using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace HamNavaMusic.Tests;

public class RoomAndAdminReportsTests
{
    private static HamNavaDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<HamNavaDbContext>()
            .UseInMemoryDatabase($"HamNavaReportsTest_{Guid.NewGuid():N}")
            .Options;
        var db = new HamNavaDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    [Fact]
    public async Task SaveAndDeleteRoom_ShouldEditAndNullAllReferences()
    {
        await using var db = CreateDb();
        var jalali = new JalaliDateService();
        var nav = new DashboardNavigationService(db, jalali);
        var availability = new TeacherAvailabilityService(db, jalali, nav);
        var scheduling = new SchedulingService(db, jalali, availability, nav);
        var attendance = new AttendanceService(db, jalali, nav);
        var requests = new StudentRequestService(db, jalali, availability, scheduling, attendance, nav);
        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav);

        var now = DateTimeOffset.UtcNow;
        var admin = new User { PhoneNumber = "09120000010", FirstName = "مدیر", LastName = "تست", Role = UserRole.Admin, ReferralCode = "ADM9", CreatedAt = now, UpdatedAt = now };
        var teacher = new User { PhoneNumber = "09120000011", FirstName = "استاد", LastName = "تست", Role = UserRole.Teacher, ReferralCode = "TCH9", CreatedAt = now, UpdatedAt = now };
        var student = new User { PhoneNumber = "09120000012", FirstName = "هنرجو", LastName = "تست", Role = UserRole.Student, ReferralCode = "STU9", CreatedAt = now, UpdatedAt = now };
        db.Users.AddRange(admin, teacher, student);
        await db.SaveChangesAsync();

        // Create room
        var createRes = await management.SaveRoomAsync(admin.Id, null, "اتاق تست", "RM-999", 1, true, [1], "یادداشت اولیه");
        Assert.True(createRes.Success);
        Assert.True(createRes.CreatedId.HasValue);
        var roomId = createRes.CreatedId!.Value;

        // Edit room
        var editRes = await management.SaveRoomAsync(admin.Id, roomId, "اتاق ویرایش‌شده", "RM-998", 2, false, [1, 2], "توضیح جدید");
        Assert.True(editRes.Success);
        var editedRoom = await db.Rooms.Include(r => r.RoomInstruments).FirstAsync(r => r.Id == roomId);
        Assert.Equal("اتاق ویرایش‌شده", editedRoom.Name);
        Assert.Equal("RM-998", editedRoom.Code);
        Assert.Equal(2, editedRoom.Capacity);
        Assert.False(editedRoom.IsActive);
        Assert.Equal(2, editedRoom.RoomInstruments.Count);

        // Link references to the room
        var avail = new TeacherAvailability { TeacherId = teacher.Id, DayOfWeek = DayOfWeek.Saturday, StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(11, 0), SessionDurationMinutes = 45, RoomId = roomId, IsActive = true, CreatedAt = now, UpdatedAt = now };
        db.TeacherAvailabilities.Add(avail);
        await db.SaveChangesAsync();

        var session = new ClassSession
        {
            TeacherId = teacher.Id,
            StudentId = student.Id,
            RoomId = roomId,
            TeacherAvailabilityId = avail.Id,
            SessionDate = jalali.TodayIran(),
            StartTime = new TimeOnly(10, 0),
            EndTime = new TimeOnly(10, 45),
            DurationMinutes = 45,
            BookingStatus = SessionBookingStatus.Booked,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        var req = new StudentRequest
        {
            StudentId = student.Id,
            TeacherId = teacher.Id,
            ClassSessionId = session.Id,
            ProposedRoomId = roomId,
            RequestType = StudentRequestType.Reschedule,
            Reason = "تغییر",
            CreatedAt = now
        };
        db.StudentRequests.Add(req);
        await db.SaveChangesAsync();

        // Delete room
        var delRes = await management.DeleteRoomAsync(admin.Id, roomId);
        Assert.True(delRes.Success);
        Assert.Null(await db.Rooms.FindAsync(roomId));
        Assert.Empty(await db.RoomInstruments.Where(ri => ri.RoomId == roomId).ToListAsync());
        Assert.Null((await db.ClassSessions.FindAsync(session.Id))!.RoomId);
        Assert.Null((await db.TeacherAvailabilities.FindAsync(avail.Id))!.RoomId);
        Assert.Null((await db.StudentRequests.FindAsync(req.Id))!.ProposedRoomId);
    }

    [Fact]
    public async Task AdminReports_ShouldAggregateAllMetricsSeparatelyAndRecordLogins()
    {
        await using var db = CreateDb();
        var jalali = new JalaliDateService();
        var auth = new AuthService(
            db,
            new DummySmsSender(),
            new DummyEmailSender(),
            Options.Create(new OtpOptions { HmacSecret = "test-secret-12345678901234567890" }),
            Options.Create(new SmsSettings { Enabled = false }),
            Options.Create(new EmailSettings { Enabled = false }));
        var reports = new AdminReportsService(db, jalali);

        var today = jalali.TodayIran();
        var probe = new DateTimeOffset(today.Year, today.Month, today.Day, 12, 0, 0, TimeSpan.Zero);
        var iranTodayNoon = new DateTimeOffset(today.Year, today.Month, today.Day, 12, 0, 0, jalali.ToIranTime(probe).Offset).ToUniversalTime();

        var admin = new User { PhoneNumber = "09121111111", FirstName = "سارا", LastName = "مدیر", Role = UserRole.Admin, ReferralCode = "ADM2", CreatedAt = iranTodayNoon, UpdatedAt = iranTodayNoon };
        var teacher = new User { PhoneNumber = "09121111112", FirstName = "رضا", LastName = "استاد", Role = UserRole.Teacher, ReferralCode = "TCH2", CreatedAt = iranTodayNoon, UpdatedAt = iranTodayNoon };
        var student = new User { PhoneNumber = "09121111113", FirstName = "علی", LastName = "هنرجو", Role = UserRole.Student, ReferralCode = "STU2", CreatedAt = iranTodayNoon, UpdatedAt = iranTodayNoon };
        db.Users.AddRange(admin, teacher, student);
        await db.SaveChangesAsync();

        // Record logins via AuthService
        await auth.RecordUserLoginAsync(student.Id, UserRole.Student);
        await auth.RecordUserLoginAsync(teacher.Id, UserRole.Teacher);
        await auth.RecordUserLoginAsync(admin.Id, UserRole.Admin);

        // Enrollment with upfront plan discount (500k) + promo discount code (200k)
        var enrollment = new StudentEnrollment
        {
            StudentId = student.Id,
            TeacherId = teacher.Id,
            InstrumentId = 1,
            PeriodStartDate = today.AddDays(-2),
            PeriodEndDate = today.AddDays(30),
            TotalSessions = 8,
            RemainingSessions = 8,
            TotalAmount = 3_300_000m,
            DiscountAmount = 700_000m,
            PromoDiscountAmount = 200_000m,
            PaidAmount = 1_500_000m,
            IsActive = true,
            CreatedAt = iranTodayNoon,
            UpdatedAt = iranTodayNoon
        };
        db.StudentEnrollments.Add(enrollment);
        await db.SaveChangesAsync();

        db.EnrollmentPayments.Add(new EnrollmentPayment
        {
            InvoiceNumber = "INV-TEST-1",
            EnrollmentId = enrollment.Id,
            StudentId = student.Id,
            Amount = 1_500_000m,
            PlanNameSnapshot = "تست",
            PaidAt = iranTodayNoon
        });

        var dc = new DiscountCode
        {
            Code = "OFF200",
            Title = "تخفیف کد",
            DiscountType = DiscountValueType.FixedAmount,
            DiscountValue = 200_000m,
            CreatedAt = iranTodayNoon,
            UpdatedAt = iranTodayNoon
        };
        db.DiscountCodes.Add(dc);
        await db.SaveChangesAsync();

        db.DiscountRedemptions.Add(new DiscountRedemption
        {
            DiscountCodeId = dc.Id,
            UserId = student.Id,
            EnrollmentId = enrollment.Id,
            OriginalAmount = 3_500_000m,
            DiscountAppliedAmount = 200_000m,
            FinalAmount = 3_300_000m,
            RedeemedAt = iranTodayNoon
        });

        var avail = new TeacherAvailability { TeacherId = teacher.Id, DayOfWeek = today.DayOfWeek, StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(15, 0), SessionDurationMinutes = 45, IsActive = true, CreatedAt = iranTodayNoon, UpdatedAt = iranTodayNoon };
        db.TeacherAvailabilities.Add(avail);
        await db.SaveChangesAsync();

        db.ClassSessions.AddRange(
            new ClassSession { TeacherId = teacher.Id, StudentId = student.Id, TeacherAvailabilityId = avail.Id, SessionDate = today, StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(14, 45), DurationMinutes = 45, BookingStatus = SessionBookingStatus.Booked, AttendanceStatus = AttendanceStatus.AuthorizedAbsence, CreatedAt = iranTodayNoon, UpdatedAt = iranTodayNoon },
            new ClassSession { TeacherId = teacher.Id, StudentId = student.Id, TeacherAvailabilityId = avail.Id, SessionDate = today.AddDays(-1), StartTime = new TimeOnly(15, 0), EndTime = new TimeOnly(15, 45), DurationMinutes = 45, BookingStatus = SessionBookingStatus.Booked, AttendanceStatus = AttendanceStatus.UnauthorizedAbsence, CreatedAt = iranTodayNoon, UpdatedAt = iranTodayNoon }
        );
        await db.SaveChangesAsync();

        var daily = await reports.GetReportsAsync(today.AddDays(-2), today, ReportGranularity.Daily);
        Assert.Equal(3, daily.Labels.Count);
        Assert.Equal(1m, daily.Charts.Single(c => c.Key == "studentLogins").SummaryValue);
        Assert.Equal(2m, daily.Charts.Single(c => c.Key == "staffLogins").SummaryValue);
        Assert.Equal(3m, daily.Charts.Single(c => c.Key == "newUsers").SummaryValue);
        Assert.Equal(1m, daily.Charts.Single(c => c.Key == "newEnrollments").SummaryValue);
        Assert.Equal(1m, daily.Charts.Single(c => c.Key == "authorizedAbsences").SummaryValue);
        Assert.Equal(1m, daily.Charts.Single(c => c.Key == "unauthorizedAbsences").SummaryValue);
        Assert.Equal(1m, daily.Charts.Single(c => c.Key == "activeStudents").SummaryValue);
        Assert.Equal(1_500_000m, daily.Charts.Single(c => c.Key == "payments").SummaryValue);
        Assert.Equal(200_000m, daily.Charts.Single(c => c.Key == "discounts").SummaryValue);
        Assert.Equal(3, daily.RecentLogins.Count);
        Assert.Contains(daily.RecentLogins, r => r.UserId == student.Id && r.FullName == "علی هنرجو" && r.Role == UserRole.Student);

        var weekly = await reports.GetReportsAsync(today.AddDays(-14), today, ReportGranularity.Weekly);
        Assert.NotEmpty(weekly.Labels);

        var monthly = await reports.GetReportsAsync(today.AddDays(-60), today, ReportGranularity.Monthly);
        Assert.NotEmpty(monthly.Labels);
    }

    private sealed class DummySmsSender : IOtpSmsSender
    {
        public Task<SmsSendResult> SendOtpAsync(string phoneNumber, string code, CancellationToken ct = default)
            => Task.FromResult(new SmsSendResult(true, true, "OK"));
    }

    private sealed class DummyEmailSender : IOtpEmailSender
    {
        public Task<EmailSendResult> SendOtpAsync(string emailAddress, string code, CancellationToken ct = default)
            => Task.FromResult(new EmailSendResult(true, "OK"));
    }
}
