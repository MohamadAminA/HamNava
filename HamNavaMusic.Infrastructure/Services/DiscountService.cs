using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class DiscountService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav) : IDiscountService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<List<DiscountCodeItemDto>> GetDiscountCodesAsync(
        int? ownerTeacherId = null,
        bool? isBirthdayGenerated = null,
        CancellationToken ct = default)
    {
        var query = _db.DiscountCodes
            .AsNoTracking()
            .Include(d => d.OwnerTeacher)
            .Include(d => d.TargetUser)
            .Include(d => d.Redemptions)
            .AsQueryable();

        if (ownerTeacherId.HasValue)
            query = query.Where(d => d.OwnerTeacherId == ownerTeacherId.Value);

        if (isBirthdayGenerated.HasValue)
            query = query.Where(d => d.IsBirthdayGenerated == isBirthdayGenerated.Value);

        var items = await query
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);

        return items.Select(MapDiscountDto).ToList();
    }

    public async Task<List<DiscountRedemptionItemDto>> GetRedemptionsAsync(
        int? discountCodeId = null,
        int? ownerTeacherId = null,
        CancellationToken ct = default)
    {
        var query = _db.DiscountRedemptions
            .AsNoTracking()
            .Include(r => r.DiscountCode)
            .Include(r => r.User)
            .AsQueryable();

        if (discountCodeId.HasValue)
            query = query.Where(r => r.DiscountCodeId == discountCodeId.Value);

        if (ownerTeacherId.HasValue)
            query = query.Where(r => r.DiscountCode.OwnerTeacherId == ownerTeacherId.Value);

        var items = await query
            .OrderByDescending(r => r.RedeemedAt)
            .Take(300)
            .ToListAsync(ct);

        return items.Select(r => new DiscountRedemptionItemDto(
            r.Id,
            r.DiscountCodeId,
            r.DiscountCode.Code,
            r.DiscountCode.Title,
            r.UserId,
            r.User.FullName,
            JalaliDateService.ToPersianDigits(r.User.PhoneNumber),
            r.EnrollmentId,
            r.OriginalAmount,
            r.DiscountAppliedAmount,
            r.FinalAmount,
            r.TeacherCommissionAmount,
            _jalali.FormatJalaliDateTime(r.RedeemedAt))).ToList();
    }

    public async Task<ServiceResult> SaveAdminDiscountCodeAsync(
        int adminUserId,
        SaveDiscountCodeRequestDto req,
        CancellationToken ct = default)
    {
        var normalizedCode = NormalizeCode(req.Code);
        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length < 3 || normalizedCode.Length > 32)
            return new ServiceResult(false, "کد تخفیف باید بین ۳ تا ۳۲ کاراکتر لاتین یا عدد باشد.");

        if (string.IsNullOrWhiteSpace(req.Title))
            return new ServiceResult(false, "عنوان کمپین تخفیف الزامی است.");

        var validationError = ValidateDiscountNumbers(req);
        if (validationError is not null)
            return new ServiceResult(false, validationError);

        if (!TryParseDates(req.ValidFromJalali, req.ValidToJalali, out var validFrom, out var validTo, out var dateErr))
            return new ServiceResult(false, dateErr!);

        var duplicateExists = await _db.DiscountCodes.AnyAsync(
            d => d.Code == normalizedCode && (!req.Id.HasValue || d.Id != req.Id.Value), ct);
        if (duplicateExists)
            return new ServiceResult(false, "این کد تخفیف قبلاً ثبت شده است.");

        var now = DateTimeOffset.UtcNow;
        DiscountCode entity;
        if (req.Id is > 0)
        {
            entity = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == req.Id.Value, ct)
                ?? throw new InvalidOperationException("DiscountCode not found.");
        }
        else
        {
            entity = new DiscountCode
            {
                CreatedByUserId = adminUserId,
                CreatedAt = now
            };
            _db.DiscountCodes.Add(entity);
        }

        entity.Code = normalizedCode;
        entity.Title = req.Title.Trim();
        entity.Description = req.Description?.Trim();
        entity.DiscountType = req.DiscountType;
        entity.DiscountValue = Math.Round(req.DiscountValue, 2, MidpointRounding.AwayFromZero);
        entity.MaxDiscountAmount = req.MaxDiscountAmount.HasValue && req.MaxDiscountAmount.Value > 0
            ? Math.Round(req.MaxDiscountAmount.Value, 2, MidpointRounding.AwayFromZero)
            : null;
        entity.MinPurchaseAmount = Math.Max(0m, Math.Round(req.MinPurchaseAmount, 2, MidpointRounding.AwayFromZero));
        entity.ValidFrom = validFrom;
        entity.ValidTo = validTo;
        entity.UsageLimit = req.UsageLimit is > 0 ? req.UsageLimit : null;
        entity.PerUserUsageLimit = Math.Max(1, req.PerUserUsageLimit);
        entity.IsActive = req.IsActive;
        entity.IsApproved = true;
        entity.AllowedPlanIdsCsv = ToCsv(req.AllowedPlanIds);
        entity.AllowedInstrumentIdsCsv = ToCsv(req.AllowedInstrumentIds);
        entity.AllowedUserIdsCsv = ToCsv(req.AllowedUserIds);
        entity.TeacherCommissionPercent = req.TeacherCommissionPercent.HasValue && req.TeacherCommissionPercent.Value >= 0
            ? Math.Round(req.TeacherCommissionPercent.Value, 2)
            : entity.TeacherCommissionPercent;
        entity.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveDiscountCode", nameof(DiscountCode),
            entity.Id.ToString(), $"Code={entity.Code}, Type={entity.DiscountType}, Value={entity.DiscountValue}", null, ct);

        return new ServiceResult(true, $"کد تخفیف «{entity.Code}» با موفقیت ذخیره شد.", entity.Id);
    }

    public async Task<ServiceResult> SaveTeacherDiscountCodeAsync(
        int teacherId,
        SaveDiscountCodeRequestDto req,
        CancellationToken ct = default)
    {
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        if (!setting.AllowTeacherDiscountCodes)
            return new ServiceResult(false, "ایجاد کد تخفیف توسط اساتید در حال حاضر توسط مدیریت غیرفعال شده است.");

        var teacher = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher && u.IsActive, ct);
        if (teacher is null)
            return new ServiceResult(false, "حساب استاد معتبر نیست.");

        var normalizedCode = NormalizeCode(req.Code);
        if (string.IsNullOrWhiteSpace(normalizedCode) || normalizedCode.Length < 3 || normalizedCode.Length > 32)
            return new ServiceResult(false, "کد تخفیف باید بین ۳ تا ۳۲ کاراکتر لاتین یا عدد باشد.");

        if (string.IsNullOrWhiteSpace(req.Title))
            return new ServiceResult(false, "عنوان کد تخفیف الزامی است.");

        var validationError = ValidateDiscountNumbers(req);
        if (validationError is not null)
            return new ServiceResult(false, validationError);

        if (req.DiscountType == DiscountValueType.Percent && req.DiscountValue > setting.TeacherDiscountMaxPercent)
            return new ServiceResult(false,
                $"حداکثر درصد مجاز کد تخفیف استاد {PersianTextHelper.ToPersianDigits(setting.TeacherDiscountMaxPercent.ToString("0.#"))}٪ است.");

        if (req.DiscountType == DiscountValueType.FixedAmount && req.DiscountValue > setting.TeacherDiscountMaxFixedAmount)
            return new ServiceResult(false,
                $"حداکثر مبلغ مجاز کد تخفیف استاد {PersianTextHelper.ToPersianDigits(setting.TeacherDiscountMaxFixedAmount.ToString("N0"))} تومان است.");

        var usageLimit = req.UsageLimit is > 0
            ? Math.Min(req.UsageLimit.Value, setting.TeacherDiscountMaxUsageLimit)
            : setting.TeacherDiscountMaxUsageLimit;

        if (!TryParseDates(req.ValidFromJalali, req.ValidToJalali, out var validFrom, out var validTo, out var dateErr))
            return new ServiceResult(false, dateErr!);

        var duplicateExists = await _db.DiscountCodes.AnyAsync(
            d => d.Code == normalizedCode && (!req.Id.HasValue || d.Id != req.Id.Value), ct);
        if (duplicateExists)
            return new ServiceResult(false, "این کد تخفیف قبلاً در سیستم ثبت شده است.");

        var now = DateTimeOffset.UtcNow;
        DiscountCode entity;
        if (req.Id is > 0)
        {
            entity = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == req.Id.Value && d.OwnerTeacherId == teacherId, ct)
                ?? throw new InvalidOperationException("Teacher discount code not found.");
        }
        else
        {
            entity = new DiscountCode
            {
                OwnerTeacherId = teacherId,
                CreatedByUserId = teacherId,
                CreatedAt = now
            };
            _db.DiscountCodes.Add(entity);
        }

        entity.Code = normalizedCode;
        entity.Title = req.Title.Trim();
        entity.Description = req.Description?.Trim();
        entity.DiscountType = req.DiscountType;
        entity.DiscountValue = Math.Round(req.DiscountValue, 2, MidpointRounding.AwayFromZero);
        entity.MaxDiscountAmount = req.MaxDiscountAmount.HasValue && req.MaxDiscountAmount.Value > 0
            ? Math.Round(req.MaxDiscountAmount.Value, 2, MidpointRounding.AwayFromZero)
            : null;
        entity.MinPurchaseAmount = Math.Max(0m, Math.Round(req.MinPurchaseAmount, 2, MidpointRounding.AwayFromZero));
        entity.ValidFrom = validFrom;
        entity.ValidTo = validTo;
        entity.UsageLimit = usageLimit;
        entity.PerUserUsageLimit = 1;
        entity.IsActive = req.IsActive;
        entity.IsApproved = !setting.TeacherDiscountRequireApproval;
        entity.TeacherCommissionPercent = setting.TeacherDiscountCommissionPercent;
        entity.AllowedPlanIdsCsv = ToCsv(req.AllowedPlanIds);
        entity.AllowedInstrumentIdsCsv = ToCsv(req.AllowedInstrumentIds);
        entity.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        if (!entity.IsApproved)
        {
            var admins = await _db.Users.Where(u => u.Role == UserRole.Admin && u.IsActive).Select(u => u.Id).ToListAsync(ct);
            foreach (var adminId in admins)
            {
                await _nav.NotifyUserAsync(adminId, "درخواست کد تخفیف استاد",
                    $"استاد {teacher.FullName} کد تخفیف «{entity.Code}» را برای تأیید ثبت کرده است.",
                    "Discount", "/Admin/Discounts", ct);
            }
        }

        await _nav.LogAuditAsync(teacherId, UserRole.Teacher, "SaveTeacherDiscountCode", nameof(DiscountCode),
            entity.Id.ToString(), $"Code={entity.Code}, Approved={entity.IsApproved}", null, ct);

        return new ServiceResult(true,
            entity.IsApproved
                ? $"کد تخفیف «{entity.Code}» فعال و آماده اشتراک‌گذاری شد."
                : $"کد تخفیف «{entity.Code}» ثبت شد و پس از تأیید مدیریت فعال خواهد شد.",
            entity.Id);
    }

    public async Task<ServiceResult> ToggleDiscountCodeActiveAsync(
        int actorUserId,
        UserRole actorRole,
        int discountCodeId,
        CancellationToken ct = default)
    {
        var code = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == discountCodeId, ct);
        if (code is null)
            return new ServiceResult(false, "کد تخفیف یافت نشد.");

        if (actorRole == UserRole.Teacher && code.OwnerTeacherId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به مدیریت کدهای تخفیف خودتان هستید.");

        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "عدم دسترسی.");

        code.IsActive = !code.IsActive;
        code.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new ServiceResult(true,
            code.IsActive ? $"کد «{code.Code}» فعال شد." : $"کد «{code.Code}» غیرفعال شد.");
    }

    public async Task<ServiceResult> SetDiscountCodeApprovalAsync(
        int adminUserId,
        int discountCodeId,
        bool approved,
        CancellationToken ct = default)
    {
        var code = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == discountCodeId, ct);
        if (code is null)
            return new ServiceResult(false, "کد تخفیف یافت نشد.");

        code.IsApproved = approved;
        code.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        if (code.OwnerTeacherId.HasValue)
        {
            await _nav.NotifyUserAsync(code.OwnerTeacherId.Value,
                approved ? "تأیید کد تخفیف استاد" : "رد کد تخفیف استاد",
                approved
                    ? $"کد تخفیف «{code.Code}» توسط مدیریت تأیید و فعال شد."
                    : $"کد تخفیف «{code.Code}» توسط مدیریت تأیید نشد.",
                "Discount", "/Teacher/Dashboard/Discounts", ct);
        }

        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "ApproveDiscountCode", nameof(DiscountCode),
            code.Id.ToString(), $"Approved={approved}", null, ct);

        return new ServiceResult(true, approved ? "کد تخفیف تأیید شد." : "کد تخفیف رد شد.");
    }

    public async Task<DiscountPreviewResultDto> PreviewDiscountAsync(
        string? rawCode,
        int studentId,
        int planId,
        int instrumentId,
        decimal originalAmount,
        CancellationToken ct = default)
    {
        var normalized = NormalizeCode(rawCode);
        if (string.IsNullOrWhiteSpace(normalized))
            return new DiscountPreviewResultDto(false, "لطفاً کد تخفیف را وارد کنید.", null, null, null, originalAmount, 0m, originalAmount);

        var code = await _db.DiscountCodes
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Code == normalized, ct);

        if (code is null)
            return new DiscountPreviewResultDto(false, "کد تخفیف واردشده یافت نشد.", null, normalized, null, originalAmount, 0m, originalAmount);

        if (!code.IsActive || !code.IsApproved)
            return new DiscountPreviewResultDto(false, "این کد تخفیف در حال حاضر فعال نیست.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        var today = _jalali.TodayIran();
        if (code.ValidFrom.HasValue && today < code.ValidFrom.Value)
            return new DiscountPreviewResultDto(false, "زمان شروع اعتبار این کد تخفیف هنوز فرا نرسیده است.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        if (code.ValidTo.HasValue && today > code.ValidTo.Value)
            return new DiscountPreviewResultDto(false, "مهلت اعتبار این کد تخفیف به پایان رسیده است.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        if (code.UsageLimit.HasValue && code.UsedCount >= code.UsageLimit.Value)
            return new DiscountPreviewResultDto(false, "سقف تعداد استفاده از این کد تخفیف تکمیل شده است.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        if (originalAmount < code.MinPurchaseAmount)
            return new DiscountPreviewResultDto(false,
                $"حداقل مبلغ خرید برای استفاده از این کد {PersianTextHelper.ToPersianDigits(code.MinPurchaseAmount.ToString("N0"))} تومان است.",
                null, normalized, code.Title, originalAmount, 0m, originalAmount);

        if (code.TargetUserId.HasValue && code.TargetUserId.Value != studentId)
            return new DiscountPreviewResultDto(false, "این کد تخفیف اختصاصی برای کاربر دیگری صادر شده است.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        if (!MatchesCsv(code.AllowedUserIdsCsv, studentId))
            return new DiscountPreviewResultDto(false, "این کد تخفیف برای حساب کاربری شما مجاز نیست.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        if (!MatchesCsv(code.AllowedPlanIdsCsv, planId))
            return new DiscountPreviewResultDto(false, "این کد تخفیف برای پلن آموزشی انتخاب‌شده قابل اعمال نیست.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        if (!MatchesCsv(code.AllowedInstrumentIdsCsv, instrumentId))
            return new DiscountPreviewResultDto(false, "این کد تخفیف برای ساز انتخاب‌شده قابل اعمال نیست.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        var userUsedCount = await _db.DiscountRedemptions
            .CountAsync(r => r.DiscountCodeId == code.Id && r.UserId == studentId, ct);
        if (userUsedCount >= Math.Max(1, code.PerUserUsageLimit))
            return new DiscountPreviewResultDto(false, "شما قبلاً از این کد تخفیف به میزان مجاز استفاده کرده‌اید.", null, normalized, code.Title, originalAmount, 0m, originalAmount);

        decimal discountAmount = code.DiscountType == DiscountValueType.Percent
            ? Math.Round(originalAmount * (code.DiscountValue / 100m), 2, MidpointRounding.AwayFromZero)
            : Math.Round(code.DiscountValue, 2, MidpointRounding.AwayFromZero);

        if (code.MaxDiscountAmount.HasValue && code.MaxDiscountAmount.Value > 0 && discountAmount > code.MaxDiscountAmount.Value)
            discountAmount = code.MaxDiscountAmount.Value;

        if (discountAmount > originalAmount)
            discountAmount = originalAmount;

        var finalAmount = Math.Max(0m, Math.Round(originalAmount - discountAmount, 2, MidpointRounding.AwayFromZero));

        return new DiscountPreviewResultDto(
            true,
            null,
            code.Id,
            code.Code,
            code.Title,
            originalAmount,
            discountAmount,
            finalAmount,
            code.IsBirthdayGenerated);
    }

    public async Task<ServiceResult> RecordRedemptionAsync(
        int discountCodeId,
        int userId,
        int enrollmentId,
        decimal originalAmount,
        decimal discountAppliedAmount,
        CancellationToken ct = default)
    {
        var code = await _db.DiscountCodes.FirstOrDefaultAsync(d => d.Id == discountCodeId, ct);
        if (code is null)
            return new ServiceResult(false, "کد تخفیف یافت نشد.");

        if (await _db.DiscountRedemptions.AnyAsync(r => r.EnrollmentId == enrollmentId, ct))
            return new ServiceResult(true, "کد تخفیف قبلاً برای این ثبت‌نام اعمال شده است.");

        var finalAmount = Math.Max(0m, Math.Round(originalAmount - discountAppliedAmount, 2, MidpointRounding.AwayFromZero));
        decimal teacherCommission = 0m;
        if (code.OwnerTeacherId.HasValue && code.TeacherCommissionPercent is > 0)
        {
            teacherCommission = Math.Round(finalAmount * (code.TeacherCommissionPercent.Value / 100m), 2, MidpointRounding.AwayFromZero);
        }

        _db.DiscountRedemptions.Add(new DiscountRedemption
        {
            DiscountCodeId = code.Id,
            UserId = userId,
            EnrollmentId = enrollmentId,
            OriginalAmount = originalAmount,
            DiscountAppliedAmount = discountAppliedAmount,
            FinalAmount = finalAmount,
            TeacherCommissionAmount = teacherCommission,
            RedeemedAt = DateTimeOffset.UtcNow
        });

        code.UsedCount += 1;
        code.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new ServiceResult(true, "استفاده از کد تخفیف ثبت شد.");
    }

    public async Task<DiscountCodeItemDto?> EnsureStudentBirthdayDiscountAsync(
        int studentId,
        CancellationToken ct = default)
    {
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        if (!setting.BirthdayDiscountEnabled)
            return null;

        var student = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == studentId && u.Role == UserRole.Student && u.IsActive, ct);
        if (student?.BirthDate is null)
            return null;

        if (setting.BirthdayDiscountActiveStudentsOnly)
        {
            var hasActive = await _db.StudentEnrollments.AnyAsync(e => e.StudentId == studentId && e.IsActive, ct);
            if (!hasActive)
                return null;
        }

        var today = _jalali.TodayIran();
        var currentJYear = _jalali.ToJalali(today).Year;
        var bdayJ = _jalali.ToJalali(student.BirthDate.Value);

        // Build this Jalali year's birthday in Gregorian safely
        var pc = new System.Globalization.PersianCalendar();
        var maxDayInMonth = pc.GetDaysInMonth(currentJYear, bdayJ.Month);
        var targetDay = Math.Min(bdayJ.Day, maxDayInMonth);
        var birthdayThisYear = DateOnly.FromDateTime(pc.ToDateTime(currentJYear, bdayJ.Month, targetDay, 0, 0, 0, 0));

        var windowStart = birthdayThisYear.AddDays(-Math.Max(0, setting.BirthdayDiscountValidDaysBefore));
        var windowEnd = birthdayThisYear.AddDays(Math.Max(0, setting.BirthdayDiscountValidDaysAfter));

        var existing = await _db.DiscountCodes
            .AsNoTracking()
            .Include(d => d.Redemptions)
            .Include(d => d.TargetUser)
            .FirstOrDefaultAsync(d => d.IsBirthdayGenerated
                                      && d.TargetUserId == studentId
                                      && d.BirthdayCycleYear == currentJYear, ct);

        if (existing is not null)
        {
            if (existing.IsActive && existing.UsedCount == 0 && today >= existing.ValidFrom && today <= existing.ValidTo)
                return MapDiscountDto(existing);
            return null;
        }

        if (today < windowStart || today > windowEnd)
            return null;

        var now = DateTimeOffset.UtcNow;
        var generatedCode = $"HNB{currentJYear % 100:D2}{studentId}{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";

        var entity = new DiscountCode
        {
            Code = generatedCode,
            Title = $"هدیه تولد سال {PersianTextHelper.ToPersianDigits(currentJYear)} — {student.FullName}",
            Description = "تخفیف خودکار جشن تولد آکادمی موسیقی هم‌نوا",
            DiscountType = setting.BirthdayDiscountType,
            DiscountValue = setting.BirthdayDiscountValue,
            MaxDiscountAmount = setting.BirthdayDiscountMaxAmount,
            MinPurchaseAmount = setting.BirthdayDiscountMinPurchaseAmount,
            ValidFrom = windowStart,
            ValidTo = windowEnd,
            UsageLimit = 1,
            PerUserUsageLimit = 1,
            IsActive = true,
            IsApproved = true,
            IsBirthdayGenerated = true,
            BirthdayCycleYear = currentJYear,
            TargetUserId = studentId,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.DiscountCodes.Add(entity);
        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(
            studentId,
            "تولدت مبارک! کد تخفیف هدیه هم‌نوا",
            $"به مناسبت زادروز شما، کد تخفیف اختصاصی {entity.Code} تا تاریخ {_jalali.FormatJalaliDate(windowEnd)} برای ثبت‌نام شما فعال شد.",
            "Birthday",
            "/Student/Dashboard/Enroll",
            ct);

        entity.TargetUser = student;
        return MapDiscountDto(entity);
    }

    public async Task<ServiceResult> GenerateDueBirthdayDiscountsAsync(
        int? adminUserId = null,
        CancellationToken ct = default)
    {
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        if (!setting.BirthdayDiscountEnabled)
            return new ServiceResult(false, "کمپین تخفیف تولد در تنظیمات غیرفعال است.");

        var studentIds = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Student && u.IsActive && u.BirthDate != null)
            .Select(u => u.Id)
            .ToListAsync(ct);

        var created = 0;
        foreach (var sid in studentIds)
        {
            var todayJYear = _jalali.ToJalali(_jalali.TodayIran()).Year;
            var alreadyExists = await _db.DiscountCodes.AnyAsync(
                d => d.IsBirthdayGenerated && d.TargetUserId == sid && d.BirthdayCycleYear == todayJYear, ct);
            if (alreadyExists) continue;

            var res = await EnsureStudentBirthdayDiscountAsync(sid, ct);
            if (res is not null) created++;
        }

        if (adminUserId.HasValue)
        {
            await _nav.LogAuditAsync(adminUserId.Value, UserRole.Admin, "GenerateBirthdayDiscounts",
                nameof(DiscountCode), "Birthday", $"GeneratedCount={created}", null, ct);
        }

        return new ServiceResult(true,
            created > 0
                ? $"{PersianTextHelper.ToPersianDigits(created)} کد تخفیف تولد جدید برای هنرجویان واجد شرایط صادر شد."
                : "همه هنرجویان واجد شرایط در بازه تولد، قبلاً کد خود را دریافت کرده‌اند.");
    }

    public async Task<BirthdayDiscountOverviewDto> GetBirthdayDiscountOverviewAsync(CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var codes = await _db.DiscountCodes
            .AsNoTracking()
            .Include(d => d.TargetUser)
            .Include(d => d.Redemptions)
            .Where(d => d.IsBirthdayGenerated)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);

        var dtos = codes.Select(MapDiscountDto).ToList();
        var redeemed = codes.Count(c => c.UsedCount > 0);
        var unusedActive = codes.Count(c => c.UsedCount == 0 && c.IsActive && (!c.ValidTo.HasValue || c.ValidTo.Value >= today));
        var expiredUnused = codes.Count(c => c.UsedCount == 0 && (!c.IsActive || (c.ValidTo.HasValue && c.ValidTo.Value < today)));
        var totalImpact = dtos.Sum(d => d.TotalDiscountImpact);

        return new BirthdayDiscountOverviewDto(
            codes.Count,
            redeemed,
            unusedActive,
            expiredUnused,
            totalImpact,
            dtos);
    }

    private DiscountCodeItemDto MapDiscountDto(DiscountCode d)
    {
        var impact = d.Redemptions?.Sum(r => r.DiscountAppliedAmount) ?? 0m;
        var commission = d.Redemptions?.Sum(r => r.TeacherCommissionAmount) ?? 0m;
        return new DiscountCodeItemDto(
            d.Id,
            d.Code,
            d.Title,
            d.Description,
            d.DiscountType,
            d.DiscountType == DiscountValueType.Percent ? "درصدی" : "مبلغ ثابت",
            d.DiscountValue,
            d.MaxDiscountAmount,
            d.MinPurchaseAmount,
            d.ValidFrom.HasValue ? _jalali.FormatJalaliDate(d.ValidFrom.Value) : null,
            d.ValidTo.HasValue ? _jalali.FormatJalaliDate(d.ValidTo.Value) : null,
            d.UsageLimit,
            d.PerUserUsageLimit,
            d.UsedCount,
            d.IsActive,
            d.IsApproved,
            d.IsBirthdayGenerated,
            d.BirthdayCycleYear,
            d.OwnerTeacherId,
            d.OwnerTeacher?.FullName,
            d.TeacherCommissionPercent,
            d.TargetUserId,
            d.TargetUser?.FullName,
            d.AllowedPlanIdsCsv,
            d.AllowedInstrumentIdsCsv,
            d.AllowedUserIdsCsv,
            impact,
            commission,
            _jalali.FormatJalaliDateTime(d.CreatedAt));
    }

    private static string NormalizeCode(string? raw)
        => string.IsNullOrWhiteSpace(raw)
            ? string.Empty
            : PhoneNumberNormalizer.ToEnglishDigits(raw).Trim().ToUpperInvariant().Replace(" ", "");

    private static string? ValidateDiscountNumbers(SaveDiscountCodeRequestDto req)
    {
        if (req.DiscountValue <= 0)
            return "مقدار تخفیف باید بزرگتر از صفر باشد.";
        if (req.DiscountType == DiscountValueType.Percent && req.DiscountValue > 100)
            return "درصد تخفیف نمی‌تواند بیشتر از ۱۰۰٪ باشد.";
        if (req.MinPurchaseAmount < 0)
            return "حداقل مبلغ خرید نمی‌تواند منفی باشد.";
        return null;
    }

    private bool TryParseDates(
        string? fromJalali,
        string? toJalali,
        out DateOnly? validFrom,
        out DateOnly? validTo,
        out string? error)
    {
        validFrom = null;
        validTo = null;
        error = null;

        if (!string.IsNullOrWhiteSpace(fromJalali))
        {
            if (!_jalali.TryParseJalali(fromJalali, out var f))
            {
                error = "تاریخ شروع اعتبار جلالی معتبر نیست.";
                return false;
            }
            validFrom = f;
        }

        if (!string.IsNullOrWhiteSpace(toJalali))
        {
            if (!_jalali.TryParseJalali(toJalali, out var t))
            {
                error = "تاریخ پایان اعتبار جلالی معتبر نیست.";
                return false;
            }
            validTo = t;
        }

        if (validFrom.HasValue && validTo.HasValue && validTo.Value < validFrom.Value)
        {
            error = "تاریخ پایان اعتبار نمی‌تواند قبل از تاریخ شروع باشد.";
            return false;
        }

        return true;
    }

    private static string? ToCsv(int[]? ids)
        => ids is { Length: > 0 }
            ? string.Join(",", ids.Where(x => x > 0).Distinct())
            : null;

    private static bool MatchesCsv(string? csv, int id)
    {
        if (string.IsNullOrWhiteSpace(csv)) return true;
        var parts = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Any(p => int.TryParse(p, out var parsed) && parsed == id);
    }
}
