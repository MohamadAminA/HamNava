using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Infrastructure.Services;

public class AcademyManagementService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    ISchedulingService scheduling,
    IStudentRequestService requests,
    IDashboardNavigationService nav) : IAcademyManagementService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly IStudentRequestService _requests = requests;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<AdminOverviewDto> GetAdminOverviewAsync(CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var todayParts = _jalali.ToJalali(today);
        var monthStart = _jalali.GetStartOfPersianMonth(todayParts.Year, todayParts.Month);
        var monthEnd = _jalali.GetEndOfPersianMonth(todayParts.Year, todayParts.Month);
        var monthName = _jalali.GetPersianMonthName(todayParts.Month);

        var totalStudents = await _db.Users.CountAsync(u => u.Role == UserRole.Student && u.IsActive, ct);
        var totalTeachers = await _db.Users.CountAsync(u => u.Role == UserRole.Teacher && u.IsActive, ct);
        var todaySessions = await _scheduling.GetCalendarSessionsAsync(0, UserRole.Admin, today, today, ct: ct);
        var pendingAttendance = await _db.ClassSessions.CountAsync(s => s.BookingStatus == SessionBookingStatus.Booked && s.AttendanceStatus == AttendanceStatus.Pending && s.SessionDate <= today, ct);
        var pendingReq = await _db.StudentRequests.CountAsync(r => r.Status == StudentRequestStatus.PendingReview, ct);
        var totalRevenue = await _db.FinancialTransactions.SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;

        var monthlyCompleted = await _db.ClassSessions.CountAsync(
            s => s.SessionDate >= monthStart
                 && s.SessionDate <= monthEnd
                 && s.BookingStatus != SessionBookingStatus.Cancelled
                 && s.AttendanceStatus == AttendanceStatus.Present,
            ct);

        var monthlyAuthAbs = await _db.ClassSessions.CountAsync(
            s => s.SessionDate >= monthStart
                 && s.SessionDate <= monthEnd
                 && s.BookingStatus != SessionBookingStatus.Cancelled
                 && s.AttendanceStatus == AttendanceStatus.AuthorizedAbsence,
            ct);

        var monthlyUnauthAbs = await _db.ClassSessions.CountAsync(
            s => s.SessionDate >= monthStart
                 && s.SessionDate <= monthEnd
                 && s.BookingStatus != SessionBookingStatus.Cancelled
                 && s.AttendanceStatus == AttendanceStatus.UnauthorizedAbsence,
            ct);

        var teachersEarned = await _db.FinancialTransactions
            .Where(f => f.RecipientUserId != null && f.RecipientUser!.Role == UserRole.Teacher)
            .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;
        var teachersPaid = await _db.TeacherPayouts.SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var teachersPayable = teachersEarned - teachersPaid;

        var recentReq = (await _requests.GetRequestsAsync(0, UserRole.Admin, StudentRequestStatus.PendingReview, ct)).Take(5).ToList();

        return new AdminOverviewDto(
            totalStudents,
            totalTeachers,
            todaySessions.Count,
            pendingAttendance,
            pendingReq,
            totalRevenue,
            monthlyCompleted,
            monthlyAuthAbs,
            monthlyUnauthAbs,
            monthlyAuthAbs + monthlyUnauthAbs,
            teachersPayable,
            monthName,
            todaySessions,
            recentReq);
    }

    public async Task<TeacherOverviewDto> GetTeacherOverviewAsync(int teacherId, CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var activeStudents = await _db.StudentEnrollments
            .Where(e => e.TeacherId == teacherId && e.IsActive)
            .Select(e => e.StudentId)
            .Distinct()
            .CountAsync(ct);

        var todaySessions = await _scheduling.GetCalendarSessionsAsync(teacherId, UserRole.Teacher, today, today, ct: ct);
        var pendingAttendance = await _db.ClassSessions.CountAsync(s => s.TeacherId == teacherId && s.BookingStatus == SessionBookingStatus.Booked && s.AttendanceStatus == AttendanceStatus.Pending && s.SessionDate <= today, ct);
        var pendingReq = await _db.StudentRequests.CountAsync(r => r.TeacherId == teacherId && r.Status == StudentRequestStatus.PendingReview, ct);
        var earned = await _db.FinancialTransactions.Where(f => f.RecipientUserId == teacherId).SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;
        var settledPayouts = await _db.TeacherPayouts.Where(p => p.TeacherId == teacherId).SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var recentReq = (await _requests.GetRequestsAsync(teacherId, UserRole.Teacher, StudentRequestStatus.PendingReview, ct)).Take(5).ToList();

        return new TeacherOverviewDto(
            activeStudents,
            todaySessions.Count,
            pendingAttendance,
            pendingReq,
            earned,
            settledPayouts,
            earned - settledPayouts,
            todaySessions,
            recentReq);
    }

    public async Task<StudentOverviewDto> GetStudentOverviewAsync(int studentId, CancellationToken ct = default)
    {
        var bookingContext = await _scheduling.GetStudentBookingContextAsync(studentId, ct);
        var present = await _db.ClassSessions.CountAsync(s => s.StudentId == studentId && s.AttendanceStatus == AttendanceStatus.Present, ct);
        var authAbs = await _db.ClassSessions.CountAsync(s => s.StudentId == studentId && s.AttendanceStatus == AttendanceStatus.AuthorizedAbsence, ct);
        var unauthAbs = await _db.ClassSessions.CountAsync(s => s.StudentId == studentId && s.AttendanceStatus == AttendanceStatus.UnauthorizedAbsence, ct);
        var pendingReq = await _db.StudentRequests.CountAsync(r => r.StudentId == studentId && r.Status == StudentRequestStatus.PendingReview, ct);
        var recentReq = (await _requests.GetRequestsAsync(studentId, UserRole.Student, null, ct)).Take(5).ToList();

        return new StudentOverviewDto(bookingContext, present, authAbs, unauthAbs, pendingReq, recentReq);
    }

    public async Task<ReferrerOverviewDto> GetReferrerOverviewAsync(int referrerId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == referrerId, ct);
        var referred = await _db.Users
            .AsNoTracking()
            .Where(u => u.ReferredByUserId == referrerId)
            .Include(u => u.StudentEnrollments.Where(e => e.IsActive))
                .ThenInclude(e => e.Instrument)
            .Include(u => u.StudentEnrollments.Where(e => e.IsActive))
                .ThenInclude(e => e.Teacher)
            .OrderByDescending(u => u.CreatedAt)
            .ToListAsync(ct);

        var txs = await _db.FinancialTransactions
            .AsNoTracking()
            .Include(f => f.ClassSession)
                .ThenInclude(s => s.Student)
            .Where(f => f.RecipientUserId == referrerId)
            .OrderByDescending(f => f.CreatedAt)
            .ToListAsync(ct);

        var studentDtos = referred.Select(u =>
        {
            var active = u.StudentEnrollments.FirstOrDefault();
            return new ReferredStudentItemDto(
                u.Id,
                u.FullName,
                JalaliDateService.ToPersianDigits(u.PhoneNumber),
                _jalali.FormatJalaliDate(u.CreatedAt.DateTime is DateTime d ? DateOnly.FromDateTime(_jalali.ToIranTime(u.CreatedAt).DateTime) : _jalali.TodayIran()),
                u.IsActive,
                active?.Instrument.Name,
                active?.Teacher.FullName);
        }).ToList();

        var commissionDtos = txs.Select(t => new ReferrerCommissionItemDto(
            t.Id,
            t.ClassSessionId,
            _jalali.FormatJalaliDate(t.ClassSession.SessionDate),
            t.ClassSession.Student?.FullName ?? "هنرجو",
            t.Amount,
            t.IsAdjustment,
            _jalali.FormatJalaliDateTime(t.CreatedAt),
            t.Description)).ToList();

        return new ReferrerOverviewDto(
            user.ReferralCode,
            referred.Count,
            txs.Sum(t => t.Amount),
            studentDtos,
            commissionDtos);
    }

    public async Task<List<AdminEnrollmentListItemDto>> GetEnrollmentsAsync(int? teacherId = null, CancellationToken ct = default)
    {
        var query = _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(e => e.TeacherId == teacherId.Value && e.IsActive);

        var items = await query.OrderByDescending(e => e.UpdatedAt).ToListAsync(ct);
        return items.Select(e => new AdminEnrollmentListItemDto(
            e.Id,
            e.StudentId,
            e.Student.FullName,
            JalaliDateService.ToPersianDigits(e.Student.PhoneNumber),
            e.TeacherId,
            e.Teacher.FullName,
            e.InstrumentId,
            e.Instrument.Name,
            e.TotalSessions,
            e.RemainingSessions,
            e.UsedAuthorizedAbsences,
            e.MaxAuthorizedAbsences,
            e.UsedReschedules,
            e.MaxReschedules,
            e.SessionFee,
            e.IsActive)).ToList();
    }

    public Task<List<User>> GetUsersByRoleAsync(UserRole role, CancellationToken ct = default)
        => _db.Users.AsNoTracking().Where(u => u.Role == role).OrderBy(u => u.FirstName).ThenBy(u => u.LastName).ToListAsync(ct);

    public Task<List<Room>> GetRoomsAsync(CancellationToken ct = default)
        => _db.Rooms.AsNoTracking().Include(r => r.RoomInstruments).ThenInclude(ri => ri.Instrument).OrderBy(r => r.Code).ToListAsync(ct);

    public Task<List<Instrument>> GetInstrumentsAsync(CancellationToken ct = default)
        => _db.Instruments.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.SortOrder).ToListAsync(ct);

    public async Task<AcademySetting> GetSettingsAsync(CancellationToken ct = default)
        => await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();

    public async Task<ServiceResult> UpdateSettingsAsync(int adminUserId, AcademySetting updated, CancellationToken ct = default)
    {
        if (updated.TeacherSharePercent + updated.AcademySharePercent != 100m)
            return new ServiceResult(false, "مجموع درصد سهم استاد و سهم آموزشگاه باید برابر ۱۰۰٪ باشد.");

        if (updated.ReferrerSharePercent < 0 || updated.ReferrerSharePercent > updated.AcademySharePercent)
            return new ServiceResult(false, "درصد سهم معرف نمی‌تواند منفی یا بیشتر از سهم آموزشگاه باشد.");

        if (updated.AbsenceNoticeDeadlineHours < 0 || updated.DefaultSessionDurationMinutes < 15)
            return new ServiceResult(false, "مقادیر مهلت اعلام غیبت یا مدت پیش‌فرض جلسه نامعتبر است.");

        var current = await _db.AcademySettings.FirstOrDefaultAsync(ct);
        if (current is null)
        {
            updated.Id = 1;
            updated.UpdatedAt = DateTimeOffset.UtcNow;
            _db.AcademySettings.Add(updated);
        }
        else
        {
            current.AbsenceNoticeDeadlineHours = updated.AbsenceNoticeDeadlineHours;
            current.DefaultAuthorizedAbsenceQuota = updated.DefaultAuthorizedAbsenceQuota;
            current.DefaultRescheduleQuota = updated.DefaultRescheduleQuota;
            current.DefaultSessionDurationMinutes = updated.DefaultSessionDurationMinutes;
            current.DefaultSessionFee = updated.DefaultSessionFee;
            current.TeacherSharePercent = updated.TeacherSharePercent;
            current.AcademySharePercent = updated.AcademySharePercent;
            current.ReferrerSharePercent = updated.ReferrerSharePercent;
            current.ChargeTeacherOnUnauthorizedAbsence = updated.ChargeTeacherOnUnauthorizedAbsence;
            current.PayTeacherOnAuthorizedAbsence = updated.PayTeacherOnAuthorizedAbsence;
            current.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "UpdateSettings", nameof(AcademySetting), "1", "Updated academy settings", null, ct);
        return new ServiceResult(true, "تنظیمات سیستم با موفقیت ذخیره شد.");
    }

    public async Task<ServiceResult> CreateOrUpdateEnrollmentAsync(
        int adminUserId,
        int? enrollmentId,
        int studentId,
        int teacherId,
        int instrumentId,
        int totalSessions,
        decimal sessionFee,
        int maxAbsences,
        int maxReschedules,
        bool isActive,
        CancellationToken ct = default)
    {
        if (totalSessions < 1)
            return new ServiceResult(false, "تعداد کل جلسات باید حداقل ۱ باشد.");

        var studentOk = await _db.Users.AnyAsync(u => u.Id == studentId && u.Role == UserRole.Student, ct);
        var teacherOk = await _db.Users.AnyAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher, ct);
        var instOk = await _db.Instruments.AnyAsync(i => i.Id == instrumentId && i.IsActive, ct);
        if (!studentOk || !teacherOk || !instOk)
            return new ServiceResult(false, "هنرجو، استاد یا ساز انتخاب‌شده معتبر نیست.");

        var now = DateTimeOffset.UtcNow;
        if (enrollmentId.HasValue && enrollmentId.Value > 0)
        {
            var e = await _db.StudentEnrollments.FirstOrDefaultAsync(x => x.Id == enrollmentId.Value, ct);
            if (e is null) return new ServiceResult(false, "ثبت‌نام یافت نشد.");

            e.TeacherId = teacherId;
            e.InstrumentId = instrumentId;
            e.TotalSessions = totalSessions;
            e.RemainingSessions = Math.Min(e.RemainingSessions, totalSessions);
            e.SessionFee = sessionFee;
            e.MaxAuthorizedAbsences = maxAbsences;
            e.MaxReschedules = maxReschedules;
            e.IsActive = isActive;
            e.UpdatedAt = now;
            await _db.SaveChangesAsync(ct);
            return new ServiceResult(true, "ثبت‌نام هنرجو با موفقیت به‌روزرسانی شد.", e.Id);
        }

        // Deactivate previous active enrollment if assigning a new active one
        if (isActive)
        {
            var prev = await _db.StudentEnrollments.Where(x => x.StudentId == studentId && x.IsActive).ToListAsync(ct);
            foreach (var p in prev)
            {
                p.IsActive = false;
                p.UpdatedAt = now;
            }
        }

        var enrollment = new StudentEnrollment
        {
            StudentId = studentId,
            TeacherId = teacherId,
            InstrumentId = instrumentId,
            TotalSessions = totalSessions,
            RemainingSessions = totalSessions,
            SessionFee = sessionFee,
            MaxAuthorizedAbsences = maxAbsences,
            MaxReschedules = maxReschedules,
            IsActive = isActive,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.StudentEnrollments.Add(enrollment);
        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(studentId, "تخصیص استاد و ثبت‌نام جدید", "ثبت‌نام شما با موفقیت توسط مدیریت فعال شد. اکنون می‌توانید از بخش انتخاب زمان کلاس، نوبت خود را رزرو کنید.", "Enrollment", "/Student/SelectTime", ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "CreateEnrollment", nameof(StudentEnrollment), enrollment.Id.ToString(), $"Student={studentId}, Teacher={teacherId}", null, ct);
        return new ServiceResult(true, "ثبت‌نام و تخصیص استاد با موفقیت انجام شد.", enrollment.Id);
    }

    public async Task<ServiceResult> CreateUserAsync(
        int adminUserId,
        string phone,
        string firstName,
        string lastName,
        UserRole role,
        string? email,
        Gender gender,
        CancellationToken ct = default)
    {
        var normalized = PhoneNumberNormalizer.Normalize(phone);
        if (!PhoneNumberNormalizer.IsValidIranianMobile(normalized))
            return new ServiceResult(false, "شماره موبایل واردشده معتبر نیست.");

        if (await _db.Users.AnyAsync(u => u.PhoneNumber == normalized, ct))
            return new ServiceResult(false, "کاربری با این شماره موبایل قبلاً ثبت شده است.");

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            PhoneNumber = normalized,
            FirstName = firstName.Trim(),
            LastName = lastName.Trim(),
            Role = role,
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            Gender = gender,
            IsActive = true,
            ReferralCode = $"HN{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}",
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "CreateUser", nameof(User), user.Id.ToString(), $"Role={role}, Phone={normalized}", null, ct);
        return new ServiceResult(true, "کاربر جدید با موفقیت ایجاد شد.", user.Id);
    }

    public async Task<ServiceResult> SaveRoomAsync(
        int adminUserId,
        int? roomId,
        string name,
        string code,
        int capacity,
        bool isActive,
        int[] instrumentIds,
        string? notes,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(code))
            return new ServiceResult(false, "نام و کد اتاق الزامی است.");

        var cleanCode = code.Trim().ToUpperInvariant();
        if (await _db.Rooms.AnyAsync(r => r.Code == cleanCode && r.Id != (roomId ?? 0), ct))
            return new ServiceResult(false, "کد اتاق تکراری است.");

        Room room;
        if (roomId.HasValue && roomId.Value > 0)
        {
            room = await _db.Rooms.Include(r => r.RoomInstruments).FirstOrDefaultAsync(r => r.Id == roomId.Value, ct)
                   ?? throw new InvalidOperationException("Room not found");
            room.Name = name.Trim();
            room.Code = cleanCode;
            room.Capacity = Math.Max(1, capacity);
            room.IsActive = isActive;
            room.Notes = notes?.Trim();
            _db.RoomInstruments.RemoveRange(room.RoomInstruments);
        }
        else
        {
            room = new Room
            {
                Name = name.Trim(),
                Code = cleanCode,
                Capacity = Math.Max(1, capacity),
                IsActive = isActive,
                Notes = notes?.Trim()
            };
            _db.Rooms.Add(room);
            await _db.SaveChangesAsync(ct);
        }

        foreach (var instId in instrumentIds.Distinct())
            _db.RoomInstruments.Add(new RoomInstrument { RoomId = room.Id, InstrumentId = instId });

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveRoom", nameof(Room), room.Id.ToString(), $"Code={cleanCode}", null, ct);
        return new ServiceResult(true, "اطلاعات اتاق با موفقیت ذخیره شد.", room.Id);
    }

    public async Task<Dictionary<int, List<int>>> GetTeacherInstrumentIdsMapAsync(CancellationToken ct = default)
    {
        var items = await _db.TeacherInstruments
            .AsNoTracking()
            .ToListAsync(ct);

        return items
            .GroupBy(ti => ti.TeacherId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.InstrumentId).Distinct().ToList());
    }

    public async Task<ServiceResult> SaveTeacherInstrumentsAsync(int adminUserId, int teacherId, int[] instrumentIds, CancellationToken ct = default)
    {
        var teacherExists = await _db.Users.AnyAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher, ct);
        if (!teacherExists)
            return new ServiceResult(false, "استاد مورد نظر یافت نشد.");

        var existing = await _db.TeacherInstruments
            .Where(ti => ti.TeacherId == teacherId)
            .ToListAsync(ct);

        _db.TeacherInstruments.RemoveRange(existing);

        var now = DateTimeOffset.UtcNow;
        var validInstrumentIds = await _db.Instruments
            .Where(i => i.IsActive && instrumentIds.Contains(i.Id))
            .Select(i => i.Id)
            .ToListAsync(ct);

        foreach (var instId in validInstrumentIds.Distinct())
        {
            _db.TeacherInstruments.Add(new TeacherInstrument
            {
                TeacherId = teacherId,
                InstrumentId = instId,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(adminUserId, UserRole.Admin, "SaveTeacherInstruments", nameof(User), teacherId.ToString(), $"Instruments={string.Join(",", validInstrumentIds)}", null, ct);
        return new ServiceResult(true, "سازهای تدریسی استاد با موفقیت ذخیره شد.", teacherId);
    }

    public async Task<List<FinancialTransactionItemDto>> GetFinancialTransactionsAsync(int? userId = null, CancellationToken ct = default)
    {
        var query = _db.FinancialTransactions
            .AsNoTracking()
            .Include(f => f.ClassSession)
            .Include(f => f.RecipientUser)
            .AsQueryable();

        if (userId.HasValue)
            query = query.Where(f => f.RecipientUserId == userId.Value);

        var items = await query.OrderByDescending(f => f.CreatedAt).Take(200).ToListAsync(ct);
        return items.Select(f => new FinancialTransactionItemDto(
            f.Id,
            f.ClassSessionId,
            _jalali.FormatJalaliDate(f.ClassSession.SessionDate),
            f.RecipientUser?.FullName ?? "آموزشگاه هم‌نوا",
            f.TransactionType,
            f.TransactionType switch
            {
                FinancialTransactionType.TeacherShare => "سهم استاد",
                FinancialTransactionType.AcademyShare => "سهم آموزشگاه",
                FinancialTransactionType.ReferrerShare => "سهم معرف",
                FinancialTransactionType.AdjustmentReversal => "تعدیل / برگشت مالی",
                _ => ""
            },
            f.Amount,
            f.IsAdjustment,
            f.Description,
            _jalali.FormatJalaliDateTime(f.CreatedAt))).ToList();
    }

    public async Task<List<TeacherBalanceSummaryDto>> GetTeacherBalanceSummariesAsync(CancellationToken ct = default)
    {
        var teachers = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role == UserRole.Teacher)
            .OrderBy(u => u.FirstName)
            .ThenBy(u => u.LastName)
            .Select(u => new { u.Id, u.FullName })
            .ToListAsync(ct);

        var earnedByTeacher = await _db.FinancialTransactions
            .AsNoTracking()
            .Where(f => f.RecipientUserId != null && f.RecipientUser!.Role == UserRole.Teacher)
            .GroupBy(f => f.RecipientUserId!.Value)
            .Select(g => new { TeacherId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.TeacherId, x => x.Total, ct);

        var paidByTeacher = await _db.TeacherPayouts
            .AsNoTracking()
            .GroupBy(p => p.TeacherId)
            .Select(g => new { TeacherId = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.TeacherId, x => x.Total, ct);

        return teachers
            .Select(t =>
            {
                var earned = earnedByTeacher.GetValueOrDefault(t.Id, 0m);
                var paid = paidByTeacher.GetValueOrDefault(t.Id, 0m);
                return new TeacherBalanceSummaryDto(t.Id, t.FullName, earned, paid, earned - paid);
            })
            .OrderByDescending(x => x.RemainingBalance)
            .ThenBy(x => x.TeacherName)
            .ToList();
    }

    public async Task<List<TeacherPayoutItemDto>> GetTeacherPayoutsAsync(int? teacherId = null, CancellationToken ct = default)
    {
        var query = _db.TeacherPayouts
            .AsNoTracking()
            .Include(p => p.Teacher)
            .Include(p => p.PaidByUser)
            .AsQueryable();

        if (teacherId.HasValue)
            query = query.Where(p => p.TeacherId == teacherId.Value);

        var items = await query
            .OrderByDescending(p => p.PaidAt)
            .Take(200)
            .ToListAsync(ct);

        return items.Select(p => new TeacherPayoutItemDto(
            p.Id,
            p.TeacherId,
            p.Teacher.FullName,
            p.Amount,
            p.IsFullSettlement,
            p.Description,
            p.PaidByUser.FullName,
            _jalali.FormatJalaliDateTime(p.PaidAt))).ToList();
    }

    public async Task<ServiceResult> RecordTeacherPayoutAsync(
        int adminUserId,
        int teacherId,
        decimal? amount,
        bool fullSettlement,
        string? description,
        CancellationToken ct = default)
    {
        var teacher = await _db.Users.FirstOrDefaultAsync(u => u.Id == teacherId && u.Role == UserRole.Teacher, ct);
        if (teacher is null)
            return new ServiceResult(false, "استاد مورد نظر یافت نشد.");

        var earned = await _db.FinancialTransactions
            .Where(f => f.RecipientUserId == teacherId)
            .SumAsync(f => (decimal?)f.Amount, ct) ?? 0m;
        var paid = await _db.TeacherPayouts
            .Where(p => p.TeacherId == teacherId)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;
        var remaining = earned - paid;

        decimal payoutAmount;
        if (fullSettlement)
        {
            if (remaining <= 0)
                return new ServiceResult(false, "برای این استاد مانده طلب قابل تسویه وجود ندارد.");
            payoutAmount = remaining;
        }
        else
        {
            if (!amount.HasValue || amount.Value <= 0)
                return new ServiceResult(false, "مبلغ واریزی باید بزرگتر از صفر باشد.");
            payoutAmount = Math.Round(amount.Value, 2);
        }

        var now = DateTimeOffset.UtcNow;
        var cleanDesc = string.IsNullOrWhiteSpace(description)
            ? (fullSettlement ? "تسویه کامل تا این تاریخ" : "واریز نقدی به استاد")
            : description.Trim();

        var payout = new TeacherPayout
        {
            TeacherId = teacherId,
            Amount = payoutAmount,
            IsFullSettlement = fullSettlement,
            Description = cleanDesc,
            PaidByUserId = adminUserId,
            PaidAt = now
        };
        _db.TeacherPayouts.Add(payout);

        _db.UserNotifications.Add(new UserNotification
        {
            UserId = teacherId,
            Title = "ثبت واریز مالی",
            Message = $"مبلغ {PersianTextHelper.ToPersianDigits(payoutAmount.ToString("N0"))} تومان بابت سهم تدریس برای شما ثبت و به سهم تسویه‌شده اضافه شد.",
            Category = "Finance",
            ActionUrl = "/Teacher/Dashboard",
            CreatedAt = now
        });

        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, $"واریزی به مبلغ {PersianTextHelper.ToPersianDigits(payoutAmount.ToString("N0"))} تومان برای {teacher.FullName} ثبت شد.", payout.Id);
    }

    public Task<User?> GetUserProfileAsync(int userId, CancellationToken ct = default)
        => _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);

    public async Task<ServiceResult> UpdateUserProfileAsync(int userId, string firstName, string lastName, string? email, Gender gender, string? bio, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
            return new ServiceResult(false, "نام و نام خانوادگی الزامی است.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            return new ServiceResult(false, "کاربر یافت نشد.");

        user.FirstName = firstName.Trim();
        user.LastName = lastName.Trim();
        user.Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        user.Gender = gender;
        user.Bio = bio?.Trim();
        user.UpdatedAt = DateTimeOffset.UtcNow;

        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "اطلاعات پروفایل با موفقیت به‌روزرسانی شد.");
    }
}