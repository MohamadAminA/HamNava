using HamNavaMusic.Infrastructure.Services;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Xunit;

namespace HamNavaMusic.Tests;

public class RequestsAndJalaliTests
{
    [Fact]
    public void JalaliDateService_ConvertsRoundTrip_AndComputesSaturdayWeekStart()
    {
        var jalali = new JalaliDateService();
        var gDate = new DateOnly(2026, 3, 21); // 1405/01/01 (Nowruz 1405, Saturday)
        var parts = jalali.ToJalali(gDate);

        Assert.Equal(1405, parts.Year);
        Assert.Equal(1, parts.Month);
        Assert.Equal(1, parts.Day);
        Assert.Equal("فروردین", parts.MonthName);

        Assert.True(jalali.TryParseJalali("۱۴۰۵/۰۱/۰۱", out var parsed));
        Assert.Equal(gDate, parsed);

        var wed = new DateOnly(2026, 3, 25);
        Assert.Equal(DayOfWeek.Saturday, jalali.GetStartOfPersianWeek(wed).DayOfWeek);
    }

    [Fact]
    public async Task StudentAbsenceAndRescheduleRequests_EnforceDeadlinesQuotasAndApproval()
    {
        var (db, jalali, _, availability, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var nearDate = jalali.TodayIran(); // Today: within 24h deadline
        var farDate1 = jalali.TodayIran().AddDays(4);
        var farDate2 = jalali.TodayIran().AddDays(6);

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, nearDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, farDate1.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, farDate2.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);

        var farBook = await scheduling.BookStudentSlotAsync(student1.Id, farDate1, new TimeOnly(14, 0));
        Assert.True(farBook.Success);

        // Reschedule request to farDate2 14:45
        var reschedReq = await requests.SubmitRescheduleRequestAsync(
            student1.Id, farBook.CreatedId!.Value, farDate2, new TimeOnly(14, 45), 1, "تداخل با امتحان دانشگاه");
        Assert.True(reschedReq.Success);

        // Unauthorized teacher2 cannot review Teacher1's request
        var unauthReview = await requests.ReviewRequestAsync(teacher2.Id, UserRole.Teacher, reschedReq.CreatedId!.Value, true, "ok");
        Assert.False(unauthReview.Success);

        // Teacher1 approves -> session moves to farDate2 14:45 & reschedule quota increments
        var okReview = await requests.ReviewRequestAsync(teacher1.Id, UserRole.Teacher, reschedReq.CreatedId!.Value, true, "موافقت شد");
        Assert.True(okReview.Success);

        var updatedSession = await db.ClassSessions.FindAsync(farBook.CreatedId!.Value);
        Assert.Equal(farDate2, updatedSession!.SessionDate);
        Assert.Equal(new TimeOnly(14, 45), updatedSession.StartTime);

        var enroll = await db.StudentEnrollments.FindAsync(updatedSession.EnrollmentId);
        Assert.Equal(1, enroll!.UsedReschedules);
    }

    [Fact]
    public async Task AuthorizedAbsence_EnforcesDeadlineAndQuota_AndExceptionsBlockSlots()
    {
        var (db, jalali, _, availability, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var today = jalali.TodayIran();
        var futureDay = today.AddDays(5);

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, today.DayOfWeek,
            new TimeOnly(18, 0), new TimeOnly(20, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, futureDay.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);

        // Exception: mark futureDay 14:00-15:00 unavailable -> 14:00-14:45 slot must NOT be generated
        var exRes = await availability.AddExceptionAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, futureDay,
            AvailabilityExceptionType.Unavailable, new TimeOnly(14, 0), new TimeOnly(15, 0), null, "مرخصی ساعتی");
        Assert.True(exRes.Success);

        var slotsOnFuture = await availability.GenerateBookableSlotsAsync(teacher1.Id, futureDay, 2);
        Assert.DoesNotContain(slotsOnFuture, s => s.StartTime == new TimeOnly(14, 0));
        Assert.Contains(slotsOnFuture, s => s.StartTime == new TimeOnly(15, 30));

        // Book a session far in future
        var booked = await scheduling.BookStudentSlotAsync(student1.Id, futureDay, new TimeOnly(15, 30));
        Assert.True(booked.Success);

        // Exhaust absence quota -> request must be rejected
        enroll1.UsedAuthorizedAbsences = enroll1.MaxAuthorizedAbsences;
        await db.SaveChangesAsync();

        var quotaRejected = await requests.SubmitAuthorizedAbsenceRequestAsync(student1.Id, booked.CreatedId!.Value, "بیماری");
        Assert.False(quotaRejected.Success);

        // Restore quota -> request succeeds
        enroll1.UsedAuthorizedAbsences = 0;
        await db.SaveChangesAsync();

        var absOk = await requests.SubmitAuthorizedAbsenceRequestAsync(student1.Id, booked.CreatedId!.Value, "سفر ضروری");
        Assert.True(absOk.Success);

        // RemoveStudentFromSession preserves student account and history
        var rem = await scheduling.RemoveStudentFromSessionAsync(teacher1.Id, UserRole.Teacher, booked.CreatedId!.Value, "آزادسازی تست");
        Assert.True(rem.Success);
        Assert.NotNull(await db.Users.FindAsync(student1.Id));
        var sessionAfterRem = await db.ClassSessions.FindAsync(booked.CreatedId!.Value);
        Assert.Null(sessionAfterRem!.StudentId);
        Assert.Equal(SessionBookingStatus.Open, sessionAfterRem.BookingStatus);
    }

    [Fact]
    public async Task MultiSessionOptionalReasonAbsence_And_CrossTeacher20MinReschedule_And_SupersedeWorkflow()
    {
        var (db, jalali, _, availability, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, teacher2, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        // Give teacher2 qualification for instrument 2 (Tar) as well
        db.TeacherInstruments.Add(new TeacherInstrument
        {
            TeacherId = teacher2.Id,
            InstrumentId = 2,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var day1 = jalali.TodayIran().AddDays(4);
        var day2 = jalali.TodayIran().AddDays(5);
        var day3 = jalali.TodayIran().AddDays(7);

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, day1.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(17, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, day2.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(17, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher2.Id, UserRole.Teacher, teacher2.Id, null, day3.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 1, true, null, null);

        var b1 = await scheduling.BookStudentSlotAsync(student1.Id, day1, new TimeOnly(14, 0));
        var b2 = await scheduling.BookStudentSlotAsync(student1.Id, day2, new TimeOnly(14, 0));
        Assert.True(b1.Success && b2.Success);

        // 1. Multi-session absence with empty (optional) reason
        var multiAbs = await requests.SubmitAuthorizedAbsenceRequestsAsync(student1.Id, [b1.CreatedId!.Value, b2.CreatedId!.Value], null);
        Assert.True(multiAbs.Success);

        // Sessions must still be Pending until approved
        var s1 = await db.ClassSessions.FindAsync(b1.CreatedId!.Value);
        Assert.Equal(AttendanceStatus.Pending, s1!.AttendanceStatus);

        // Duplicate active absence request must be prevented
        var dupAbs = await requests.SubmitAuthorizedAbsenceRequestsAsync(student1.Id, [b1.CreatedId!.Value], "تست تکراری");
        Assert.False(dupAbs.Success);

        // 2. Duration-matched reschedule slots for qualified teachers (45-min class -> 45-min intervals)
        var slotsDay3 = await requests.GetAvailableRescheduleSlotsAsync(student1.Id, b1.CreatedId!.Value, day3);
        Assert.Contains(slotsDay3, s => s.TeacherId == teacher2.Id && s.IntervalStart == new TimeOnly(14, 0) && s.ActualClassEnd == new TimeOnly(14, 45));
        Assert.Contains(slotsDay3, s => s.TeacherId == teacher2.Id && s.IntervalStart == new TimeOnly(14, 45) && s.ActualClassEnd == new TimeOnly(15, 30));
        // 15:30 + 45 = 16:15 > 16:00 -> must NOT be available
        Assert.DoesNotContain(slotsDay3, s => s.TeacherId == teacher2.Id && s.IntervalStart == new TimeOnly(15, 30));

        // 3. Submit first reschedule request, then submit second -> first becomes Superseded
        var firstResched = await requests.SubmitRescheduleRequestAsync(
            student1.Id, b1.CreatedId!.Value, teacher2.Id, day3, new TimeOnly(14, 0), 1, "درخواست اول");
        Assert.True(firstResched.Success);

        var secondResched = await requests.SubmitRescheduleRequestAsync(
            student1.Id, b1.CreatedId!.Value, teacher2.Id, day3, new TimeOnly(14, 45), 1, "درخواست دوم");
        Assert.True(secondResched.Success);

        var firstReqEntity = await db.StudentRequests.FindAsync(firstResched.CreatedId!.Value);
        Assert.Equal(StudentRequestStatus.Superseded, firstReqEntity!.Status);
        Assert.Equal(secondResched.CreatedId!.Value, firstReqEntity.SupersededByRequestId);

        // Superseded request cannot be approved
        var approveSuperseded = await requests.ReviewRequestAsync(admin.Id, UserRole.Admin, firstResched.CreatedId!.Value, true, null);
        Assert.False(approveSuperseded.Success);

        // 4. Approve second request (by destination teacher2) -> moves session date, time, AND teacherId; admin cannot re-approve
        var approveLatest = await requests.ReviewRequestAsync(teacher2.Id, UserRole.Teacher, secondResched.CreatedId!.Value, true, "تأیید استاد مقصد");
        Assert.True(approveLatest.Success);

        var movedSession = await db.ClassSessions.FindAsync(b1.CreatedId!.Value);
        Assert.Equal(teacher2.Id, movedSession!.TeacherId);
        Assert.Equal(day3, movedSession.SessionDate);
        Assert.Equal(new TimeOnly(14, 45), movedSession.StartTime);
        Assert.Equal(new TimeOnly(15, 30), movedSession.EndTime);

        var secondApproval = await requests.ReviewRequestAsync(admin.Id, UserRole.Admin, secondResched.CreatedId!.Value, true, "تأیید تکراری");
        Assert.False(secondApproval.Success);
    }
}
