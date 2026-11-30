using HamNavaMusic.Infrastructure.Services;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HamNavaMusic.Tests;

internal static class TestFixtureFactory
{
    public static (HamNavaDbContext Db, IJalaliDateService Jalali, IDashboardNavigationService Nav, ITeacherAvailabilityService Availability, ISchedulingService Scheduling, IAttendanceService Attendance, IStudentRequestService Requests) CreateContext()
    {
        var options = new DbContextOptionsBuilder<HamNavaDbContext>()
            .UseInMemoryDatabase($"HamNavaTest_{Guid.NewGuid():N}")
            .Options;

        var db = new HamNavaDbContext(options);
        db.Database.EnsureCreated();

        var jalali = new JalaliDateService();
        var nav = new DashboardNavigationService(db, jalali);
        var availability = new TeacherAvailabilityService(db, jalali, nav);
        var scheduling = new SchedulingService(db, jalali, availability, nav);
        var attendance = new AttendanceService(db, jalali, nav);
        var requests = new StudentRequestService(db, jalali, availability, scheduling, attendance, nav);

        return (db, jalali, nav, availability, scheduling, attendance, requests);
    }

    public static async Task<(User Admin, User Teacher1, User Teacher2, User Referrer, User Student1, User Student2, StudentEnrollment Enroll1, StudentEnrollment Enroll2)> SeedActorsAsync(HamNavaDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var admin = new User { PhoneNumber = "09120000001", FirstName = "مدیر", LastName = "کل", Role = UserRole.Admin, ReferralCode = "ADM1", CreatedAt = now, UpdatedAt = now };
        var teacher1 = new User { PhoneNumber = "09120000002", FirstName = "مهدی", LastName = "فرزانه", Role = UserRole.Teacher, ReferralCode = "TCH1", CreatedAt = now, UpdatedAt = now };
        var teacher2 = new User { PhoneNumber = "09120000003", FirstName = "اهورا", LastName = "آرمان", Role = UserRole.Teacher, ReferralCode = "TCH2", CreatedAt = now, UpdatedAt = now };
        var referrer = new User { PhoneNumber = "09120000004", FirstName = "معین", LastName = "معرف", Role = UserRole.Referrer, ReferralCode = "REF1", CreatedAt = now, UpdatedAt = now };
        db.Users.AddRange(admin, teacher1, teacher2, referrer);
        await db.SaveChangesAsync();

        var student1 = new User { PhoneNumber = "09120000005", FirstName = "سارا", LastName = "محمدی", Role = UserRole.Student, ReferralCode = "STU1", ReferredByUserId = referrer.Id, CreatedAt = now, UpdatedAt = now };
        var student2 = new User { PhoneNumber = "09120000006", FirstName = "آرش", LastName = "کاظمی", Role = UserRole.Student, ReferralCode = "STU2", CreatedAt = now, UpdatedAt = now };
        db.Users.AddRange(student1, student2);
        await db.SaveChangesAsync();

        var enroll1 = new StudentEnrollment
        {
            StudentId = student1.Id, TeacherId = teacher1.Id, InstrumentId = 2, // Piano (Room 1 compatible)
            TotalSessions = 8, RemainingSessions = 8, SessionFee = 500000m,
            MaxAuthorizedAbsences = 2, MaxReschedules = 2, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        var enroll2 = new StudentEnrollment
        {
            StudentId = student2.Id, TeacherId = teacher1.Id, InstrumentId = 2,
            TotalSessions = 8, RemainingSessions = 8, SessionFee = 500000m,
            MaxAuthorizedAbsences = 2, MaxReschedules = 2, IsActive = true, CreatedAt = now, UpdatedAt = now
        };
        db.StudentEnrollments.AddRange(enroll1, enroll2);
        await db.SaveChangesAsync();

        return (admin, teacher1, teacher2, referrer, student1, student2, enroll1, enroll2);
    }
}

public class AttendanceAndFinancialTests
{
    [Fact]
    public async Task TeacherCanRecordOwnAttendance_AndCannotRecordAnotherTeachersClass()
    {
        var (db, jalali, _, _, _, attendance, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var pastDate = jalali.TodayIran().AddDays(-3);
        var session = new ClassSession
        {
            TeacherId = teacher1.Id, StudentId = student1.Id, EnrollmentId = enroll1.Id,
            RoomId = 1, InstrumentId = 2, SessionDate = pastDate,
            StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(14, 45), DurationMinutes = 45,
            SessionType = SessionType.Regular, BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending, SessionFee = 500000m,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        // Unauthorized teacher cannot record attendance
        var unauth = await attendance.RecordOrUpdateAttendanceAsync(teacher2.Id, UserRole.Teacher, session.Id, AttendanceStatus.Present, null, null);
        Assert.False(unauth.Success);

        // Authorized teacher CAN record past session attendance
        var ok = await attendance.RecordOrUpdateAttendanceAsync(teacher1.Id, UserRole.Teacher, session.Id, AttendanceStatus.Present, null, "عالی");
        Assert.True(ok.Success);

        var updatedEnroll = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(7, updatedEnroll!.RemainingSessions);

        // Default setting is FixedAmount = 200,000 Toman -> Teacher (60% = 300k), Referrer (200k), Academy (0)
        var txs = await db.FinancialTransactions.Where(f => f.ClassSessionId == session.Id).ToListAsync();
        Assert.Equal(2, txs.Count);
        Assert.Equal(300000m, txs.Single(t => t.TransactionType == FinancialTransactionType.TeacherShare).Amount);
        Assert.Equal(200000m, txs.Single(t => t.TransactionType == FinancialTransactionType.ReferrerShare).Amount);
    }

    [Fact]
    public async Task ReferrerShare_SupportsPercentAndFixedAmountModes_AndValidation()
    {
        var (db, jalali, nav, _, scheduling, attendance, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav);

        // Switch to Percent mode (5%)
        var setting = await management.GetSettingsAsync();
        Assert.Equal(ReferrerShareType.FixedAmount, setting.ReferrerShareType);
        Assert.Equal(200000m, setting.ReferrerShareFixedAmount);

        setting.ReferrerShareType = ReferrerShareType.Percent;
        setting.ReferrerSharePercent = 5m;
        var updateRes = await management.UpdateSettingsAsync(admin.Id, setting);
        Assert.True(updateRes.Success);

        var session = new ClassSession
        {
            TeacherId = teacher1.Id, StudentId = student1.Id, EnrollmentId = enroll1.Id,
            RoomId = 1, InstrumentId = 2, SessionDate = jalali.TodayIran().AddDays(-2),
            StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(14, 45), DurationMinutes = 45,
            SessionType = SessionType.Regular, BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending, SessionFee = 500000m,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        var ok = await attendance.RecordOrUpdateAttendanceAsync(teacher1.Id, UserRole.Teacher, session.Id, AttendanceStatus.Present, null, null);
        Assert.True(ok.Success);

        // Verify Teacher (60% = 300k), Referrer (5% = 25k), Academy (35% = 175k)
        var txs = await db.FinancialTransactions.Where(f => f.ClassSessionId == session.Id).ToListAsync();
        Assert.Equal(3, txs.Count);
        Assert.Equal(300000m, txs.Single(t => t.TransactionType == FinancialTransactionType.TeacherShare).Amount);
        Assert.Equal(25000m, txs.Single(t => t.TransactionType == FinancialTransactionType.ReferrerShare).Amount);
        Assert.Equal(175000m, txs.Single(t => t.TransactionType == FinancialTransactionType.AcademyShare).Amount);

        // Negative fixed amount must fail validation
        setting.ReferrerShareType = ReferrerShareType.FixedAmount;
        setting.ReferrerShareFixedAmount = -1000m;
        var invalidFixed = await management.UpdateSettingsAsync(admin.Id, setting);
        Assert.False(invalidFixed.Success);
    }

    [Fact]
    public async Task EditingAttendance_IsIdempotent_CreatesHistory_AndUsesCompensatingAdjustments()
    {
        var (db, jalali, _, _, _, attendance, _) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var session = new ClassSession
        {
            TeacherId = teacher1.Id, StudentId = student1.Id, EnrollmentId = enroll1.Id,
            RoomId = 1, InstrumentId = 2, SessionDate = jalali.TodayIran(),
            StartTime = new TimeOnly(15, 0), EndTime = new TimeOnly(15, 45), DurationMinutes = 45,
            BookingStatus = SessionBookingStatus.Booked, AttendanceStatus = AttendanceStatus.Pending,
            SessionFee = 500000m, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        // 1. Mark Present
        Assert.True((await attendance.RecordOrUpdateAttendanceAsync(admin.Id, UserRole.Admin, session.Id, AttendanceStatus.Present, null, null)).Success);
        // 2. Re-submit Present (must be idempotent: zero new transactions!)
        Assert.True((await attendance.RecordOrUpdateAttendanceAsync(admin.Id, UserRole.Admin, session.Id, AttendanceStatus.Present, null, null)).Success);
        Assert.Equal(2, await db.FinancialTransactions.CountAsync(f => f.ClassSessionId == session.Id));

        // 3. Edit without reason -> must fail
        var missingReason = await attendance.RecordOrUpdateAttendanceAsync(teacher1.Id, UserRole.Teacher, session.Id, AttendanceStatus.ClassHoliday, null, null);
        Assert.False(missingReason.Success);

        // 4. Edit Present -> ClassHoliday with reason -> must restore session, emit negative compensating transactions, keep original rows
        var holidayEdit = await attendance.RecordOrUpdateAttendanceAsync(teacher1.Id, UserRole.Teacher, session.Id, AttendanceStatus.ClassHoliday, "تعطیلی رسمی آموزشگاه", null);
        Assert.True(holidayEdit.Success);

        var enrollAfter = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(8, enrollAfter!.RemainingSessions);

        var allTxs = await db.FinancialTransactions.Where(f => f.ClassSessionId == session.Id).ToListAsync();
        Assert.Equal(4, allTxs.Count); // 2 original (Teacher + Referrer) + 2 compensating negative adjustments
        Assert.Equal(0m, allTxs.Sum(t => t.Amount)); // Net zero!

        var histories = await db.AttendanceHistories.Where(h => h.ClassSessionId == session.Id).ToListAsync();
        Assert.Equal(2, histories.Count);
    }

    [Fact]
    public async Task CancelledSession_PreservesRecord_AndDoesNotSettleFinancially()
    {
        var (db, jalali, _, _, _, attendance, _) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var session = new ClassSession
        {
            TeacherId = teacher1.Id, StudentId = student1.Id, EnrollmentId = enroll1.Id,
            RoomId = 1, InstrumentId = 2, SessionDate = jalali.TodayIran(),
            StartTime = new TimeOnly(16, 0), EndTime = new TimeOnly(16, 45), DurationMinutes = 45,
            BookingStatus = SessionBookingStatus.Booked, AttendanceStatus = AttendanceStatus.Pending,
            SessionFee = 500000m, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        var res = await attendance.RecordOrUpdateAttendanceAsync(admin.Id, UserRole.Admin, session.Id, AttendanceStatus.ClassCancelled, "لغو توسط آموزشگاه", null);
        Assert.True(res.Success);

        var reloaded = await db.ClassSessions.FindAsync(session.Id);
        Assert.NotNull(reloaded);
        Assert.Equal(SessionBookingStatus.Cancelled, reloaded!.BookingStatus);
        Assert.Equal(AttendanceStatus.ClassCancelled, reloaded.AttendanceStatus);
        Assert.Empty(await db.FinancialTransactions.Where(f => f.ClassSessionId == session.Id).ToListAsync());
    }
}
