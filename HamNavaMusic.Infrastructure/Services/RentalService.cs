using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class RentalService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav) : IRentalService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<List<RentalInstrumentItemDto>> GetRentalCatalogAsync(
        bool onlyActive = false,
        DateOnly? checkStartDate = null,
        DateOnly? checkEndDate = null,
        CancellationToken ct = default)
    {
        var query = _db.RentalInstruments
            .AsNoTracking()
            .Include(r => r.Instrument)
            .Include(r => r.Units)
            .AsQueryable();

        if (onlyActive)
            query = query.Where(r => r.IsActive);

        var items = await query.OrderBy(r => r.Title).ToListAsync(ct);

        var activeRentals = await _db.InstrumentRentals
            .AsNoTracking()
            .Include(r => r.Student)
            .Where(r => r.RentalInventoryUnitId != null &&
                        (r.Status == RentalRequestStatus.Approved || r.Status == RentalRequestStatus.Active))
            .ToListAsync(ct);

        var activeByUnit = activeRentals
            .GroupBy(r => r.RentalInventoryUnitId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First());

        var result = new List<RentalInstrumentItemDto>(items.Count);
        foreach (var item in items)
        {
            var unitDtos = item.Units
                .OrderBy(u => u.SerialNumber)
                .Select(u =>
                {
                    activeByUnit.TryGetValue(u.Id, out var currentRental);

                    var effectiveAvailable = u.AvailabilityStatus == RentalUnitAvailability.Available
                                             && u.ConditionStatus is RentalUnitCondition.Good or RentalUnitCondition.MinorWear;

                    if (effectiveAvailable && checkStartDate.HasValue && checkEndDate.HasValue && currentRental is not null)
                    {
                        var rStart = currentRental.ActualStartDate ?? currentRental.RequestedStartDate;
                        var rEnd = currentRental.DueDate ?? currentRental.RequestedEndDate;
                        if (rStart <= checkEndDate.Value && rEnd >= checkStartDate.Value)
                            effectiveAvailable = false;
                    }

                    return new RentalInventoryUnitDto(
                        u.Id,
                        u.RentalInstrumentId,
                        u.SerialNumber,
                        u.AssetCode,
                        u.ConditionStatus,
                        GetConditionLabel(u.ConditionStatus),
                        u.AvailabilityStatus,
                        GetAvailabilityLabel(u.AvailabilityStatus),
                        u.Notes,
                        currentRental?.Student.FullName,
                        currentRental is null
                            ? null
                            : _jalali.FormatJalaliDate(currentRental.DueDate ?? currentRental.RequestedEndDate));
                })
                .ToList();

            var availableCount = item.Units.Count(u =>
                u.AvailabilityStatus == RentalUnitAvailability.Available
                && u.ConditionStatus is RentalUnitCondition.Good or RentalUnitCondition.MinorWear
                && (!checkStartDate.HasValue || !checkEndDate.HasValue || !activeRentals.Any(ar =>
                    ar.RentalInventoryUnitId == u.Id
                    && (ar.ActualStartDate ?? ar.RequestedStartDate) <= checkEndDate.Value
                    && (ar.DueDate ?? ar.RequestedEndDate) >= checkStartDate.Value)));

            result.Add(new RentalInstrumentItemDto(
                item.Id,
                item.InstrumentId,
                item.Instrument?.Name,
                item.Title,
                item.BrandModel,
                item.Description,
                item.ImagePath,
                item.DailyRate,
                item.MonthlyRate,
                item.DepositAmount,
                item.MinRentalDays,
                item.MaxRentalDays,
                item.ConditionsText,
                item.IsActive,
                item.Units.Count,
                availableCount,
                item.Units.Count(u => u.AvailabilityStatus == RentalUnitAvailability.Reserved),
                item.Units.Count(u => u.AvailabilityStatus == RentalUnitAvailability.Rented),
                item.Units.Count(u => u.AvailabilityStatus == RentalUnitAvailability.Unavailable || u.ConditionStatus is RentalUnitCondition.Damaged or RentalUnitCondition.UnderMaintenance),
                unitDtos));
        }

        return result;
    }

    public async Task<List<InstrumentRentalItemDto>> GetRentalsAsync(
        int actorUserId,
        UserRole actorRole,
        RentalRequestStatus? statusFilter = null,
        CancellationToken ct = default)
    {
        var query = _db.InstrumentRentals
            .AsNoTracking()
            .Include(r => r.RentalInstrument)
            .Include(r => r.RentalInventoryUnit)
            .Include(r => r.Student)
            .Include(r => r.Teacher)
            .AsQueryable();

        if (actorRole == UserRole.Student)
        {
            query = query.Where(r => r.StudentId == actorUserId);
        }
        else if (actorRole == UserRole.Teacher)
        {
            var myStudentIds = await _db.StudentEnrollments
                .Where(e => e.TeacherId == actorUserId)
                .Select(e => e.StudentId)
                .Distinct()
                .ToListAsync(ct);

            query = query.Where(r => r.TeacherId == actorUserId || myStudentIds.Contains(r.StudentId));
        }
        else if (actorRole != UserRole.Admin)
        {
            return [];
        }

        if (statusFilter.HasValue)
            query = query.Where(r => r.Status == statusFilter.Value);

        var items = await query.OrderByDescending(r => r.CreatedAt).Take(250).ToListAsync(ct);

        return items.Select(r => new InstrumentRentalItemDto(
            r.Id,
            r.RentalInstrumentId,
            r.RentalInstrument.Title,
            r.RentalInstrument.BrandModel,
            r.RentalInstrument.ImagePath,
            r.RentalInventoryUnitId,
            r.RentalInventoryUnit?.SerialNumber,
            r.StudentId,
            r.Student.FullName,
            JalaliDateService.ToPersianDigits(r.Student.PhoneNumber),
            r.TeacherId,
            r.Teacher?.FullName,
            r.Status,
            GetRentalStatusLabel(r.Status),
            _jalali.FormatJalaliDate(r.RequestedStartDate),
            _jalali.FormatJalaliDate(r.RequestedEndDate),
            r.DurationDays,
            r.ActualStartDate.HasValue ? _jalali.FormatJalaliDate(r.ActualStartDate.Value) : null,
            r.DueDate.HasValue ? _jalali.FormatJalaliDate(r.DueDate.Value) : null,
            r.ReturnedDate.HasValue ? _jalali.FormatJalaliDate(r.ReturnedDate.Value) : null,
            r.RentalFee,
            r.DepositAmount,
            r.IsPaid,
            r.StudentNotes,
            r.TeacherNotes,
            r.AdminNotes,
            r.ReturnConditionNotes,
            r.RenewalPending,
            r.RenewalRequestedDays,
            r.RenewalNote,
            _jalali.FormatJalaliDateTime(r.CreatedAt))).ToList();
    }

    public async Task<ServiceResult> SaveRentalInstrumentAsync(
        int adminUserId,
        SaveRentalInstrumentRequestDto req,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Title))
            return new ServiceResult(false, "عنوان ساز اجاره‌ای الزامی است.");
        if (req.DailyRate < 0 || req.MonthlyRate < 0 || req.DepositAmount < 0)
            return new ServiceResult(false, "مبالغ اجاره و ودیعه نمی‌تواند منفی باشد.");
        if (req.MinRentalDays < 1 || req.MaxRentalDays < req.MinRentalDays)
            return new ServiceResult(false, "بازه حداقل و حداکثر روز اجاره معتبر نیست.");

        var now = DateTimeOffset.UtcNow;
        RentalInstrument entity;
        if (req.Id is > 0)
        {
            entity = await _db.RentalInstruments.FirstOrDefaultAsync(r => r.Id == req.Id.Value, ct)
                ?? throw new InvalidOperationException("RentalInstrument not found.");
        }
        else
        {
            entity = new RentalInstrument { CreatedAt = now };
            _db.RentalInstruments.Add(entity);
        }

        entity.InstrumentId = req.InstrumentId is > 0 ? req.InstrumentId : null;
        entity.Title = req.Title.Trim();
        entity.BrandModel = req.BrandModel?.Trim();
        entity.Description = req.Description?.Trim();
        if (!string.IsNullOrWhiteSpace(req.ImagePath))
            entity.ImagePath = req.ImagePath.Trim();
        entity.DailyRate = Math.Round(req.DailyRate, 2);
        entity.MonthlyRate = Math.Round(req.MonthlyRate, 2);
        entity.DepositAmount = Math.Round(req.DepositAmount, 2);
        entity.MinRentalDays = req.MinRentalDays;
        entity.MaxRentalDays = req.MaxRentalDays;
        entity.ConditionsText = req.ConditionsText?.Trim();
        entity.IsActive = req.IsActive;
        entity.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveRentalInstrument", nameof(RentalInstrument),
            entity.Id.ToString(), entity.Title, null, ct);

        return new ServiceResult(true, $"ساز اجاره‌ای «{entity.Title}» ذخیره شد.", entity.Id);
    }

    public async Task<ServiceResult> SaveRentalUnitAsync(
        int adminUserId,
        SaveRentalUnitRequestDto req,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.SerialNumber))
            return new ServiceResult(false, "شماره سریال ساز الزامی است.");

        var serial = PhoneNumberNormalizer.ToEnglishDigits(req.SerialNumber).Trim().ToUpperInvariant();
        var duplicate = await _db.RentalInventoryUnits.AnyAsync(
            u => u.SerialNumber == serial && (!req.Id.HasValue || u.Id != req.Id.Value), ct);
        if (duplicate)
            return new ServiceResult(false, "این شماره سریال قبلاً ثبت شده است.");

        var now = DateTimeOffset.UtcNow;
        RentalInventoryUnit unit;
        if (req.Id is > 0)
        {
            unit = await _db.RentalInventoryUnits.FirstOrDefaultAsync(u => u.Id == req.Id.Value, ct)
                ?? throw new InvalidOperationException("RentalInventoryUnit not found.");

            // Do not allow manually setting Available if unit has an active/approved rental
            if (req.AvailabilityStatus == RentalUnitAvailability.Available)
            {
                var hasOpenRental = await _db.InstrumentRentals.AnyAsync(r =>
                    r.RentalInventoryUnitId == unit.Id &&
                    (r.Status == RentalRequestStatus.Approved || r.Status == RentalRequestStatus.Active), ct);
                if (hasOpenRental)
                    return new ServiceResult(false, "این نسخه فیزیکی هم‌اکنون در اجاره یا رزرو فعال است و ابتدا باید بازگشت ثبت شود.");
            }
        }
        else
        {
            unit = new RentalInventoryUnit
            {
                RentalInstrumentId = req.RentalInstrumentId,
                CreatedAt = now
            };
            _db.RentalInventoryUnits.Add(unit);
        }

        unit.SerialNumber = serial;
        unit.AssetCode = req.AssetCode?.Trim();
        unit.ConditionStatus = req.ConditionStatus;
        unit.AvailabilityStatus = req.ConditionStatus is RentalUnitCondition.Damaged or RentalUnitCondition.UnderMaintenance
            ? RentalUnitAvailability.Unavailable
            : req.AvailabilityStatus;
        unit.Notes = req.Notes?.Trim();
        unit.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveRentalUnit", nameof(RentalInventoryUnit),
            unit.Id.ToString(), $"Serial={unit.SerialNumber}, Status={unit.AvailabilityStatus}", null, ct);

        return new ServiceResult(true, $"نسخه فیزیکی با سریال {unit.SerialNumber} ذخیره شد.", unit.Id);
    }

    public async Task<ServiceResult> SubmitStudentRentalRequestAsync(
        int studentId,
        SubmitRentalRequestDto req,
        CancellationToken ct = default)
    {
        var student = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == studentId && u.Role == UserRole.Student && u.IsActive, ct);
        if (student is null)
            return new ServiceResult(false, "حساب کاربری هنرجو معتبر نیست.");

        var inst = await _db.RentalInstruments
            .Include(r => r.Units)
            .FirstOrDefaultAsync(r => r.Id == req.RentalInstrumentId && r.IsActive, ct);
        if (inst is null)
            return new ServiceResult(false, "ساز انتخاب‌شده برای اجاره فعال نیست.");

        if (!_jalali.TryParseJalali(req.StartJalaliDate, out var startDate))
            return new ServiceResult(false, "تاریخ شروع اجاره جلالی معتبر نیست.");

        var today = _jalali.TodayIran();
        if (startDate < today)
            return new ServiceResult(false, "تاریخ شروع اجاره نمی‌تواند در گذشته باشد.");

        if (req.DurationDays < inst.MinRentalDays || req.DurationDays > inst.MaxRentalDays)
            return new ServiceResult(false,
                $"مدت اجاره باید بین {PersianTextHelper.ToPersianDigits(inst.MinRentalDays)} تا {PersianTextHelper.ToPersianDigits(inst.MaxRentalDays)} روز باشد.");

        var endDate = startDate.AddDays(req.DurationDays);

        // Ensure at least 1 physical unit is actually available for the period
        var availableUnits = await FindAvailableUnitIdsAsync(inst.Id, startDate, endDate, ct);
        if (availableUnits.Count == 0)
            return new ServiceResult(false, "در بازه تاریخ انتخاب‌شده، هیچ نسخه آماده‌ای از این ساز در انبار موجود نیست.");

        var activeEnrollment = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.StudentId == studentId && e.IsActive)
            .OrderByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        var rentalFee = CalculateFee(inst, req.DurationDays);
        var now = DateTimeOffset.UtcNow;

        var rental = new InstrumentRental
        {
            RentalInstrumentId = inst.Id,
            StudentId = studentId,
            TeacherId = activeEnrollment?.TeacherId,
            Status = activeEnrollment is not null ? RentalRequestStatus.PendingTeacherReview : RentalRequestStatus.ForwardedToAdmin,
            RequestedStartDate = startDate,
            RequestedEndDate = endDate,
            DurationDays = req.DurationDays,
            RentalFee = rentalFee,
            DepositAmount = inst.DepositAmount,
            StudentNotes = req.StudentNotes?.Trim(),
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.InstrumentRentals.Add(rental);
        await _db.SaveChangesAsync(ct);

        if (rental.TeacherId.HasValue)
        {
            await _nav.NotifyUserAsync(rental.TeacherId.Value, "درخواست اجاره ساز هنرجو",
                $"{student.FullName} درخواست اجاره «{inst.Title}» را به مدت {PersianTextHelper.ToPersianDigits(req.DurationDays)} روز ثبت کرده است.",
                "Rental", "/Teacher/Dashboard/Rentals", ct);
        }

        var adminIds = await _db.Users.Where(u => u.Role == UserRole.Admin && u.IsActive).Select(u => u.Id).ToListAsync(ct);
        foreach (var adminId in adminIds)
        {
            await _nav.NotifyUserAsync(adminId, "درخواست اجاره ساز جدید",
                $"{student.FullName} درخواست اجاره «{inst.Title}» ثبت کرده است.",
                "Rental", "/Admin/Rentals", ct);
        }

        return new ServiceResult(true, "درخواست اجاره ساز با موفقیت ثبت شد و برای بررسی ارسال گردید.", rental.Id);
    }

    public async Task<ServiceResult> RequestRentalRenewalAsync(
        int studentId,
        int rentalId,
        int extraDays,
        string? note,
        CancellationToken ct = default)
    {
        if (extraDays < 1 || extraDays > 90)
            return new ServiceResult(false, "تعداد روزهای تمدید باید بین ۱ تا ۹۰ روز باشد.");

        var rental = await _db.InstrumentRentals
            .Include(r => r.RentalInstrument)
            .FirstOrDefaultAsync(r => r.Id == rentalId && r.StudentId == studentId, ct);

        if (rental is null)
            return new ServiceResult(false, "قرارداد اجاره یافت نشد.");

        if (rental.Status != RentalRequestStatus.Active)
            return new ServiceResult(false, "فقط اجاره‌های فعال امکان درخواست تمدید دارند.");

        if (rental.RenewalPending)
            return new ServiceResult(false, "قبلاً یک درخواست تمدید در حال بررسی برای این اجاره ثبت شده است.");

        rental.RenewalPending = true;
        rental.RenewalRequestedDays = extraDays;
        rental.RenewalNote = note?.Trim();
        rental.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);

        var adminIds = await _db.Users.Where(u => u.Role == UserRole.Admin && u.IsActive).Select(u => u.Id).ToListAsync(ct);
        foreach (var adminId in adminIds)
        {
            await _nav.NotifyUserAsync(adminId, "درخواست تمدید اجاره ساز",
                $"درخواست تمدید {PersianTextHelper.ToPersianDigits(extraDays)} روزه برای «{rental.RentalInstrument.Title}» ثبت شد.",
                "Rental", "/Admin/Rentals", ct);
        }

        return new ServiceResult(true, "درخواست تمدید اجاره ثبت شد و پس از بررسی مدیریت اعمال خواهد شد.");
    }

    public async Task<ServiceResult> ProcessRentalActionAsync(
        int actorUserId,
        UserRole actorRole,
        ReviewRentalRequestDto req,
        CancellationToken ct = default)
    {
        var rental = await _db.InstrumentRentals
            .Include(r => r.RentalInstrument)
            .Include(r => r.RentalInventoryUnit)
            .Include(r => r.Student)
            .FirstOrDefaultAsync(r => r.Id == req.RentalId, ct);

        if (rental is null)
            return new ServiceResult(false, "درخواست اجاره مورد نظر یافت نشد.");

        var now = DateTimeOffset.UtcNow;
        var today = _jalali.TodayIran();
        var action = (req.Action ?? string.Empty).Trim().ToLowerInvariant();

        if (actorRole == UserRole.Student)
        {
            if (rental.StudentId != actorUserId || action != "cancel")
                return new ServiceResult(false, "شما فقط مجاز به لغو درخواست در انتظار خود هستید.");
            if (rental.Status is not (RentalRequestStatus.PendingTeacherReview or RentalRequestStatus.ForwardedToAdmin))
                return new ServiceResult(false, "در این مرحله امکان لغو درخواست وجود ندارد.");

            rental.Status = RentalRequestStatus.Cancelled;
            rental.UpdatedAt = now;
            await _db.SaveChangesAsync(ct);
            return new ServiceResult(true, "درخواست اجاره لغو شد.");
        }

        if (actorRole == UserRole.Teacher)
        {
            var isMyStudent = rental.TeacherId == actorUserId || await _db.StudentEnrollments.AnyAsync(
                e => e.TeacherId == actorUserId && e.StudentId == rental.StudentId, ct);
            if (!isMyStudent)
                return new ServiceResult(false, "شما فقط مجاز به بررسی درخواست‌های هنرجویان خود هستید.");

            if (action is "forward" or "approve")
            {
                if (rental.Status != RentalRequestStatus.PendingTeacherReview)
                    return new ServiceResult(false, "این درخواست در مرحله بررسی استاد قرار ندارد.");

                // Teacher cannot assign physical unit or bypass admin inventory check — forwards to admin after verifying stock
                var available = await FindAvailableUnitIdsAsync(rental.RentalInstrumentId, rental.RequestedStartDate, rental.RequestedEndDate, ct);
                if (available.Count == 0)
                    return new ServiceResult(false, "در حال حاضر نسخه آماده‌ای از این ساز در انبار موجود نیست؛ امکان تأیید وجود ندارد.");

                rental.Status = RentalRequestStatus.ForwardedToAdmin;
                rental.TeacherNotes = req.Notes?.Trim();
                rental.ReviewedByTeacherId = actorUserId;
                rental.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);

                return new ServiceResult(true, "درخواست تأیید اولیه و جهت تخصیص ساز به مدیریت ارجاع شد.");
            }

            if (action == "reject")
            {
                if (rental.Status != RentalRequestStatus.PendingTeacherReview)
                    return new ServiceResult(false, "این درخواست در مرحله بررسی استاد قرار ندارد.");

                rental.Status = RentalRequestStatus.Rejected;
                rental.TeacherNotes = req.Notes?.Trim();
                rental.ReviewedByTeacherId = actorUserId;
                rental.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);

                await _nav.NotifyUserAsync(rental.StudentId, "نتیجه درخواست اجاره ساز",
                    $"درخواست اجاره «{rental.RentalInstrument.Title}» توسط استاد رد شد.", "Rental", "/Student/Dashboard/Rentals", ct);

                return new ServiceResult(true, "درخواست اجاره رد شد.");
            }

            return new ServiceResult(false, "عملیات انتخاب‌شده برای نقش استاد مجاز نیست.");
        }

        if (actorRole != UserRole.Admin)
            return new ServiceResult(false, "عدم دسترسی.");

        switch (action)
        {
            case "approve":
            {
                if (rental.Status is not (RentalRequestStatus.PendingTeacherReview or RentalRequestStatus.ForwardedToAdmin))
                    return new ServiceResult(false, "این درخواست قابل تأیید نیست.");

                var unit = await ResolveAndLockUnitForRentalAsync(rental, req.UnitId, ct);
                if (unit is null)
                    return new ServiceResult(false, "نسخه فیزیکی قابل تخصیص و بدون تداخل در انبار یافت نشد.");

                rental.RentalInventoryUnitId = unit.Id;
                rental.Status = RentalRequestStatus.Approved;
                rental.AdminNotes = req.Notes?.Trim();
                rental.ReviewedByAdminId = actorUserId;
                if (req.MarkPaid) rental.IsPaid = true;
                rental.UpdatedAt = now;

                unit.AvailabilityStatus = RentalUnitAvailability.Reserved;
                unit.UpdatedAt = now;

                await _db.SaveChangesAsync(ct);
                await _nav.NotifyUserAsync(rental.StudentId, "تأیید و رزرو اجاره ساز",
                    $"درخواست اجاره «{rental.RentalInstrument.Title}» (سریال {unit.SerialNumber}) تأیید و رزرو شد.",
                    "Rental", "/Student/Dashboard/Rentals", ct);
                return new ServiceResult(true, $"درخواست تأیید و ساز با سریال {unit.SerialNumber} رزرو شد.");
            }

            case "handover":
            {
                RentalInventoryUnit? unit;
                if (rental.Status == RentalRequestStatus.Approved && rental.RentalInventoryUnitId.HasValue)
                {
                    unit = await _db.RentalInventoryUnits.FirstOrDefaultAsync(u => u.Id == rental.RentalInventoryUnitId.Value, ct);
                }
                else if (rental.Status is RentalRequestStatus.PendingTeacherReview or RentalRequestStatus.ForwardedToAdmin)
                {
                    unit = await ResolveAndLockUnitForRentalAsync(rental, req.UnitId, ct);
                }
                else
                {
                    return new ServiceResult(false, "درخواست در وضعیت مناسب برای تحویل نیست.");
                }

                if (unit is null)
                    return new ServiceResult(false, "نسخه فیزیکی قابل تحویل یافت نشد.");

                // Prevent double-assignment at handover
                var anotherActive = await _db.InstrumentRentals.AnyAsync(r =>
                    r.Id != rental.Id && r.RentalInventoryUnitId == unit.Id &&
                    (r.Status == RentalRequestStatus.Approved || r.Status == RentalRequestStatus.Active), ct);
                if (anotherActive)
                    return new ServiceResult(false, "این ساز هم‌اکنون در اجاره فعال دیگری ثبت شده است.");

                rental.RentalInventoryUnitId = unit.Id;
                rental.Status = RentalRequestStatus.Active;
                rental.ActualStartDate = today;
                rental.DueDate = today.AddDays(rental.DurationDays);
                rental.ReviewedByAdminId = actorUserId;
                if (req.MarkPaid) rental.IsPaid = true;
                if (!string.IsNullOrWhiteSpace(req.Notes)) rental.AdminNotes = req.Notes.Trim();
                rental.UpdatedAt = now;

                unit.AvailabilityStatus = RentalUnitAvailability.Rented;
                unit.UpdatedAt = now;

                await _db.SaveChangesAsync(ct);
                await _nav.NotifyUserAsync(rental.StudentId, "تحویل ساز اجاره‌ای",
                    $"ساز «{rental.RentalInstrument.Title}» تحویل داده شد. تاریخ سررسید بازگشت: {_jalali.FormatJalaliDate(rental.DueDate.Value)}",
                    "Rental", "/Student/Dashboard/Rentals", ct);
                return new ServiceResult(true, "تحویل ساز و شروع اجاره فعال ثبت شد.");
            }

            case "return":
            {
                if (rental.Status is not (RentalRequestStatus.Active or RentalRequestStatus.Approved))
                    return new ServiceResult(false, "فقط اجاره‌های فعال یا رزروشده قابل ثبت بازگشت هستند.");

                var cond = req.ReturnCondition ?? RentalUnitCondition.Good;
                rental.Status = RentalRequestStatus.Returned;
                rental.ReturnedDate = today;
                rental.ReturnConditionNotes = req.Notes?.Trim();
                rental.RenewalPending = false;
                rental.UpdatedAt = now;

                if (rental.RentalInventoryUnitId.HasValue)
                {
                    var unit = await _db.RentalInventoryUnits.FirstOrDefaultAsync(u => u.Id == rental.RentalInventoryUnitId.Value, ct);
                    if (unit is not null)
                    {
                        unit.ConditionStatus = cond;
                        unit.AvailabilityStatus = cond is RentalUnitCondition.Damaged or RentalUnitCondition.UnderMaintenance
                            ? RentalUnitAvailability.Unavailable
                            : RentalUnitAvailability.Available;
                        unit.UpdatedAt = now;
                    }
                }

                await _db.SaveChangesAsync(ct);
                await _nav.NotifyUserAsync(rental.StudentId, "ثبت بازگشت ساز اجاره‌ای",
                    $"بازگشت ساز «{rental.RentalInstrument.Title}» در سیستم ثبت شد.", "Rental", "/Student/Dashboard/Rentals", ct);
                return new ServiceResult(true, "بازگشت ساز با موفقیت ثبت شد و موجودی انبار به‌روز گردید.");
            }

            case "reject":
            {
                if (rental.Status is not (RentalRequestStatus.PendingTeacherReview or RentalRequestStatus.ForwardedToAdmin or RentalRequestStatus.Approved))
                    return new ServiceResult(false, "در این وضعیت امکان رد درخواست نیست.");

                if (rental.RentalInventoryUnitId.HasValue && rental.Status == RentalRequestStatus.Approved)
                {
                    var unit = await _db.RentalInventoryUnits.FirstOrDefaultAsync(u => u.Id == rental.RentalInventoryUnitId.Value, ct);
                    if (unit is not null)
                    {
                        unit.AvailabilityStatus = RentalUnitAvailability.Available;
                        unit.UpdatedAt = now;
                    }
                }

                rental.Status = RentalRequestStatus.Rejected;
                rental.AdminNotes = req.Notes?.Trim();
                rental.ReviewedByAdminId = actorUserId;
                rental.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);

                await _nav.NotifyUserAsync(rental.StudentId, "رد درخواست اجاره ساز",
                    $"درخواست اجاره «{rental.RentalInstrument.Title}» توسط مدیریت رد شد.", "Rental", "/Student/Dashboard/Rentals", ct);
                return new ServiceResult(true, "درخواست اجاره رد شد.");
            }

            case "approve_renewal":
            {
                if (rental.Status != RentalRequestStatus.Active || !rental.RenewalPending || !rental.RenewalRequestedDays.HasValue)
                    return new ServiceResult(false, "درخواست تمدید فعالی یافت نشد.");

                var extraDays = rental.RenewalRequestedDays.Value;
                var extraFee = CalculateFee(rental.RentalInstrument, extraDays);
                rental.DurationDays += extraDays;
                rental.DueDate = (rental.DueDate ?? rental.RequestedEndDate).AddDays(extraDays);
                rental.RequestedEndDate = rental.DueDate.Value;
                rental.RentalFee += extraFee;
                rental.RenewalPending = false;
                rental.RenewalRequestedDays = null;
                rental.AdminNotes = req.Notes?.Trim() ?? rental.AdminNotes;
                rental.UpdatedAt = now;

                await _db.SaveChangesAsync(ct);
                await _nav.NotifyUserAsync(rental.StudentId, "تأیید تمدید اجاره ساز",
                    $"تمدید اجاره «{rental.RentalInstrument.Title}» تا تاریخ {_jalali.FormatJalaliDate(rental.DueDate.Value)} تأیید شد.",
                    "Rental", "/Student/Dashboard/Rentals", ct);
                return new ServiceResult(true, "تمدید اجاره ساز با موفقیت اعمال شد.");
            }

            case "reject_renewal":
            {
                if (!rental.RenewalPending)
                    return new ServiceResult(false, "درخواست تمدید فعالی یافت نشد.");

                rental.RenewalPending = false;
                rental.RenewalRequestedDays = null;
                rental.AdminNotes = req.Notes?.Trim() ?? rental.AdminNotes;
                rental.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);
                return new ServiceResult(true, "درخواست تمدید رد شد.");
            }

            default:
                return new ServiceResult(false, "عملیات نامعتبر است.");
        }
    }

    private async Task<List<int>> FindAvailableUnitIdsAsync(
        int rentalInstrumentId,
        DateOnly startDate,
        DateOnly endDate,
        CancellationToken ct)
    {
        var units = await _db.RentalInventoryUnits
            .AsNoTracking()
            .Where(u => u.RentalInstrumentId == rentalInstrumentId
                        && u.AvailabilityStatus == RentalUnitAvailability.Available
                        && (u.ConditionStatus == RentalUnitCondition.Good || u.ConditionStatus == RentalUnitCondition.MinorWear))
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .ToListAsync(ct);

        if (units.Count == 0) return [];

        var busyUnitIds = await _db.InstrumentRentals
            .AsNoTracking()
            .Where(r => r.RentalInventoryUnitId.HasValue
                        && units.Contains(r.RentalInventoryUnitId.Value)
                        && (r.Status == RentalRequestStatus.Approved || r.Status == RentalRequestStatus.Active))
            .Select(r => new { UnitId = r.RentalInventoryUnitId!.Value, Start = r.ActualStartDate ?? r.RequestedStartDate, End = r.DueDate ?? r.RequestedEndDate })
            .ToListAsync(ct);

        return units.Where(uid => !busyUnitIds.Any(b => b.UnitId == uid && b.Start <= endDate && b.End >= startDate)).ToList();
    }

    private async Task<RentalInventoryUnit?> ResolveAndLockUnitForRentalAsync(
        InstrumentRental rental,
        int? requestedUnitId,
        CancellationToken ct)
    {
        if (requestedUnitId is > 0)
        {
            var specific = await _db.RentalInventoryUnits.FirstOrDefaultAsync(
                u => u.Id == requestedUnitId.Value && u.RentalInstrumentId == rental.RentalInstrumentId, ct);
            if (specific is null
                || specific.AvailabilityStatus != RentalUnitAvailability.Available
                || specific.ConditionStatus is not (RentalUnitCondition.Good or RentalUnitCondition.MinorWear))
                return null;

            var busy = await _db.InstrumentRentals.AnyAsync(r =>
                r.Id != rental.Id && r.RentalInventoryUnitId == specific.Id &&
                (r.Status == RentalRequestStatus.Approved || r.Status == RentalRequestStatus.Active), ct);
            return busy ? null : specific;
        }

        var availableIds = await FindAvailableUnitIdsAsync(rental.RentalInstrumentId, rental.RequestedStartDate, rental.RequestedEndDate, ct);
        if (availableIds.Count == 0) return null;

        return await _db.RentalInventoryUnits.FirstOrDefaultAsync(u => u.Id == availableIds[0], ct);
    }

    private static decimal CalculateFee(RentalInstrument inst, int days)
    {
        if (days >= 30 && inst.MonthlyRate > 0)
        {
            var months = days / 30;
            var remDays = days % 30;
            return Math.Round((months * inst.MonthlyRate) + (remDays * inst.DailyRate), 2, MidpointRounding.AwayFromZero);
        }
        return Math.Round(days * inst.DailyRate, 2, MidpointRounding.AwayFromZero);
    }

    private static string GetConditionLabel(RentalUnitCondition c) => c switch
    {
        RentalUnitCondition.Good => "سالم و آماده",
        RentalUnitCondition.MinorWear => "سالم (استهلاک جزئی)",
        RentalUnitCondition.Damaged => "آسیب‌دیده",
        RentalUnitCondition.UnderMaintenance => "در حال تعمیر",
        _ => "نامشخص"
    };

    private static string GetAvailabilityLabel(RentalUnitAvailability a) => a switch
    {
        RentalUnitAvailability.Available => "آزاد / قابل اجاره",
        RentalUnitAvailability.Reserved => "رزروشده",
        RentalUnitAvailability.Rented => "در اجاره",
        RentalUnitAvailability.Unavailable => "غیرقابل دسترس",
        _ => "نامشخص"
    };

    private static string GetRentalStatusLabel(RentalRequestStatus s) => s switch
    {
        RentalRequestStatus.PendingTeacherReview => "در انتظار بررسی استاد",
        RentalRequestStatus.ForwardedToAdmin => "در انتظار تأیید مدیریت",
        RentalRequestStatus.Approved => "تأیید و رزروشده",
        RentalRequestStatus.Active => "اجاره فعال",
        RentalRequestStatus.Returned => "بازگشت داده‌شده",
        RentalRequestStatus.Rejected => "ردشده",
        RentalRequestStatus.Cancelled => "لغوشده",
        _ => "نامشخص"
    };
}
