using System.Security.Claims;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HamNavaMusic.Tests;

public class PricingAndEnrollmentTests
{
    [Fact]
    public async Task SeededPlans_MatchRequiredDefaults_AndAllowUnlimitedDynamicPlans()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (admin, _, _, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);

        var initialPlans = await pricing.GetAllPlansAsync();
        Assert.Equal(2, initialPlans.Count);

        var p20 = initialPlans.Single(p => p.DurationMinutes == 20);
        Assert.Equal(450000m, p20.StandardPricePerSession);
        Assert.Equal(400000m, p20.DiscountedPricePerSession);
        Assert.Equal(3, p20.UpfrontPaymentPeriodMonths);

        var p40 = initialPlans.Single(p => p.DurationMinutes == 40);
        Assert.Equal(675000m, p40.StandardPricePerSession);
        Assert.Equal(600000m, p40.DiscountedPricePerSession);
        Assert.Equal(3, p40.UpfrontPaymentPeriodMonths);

        // Admin creates a new 30-minute plan dynamically (no 2-plan limit)
        var createRes = await pricing.SavePlanAsync(admin.Id, new SaveEnrollmentPlanRequestDto(
            null, "جلسه ۳۰ دقیقه‌ای", 30, 550000m, 490000m, 4, 3, true));
        Assert.True(createRes.Success);

        var allAfterCreate = await pricing.GetAllPlansAsync();
        Assert.Equal(3, allAfterCreate.Count);
        var p30 = allAfterCreate.Single(p => p.DurationMinutes == 30);
        Assert.Equal(550000m, p30.StandardPricePerSession);
        Assert.Equal(490000m, p30.DiscountedPricePerSession);
        Assert.Equal(4, p30.UpfrontPaymentPeriodMonths);

        // Deactivate 30-min plan -> excluded from active plans
        Assert.True((await pricing.TogglePlanActiveAsync(admin.Id, p30.Id)).Success);
        var activeOnly = await pricing.GetActivePlansForTeacherAsync(null);
        Assert.Equal(2, activeOnly.Count);
        Assert.DoesNotContain(activeOnly, p => p.PlanId == p30.Id);

        // Unused plan can be hard deleted
        Assert.True((await pricing.DeletePlanAsync(admin.Id, p30.Id)).Success);
        Assert.Equal(2, (await pricing.GetAllPlansAsync()).Count);
    }

    [Fact]
    public async Task TeacherSpecificPricing_TakesPriorityOverSystemDefaults_AndFallsBackPerField()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, teacher2, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);

        // Override only StandardPricePerSession and DiscountedPricePerSession for teacher1 on 20-min plan
        var saveOv = await pricing.SaveTeacherPlanPricingAsync(admin.Id, new SaveTeacherPlanPricingRequestDto(
            teacher1.Id, 1, null, 500000m, 440000m, null, true));
        Assert.True(saveOv.Success);

        var t1Plans = await pricing.GetActivePlansForTeacherAsync(teacher1.Id);
        var t1Plan20 = t1Plans.Single(p => p.PlanId == 1);
        Assert.True(t1Plan20.HasTeacherOverride);
        Assert.Equal(500000m, t1Plan20.StandardPricePerSession);
        Assert.Equal(440000m, t1Plan20.DiscountedPricePerSession);
        // Non-overridden fields fall back to system default
        Assert.Equal(20, t1Plan20.DurationMinutes);
        Assert.Equal(3, t1Plan20.UpfrontPaymentPeriodMonths);

        // Teacher2 has no override -> uses system default
        var t2Plans = await pricing.GetActivePlansForTeacherAsync(teacher2.Id);
        var t2Plan20 = t2Plans.Single(p => p.PlanId == 1);
        Assert.False(t2Plan20.HasTeacherOverride);
        Assert.Equal(450000m, t2Plan20.StandardPricePerSession);
        Assert.Equal(400000m, t2Plan20.DiscountedPricePerSession);

        // Newly created plan also supports teacher-specific overrides immediately
        var p30Res = await pricing.SavePlanAsync(admin.Id, new SaveEnrollmentPlanRequestDto(
            null, "جلسه ۳۰ دقیقه‌ای", 30, 520000m, 470000m, 3, 3, true));
        Assert.True(p30Res.Success);

        Assert.True((await pricing.SaveTeacherPlanPricingAsync(admin.Id, new SaveTeacherPlanPricingRequestDto(
            teacher1.Id, p30Res.CreatedId!.Value, 35, 600000m, 540000m, 2, true))).Success);

        var t1Plan30 = (await pricing.GetActivePlansForTeacherAsync(teacher1.Id)).Single(p => p.PlanId == p30Res.CreatedId!.Value);
        Assert.Equal(35, t1Plan30.DurationMinutes);
        Assert.Equal(600000m, t1Plan30.StandardPricePerSession);
        Assert.Equal(540000m, t1Plan30.DiscountedPricePerSession);
        Assert.Equal(2, t1Plan30.UpfrontPaymentPeriodMonths);
    }

    [Fact]
    public async Task EnrollmentCalculation_UsesActualRecurringScheduleSessions_AndUpfrontPerSessionDiscount()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);

        // Start on 1405/09/01 (Azar 1, 1405 -> 3 months = Azar(30) + Dey(30) + Bahman(30) = 90 days)
        // Wait: 90 days = 12 weeks + 6 days. Let's pick a weekday that occurs 12 times vs 13 times!
        Assert.True(jalali.TryParseJalali("1405/09/01", out var start));
        // 1405/09/01 is Sunday (Nov 22, 2026). In 90 days (Sun..Fri extra 6 days), Saturday occurs 12 times!
        var quoteUpfront20 = await pricing.CalculateEnrollmentQuoteAsync(new EnrollmentQuoteRequestDto(
            1, null, EnrollmentPaymentType.Upfront, null, start, [DayOfWeek.Saturday]));

        Assert.True(quoteUpfront20.Success);
        Assert.Equal(3, quoteUpfront20.PeriodMonths);
        Assert.Equal(12, quoteUpfront20.SessionCount);
        Assert.Equal(400000m, quoteUpfront20.AppliedPricePerSession);
        Assert.Equal(4800000m, quoteUpfront20.FinalTotalAmount);
        Assert.Equal(600000m, quoteUpfront20.DiscountAmount); // 12 * (450k - 400k)

        // Same schedule on 40-minute plan upfront: 12 * 600,000 = 7,200,000 Toman
        var quoteUpfront40 = await pricing.CalculateEnrollmentQuoteAsync(new EnrollmentQuoteRequestDto(
            2, null, EnrollmentPaymentType.Upfront, null, start, [DayOfWeek.Saturday]));
        Assert.True(quoteUpfront40.Success);
        Assert.Equal(12, quoteUpfront40.SessionCount);
        Assert.Equal(600000m, quoteUpfront40.AppliedPricePerSession);
        Assert.Equal(7200000m, quoteUpfront40.FinalTotalAmount);

        // Sunday occurs 13 times in that same 90-day range -> 13 * 450,000 = 5,850,000 (standard 3 months? Standard defaults to 1 month!)
        var quoteStandard20 = await pricing.CalculateEnrollmentQuoteAsync(new EnrollmentQuoteRequestDto(
            1, null, EnrollmentPaymentType.Standard, 1, start, [DayOfWeek.Sunday]));
        Assert.True(quoteStandard20.Success);
        Assert.Equal(1, quoteStandard20.PeriodMonths);
        Assert.Equal(5, quoteStandard20.SessionCount); // 5 Sundays in Azar 1405 (days 1, 8, 15, 22, 29)
        Assert.Equal(450000m, quoteStandard20.AppliedPricePerSession);
        Assert.Equal(2250000m, quoteStandard20.FinalTotalAmount);
        Assert.Equal(0m, quoteStandard20.DiscountAmount);
    }

    [Fact]
    public async Task HistoricalRecords_AndFinancialSettlements_ArePreservedWhenPlansOrOverridesChange()
    {
        var (db, jalali, nav, availability, scheduling, attendance, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, referrer, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);
        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav, pricing);

        var today = jalali.TodayIran();
        var todayJalali = jalali.FormatJalaliDate(today, persianDigits: false);

        // Student enrolls in 20-min upfront plan (3 months, 400k/session) with full immediate payment
        var enrollRes = await management.StudentSelfEnrollAsync(student1.Id, new StudentSelfEnrollRequestDto(
            teacher1.Id, 2, 1, EnrollmentPaymentType.Upfront, null, todayJalali, [DayOfWeek.Saturday],
            RecordInitialPayment: true, PaymentMethod: "پرداخت آنلاین", ReferenceCode: "TRX-1001"));
        Assert.True(enrollRes.Success);

        var enrollment = await db.StudentEnrollments.FindAsync(enrollRes.CreatedId!.Value);
        Assert.NotNull(enrollment);
        var originalSessionFee = enrollment!.SessionFee;
        var originalTotalAmount = enrollment.TotalAmount;
        var originalSessions = enrollment.TotalSessions;
        Assert.Equal(400000m, originalSessionFee);
        Assert.Equal(originalTotalAmount, enrollment.PaidAmount);

        // Now admin changes Plan 1 prices to 550,000 / 500,000, adds teacher1 override of 700,000, and soft-deletes Plan 1
        Assert.True((await pricing.SavePlanAsync(admin.Id, new SaveEnrollmentPlanRequestDto(
            1, "پلن ۲۰ دقیقه جدید", 25, 550000m, 500000m, 4, 1, true))).Success);
        Assert.True((await pricing.SaveTeacherPlanPricingAsync(admin.Id, new SaveTeacherPlanPricingRequestDto(
            teacher1.Id, 1, 25, 700000m, 650000m, 4, true))).Success);
        Assert.True((await pricing.DeletePlanAsync(admin.Id, 1)).Success); // soft-deletes because of usage

        // Previously registered enrollment & payment snapshot MUST remain completely unchanged!
        var reloadedEnrollment = await db.StudentEnrollments.FindAsync(enrollment.Id);
        Assert.Equal(400000m, reloadedEnrollment!.SessionFee);
        Assert.Equal(20, reloadedEnrollment.DurationMinutes);
        Assert.Equal("جلسه ۲۰ دقیقه‌ای", reloadedEnrollment.PlanNameSnapshot);
        Assert.Equal(originalTotalAmount, reloadedEnrollment.TotalAmount);
        Assert.Equal(originalSessions, reloadedEnrollment.TotalSessions);

        var payment = await db.EnrollmentPayments.SingleAsync(p => p.EnrollmentId == enrollment.Id);
        Assert.Equal(400000m, payment.PricePerSessionSnapshot);
        Assert.Equal(originalTotalAmount, payment.TotalEnrollmentAmountSnapshot);

        // Settling a session on this enrollment uses the snapshotted 400,000 Toman fee, NOT the newly modified 700,000!
        var session = new ClassSession
        {
            TeacherId = teacher1.Id,
            StudentId = student1.Id,
            EnrollmentId = enrollment.Id,
            RoomId = 1,
            InstrumentId = 2,
            SessionDate = today.AddDays(-1),
            StartTime = new TimeOnly(14, 0),
            EndTime = new TimeOnly(14, 20),
            DurationMinutes = 20,
            BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending,
            SessionFee = reloadedEnrollment.SessionFee,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.ClassSessions.Add(session);
        await db.SaveChangesAsync();

        var attRes = await attendance.RecordOrUpdateAttendanceAsync(teacher1.Id, UserRole.Teacher, session.Id, AttendanceStatus.Present, null, null);
        Assert.True(attRes.Success);

        var txs = await db.FinancialTransactions.Where(f => f.ClassSessionId == session.Id).ToListAsync();
        // 60% of 400,000 = 240,000 TeacherShare; Referrer Fixed = 200,000 -> total 440? Wait: 400k - 240k - 200k => academyShare = max(0, ...) = 0
        Assert.Equal(240000m, txs.Single(t => t.TransactionType == FinancialTransactionType.TeacherShare).Amount);
        Assert.Equal(200000m, txs.Single(t => t.TransactionType == FinancialTransactionType.ReferrerShare).Amount);
    }

    [Fact]
    public async Task PartialAndSubsequentPayments_UpdateStudentBalance_AndWeeklySelectTimeUsesPlanDuration()
    {
        var (db, jalali, nav, availability, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);
        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav, pricing);

        var today = jalali.TodayIran();
        var todayJalali = jalali.FormatJalaliDate(today, persianDigits: false);

        var student3Res = await management.CreateUserAsync(admin.Id, "09129998877", "نیما", "حسینی", UserRole.Student, null, Gender.Male);
        Assert.True(student3Res.Success);
        var targetStudentId = student3Res.CreatedId!.Value;

        // Teacher1 available Saturday 14:00 - 16:00
        Assert.True((await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, null, DayOfWeek.Saturday,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 1, true, null, null)).Success);

        // Enroll targetStudent in 40-minute plan (Plan 2) via Admin with partial initial payment
        var adminEnrollRes = await management.CreateOrUpdateEnrollmentAsync(admin.Id, new SaveStudentEnrollmentRequestDto(
            null, targetStudentId, teacher1.Id, 2, 2, EnrollmentPaymentType.Upfront, null, todayJalali,
            [DayOfWeek.Saturday], null, 2, 2, true, 1000000m, "کارت به کارت", "REF-55", null));
        Assert.True(adminEnrollRes.Success);

        var enrollment = await db.StudentEnrollments.FindAsync(adminEnrollRes.CreatedId!.Value);
        Assert.NotNull(enrollment);
        Assert.Equal(40, enrollment!.DurationMinutes);
        Assert.Equal(600000m, enrollment.SessionFee);
        Assert.Equal(enrollment.TotalSessions * 600000m, enrollment.TotalAmount);
        Assert.Equal(1000000m, enrollment.PaidAmount);

        // Overpayment must be rejected
        var overpay = await management.RecordEnrollmentPaymentAsync(targetStudentId, UserRole.Student, new RecordEnrollmentPaymentRequestDto(
            enrollment.Id, enrollment.TotalAmount, "پرداخت آنلاین", null, null));
        Assert.False(overpay.Success);

        // Valid remaining payment clears balance
        var remaining = enrollment.TotalAmount - enrollment.PaidAmount;
        var clearPay = await management.RecordEnrollmentPaymentAsync(targetStudentId, UserRole.Student, new RecordEnrollmentPaymentRequestDto(
            enrollment.Id, remaining, "پرداخت آنلاین", "TRX-2", null));
        Assert.True(clearPay.Success);

        var balances = await management.GetStudentBalanceSummariesAsync();
        var sBalance = balances.Single(b => b.StudentId == targetStudentId);
        Assert.Equal(0m, sBalance.RemainingBalance);
        Assert.Equal(enrollment.TotalAmount, sBalance.TotalPaidAmount);

        // Weekly SelectTime must slice Teacher1's 14:00-16:00 window into 40-minute slots (14:00-14:40, 14:40-15:20, 15:20-16:00)
        var week = await scheduling.GetStudentWeeklySelectTimeAsync(targetStudentId, todayJalali);
        Assert.True(week.HasActiveEnrollment);
        Assert.Equal(40, week.DurationMinutes);
        var satDay = week.Days.FirstOrDefault(d => d.Date.DayOfWeek == DayOfWeek.Saturday && d.IsSelectable);
        if (satDay is not null)
        {
            Assert.Equal(3, satDay.Slots.Count);
            Assert.All(satDay.Slots, s => Assert.Equal(40, s.DurationMinutes));
        }
    }

    [Fact]
    public async Task PlanPresentationDetails_AndUpperDiscountRounding_AreDrivenFromBackend()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (admin, _, _, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);

        var plans = await pricing.GetActivePlansForTeacherAsync(null);
        Assert.Equal(2, plans.Count);

        var p20 = plans.Single(p => p.PlanId == 1);
        Assert.True(p20.IsPopular);
        Assert.Equal("محبوب‌ترین انتخاب", p20.PopularBadgeText);
        Assert.False(string.IsNullOrWhiteSpace(p20.Description));
        Assert.NotNull(p20.Features);
        Assert.Equal(3, p20.Features!.Count);
        // (450,000 - 400,000) / 450,000 * 100 = 11.111... -> Math.Ceiling = 12
        Assert.Equal(12, p20.DiscountPercentage);

        var p40 = plans.Single(p => p.PlanId == 2);
        Assert.False(p40.IsPopular);
        Assert.False(string.IsNullOrWhiteSpace(p40.Description));
        Assert.NotNull(p40.Features);
        Assert.Equal(3, p40.Features!.Count);
        // (675,000 - 600,000) / 675,000 * 100 = 11.111... -> Math.Ceiling = 12
        Assert.Equal(12, p40.DiscountPercentage);

        // Exact integer percentage (10%) must remain 10, not round to 11
        Assert.Equal(10, PricingService.CalculateUpperDiscountPercent(500000m, 450000m));
        Assert.Equal(0, PricingService.CalculateUpperDiscountPercent(500000m, 500000m));

        // Admin creates a third dynamic plan with custom features, description, and popular badge
        var saveRes = await pricing.SavePlanAsync(admin.Id, new SaveEnrollmentPlanRequestDto(
            null,
            "جلسه ۶۰ دقیقه‌ای پیشرفته",
            60,
            900000m,
            780000m,
            6,
            3,
            true,
            "مناسب هنرجویان پیشرفته و آماده‌سازی کنسرت",
            "مدت زمان هر جلسه: ۶۰ دقیقه\nتمرکز بر رپرتوار تخصصی\nپشتیبانی تمرینی هفتگی",
            true,
            "پیشنهاد ویژه اساتید"));
        Assert.True(saveRes.Success);

        var updatedPlans = await pricing.GetActivePlansForTeacherAsync(null);
        Assert.Equal(3, updatedPlans.Count);
        var p60 = updatedPlans.Single(p => p.PlanId == saveRes.CreatedId!.Value);
        Assert.True(p60.IsPopular);
        Assert.Equal("پیشنهاد ویژه اساتید", p60.PopularBadgeText);
        Assert.Equal("مناسب هنرجویان پیشرفته و آماده‌سازی کنسرت", p60.Description);
        Assert.Equal(["مدت زمان هر جلسه: ۶۰ دقیقه", "تمرکز بر رپرتوار تخصصی", "پشتیبانی تمرینی هفتگی"], p60.Features);
        // (900,000 - 780,000) / 900,000 * 100 = 13.333... -> 14
        Assert.Equal(14, p60.DiscountPercentage);
    }

    [Fact]
    public async Task HomeController_BuildsDynamicPricingViewModel_WithSystemDefaultsAndTeacherOverrides()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);
        var controller = new HomeController(pricing);

        // Default homepage view (no teacher selected) -> system default prices and dynamic 3-month tab label
        var defaultResult = Assert.IsType<ViewResult>(await controller.Index(null));
        var defaultVm = Assert.IsType<HomePageViewModel>(defaultResult.Model);
        Assert.Equal("پرداخت سه‌ماهه", defaultVm.UpfrontTabLabel);
        Assert.Equal("پرداخت ماهانه", defaultVm.MonthlyTabLabel);
        Assert.Equal(2, defaultVm.Plans.Count);
        Assert.False(defaultVm.HasTeacherSpecificPricing);
        Assert.Equal(450000m, defaultVm.Plans.Single(p => p.PlanId == 1).StandardPricePerSession);
        Assert.Equal(400000m, defaultVm.Plans.Single(p => p.PlanId == 1).DiscountedPricePerSession);

        // Configure a teacher-specific pricing override for teacher1
        Assert.True((await pricing.SaveTeacherPlanPricingAsync(admin.Id, new SaveTeacherPlanPricingRequestDto(
            teacher1.Id, 1, null, 550000m, 470000m, 4, true))).Success);

        var teacherResult = Assert.IsType<ViewResult>(await controller.Index(teacher1.Id));
        var teacherVm = Assert.IsType<HomePageViewModel>(teacherResult.Model);
        Assert.True(teacherVm.HasTeacherSpecificPricing);
        Assert.Equal(teacher1.Id, teacherVm.SelectedTeacherId);
        Assert.Equal("پرداخت سه‌ماهه و چهارماهه", teacherVm.UpfrontTabLabel);

        var resolvedPlan1 = teacherVm.Plans.Single(p => p.PlanId == 1);
        Assert.True(resolvedPlan1.HasTeacherOverride);
        Assert.Equal(550000m, resolvedPlan1.StandardPricePerSession);
        Assert.Equal(470000m, resolvedPlan1.DiscountedPricePerSession);
        // (550,000 - 470,000) / 550,000 * 100 = 14.545... -> 15
        Assert.Equal(15, resolvedPlan1.DiscountPercentage);
    }

    [Fact]
    public async Task SavePlan_UpdatesExistingPlanFields_IncludingDescriptionFeaturesAndPopularFlag()
    {
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (admin, _, _, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);

        var updateRes = await pricing.SavePlanAsync(admin.Id, new SaveEnrollmentPlanRequestDto(
            2,
            "جلسه ۴۰ دقیقه‌ای ویرایش‌شده",
            45,
            700000m,
            610000m,
            4,
            2,
            true,
            "توضیح جدید پلن ۴۰ دقیقه‌ای",
            "ویژگی اول\nویژگی دوم",
            true,
            "انتخاب حرفه‌ای"));
        Assert.True(updateRes.Success);

        var plans = await pricing.GetAllPlansAsync(includeInactive: true);
        var edited = plans.Single(p => p.Id == 2);
        Assert.Equal("جلسه ۴۰ دقیقه‌ای ویرایش‌شده", edited.Name);
        Assert.Equal(45, edited.DurationMinutes);
        Assert.Equal(700000m, edited.StandardPricePerSession);
        Assert.Equal(610000m, edited.DiscountedPricePerSession);
        Assert.Equal(4, edited.UpfrontPaymentPeriodMonths);
        Assert.Equal("توضیح جدید پلن ۴۰ دقیقه‌ای", edited.Description);
        Assert.Equal("ویژگی اول\nویژگی دوم", edited.FeaturesText);
        Assert.True(edited.IsPopular);
        Assert.Equal("انتخاب حرفه‌ای", edited.PopularBadgeText);
        Assert.Equal(13, edited.DiscountPercentage); // (90,000 / 700,000) * 100 = 12.857... -> 13
    }

    [Fact]
    public async Task TeacherStudentsController_CreatesStudentAndEnrollsWithDefaults_WithoutPaymentType()
    {
        var (db, jalali, nav, availability, scheduling, attendance, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, _, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var pricing = new PricingService(db, jalali, nav);
        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav, pricing);

        await management.SaveTeacherInstrumentsAsync(admin.Id, teacher1.Id, [2]);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, teacher1.Id.ToString()),
                new Claim(ClaimTypes.Role, nameof(UserRole.Teacher))
            ], "Test"))
        };

        var controller = new HamNavaMusic.Areas.Teacher.Controllers.DashboardController(
            management,
            attendance,
            null!,
            null!,
            null!,
            null!,
            null!,
            jalali,
            requests,
            null!,
            scheduling,
            pricing,
            availability)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new TestTempDataProvider())
        };

        var createResult = Assert.IsType<RedirectToActionResult>(
            await controller.CreateStudent("09127776655", "باران", "کریمی"));
        Assert.Equal("Students", createResult.ActionName);

        var createdStudent = await db.Users.SingleAsync(u => u.PhoneNumber == "09127776655");
        Assert.Equal(UserRole.Student, createdStudent.Role);
        Assert.Equal(Gender.Unspecified, createdStudent.Gender);
        Assert.Equal(createdStudent.Id, controller.TempData["CreatedStudentId"]);

        var enrollResult = Assert.IsType<RedirectToActionResult>(
            await controller.SaveEnrollment(createdStudent.Id));
        Assert.Equal("Students", enrollResult.ActionName);

        var enrollment = await db.StudentEnrollments.SingleAsync(e => e.StudentId == createdStudent.Id);
        var settings = await management.GetSettingsAsync();
        Assert.Equal(teacher1.Id, enrollment.TeacherId);
        Assert.Equal(2, enrollment.InstrumentId);
        Assert.Equal(1, enrollment.EnrollmentPlanId);
        Assert.Equal(EnrollmentPaymentType.Standard, enrollment.PaymentType);
        Assert.Equal(1, enrollment.PeriodMonths);
        Assert.Equal(4, enrollment.TotalSessions);
        Assert.Equal(settings.DefaultAuthorizedAbsenceQuota, enrollment.MaxAuthorizedAbsences);
        Assert.Equal(settings.DefaultRescheduleQuota, enrollment.MaxReschedules);
        Assert.Equal(0m, enrollment.PaidAmount);
        Assert.True(enrollment.IsActive);

        // Verify Admin CalculateQuote also defaults to Standard when payment type is omitted
        var adminController = new HamNavaMusic.Areas.Admin.Controllers.StudentsController(
            management,
            pricing,
            availability,
            jalali,
            null!,
            null!);
        var quoteResult = Assert.IsType<OkObjectResult>(await adminController.CalculateQuote(
            new HamNavaMusic.Areas.Admin.Controllers.StudentsController.AdminQuotePreviewRequestDto(
                1, teacher1.Id, 1, null, null, 4), CancellationToken.None));
        var quote = Assert.IsType<EnrollmentQuoteDto>(quoteResult.Value);
        Assert.Equal(EnrollmentPaymentType.Standard, quote.PaymentType);
    }

    private sealed class TestTempDataProvider : ITempDataProvider
    {
        private readonly Dictionary<string, object?> _data = [];
        public IDictionary<string, object?> LoadTempData(HttpContext context) => _data;
        public void SaveTempData(HttpContext context, IDictionary<string, object?> values)
        {
            _data.Clear();
            foreach (var kv in values)
                _data[kv.Key] = kv.Value;
        }
    }
}
