using System.Text;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace HamNavaMusic.Tests;

public class RemainingDashboardFeaturesTests
{
    [Fact]
    public async Task DiscountCode_And_StudentSelfEnroll_AppliesRestrictionsAndTracksImpact()
    {
        var (db, jalali, nav, _, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, student1, student2, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var pricing = new PricingService(db, jalali, nav);
        var discounts = new DiscountService(db, jalali, nav);
        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav, pricing, discounts);

        var today = jalali.TodayIran();
        var todayFa = jalali.FormatJalaliDate(today, persianDigits: false);
        var nextMonthFa = jalali.FormatJalaliDate(today.AddDays(30), persianDigits: false);

        var saveRes = await discounts.SaveAdminDiscountCodeAsync(admin.Id, new SaveDiscountCodeRequestDto(
            null,
            "SPRING20",
            "جشنواره بهار",
            null,
            DiscountValueType.Percent,
            20m,
            500000m,
            100000m,
            todayFa,
            nextMonthFa,
            UsageLimit: 1,
            PerUserUsageLimit: 1,
            IsActive: true,
            AllowedPlanIds: [1],
            AllowedInstrumentIds: [2],
            AllowedUserIds: [student1.Id]), CancellationToken.None);

        Assert.True(saveRes.Success);

        // Unauthorized student2 cannot use student1-restricted code
        var denyPreview = await discounts.PreviewDiscountAsync("SPRING20", student2.Id, 1, 2, 1000000m);
        Assert.False(denyPreview.Success);

        // Wrong plan cannot use plan-restricted code
        var wrongPlanPreview = await discounts.PreviewDiscountAsync("SPRING20", student1.Id, 2, 2, 1000000m);
        Assert.False(wrongPlanPreview.Success);

        // Valid enrollment with discount code for student1
        var enrollRes = await management.StudentSelfEnrollAsync(student1.Id, new StudentSelfEnrollRequestDto(
            teacher1.Id,
            2,
            1,
            EnrollmentPaymentType.Standard,
            1,
            todayFa,
            [DayOfWeek.Saturday],
            RecordInitialPayment: true,
            PaymentMethod: "پرداخت آنلاین",
            ReferenceCode: "REF123",
            DiscountCode: "SPRING20"));

        Assert.True(enrollRes.Success);

        var redemptions = await discounts.GetRedemptionsAsync();
        Assert.Single(redemptions);
        Assert.Equal("SPRING20", redemptions[0].Code);
        Assert.True(redemptions[0].DiscountAppliedAmount > 0);

        // Second attempt exceeds UsageLimit (1)
        var secondPreview = await discounts.PreviewDiscountAsync("SPRING20", student1.Id, 1, 2, 1000000m);
        Assert.False(secondPreview.Success);
    }

    [Fact]
    public async Task BirthdayDiscount_GeneratesOncePerCycle_AndPreventsDuplicates()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, _, _, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var today = jalali.TodayIran();
        var s1 = await db.Users.FindAsync(student1.Id);
        Assert.NotNull(s1);
        s1!.BirthDate = today.AddYears(-20);
        await db.SaveChangesAsync();

        var discounts = new DiscountService(db, jalali, nav);
        var first = await discounts.EnsureStudentBirthdayDiscountAsync(student1.Id);
        Assert.NotNull(first);
        Assert.True(first!.IsBirthdayGenerated);

        // Calling again in same cycle returns same code, does not create duplicate row
        var second = await discounts.EnsureStudentBirthdayDiscountAsync(student1.Id);
        Assert.NotNull(second);
        Assert.Equal(first.Id, second!.Id);

        var overview = await discounts.GetBirthdayDiscountOverviewAsync();
        Assert.Equal(1, overview.TotalGeneratedCount);
        Assert.Equal(1, overview.UnusedActiveCount);
    }

    [Fact]
    public async Task TeacherDiscountCode_EnforcesAdminMaxLimits()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var discounts = new DiscountService(db, jalali, nav);

        // Default max percent is 20% -> 50% must fail
        var tooHigh = await discounts.SaveTeacherDiscountCodeAsync(teacher1.Id, new SaveDiscountCodeRequestDto(
            null, "TCH50", "کد استاد", null, DiscountValueType.Percent, 50m, null, 0m, null, null, 10, 1, true));
        Assert.False(tooHigh.Success);

        var valid = await discounts.SaveTeacherDiscountCodeAsync(teacher1.Id, new SaveDiscountCodeRequestDto(
            null, "TCH10", "کد استاد", null, DiscountValueType.Percent, 10m, null, 0m, null, null, 10, 1, true));
        Assert.True(valid.Success);
    }

    [Fact]
    public async Task RentalInventory_PreventsDoubleAssignment_AndTracksDamagedReturn()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, student1, student2, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var rentals = new RentalService(db, jalali, nav);
        var todayFa = jalali.FormatJalaliDate(jalali.TodayIran(), persianDigits: false);

        var instRes = await rentals.SaveRentalInstrumentAsync(admin.Id, new SaveRentalInstrumentRequestDto(
            null, 2, "پیانو دیجیتال آموزشی", "Yamaha P45", null, null, 50000m, 1200000m, 5000000m, 7, 90, null, true));
        Assert.True(instRes.Success);

        var unitRes = await rentals.SaveRentalUnitAsync(admin.Id, new SaveRentalUnitRequestDto(
            null, instRes.CreatedId!.Value, "SN-P45-01", "AST-1", RentalUnitCondition.Good, RentalUnitAvailability.Available, null));
        Assert.True(unitRes.Success);

        var req1 = await rentals.SubmitStudentRentalRequestAsync(student1.Id, new SubmitRentalRequestDto(
            instRes.CreatedId.Value, todayFa, 30, "برای تمرین منزل"));
        Assert.True(req1.Success);

        // Teacher forwards student1's request
        var fwd = await rentals.ProcessRentalActionAsync(teacher1.Id, UserRole.Teacher,
            new ReviewRentalRequestDto(req1.CreatedId!.Value, "forward", Notes: "تأیید استاد"));
        Assert.True(fwd.Success);

        // Admin hands over the single physical unit to student1
        var handover = await rentals.ProcessRentalActionAsync(admin.Id, UserRole.Admin,
            new ReviewRentalRequestDto(req1.CreatedId.Value, "handover", UnitId: unitRes.CreatedId!.Value, MarkPaid: true));
        Assert.True(handover.Success);

        // Student2 tries to request the same instrument while the only unit is rented -> blocked!
        var req2 = await rentals.SubmitStudentRentalRequestAsync(student2.Id, new SubmitRentalRequestDto(
            instRes.CreatedId.Value, todayFa, 14, null));
        Assert.False(req2.Success);

        // Return damaged -> unit becomes Unavailable
        var ret = await rentals.ProcessRentalActionAsync(admin.Id, UserRole.Admin,
            new ReviewRentalRequestDto(req1.CreatedId.Value, "return", ReturnCondition: RentalUnitCondition.Damaged, Notes: "آسیب کلاویه"));
        Assert.True(ret.Success);

        var catalog = await rentals.GetRentalCatalogAsync();
        Assert.Equal(0, catalog[0].AvailableUnits);
        Assert.Equal(1, catalog[0].UnavailableUnits);
    }

    [Fact]
    public async Task PracticeNotebook_And_EducationalMedia_EnforceTeacherStudentScoping()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var practice = new PracticeNotebookService(db, jalali, nav);
        var media = new EducationalMediaService(db, jalali, nav);

        // Teacher2 does not have student1 -> cannot assign practice
        var unauthPractice = await practice.SaveAssignmentByTeacherAsync(teacher2.Id, new SavePracticeAssignmentRequestDto(
            null, student1.Id, 2, null, "تمرین غیرمجاز", null, "دستورالعمل", null, null));
        Assert.False(unauthPractice.Success);

        // Teacher1 assigns to student1
        var okPractice = await practice.SaveAssignmentByTeacherAsync(teacher1.Id, new SavePracticeAssignmentRequestDto(
            null, student1.Id, 2, null, "تمرین گام", "گام دو ماژور", "روزی ۱۵ دقیقه", null, null));
        Assert.True(okPractice.Success);

        var submitRes = await practice.SubmitProgressByStudentAsync(student1.Id,
            new SubmitStudentPracticeProgressDto(okPractice.CreatedId!.Value, 100, true, "کامل تمرین کردم"));
        Assert.True(submitRes.Success);

        var reviewRes = await practice.ReviewAssignmentByTeacherAsync(teacher1.Id,
            new ReviewPracticeAssignmentDto(okPractice.CreatedId.Value, PracticeAssignmentStatus.Completed, "عالی بود"));
        Assert.True(reviewRes.Success);

        // Media upload & authorization
        var tempRoot = Path.Combine(Path.GetTempPath(), $"hn_media_test_{Guid.NewGuid():N}");
        try
        {
            await using var ms = new MemoryStream(Encoding.UTF8.GetBytes("fake-png-bytes"));
            var upRes = await media.UploadByTeacherAsync(
                teacher1.Id,
                new UploadEducationalMediaRequestDto(student1.Id, 2, null, "نت قطعه", null, null, EducationalMediaVisibility.AssignedStudentOnly, true),
                ms, "sheet.png", "image/png", ms.Length, tempRoot);
            Assert.True(upRes.Success);

            var student1Media = await media.GetStudentAuthorizedMediaAsync(student1.Id);
            Assert.Single(student1Media);

            var accessStudent1 = await media.AuthorizeFileAccessAsync(upRes.CreatedId!.Value, student1.Id, UserRole.Student, tempRoot);
            Assert.True(accessStudent1.Authorized);

            // Teacher2 cannot access Teacher1's media
            var accessTeacher2 = await media.AuthorizeFileAccessAsync(upRes.CreatedId.Value, teacher2.Id, UserRole.Teacher, tempRoot);
            Assert.False(accessTeacher2.Authorized);
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task WalletAndWithdrawals_ReservePendingFunds_AndSettleReferrerAndTeacher()
    {
        var (db, jalali, nav, _, scheduling, attendance, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, referrer, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        // Settle 1 Present session -> creates TeacherShare (300,000) & ReferrerShare (200,000)
        var session = new ClassSession
        {
            TeacherId = teacher1.Id, StudentId = student1.Id, EnrollmentId = enroll1.Id,
            RoomId = 1, InstrumentId = 2, SessionDate = jalali.TodayIran().AddDays(-1),
            StartTime = new TimeOnly(15, 0), EndTime = new TimeOnly(15, 45), DurationMinutes = 45,
            SessionType = SessionType.Regular, BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending, SessionFee = 500000m,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        var rec = await attendance.RecordOrUpdateAttendanceAsync(teacher1.Id, UserRole.Teacher,
            session.Id, AttendanceStatus.Present, null, null);
        Assert.True(rec.Success);

        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav);
        var wallet = new WalletService(db, jalali, management, nav);

        var teacherWallet = await wallet.GetWalletOverviewAsync(teacher1.Id, UserRole.Teacher);
        Assert.Equal(300000m, teacherWallet.AvailableBalance);

        // Request 200,000 -> reserves 200,000 -> only 100,000 available
        var wd1 = await wallet.SubmitWithdrawalRequestAsync(teacher1.Id, UserRole.Teacher,
            new SubmitWithdrawalRequestDto(200000m, "6037991111111111", null, "مهدی فرزانه", null));
        Assert.True(wd1.Success);

        // Trying to withdraw another 200,000 (exceeds remaining 100,000) fails!
        var wd2 = await wallet.SubmitWithdrawalRequestAsync(teacher1.Id, UserRole.Teacher,
            new SubmitWithdrawalRequestDto(200000m, "6037991111111111", null, "مهدی فرزانه", null));
        Assert.False(wd2.Success);

        // Referrer wallet checks & withdrawal payout
        var refWallet = await wallet.GetWalletOverviewAsync(referrer.Id, UserRole.Referrer);
        Assert.Equal(200000m, refWallet.AvailableBalance);

        var refWd = await wallet.SubmitWithdrawalRequestAsync(referrer.Id, UserRole.Referrer,
            new SubmitWithdrawalRequestDto(200000m, "6037992222222222", null, "معین معرف", null));
        Assert.True(refWd.Success);

        var payRef = await wallet.ProcessWithdrawalRequestAsync(admin.Id,
            new ProcessWithdrawalRequestDto(refWd.CreatedId!.Value, "pay", "TRK-9988"));
        Assert.True(payRef.Success);

        var refWalletAfter = await wallet.GetWalletOverviewAsync(referrer.Id, UserRole.Referrer);
        Assert.Equal(0m, refWalletAfter.AvailableBalance);
        Assert.Equal(200000m, refWalletAfter.TotalSettled);
    }

    [Fact]
    public async Task TeacherSms_EnforcesOwnStudentAuthorization()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var sms = new SmsService(db, jalali, nav,
            Options.Create(new SmsProviderOptions { ProviderName = "Development" }),
            Options.Create(new SmsSettings { Enabled = true }),
            isDevelopment: true);

        // Teacher2 cannot SMS student1
        var unauth = await sms.SendTeacherSmsAsync(teacher2.Id, new SendTeacherSmsRequestDto([student1.Id], "سلام"));
        Assert.False(unauth.Success);

        // Teacher1 can SMS student1
        var ok = await sms.SendTeacherSmsAsync(teacher1.Id, new SendTeacherSmsRequestDto([student1.Id], "سلام {StudentName}"));
        Assert.True(ok.Success);
        Assert.Equal(1, ok.SentCount);
    }

    [Fact]
    public async Task CourseCertificate_RequiresCompletion_GeneratesPdf_AndVerifies()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var certs = new CertificateService(db, jalali, nav);

        // Ineligible while RemainingSessions == 8
        var early = await certs.IssueCertificateAsync(student1.Id, UserRole.Student, enroll1.Id);
        Assert.False(early.Success);

        // Mark enrollment completed with 8 Present sessions
        var en = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.NotNull(en);
        en!.RemainingSessions = 0;
        for (var i = 0; i < 8; i++)
        {
            db.ClassSessions.Add(new ClassSession
            {
                TeacherId = teacher1.Id, StudentId = student1.Id, EnrollmentId = enroll1.Id,
                RoomId = 1, InstrumentId = 2, SessionDate = jalali.TodayIran().AddDays(-10 - i),
                StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(10, 45), DurationMinutes = 45,
                SessionType = SessionType.Regular, BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Present, SessionFee = 500000m,
                CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
            });
        }
        await db.SaveChangesAsync();

        var issued = await certs.IssueCertificateAsync(student1.Id, UserRole.Student, enroll1.Id);
        Assert.True(issued.Success);

        var pdf = await certs.GenerateCertificatePdfAsync(issued.CreatedId!.Value, student1.Id, UserRole.Student);
        Assert.True(pdf.Success);
        Assert.NotNull(pdf.PdfBytes);
        Assert.True(pdf.PdfBytes!.Length > 500);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf.PdfBytes, 0, 5));

        var list = await certs.GetStudentCertificatesAsync(student1.Id);
        Assert.Single(list);
        var verified = await certs.VerifyByCodeAsync(list[0].VerificationCode);
        Assert.True(verified.Found);
        Assert.True(verified.IsValid);
    }

    [Fact]
    public async Task PublicContent_And_ContactMessage_WorkEndToEnd()
    {
        var (db, _, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var content = new PublicContentService(db, nav);

        var itemRes = await content.SaveContentItemAsync(1, new SavePublicContentItemRequestDto(
            null, PublicContentSectionType.GalleryMedia, "اجرای جدید", null, "توضیح", null, "/uploads/test.jpg", null, null, null, "اجرا", 1, true));
        Assert.True(itemRes.Success);

        var gallery = await content.GetContentItemsAsync(PublicContentSectionType.GalleryMedia, onlyVisible: true);
        Assert.Contains(gallery, g => g.Title == "اجرای جدید");

        var msgRes = await content.SubmitContactMessageAsync("سارا", "09123456789", "سوال درباره کلاس پیانو");
        Assert.True(msgRes.Success);
        Assert.Single(await content.GetContactMessagesAsync());
    }

    [Fact]
    public async Task ReferrerOverview_TracksConversionFunnel_AndDeduplicatesLinkVisits()
    {
        var (db, jalali, nav, _, scheduling, attendance, requests) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, referrer, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var auth = new AuthService(
            db,
            new DevelopmentOtpSmsSender(Options.Create(new SmsProviderOptions()), true),
            Options.Create(new OtpOptions { HmacSecret = "test-secret-key-1234567890" }),
            Options.Create(new SmsSettings { Enabled = false }));

        // Record same visitor key twice -> counted once
        Assert.True(await auth.RecordReferralLinkVisitAsync(referrer.ReferralCode, "sess-abc", "127.0.0.1"));
        Assert.True(await auth.RecordReferralLinkVisitAsync(referrer.ReferralCode, "sess-abc", "127.0.0.1"));

        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav);
        var beforeSession = await management.GetReferrerOverviewAsync(referrer.Id);

        Assert.Equal(1, beforeSession.InvitedClicksCount);
        Assert.Equal(1, beforeSession.ReferredStudentsCount);
        Assert.Equal(1, beforeSession.EnrolledStudentsCount);
        Assert.Equal(0, beforeSession.RewardEligibleCount);
        Assert.Equal(1, beforeSession.RewardPendingCount);
        Assert.Equal(0m, beforeSession.TotalCommissionEarned);

        // Once student1 attends a Present session, reward accrues
        var session = new ClassSession
        {
            TeacherId = teacher1.Id, StudentId = student1.Id, EnrollmentId = enroll1.Id,
            RoomId = 1, InstrumentId = 2, SessionDate = jalali.TodayIran().AddDays(-1),
            StartTime = new TimeOnly(11, 0), EndTime = new TimeOnly(11, 45), DurationMinutes = 45,
            SessionType = SessionType.Regular, BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending, SessionFee = 500000m,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        var rec = await attendance.RecordOrUpdateAttendanceAsync(teacher1.Id, UserRole.Teacher,
            session.Id, AttendanceStatus.Present, null, null);
        Assert.True(rec.Success);

        var afterSession = await management.GetReferrerOverviewAsync(referrer.Id);
        Assert.Equal(1, afterSession.RewardEligibleCount);
        Assert.Equal(0, afterSession.RewardPendingCount);
        Assert.Equal(200000m, afterSession.TotalCommissionEarned);
    }
}
