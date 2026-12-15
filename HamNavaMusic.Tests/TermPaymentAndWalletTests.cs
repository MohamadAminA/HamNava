using System.Text;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HamNavaMusic.Tests;

public class TermPaymentAndWalletTests
{
    private sealed class FakeZarinpalGatewayClient(bool enabled, bool verifyOk = true) : IZarinpalGatewayClient
    {
        public bool IsEnabled => enabled;

        public Task<ZarinpalRequestResult> RequestPaymentAsync(
            decimal amountToman, string description, string callbackUrl, string? mobile, string? email, CancellationToken ct = default)
        {
            return Task.FromResult(enabled
                ? new ZarinpalRequestResult(true, "AUTH-TEST-123", "https://sandbox.zarinpal.com/pg/StartPay/AUTH-TEST-123")
                : new ZarinpalRequestResult(false, ErrorMessage: "Disabled"));
        }

        public Task<ZarinpalVerifyResult> VerifyPaymentAsync(
            decimal amountToman, string authority, CancellationToken ct = default)
        {
            return Task.FromResult(verifyOk
                ? new ZarinpalVerifyResult(true, "987654321", 100)
                : new ZarinpalVerifyResult(false, Code: -50, ErrorMessage: "Verification failed"));
        }
    }

    [Fact]
    public async Task EnrollContext_BuildsFourPlanCards_SelectsCurrentPlan_AndRequiresPriorSchedule()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, student2, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        // Set student1 enrollment plan to Plan 2 (40m) Upfront
        var e1 = await db.StudentEnrollments.FindAsync(enroll1.Id);
        e1!.EnrollmentPlanId = 2;
        e1.PaymentType = EnrollmentPaymentType.Upfront;
        e1.DurationMinutes = 40;
        await db.SaveChangesAsync();

        // Add weekly schedule for student1, none for student2
        var avail = new TeacherAvailability
        {
            TeacherId = teacher1.Id, DayOfWeek = DayOfWeek.Saturday,
            StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(18, 0),
            SessionDurationMinutes = 40, RoomId = 1, IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.TeacherAvailabilities.Add(avail);
        await db.SaveChangesAsync();

        db.StudentWeeklySchedules.Add(new StudentWeeklySchedule
        {
            StudentId = student1.Id, TeacherId = teacher1.Id, InstrumentId = 2,
            EnrollmentId = enroll1.Id, TeacherAvailabilityId = avail.Id,
            DayOfWeek = DayOfWeek.Saturday, StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(14, 40),
            DurationMinutes = 40, StartDate = jalali.TodayIran(), IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var pricing = new PricingService(db, jalali, nav);
        var discounts = new DiscountService(db, jalali, nav);
        var termSvc = new TermPaymentService(db, jalali, pricing, discounts, nav, new FakeZarinpalGatewayClient(false));

        // student2 has no weekly schedule -> HasPriorInfo == false
        var ctx2 = await termSvc.GetStudentEnrollContextAsync(student2.Id);
        Assert.False(ctx2.HasPriorInfo);

        // student1 has 4 plan cards (2 upfront 3-mo, 2 standard 1-mo) with 40-min Upfront selected
        var ctx1 = await termSvc.GetStudentEnrollContextAsync(student1.Id);
        Assert.True(ctx1.HasPriorInfo);
        Assert.Equal(4, ctx1.PlanCards.Count);
        Assert.Equal(2, ctx1.PlanCards.Count(c => c.PaymentType == EnrollmentPaymentType.Upfront));
        Assert.Equal(2, ctx1.PlanCards.Count(c => c.PaymentType == EnrollmentPaymentType.Standard));

        var selected = ctx1.PlanCards.Single(c => c.IsCurrentPlan);
        Assert.Equal(2, selected.PlanId);
        Assert.Equal(EnrollmentPaymentType.Upfront, selected.PaymentType);

        // 1-month term must always be 4 sessions, and 3-month term must always be 12 sessions (for 1 weekly class)
        var quote1Mo = await termSvc.CalculateStudentTermQuoteAsync(student1.Id, 1, EnrollmentPaymentType.Standard);
        Assert.True(quote1Mo.Success);
        Assert.Equal(4, quote1Mo.SessionCount);

        var quote3Mo = await termSvc.CalculateStudentTermQuoteAsync(student1.Id, 1, EnrollmentPaymentType.Upfront);
        Assert.True(quote3Mo.Success);
        Assert.Equal(12, quote3Mo.SessionCount);
    }

    [Fact]
    public async Task CardToCard_Upload_EditSessions_Approve_CarriesOverRemaining_AndBlocksUnauthorizedTeacher()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, teacher2, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        // Student1 has 1 remaining session left
        var e1 = await db.StudentEnrollments.FindAsync(enroll1.Id);
        e1!.RemainingSessions = 1;
        await db.SaveChangesAsync();

        var avail = new TeacherAvailability
        {
            TeacherId = teacher1.Id, DayOfWeek = DayOfWeek.Saturday,
            StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(18, 0),
            SessionDurationMinutes = 20, RoomId = 1, IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.TeacherAvailabilities.Add(avail);
        await db.SaveChangesAsync();

        db.StudentWeeklySchedules.Add(new StudentWeeklySchedule
        {
            StudentId = student1.Id, TeacherId = teacher1.Id, InstrumentId = 2,
            EnrollmentId = enroll1.Id, TeacherAvailabilityId = avail.Id,
            DayOfWeek = DayOfWeek.Saturday, StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(14, 20),
            DurationMinutes = 20, StartDate = jalali.TodayIran(), IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var pricing = new PricingService(db, jalali, nav);
        var discounts = new DiscountService(db, jalali, nav);
        var termSvc = new TermPaymentService(db, jalali, pricing, discounts, nav, new FakeZarinpalGatewayClient(false));

        var orderRes = await termSvc.CreateTermOrderAsync(student1.Id, new CreateTermOrderRequestDto(1, EnrollmentPaymentType.Upfront, null));
        Assert.True(orderRes.Success);
        var orderId = orderRes.CreatedId!.Value;

        // Current enrollment must STILL be active before payment/approval
        Assert.True((await db.StudentEnrollments.FindAsync(enroll1.Id))!.IsActive);

        var tempWebRoot = Path.Combine(Path.GetTempPath(), $"hn_receipt_test_{Guid.NewGuid():N}");
        try
        {
            await using var ms = new MemoryStream(Encoding.UTF8.GetBytes("fake-png-bytes"));
            var uploadRes = await termSvc.SubmitCardToCardReceiptAsync(
                orderId, student1.Id, false, ms, "receipt.png", ms.Length, tempWebRoot);
            Assert.True(uploadRes.Success);

            // Unauthorized teacher2 cannot review
            var unauthReview = await termSvc.ReviewCardReceiptAsync(teacher2.Id, UserRole.Teacher,
                new ReviewCardReceiptRequestDto(orderId, true, 15, null));
            Assert.False(unauthReview.Success);

            // Teacher1 approves and edits session count to 15
            var approveRes = await termSvc.ReviewCardReceiptAsync(teacher1.Id, UserRole.Teacher,
                new ReviewCardReceiptRequestDto(orderId, true, 15, "تأیید شد"));
            Assert.True(approveRes.Success);

            // Double approval by admin must be rejected
            var doubleApprove = await termSvc.ReviewCardReceiptAsync(admin.Id, UserRole.Admin,
                new ReviewCardReceiptRequestDto(orderId, true, 15, null));
            Assert.False(doubleApprove.Success);

            // Old enrollment deactivated; new enrollment active with 15 + 1 carried over = 16 sessions
            Assert.False((await db.StudentEnrollments.FindAsync(enroll1.Id))!.IsActive);
            var newEnroll = await db.StudentEnrollments.FindAsync(approveRes.CreatedId!.Value);
            Assert.NotNull(newEnroll);
            Assert.True(newEnroll!.IsActive);
            Assert.Equal(15, newEnroll.TotalSessions);
            Assert.Equal(16, newEnroll.RemainingSessions);
            Assert.Single(await db.EnrollmentPayments.Where(p => p.EnrollmentId == newEnroll.Id).ToListAsync());
        }
        finally
        {
            if (Directory.Exists(tempWebRoot))
                Directory.Delete(tempWebRoot, true);
        }
    }

    [Fact]
    public async Task WalletCredit_PartialZarinpalPayment_AndManualOperations_WorkWithRoleRestrictions()
    {
        var (db, jalali, nav, _, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, teacher2, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var avail = new TeacherAvailability
        {
            TeacherId = teacher1.Id, DayOfWeek = DayOfWeek.Saturday,
            StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(18, 0),
            SessionDurationMinutes = 20, RoomId = 1, IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        };
        db.TeacherAvailabilities.Add(avail);
        await db.SaveChangesAsync();

        db.StudentWeeklySchedules.Add(new StudentWeeklySchedule
        {
            StudentId = student1.Id, TeacherId = teacher1.Id, InstrumentId = 2,
            EnrollmentId = enroll1.Id, TeacherAvailabilityId = avail.Id,
            DayOfWeek = DayOfWeek.Saturday, StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(14, 20),
            DurationMinutes = 20, StartDate = jalali.TodayIran(), IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var pricing = new PricingService(db, jalali, nav);
        var discounts = new DiscountService(db, jalali, nav);
        var termSvc = new TermPaymentService(db, jalali, pricing, discounts, nav, new FakeZarinpalGatewayClient(enabled: true));

        // Teacher2 cannot credit student1 wallet or adjust sessions or add manual payment
        Assert.False((await termSvc.AddStudentWalletCreditAsync(teacher2.Id, UserRole.Teacher,
            new AddStudentWalletCreditRequestDto(student1.Id, 500000m, "test"))).Success);
        Assert.False((await termSvc.AdjustStudentSessionsAsync(teacher2.Id, UserRole.Teacher,
            new AdjustStudentSessionsRequestDto(student1.Id, enroll1.Id, 2, "test"))).Success);
        Assert.False((await termSvc.AddManualStudentPaymentAsync(teacher2.Id, UserRole.Teacher,
            new AddManualStudentPaymentRequestDto(student1.Id, enroll1.Id, 200000m, "نقدی", null, null))).Success);

        // Teacher1 adds 1,000,000 Toman to student1 wallet
        Assert.True((await termSvc.AddStudentWalletCreditAsync(teacher1.Id, UserRole.Teacher,
            new AddStudentWalletCreditRequestDto(student1.Id, 1000000m, "بستانکاری قبلی"))).Success);

        // Admin adds 2 sessions to student1
        Assert.True((await termSvc.AdjustStudentSessionsAsync(admin.Id, UserRole.Admin,
            new AdjustStudentSessionsRequestDto(student1.Id, enroll1.Id, 2, "هدیه"))).Success);
        Assert.Equal(10, (await db.StudentEnrollments.FindAsync(enroll1.Id))!.RemainingSessions);

        // Create 1-month order & pay using wallet + Zarinpal
        var orderRes = await termSvc.CreateTermOrderAsync(student1.Id, new CreateTermOrderRequestDto(1, EnrollmentPaymentType.Standard, null));
        Assert.True(orderRes.Success);
        var orderId = orderRes.CreatedId!.Value;

        var startRes = await termSvc.InitiateZarinpalPaymentAsync(orderId, student1.Id, useWallet: true, "https://localhost/cb");
        Assert.True(startRes.Success);
        Assert.Equal("AUTH-TEST-123", startRes.Authority);

        var verifyRes = await termSvc.VerifyZarinpalCallbackAsync(orderId, student1.Id, "AUTH-TEST-123", "OK");
        Assert.True(verifyRes.Success);

        // Wallet should now be 0, and new enrollment should carry over the 10 remaining sessions + new sessions!
        var updatedStudent = await db.Users.FindAsync(student1.Id);
        Assert.Equal(0m, updatedStudent!.WalletBalance);
        var newEnrollment = await db.StudentEnrollments.FindAsync(verifyRes.CreatedId!.Value);
        Assert.NotNull(newEnrollment);
        Assert.True(newEnrollment!.RemainingSessions > 10);

        // Admin adds manual payment even after term is settled
        var manualPay = await termSvc.AddManualStudentPaymentAsync(admin.Id, UserRole.Admin,
            new AddManualStudentPaymentRequestDto(student1.Id, newEnrollment.Id, 300000m, "کارت به کارت", "REF99", "واریزی متفرقه"));
        Assert.True(manualPay.Success);

        // Practice assignment visibility on overview
        var practiceSvc = new PracticeNotebookService(db, jalali, nav);
        await practiceSvc.SaveAssignmentByTeacherAsync(teacher1.Id, new SavePracticeAssignmentRequestDto(
            null, student1.Id, 2, null, "تمرین جلسه آینده", "گام‌ها", "۳ بار تکرار شود", null, null));

        var mgmt = new AcademyManagementService(db, jalali, scheduling, requests, nav, pricing, discounts);
        var overview = await mgmt.GetStudentOverviewAsync(student1.Id);
        Assert.NotNull(overview.UpcomingPracticeAssignments);
        Assert.Single(overview.UpcomingPracticeAssignments!);
        Assert.Contains(overview.PaymentHistory!, p => p.ReferenceCode == "REF99");
    }
}
