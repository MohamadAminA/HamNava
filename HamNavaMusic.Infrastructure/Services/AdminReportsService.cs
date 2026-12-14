using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class AdminReportsService(
    HamNavaDbContext db,
    IJalaliDateService jalali) : IAdminReportsService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;

    private sealed record BucketRange(DateOnly Start, DateOnly End, string Label);

    public async Task<AdminReportsResponseDto> GetReportsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        ReportGranularity granularity,
        CancellationToken ct = default)
    {
        if (toDate < fromDate)
            (fromDate, toDate) = (toDate, fromDate);

        // Guard against excessively large daily buckets (max ~730 buckets)
        if (granularity == ReportGranularity.Daily && toDate.DayNumber - fromDate.DayNumber > 366)
            fromDate = toDate.AddDays(-366);

        var buckets = BuildBuckets(fromDate, toDate, granularity);
        var effectiveStart = buckets[0].Start;
        var effectiveEnd = buckets[^1].End;

        var utcFrom = ToIranMidnightUtc(effectiveStart);
        var utcToExclusive = ToIranMidnightUtc(effectiveEnd.AddDays(1));

        // 1. User logins (compact projection: only Role + LoggedInAt)
        var loginRows = await _db.UserLoginLogs
            .AsNoTracking()
            .Where(l => l.LoggedInAt >= utcFrom && l.LoggedInAt < utcToExclusive)
            .Select(l => new { l.Role, l.LoggedInAt })
            .ToListAsync(ct);

        // 2. New users (by CreatedAt)
        var userCreatedRows = await _db.Users
            .AsNoTracking()
            .Where(u => u.CreatedAt >= utcFrom && u.CreatedAt < utcToExclusive)
            .Select(u => new { u.Role, u.CreatedAt })
            .ToListAsync(ct);

        // 3. New course enrollments (by CreatedAt)
        var enrollmentCreatedRows = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.CreatedAt >= utcFrom && e.CreatedAt < utcToExclusive)
            .Select(e => e.CreatedAt)
            .ToListAsync(ct);

        // 4. Absences (authorized & unauthorized by SessionDate)
        var absenceRows = await _db.ClassSessions
            .AsNoTracking()
            .Where(s => s.SessionDate >= effectiveStart
                        && s.SessionDate <= effectiveEnd
                        && s.BookingStatus != SessionBookingStatus.Cancelled
                        && (s.AttendanceStatus == AttendanceStatus.AuthorizedAbsence
                            || s.AttendanceStatus == AttendanceStatus.UnauthorizedAbsence))
            .Select(s => new { s.SessionDate, s.AttendanceStatus })
            .ToListAsync(ct);

        // 5. Active students (enrollments with IsActive overlapping bucket)
        var activeEnrollmentRows = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.IsActive)
            .Select(e => new
            {
                e.StudentId,
                e.PeriodStartDate,
                e.PeriodEndDate,
                e.PeriodMonths,
                e.CreatedAt
            })
            .ToListAsync(ct);

        // 6. Payments received (EnrollmentPayment.Amount by PaidAt)
        var paymentRows = await _db.EnrollmentPayments
            .AsNoTracking()
            .Where(p => p.PaidAt >= utcFrom && p.PaidAt < utcToExclusive)
            .Select(p => new { p.Amount, p.PaidAt })
            .ToListAsync(ct);

        // 7. Promo/Birthday Discounts redeemed (DiscountRedemption.DiscountAppliedAmount by RedeemedAt)
        var discountRows = await _db.DiscountRedemptions
            .AsNoTracking()
            .Where(r => r.RedeemedAt >= utcFrom && r.RedeemedAt < utcToExclusive)
            .Select(r => new { r.DiscountAppliedAmount, r.RedeemedAt })
            .ToListAsync(ct);

        var count = buckets.Count;
        var studentLogins = new decimal[count];
        var teacherLogins = new decimal[count];
        var adminLogins = new decimal[count];
        var referrerLogins = new decimal[count];
        var newUsers = new decimal[count];
        var newEnrollments = new decimal[count];
        var authAbsences = new decimal[count];
        var unauthAbsences = new decimal[count];
        var activeStudents = new decimal[count];
        var paymentAmounts = new decimal[count];
        var discountAmounts = new decimal[count];

        foreach (var l in loginRows)
        {
            var idx = FindBucketIndex(buckets, _jalali.ToJalali(l.LoggedInAt).GregorianDate, granularity);
            if (idx < 0) continue;

            switch (l.Role)
            {
                case UserRole.Student:
                    studentLogins[idx]++;
                    break;
                case UserRole.Teacher:
                    teacherLogins[idx]++;
                    break;
                case UserRole.Admin:
                    adminLogins[idx]++;
                    break;
                case UserRole.Referrer:
                    referrerLogins[idx]++;
                    break;
            }
        }

        foreach (var u in userCreatedRows)
        {
            var idx = FindBucketIndex(buckets, _jalali.ToJalali(u.CreatedAt).GregorianDate, granularity);
            if (idx >= 0) newUsers[idx]++;
        }

        foreach (var createdAt in enrollmentCreatedRows)
        {
            var idx = FindBucketIndex(buckets, _jalali.ToJalali(createdAt).GregorianDate, granularity);
            if (idx >= 0) newEnrollments[idx]++;
        }

        foreach (var a in absenceRows)
        {
            var idx = FindBucketIndex(buckets, a.SessionDate, granularity);
            if (idx < 0) continue;

            if (a.AttendanceStatus == AttendanceStatus.AuthorizedAbsence)
                authAbsences[idx]++;
            else if (a.AttendanceStatus == AttendanceStatus.UnauthorizedAbsence)
                unauthAbsences[idx]++;
        }

        foreach (var p in paymentRows)
        {
            var idx = FindBucketIndex(buckets, _jalali.ToJalali(p.PaidAt).GregorianDate, granularity);
            if (idx >= 0) paymentAmounts[idx] += p.Amount;
        }

        foreach (var d in discountRows)
        {
            var idx = FindBucketIndex(buckets, _jalali.ToJalali(d.RedeemedAt).GregorianDate, granularity);
            if (idx >= 0) discountAmounts[idx] += d.DiscountAppliedAmount;
        }

        // Active students per bucket (distinct students with overlapping active enrollment)
        var resolvedActiveEnrollments = activeEnrollmentRows.Select(e =>
        {
            var start = e.PeriodStartDate ?? _jalali.ToJalali(e.CreatedAt).GregorianDate;
            var end = e.PeriodEndDate ?? start.AddDays(Math.Max(1, e.PeriodMonths) * 30);
            if (end < start) end = start;
            return (e.StudentId, Start: start, End: end);
        }).ToList();

        var distinctActiveInRange = new HashSet<int>();
        for (var i = 0; i < count; i++)
        {
            var b = buckets[i];
            var set = new HashSet<int>();
            foreach (var e in resolvedActiveEnrollments)
            {
                if (e.Start <= b.End && e.End >= b.Start)
                {
                    set.Add(e.StudentId);
                    distinctActiveInRange.Add(e.StudentId);
                }
            }
            activeStudents[i] = set.Count;
        }

        // Recent logins with UserId + Person Name (Admin-only view)
        var recentLoginEntities = await _db.UserLoginLogs
            .AsNoTracking()
            .Where(l => l.LoggedInAt >= utcFrom && l.LoggedInAt < utcToExclusive)
            .OrderByDescending(l => l.LoggedInAt)
            .Take(25)
            .Select(l => new
            {
                l.UserId,
                FullName = (l.User.FirstName + " " + l.User.LastName).Trim(),
                l.Role,
                l.LoggedInAt
            })
            .ToListAsync(ct);

        var recentLogins = recentLoginEntities.Select(l => new RecentLoginItemDto(
            l.UserId,
            string.IsNullOrWhiteSpace(l.FullName) ? $"کاربر #{l.UserId}" : l.FullName,
            l.Role,
            DashboardNavigationService.GetRoleDisplayName(l.Role),
            _jalali.FormatJalaliDateTime(l.LoggedInAt))).ToList();

        var charts = new List<ReportChartDto>
        {
            new("studentLogins", "لاگین هنرجویان", "ورود", false, studentLogins.Sum(), "مجموع بازه",
                [new("students", "هنرجویان", "#1F5758", [.. studentLogins])]),
            new("staffLogins", "لاگین اساتید، مدیران و معرف‌ها", "ورود", false,
                teacherLogins.Sum() + adminLogins.Sum() + referrerLogins.Sum(), "مجموع بازه",
                [
                    new("teachers", "اساتید", "#C87941", [.. teacherLogins]),
                    new("admins", "مدیران", "#2D1B12", [.. adminLogins]),
                    new("referrers", "معرف‌ها", "#4B7BEC", [.. referrerLogins])
                ]),
            new("newUsers", "ثبت‌نام کاربران جدید", "کاربر", false, newUsers.Sum(), "مجموع بازه",
                [new("users", "کاربران جدید", "#1F5758", [.. newUsers])]),
            new("newEnrollments", "ثبت‌نام دوره‌های جدید", "ثبت‌نام", false, newEnrollments.Sum(), "مجموع بازه",
                [new("enrollments", "دوره‌های جدید", "#2E8B57", [.. newEnrollments])]),
            new("authorizedAbsences", "غیبت‌های موجه", "جلسه", false, authAbsences.Sum(), "مجموع بازه",
                [new("authAbs", "غیبت موجه", "#D97706", [.. authAbsences])]),
            new("unauthorizedAbsences", "غیبت‌های غیرموجه", "جلسه", false, unauthAbsences.Sum(), "مجموع بازه",
                [new("unauthAbs", "غیبت غیرموجه", "#B91C1C", [.. unauthAbsences])]),
            new("activeStudents", "روند هنرجویان فعال", "هنرجو", false, distinctActiveInRange.Count, "یکتا در بازه",
                [new("active", "هنرجویان فعال", "#0F766E", [.. activeStudents])]),
            new("payments", "مبلغ واریز شده", "تومان", true, paymentAmounts.Sum(), "مجموع بازه",
                [new("payments", "واریزی شهریه", "#15803D", [.. paymentAmounts])]),
            new("discounts", "مبلغ تخفیف داده شده (کد و تولد)", "تومان", true, discountAmounts.Sum(), "مجموع بازه",
                [new("discounts", "تخفیف اعمال‌شده", "#9333EA", [.. discountAmounts])])
        };

        return new AdminReportsResponseDto(
            _jalali.FormatJalaliDate(fromDate, persianDigits: false),
            _jalali.FormatJalaliDate(toDate, persianDigits: false),
            granularity.ToString().ToLowerInvariant(),
            buckets.Select(b => b.Label).ToList(),
            charts,
            recentLogins);
    }

    private DateTimeOffset ToIranMidnightUtc(DateOnly date)
    {
        var probe = new DateTimeOffset(date.Year, date.Month, date.Day, 12, 0, 0, TimeSpan.Zero);
        var iranOffset = _jalali.ToIranTime(probe).Offset;
        return new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, iranOffset).ToUniversalTime();
    }

    private List<BucketRange> BuildBuckets(DateOnly fromDate, DateOnly toDate, ReportGranularity granularity)
    {
        var list = new List<BucketRange>();

        if (granularity == ReportGranularity.Daily)
        {
            for (var d = fromDate; d <= toDate; d = d.AddDays(1))
            {
                var p = _jalali.ToJalali(d);
                list.Add(new BucketRange(d, d, PersianTextHelper.ToPersianDigits($"{p.Month:00}/{p.Day:00}")));
            }
            return list;
        }

        if (granularity == ReportGranularity.Weekly)
        {
            var curStart = _jalali.GetStartOfPersianWeek(fromDate);
            var lastStart = _jalali.GetStartOfPersianWeek(toDate);
            while (curStart <= lastStart)
            {
                var curEnd = curStart.AddDays(6);
                var sParts = _jalali.ToJalali(curStart);
                var eParts = _jalali.ToJalali(curEnd);
                var label = PersianTextHelper.ToPersianDigits($"{sParts.Month:00}/{sParts.Day:00} تا {eParts.Month:00}/{eParts.Day:00}");
                list.Add(new BucketRange(curStart, curEnd, label));
                curStart = curStart.AddDays(7);
            }
            return list;
        }

        // Monthly (Jalali months)
        var startParts = _jalali.ToJalali(fromDate);
        var endParts = _jalali.ToJalali(toDate);
        var y = startParts.Year;
        var m = startParts.Month;
        while (y < endParts.Year || (y == endParts.Year && m <= endParts.Month))
        {
            var mStart = _jalali.GetStartOfPersianMonth(y, m);
            var mEnd = _jalali.GetEndOfPersianMonth(y, m);
            var monthName = _jalali.GetPersianMonthName(m);
            list.Add(new BucketRange(mStart, mEnd, $"{monthName} {PersianTextHelper.ToPersianDigits(y)}"));
            (y, m) = _jalali.AddPersianMonths(y, m, 1);
        }

        return list;
    }

    private static int FindBucketIndex(List<BucketRange> buckets, DateOnly date, ReportGranularity granularity)
    {
        if (buckets.Count == 0 || date < buckets[0].Start || date > buckets[^1].End)
            return -1;

        if (granularity == ReportGranularity.Daily)
        {
            var idx = date.DayNumber - buckets[0].Start.DayNumber;
            return idx >= 0 && idx < buckets.Count ? idx : -1;
        }

        if (granularity == ReportGranularity.Weekly)
        {
            var idx = (date.DayNumber - buckets[0].Start.DayNumber) / 7;
            return idx >= 0 && idx < buckets.Count ? idx : -1;
        }

        for (var i = 0; i < buckets.Count; i++)
        {
            if (date >= buckets[i].Start && date <= buckets[i].End)
                return i;
        }
        return -1;
    }
}
