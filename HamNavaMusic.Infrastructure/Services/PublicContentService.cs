using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class PublicContentService(
    HamNavaDbContext db,
    IDashboardNavigationService nav) : IPublicContentService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IDashboardNavigationService _nav = nav;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".webm", ".mov"
    };

    public async Task<PublicSiteSetting> GetSiteSettingAsync(CancellationToken ct = default)
        => await _db.PublicSiteSettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new PublicSiteSetting();

    public async Task<ServiceResult> UpdateSiteSettingAsync(
        int adminUserId,
        PublicSiteSetting updated,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(updated.HeroTitle))
            return new ServiceResult(false, "عنوان اصلی صفحه نخست الزامی است.");

        var current = await _db.PublicSiteSettings.FirstOrDefaultAsync(ct);
        if (current is null)
        {
            updated.Id = 1;
            updated.UpdatedAt = DateTimeOffset.UtcNow;
            _db.PublicSiteSettings.Add(updated);
        }
        else
        {
            current.HeroTitle = updated.HeroTitle.Trim();
            current.HeroSubtitle = updated.HeroSubtitle.Trim();
            current.HeroCtaText = updated.HeroCtaText.Trim();
            current.HeroCtaUrl = updated.HeroCtaUrl.Trim();
            if (!string.IsNullOrWhiteSpace(updated.HeroBackgroundImagePath))
                current.HeroBackgroundImagePath = updated.HeroBackgroundImagePath.Trim();
            current.HeroStudentsCountText = updated.HeroStudentsCountText.Trim();
            current.HeroTeachersCountText = updated.HeroTeachersCountText.Trim();
            current.HeroInstrumentsCountText = updated.HeroInstrumentsCountText.Trim();
            current.ShowFreeTrialBanner = updated.ShowFreeTrialBanner;
            current.FreeTrialBadgeText = updated.FreeTrialBadgeText.Trim();
            current.FreeTrialHeading = updated.FreeTrialHeading.Trim();
            current.FreeTrialDescription = updated.FreeTrialDescription.Trim();
            current.FreeTrialCtaText = updated.FreeTrialCtaText.Trim();
            current.ShowCtaBanner = updated.ShowCtaBanner;
            current.CtaHeading = updated.CtaHeading.Trim();
            current.CtaSubtext = updated.CtaSubtext.Trim();
            current.CtaButtonText = updated.CtaButtonText.Trim();
            current.CtaButtonUrl = updated.CtaButtonUrl.Trim();
            current.FooterSubtitle = updated.FooterSubtitle.Trim();
            current.AddressText = updated.AddressText.Trim();
            current.PrimaryPhone = updated.PrimaryPhone.Trim();
            current.SecondaryPhone = updated.SecondaryPhone.Trim();
            current.MapNeshanUrl = updated.MapNeshanUrl.Trim();
            current.InstagramUrl = updated.InstagramUrl.Trim();
            current.TelegramUrl = updated.TelegramUrl?.Trim();
            current.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "UpdatePublicSiteSetting", nameof(PublicSiteSetting), "1",
            "Updated public website settings", null, ct);

        return new ServiceResult(true, "تنظیمات و محتوای عمومی وب‌سایت با موفقیت ذخیره شد.");
    }

    public async Task<List<PublicContentItem>> GetContentItemsAsync(
        PublicContentSectionType? sectionType = null,
        bool onlyVisible = false,
        CancellationToken ct = default)
    {
        var query = _db.PublicContentItems.AsNoTracking().AsQueryable();
        if (sectionType.HasValue)
            query = query.Where(c => c.SectionType == sectionType.Value);
        if (onlyVisible)
            query = query.Where(c => c.IsVisible);

        return await query
            .OrderBy(c => c.SectionType)
            .ThenBy(c => c.DisplayOrder)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);
    }

    public async Task<ServiceResult> SaveContentItemAsync(
        int adminUserId,
        SavePublicContentItemRequestDto req,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Title))
            return new ServiceResult(false, "عنوان آیتم الزامی است.");

        var now = DateTimeOffset.UtcNow;
        PublicContentItem entity;
        if (req.Id is > 0)
        {
            entity = await _db.PublicContentItems.FirstOrDefaultAsync(c => c.Id == req.Id.Value, ct)
                ?? throw new InvalidOperationException("PublicContentItem not found.");
        }
        else
        {
            entity = new PublicContentItem { CreatedAt = now };
            _db.PublicContentItems.Add(entity);
        }

        entity.SectionType = req.SectionType;
        entity.Title = req.Title.Trim();
        entity.Subtitle = req.Subtitle?.Trim();
        entity.Description = req.Description?.Trim();
        entity.BadgeText = req.BadgeText?.Trim();
        if (!string.IsNullOrWhiteSpace(req.ImagePath))
            entity.ImagePath = req.ImagePath.Trim();
        if (req.VideoPath is not null)
            entity.VideoPath = string.IsNullOrWhiteSpace(req.VideoPath) ? null : req.VideoPath.Trim();
        entity.AltText = string.IsNullOrWhiteSpace(req.AltText) ? req.Title.Trim() : req.AltText.Trim();
        entity.LinkUrl = string.IsNullOrWhiteSpace(req.LinkUrl) ? null : req.LinkUrl.Trim();
        entity.Category = string.IsNullOrWhiteSpace(req.Category) ? null : req.Category.Trim();
        entity.DisplayOrder = Math.Max(1, req.DisplayOrder);
        entity.IsVisible = req.IsVisible;
        entity.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SavePublicContentItem", nameof(PublicContentItem),
            entity.Id.ToString(), $"Section={entity.SectionType}, Title={entity.Title}", null, ct);

        return new ServiceResult(true, "آیتم محتوای عمومی با موفقیت ذخیره شد.", entity.Id);
    }

    public async Task<ServiceResult> ToggleContentVisibilityAsync(int adminUserId, int itemId, CancellationToken ct = default)
    {
        var item = await _db.PublicContentItems.FirstOrDefaultAsync(c => c.Id == itemId, ct);
        if (item is null)
            return new ServiceResult(false, "آیتم مورد نظر یافت نشد.");

        item.IsVisible = !item.IsVisible;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "TogglePublicContentVisibility", nameof(PublicContentItem),
            item.Id.ToString(), $"IsVisible={item.IsVisible}", null, ct);

        return new ServiceResult(true, item.IsVisible ? "آیتم در سایت منتشر شد." : "آیتم در سایت مخفی شد.");
    }

    public async Task<ServiceResult> MoveContentOrderAsync(int adminUserId, int itemId, int delta, CancellationToken ct = default)
    {
        var item = await _db.PublicContentItems.FirstOrDefaultAsync(c => c.Id == itemId, ct);
        if (item is null)
            return new ServiceResult(false, "آیتم یافت نشد.");

        var siblings = await _db.PublicContentItems
            .Where(c => c.SectionType == item.SectionType)
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

        var idx = siblings.FindIndex(x => x.Id == itemId);
        if (idx < 0) return new ServiceResult(false, "آیتم یافت نشد.");

        var swapIdx = idx + (delta < 0 ? -1 : 1);
        if (swapIdx >= 0 && swapIdx < siblings.Count)
        {
            (siblings[idx], siblings[swapIdx]) = (siblings[swapIdx], siblings[idx]);
        }

        for (var i = 0; i < siblings.Count; i++)
        {
            siblings[i].DisplayOrder = i + 1;
            siblings[i].UpdatedAt = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "ترتیب نمایش به‌روزرسانی شد.");
    }

    public async Task<ServiceResult> DeleteContentItemAsync(int adminUserId, int itemId, CancellationToken ct = default)
    {
        var item = await _db.PublicContentItems.FirstOrDefaultAsync(c => c.Id == itemId, ct);
        if (item is null)
            return new ServiceResult(false, "آیتم یافت نشد.");

        _db.PublicContentItems.Remove(item);
        await _db.SaveChangesAsync(ct);

        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "DeletePublicContentItem", nameof(PublicContentItem),
            itemId.ToString(), item.Title, null, ct);

        return new ServiceResult(true, "آیتم با موفقیت حذف شد.");
    }

    public async Task<PublicMediaUploadResult> UploadPublicMediaAsync(
        Stream fileStream,
        string originalFileName,
        long fileLength,
        string webRootPath,
        string subFolder,
        bool isVideo,
        CancellationToken ct = default)
    {
        if (fileLength <= 0)
            return new PublicMediaUploadResult(false, "فایل انتخاب‌شده خالی است.");

        var maxBytes = isVideo ? 120L * 1024 * 1024 : 15L * 1024 * 1024;
        if (fileLength > maxBytes)
            return new PublicMediaUploadResult(false, isVideo ? "حداکثر حجم ویدیو ۱۲۰ مگابایت است." : "حداکثر حجم تصویر ۱۵ مگابایت است.");

        var ext = Path.GetExtension(originalFileName ?? string.Empty);
        var allowed = isVideo ? VideoExtensions : ImageExtensions;
        if (string.IsNullOrWhiteSpace(ext) || !allowed.Contains(ext))
            return new PublicMediaUploadResult(false, isVideo
                ? "فرمت ویدیو مجاز نیست (MP4, WebM, MOV)."
                : "فرمت تصویر مجاز نیست (JPG, PNG, WebP, GIF).");

        var safeFolder = string.Concat((subFolder ?? "cms").Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'));
        if (string.IsNullOrWhiteSpace(safeFolder)) safeFolder = "cms";

        var dir = Path.Combine(webRootPath, "uploads", safeFolder);
        Directory.CreateDirectory(dir);

        var fileName = $"{safeFolder}-{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(dir, fileName);

        await using (var fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await fileStream.CopyToAsync(fs, ct);
        }

        return new PublicMediaUploadResult(true, "فایل با موفقیت بارگذاری شد.", $"/uploads/{safeFolder}/{fileName}");
    }

    public async Task<ServiceResult> SubmitContactMessageAsync(
        string fullName,
        string phoneNumber,
        string message,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(phoneNumber) || string.IsNullOrWhiteSpace(message))
            return new ServiceResult(false, "لطفاً نام، شماره تماس و متن پیام را کامل وارد کنید.");

        _db.ContactMessages.Add(new ContactMessage
        {
            FullName = fullName.Trim(),
            PhoneNumber = PhoneNumberNormalizer.ToEnglishDigits(phoneNumber).Trim(),
            Message = message.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        return new ServiceResult(true, "پیام شما با موفقیت ثبت شد. همکاران ما در اسرع وقت با شما تماس می‌گیرند.");
    }

    public Task<List<ContactMessage>> GetContactMessagesAsync(CancellationToken ct = default)
        => _db.ContactMessages.AsNoTracking().OrderByDescending(m => m.CreatedAt).Take(100).ToListAsync(ct);

    public async Task<ServiceResult> MarkContactMessageReviewedAsync(int adminUserId, int id, CancellationToken ct = default)
    {
        var msg = await _db.ContactMessages.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (msg is null) return new ServiceResult(false, "پیام یافت نشد.");

        msg.IsReviewed = !msg.IsReviewed;
        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, msg.IsReviewed ? "پیام به عنوان بررسی‌شده علامت‌گذاری شد." : "وضعیت پیام به بررسی‌نشده بازگشت.");
    }
}
