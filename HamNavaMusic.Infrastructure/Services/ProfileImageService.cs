using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace HamNavaMusic.Infrastructure.Services;

public class ProfileImageService(
    HamNavaDbContext db,
    IConfiguration configuration) : IProfileImageService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IConfiguration _configuration = configuration;

    private static readonly ConcurrentDictionary<int, SemaphoreSlim> UserLocks = new();
    private static readonly SemaphoreSlim FfmpegGate = new(Math.Max(2, Environment.ProcessorCount / 2));

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    private const long MaxUploadBytes = 30 * 1024 * 1024; // 50 MB

    public async Task<ProfileImageResult> UploadProfileImageAsync(
        int userId,
        Stream fileStream,
        string originalFileName,
        long fileLength,
        string webRootPath,
        CancellationToken ct = default)
    {
        if (userId <= 0)
            return new ProfileImageResult(false, "کاربر نامعتبر است.");

        if (fileLength <= 0)
            return new ProfileImageResult(false, "فایل انتخاب‌شده خالی است.");

        if (fileLength > MaxUploadBytes)
            return new ProfileImageResult(false, "حجم تصویر نباید بیشتر از ۱۰ مگابایت باشد.");

        var ext = Path.GetExtension(originalFileName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
            return new ProfileImageResult(false, "فرمت تصویر مجاز نیست. فرمت‌های مجاز: JPG، PNG، WebP، GIF، BMP");

        var tempId = Guid.NewGuid().ToString("N");
        var tempInputPath = Path.Combine(Path.GetTempPath(), $"hn_av_in_{tempId}{ext}");
        var tempOutputPath = Path.Combine(Path.GetTempPath(), $"hn_av_out_{tempId}.webp");

        try
        {
            await using (var fs = new FileStream(tempInputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                             81920, useAsync: true))
            {
                await fileStream.CopyToAsync(fs, ct);
            }

            var actualInputSize = new FileInfo(tempInputPath).Length;
            var targetMaxBytes = (long)Math.Floor(actualInputSize * 0.90);

            var ffmpegExe = _configuration["Ffmpeg:ExecutablePath"];
            if (string.IsNullOrWhiteSpace(ffmpegExe))
                ffmpegExe = "ffmpeg";

            // Convert to WebP and ensure at least 10% size reduction when possible
            var qualityLevels = new[] { 80, 65, 50, 35, 22 };
            var converted = false;

            await FfmpegGate.WaitAsync(ct);
            try
            {
                foreach (var q in qualityLevels)
                {
                    var ok = await RunFfmpegAsync(ffmpegExe, tempInputPath, tempOutputPath, q, ct);
                    if (!ok)
                        return new ProfileImageResult(false,
                            "تبدیل تصویر به WebP با خطا مواجه شد. لطفاً فایل تصویر معتبر انتخاب کنید.");

                    var outInfo = new FileInfo(tempOutputPath);
                    if (outInfo.Exists && outInfo.Length > 0)
                    {
                        converted = true;
                        if (outInfo.Length <= targetMaxBytes)
                            break;
                    }
                }
            }
            catch (Win32Exception)
            {
                return new ProfileImageResult(false, "ابزار ffmpeg روی سرور نصب یا در PATH یافت نشد.");
            }
            finally
            {
                FfmpegGate.Release();
            }

            if (!converted || !File.Exists(tempOutputPath))
                return new ProfileImageResult(false, "خطا در پردازش تصویر پروفایل.");

            var avatarsDir = Path.Combine(webRootPath, "uploads", "avatars");
            Directory.CreateDirectory(avatarsDir);

            var finalFileName = $"avatar-{userId}-{Guid.NewGuid():N}.webp";
            var finalPhysicalPath = Path.Combine(avatarsDir, finalFileName);
            var finalRelativePath = $"/uploads/avatars/{finalFileName}";

            // Serialize per-user DB + old-file cleanup so concurrent uploads/deletes never race
            var userLock = UserLocks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
            await userLock.WaitAsync(ct);
            try
            {
                var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
                if (user is null)
                    return new ProfileImageResult(false, "حساب کاربری یافت نشد.");

                File.Move(tempOutputPath, finalPhysicalPath, overwrite: true);

                var oldPath = user.ProfileImagePath;
                user.ProfileImagePath = finalRelativePath;
                user.UpdatedAt = DateTimeOffset.UtcNow;
                await _db.SaveChangesAsync(ct);

                DeletePhysicalAvatarIfSafe(webRootPath, oldPath);
            }
            finally
            {
                userLock.Release();
            }

            return new ProfileImageResult(true, "تصویر پروفایل با موفقیت به WebP تبدیل و ذخیره شد.", finalRelativePath);
        }
        finally
        {
            TryDeleteFile(tempInputPath);
            TryDeleteFile(tempOutputPath);
        }
    }

    public async Task<ProfileImageResult> DeleteProfileImageAsync(
        int userId,
        string webRootPath,
        CancellationToken ct = default)
    {
        if (userId <= 0)
            return new ProfileImageResult(false, "کاربر نامعتبر است.");

        var userLock = UserLocks.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));
        await userLock.WaitAsync(ct);
        try
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null)
                return new ProfileImageResult(false, "حساب کاربری یافت نشد.");

            var oldPath = user.ProfileImagePath;
            user.ProfileImagePath = null;
            user.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);

            DeletePhysicalAvatarIfSafe(webRootPath, oldPath);
            return new ProfileImageResult(true, "تصویر پروفایل با موفقیت حذف شد.", null);
        }
        finally
        {
            userLock.Release();
        }
    }

    private static async Task<bool> RunFfmpegAsync(
        string ffmpegExe,
        string inputPath,
        string outputPath,
        int quality,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegExe,
            Arguments =
                $"-y -hide_banner -loglevel error -i \"{inputPath}\" -vf \"scale='min(512,iw)':-1\" -c:v libwebp -compression_level 6 -q:v {quality} \"{outputPath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi);
        if (proc is null)
            return false;

        await proc.WaitForExitAsync(ct);
        return proc.ExitCode == 0;
    }

    private static void DeletePhysicalAvatarIfSafe(string webRootPath, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return;

        if (!relativePath.StartsWith("/uploads/avatars/", StringComparison.OrdinalIgnoreCase))
            return;

        var fileName = Path.GetFileName(relativePath);
        if (string.IsNullOrWhiteSpace(fileName))
            return;

        var fullPath = Path.Combine(webRootPath, "uploads", "avatars", fileName);
        TryDeleteFile(fullPath);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // Ignore transient cleanup failures
        }
    }
}
