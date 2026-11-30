using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class EducationalMediaService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav) : IEducationalMediaService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".webm", ".mov", ".m4v"
    };

    public async Task<List<EducationalMediaItemDto>> GetTeacherMediaAsync(int teacherId, CancellationToken ct = default)
    {
        var items = await _db.EducationalMedias
            .AsNoTracking()
            .Include(m => m.Teacher)
            .Include(m => m.Student)
            .Include(m => m.Instrument)
            .Where(m => m.TeacherId == teacherId)
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync(ct);

        return items.Select(MapDto).ToList();
    }

    public async Task<List<EducationalMediaItemDto>> GetStudentAuthorizedMediaAsync(
        int studentId,
        int? instrumentIdFilter = null,
        CancellationToken ct = default)
    {
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId)
            .Select(e => new { e.TeacherId, e.InstrumentId, e.IsActive })
            .ToListAsync(ct);

        var teacherIds = enrollments.Select(e => e.TeacherId).Distinct().ToList();
        var teacherInstrumentPairs = enrollments.Select(e => $"{e.TeacherId}:{e.InstrumentId}").ToHashSet();

        var candidates = await _db.EducationalMedias
            .AsNoTracking()
            .Include(m => m.Teacher)
            .Include(m => m.Student)
            .Include(m => m.Instrument)
            .Where(m => m.IsVisible && m.Visibility != EducationalMediaVisibility.PrivateDraft &&
                        (m.StudentId == studentId || teacherIds.Contains(m.TeacherId)))
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync(ct);

        var authorized = candidates.Where(m => IsStudentAuthorizedForItem(m, studentId, teacherIds, teacherInstrumentPairs));

        if (instrumentIdFilter.HasValue)
            authorized = authorized.Where(m => m.InstrumentId == instrumentIdFilter.Value);

        return authorized.Select(MapDto).ToList();
    }

    public async Task<ServiceResult> UploadByTeacherAsync(
        int teacherId,
        UploadEducationalMediaRequestDto req,
        Stream fileStream,
        string originalFileName,
        string contentType,
        long fileLength,
        string contentRootPath,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Title))
            return new ServiceResult(false, "عنوان محتوای آموزشی الزامی است.");

        if (fileLength <= 0)
            return new ServiceResult(false, "فایل انتخاب‌شده خالی است.");

        var ext = Path.GetExtension(originalFileName ?? string.Empty);
        EducationalMediaType mediaType;
        if (ImageExtensions.Contains(ext))
            mediaType = EducationalMediaType.Image;
        else if (VideoExtensions.Contains(ext))
            mediaType = EducationalMediaType.Video;
        else
            return new ServiceResult(false, "فرمت فایل مجاز نیست. فرمت‌های مجاز تصویر (JPG, PNG, WebP) و ویدیو (MP4, WebM, MOV) هستند.");

        var maxBytes = mediaType == EducationalMediaType.Video ? 250L * 1024 * 1024 : 20L * 1024 * 1024;
        if (fileLength > maxBytes)
            return new ServiceResult(false, mediaType == EducationalMediaType.Video
                ? "حداکثر حجم مجاز ویدیوی آموزشی ۲۵۰ مگابایت است."
                : "حداکثر حجم مجاز تصویر آموزشی ۲۰ مگابایت است.");

        int? enrollmentId = null;
        if (req.StudentId.HasValue)
        {
            var enrollment = await _db.StudentEnrollments
                .AsNoTracking()
                .Where(e => e.TeacherId == teacherId && e.StudentId == req.StudentId.Value)
                .OrderByDescending(e => e.IsActive)
                .ThenByDescending(e => e.UpdatedAt)
                .FirstOrDefaultAsync(ct);

            if (enrollment is null)
                return new ServiceResult(false, "شما فقط مجاز به تخصیص محتوای آموزشی به هنرجویان خودتان هستید.");

            enrollmentId = enrollment.Id;
        }
        else if (req.Visibility == EducationalMediaVisibility.AssignedStudentOnly)
        {
            return new ServiceResult(false, "برای سطح دسترسی «فقط هنرجوی انتخاب‌شده»، انتخاب هنرجو الزامی است.");
        }

        var folder = Path.Combine(contentRootPath, "App_Data", "educational-media", teacherId.ToString());
        Directory.CreateDirectory(folder);

        var storedFileName = $"edu-{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var physicalPath = Path.Combine(folder, storedFileName);

        await using (var fs = new FileStream(physicalPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await fileStream.CopyToAsync(fs, ct);
        }

        var now = DateTimeOffset.UtcNow;
        var entity = new EducationalMedia
        {
            TeacherId = teacherId,
            StudentId = req.StudentId,
            EnrollmentId = enrollmentId,
            InstrumentId = req.InstrumentId,
            ClassSessionId = req.ClassSessionId,
            Title = req.Title.Trim(),
            Description = req.Description?.Trim(),
            LessonTopic = req.LessonTopic?.Trim(),
            MediaType = mediaType,
            Visibility = req.Visibility,
            StorageRelativePath = Path.Combine("App_Data", "educational-media", teacherId.ToString(), storedFileName),
            OriginalFileName = Path.GetFileName(originalFileName ?? storedFileName),
            ContentType = string.IsNullOrWhiteSpace(contentType)
                ? (mediaType == EducationalMediaType.Video ? "video/mp4" : "image/jpeg")
                : contentType,
            FileSizeBytes = fileLength,
            IsVisible = req.IsVisible,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.EducationalMedias.Add(entity);
        await _db.SaveChangesAsync(ct);

        if (entity.IsVisible && entity.StudentId.HasValue && entity.Visibility != EducationalMediaVisibility.PrivateDraft)
        {
            await _nav.NotifyUserAsync(entity.StudentId.Value, "محتوای آموزشی جدید",
                $"استاد محتوای آموزشی جدید «{entity.Title}» را برای شما بارگذاری کرد.",
                "Media", "/Student/Dashboard/Media", ct);
        }

        return new ServiceResult(true, $"محتوای آموزشی «{entity.Title}» با موفقیت بارگذاری شد.", entity.Id);
    }

    public async Task<ServiceResult> UpdateMetadataByTeacherAsync(
        int teacherId,
        UpdateEducationalMediaRequestDto req,
        CancellationToken ct = default)
    {
        var entity = await _db.EducationalMedias.FirstOrDefaultAsync(m => m.Id == req.Id && m.TeacherId == teacherId, ct);
        if (entity is null)
            return new ServiceResult(false, "محتوای آموزشی مورد نظر یافت نشد.");

        if (string.IsNullOrWhiteSpace(req.Title))
            return new ServiceResult(false, "عنوان محتوا الزامی است.");

        if (req.StudentId.HasValue)
        {
            var isMyStudent = await _db.StudentEnrollments.AnyAsync(e => e.TeacherId == teacherId && e.StudentId == req.StudentId.Value, ct);
            if (!isMyStudent)
                return new ServiceResult(false, "هنرجوی انتخاب‌شده متعلق به کلاس‌های شما نیست.");
        }
        else if (req.Visibility == EducationalMediaVisibility.AssignedStudentOnly)
        {
            return new ServiceResult(false, "برای دسترسی اختصاصی، انتخاب هنرجو الزامی است.");
        }

        entity.StudentId = req.StudentId;
        entity.InstrumentId = req.InstrumentId;
        entity.Title = req.Title.Trim();
        entity.Description = req.Description?.Trim();
        entity.LessonTopic = req.LessonTopic?.Trim();
        entity.Visibility = req.Visibility;
        entity.IsVisible = req.IsVisible;
        entity.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "مشخصات محتوای آموزشی به‌روزرسانی شد.");
    }

    public async Task<ServiceResult> ToggleVisibilityByTeacherAsync(int teacherId, int mediaId, CancellationToken ct = default)
    {
        var entity = await _db.EducationalMedias.FirstOrDefaultAsync(m => m.Id == mediaId && m.TeacherId == teacherId, ct);
        if (entity is null)
            return new ServiceResult(false, "محتوای آموزشی یافت نشد.");

        entity.IsVisible = !entity.IsVisible;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, entity.IsVisible ? "محتوا برای هنرجویان مجاز قابل مشاهده شد." : "محتوا مخفی شد.");
    }

    public async Task<ServiceResult> DeleteByTeacherAsync(
        int teacherId,
        int mediaId,
        string contentRootPath,
        CancellationToken ct = default)
    {
        var entity = await _db.EducationalMedias.FirstOrDefaultAsync(m => m.Id == mediaId && m.TeacherId == teacherId, ct);
        if (entity is null)
            return new ServiceResult(false, "محتوای آموزشی یافت نشد.");

        var fullPath = Path.Combine(contentRootPath, entity.StorageRelativePath);
        _db.EducationalMedias.Remove(entity);
        await _db.SaveChangesAsync(ct);

        try
        {
            if (File.Exists(fullPath)) File.Delete(fullPath);
        }
        catch
        {
            // ignore cleanup failure
        }

        return new ServiceResult(true, "محتوای آموزشی با موفقیت حذف شد.");
    }

    public async Task<EducationalMediaFileAccessDto> AuthorizeFileAccessAsync(
        int mediaId,
        int actorUserId,
        UserRole actorRole,
        string contentRootPath,
        CancellationToken ct = default)
    {
        var media = await _db.EducationalMedias.AsNoTracking().FirstOrDefaultAsync(m => m.Id == mediaId, ct);
        if (media is null)
            return new EducationalMediaFileAccessDto(false, null, null, null);

        var allowed = actorRole switch
        {
            UserRole.Admin => true,
            UserRole.Teacher => media.TeacherId == actorUserId,
            UserRole.Student => await CanStudentAccessAsync(media, actorUserId, ct),
            _ => false
        };

        if (!allowed)
            return new EducationalMediaFileAccessDto(false, null, null, null);

        var fullPath = Path.Combine(contentRootPath, media.StorageRelativePath);
        if (!File.Exists(fullPath))
            return new EducationalMediaFileAccessDto(false, null, null, null);

        return new EducationalMediaFileAccessDto(true, fullPath, media.ContentType, media.OriginalFileName);
    }

    private async Task<bool> CanStudentAccessAsync(EducationalMedia media, int studentId, CancellationToken ct)
    {
        if (!media.IsVisible || media.Visibility == EducationalMediaVisibility.PrivateDraft)
            return false;

        if (media.Visibility == EducationalMediaVisibility.AssignedStudentOnly)
            return media.StudentId == studentId;

        if (media.StudentId.HasValue && media.StudentId.Value == studentId)
            return true;

        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId && e.TeacherId == media.TeacherId)
            .Select(e => e.InstrumentId)
            .ToListAsync(ct);

        if (enrollments.Count == 0)
            return false;

        if (media.Visibility == EducationalMediaVisibility.TeacherStudents)
            return true;

        if (media.Visibility == EducationalMediaVisibility.InstrumentEnrolledStudents)
            return !media.InstrumentId.HasValue || enrollments.Contains(media.InstrumentId.Value);

        return false;
    }

    private static bool IsStudentAuthorizedForItem(
        EducationalMedia media,
        int studentId,
        List<int> teacherIds,
        HashSet<string> teacherInstrumentPairs)
    {
        if (!media.IsVisible || media.Visibility == EducationalMediaVisibility.PrivateDraft)
            return false;

        return media.Visibility switch
        {
            EducationalMediaVisibility.AssignedStudentOnly => media.StudentId == studentId,
            EducationalMediaVisibility.TeacherStudents =>
                media.StudentId == studentId || (!media.StudentId.HasValue && teacherIds.Contains(media.TeacherId)),
            EducationalMediaVisibility.InstrumentEnrolledStudents =>
                media.StudentId == studentId ||
                (!media.StudentId.HasValue &&
                 (media.InstrumentId.HasValue
                     ? teacherInstrumentPairs.Contains($"{media.TeacherId}:{media.InstrumentId.Value}")
                     : teacherIds.Contains(media.TeacherId))),
            _ => false
        };
    }

    private EducationalMediaItemDto MapDto(EducationalMedia m) => new(
        m.Id,
        m.TeacherId,
        m.Teacher.FullName,
        m.StudentId,
        m.Student?.FullName,
        m.InstrumentId,
        m.Instrument?.Name,
        m.ClassSessionId,
        m.Title,
        m.Description,
        m.LessonTopic,
        m.MediaType,
        m.MediaType == EducationalMediaType.Video ? "ویدیو آموزشی" : "تصویر / جزوه",
        m.Visibility,
        m.Visibility switch
        {
            EducationalMediaVisibility.PrivateDraft => "پیش‌نویس (مخفی)",
            EducationalMediaVisibility.AssignedStudentOnly => "فقط هنرجوی انتخاب‌شده",
            EducationalMediaVisibility.TeacherStudents => "همه هنرجویان استاد",
            EducationalMediaVisibility.InstrumentEnrolledStudents => "هنرجویان این ساز",
            _ => "نامشخص"
        },
        m.OriginalFileName,
        m.ContentType,
        m.FileSizeBytes,
        m.IsVisible,
        _jalali.FormatJalaliDateTime(m.CreatedAt));
}
