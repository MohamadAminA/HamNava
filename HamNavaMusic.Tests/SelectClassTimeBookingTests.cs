using HamNavaMusic.Infrastructure.Services;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HamNavaMusic.Tests;

public class SelectClassTimeBookingTests
{
    private static DateOnly NextWeekdayAfterToday(IJalaliDateService jalali, DayOfWeek targetDay, int minDaysAhead = 2)
    {
        var d = jalali.TodayIran().AddDays(minDaysAhead);
        while (d.DayOfWeek != targetDay)
            d = d.AddDays(1);
        return d;
    }

    [Fact]
    public async Task TwentyMinuteSlots_DivideExactly_AndExcludeIncompleteTrailingMinutes()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var targetSaturday = NextWeekdayAfterToday(jalali, DayOfWeek.Saturday);
        var targetSunday = targetSaturday.AddDays(1);

        // Saturday: 14:00 - 16:00 -> exact 6 slots of 20 minutes
        Assert.True((await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, null, DayOfWeek.Saturday,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 1, true, null, null)).Success);

        // Sunday: 14:00 - 15:50 (110 min) -> exact 5 slots (14:00..15:40); trailing 15:40-15:50 MUST NOT appear
        Assert.True((await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, null, DayOfWeek.Sunday,
            new TimeOnly(14, 0), new TimeOnly(15, 50), 45, 1, true, null, null)).Success);

        var satResponse = await scheduling.GetStudentDayTwentyMinuteSlotsAsync(student1.Id, targetSaturday, enroll1.Id);
        Assert.True(satResponse.Success);
        Assert.Equal(6, satResponse.Slots.Count);
        Assert.Equal("14:00", satResponse.Slots[0].StartTime);
        Assert.Equal("14:20", satResponse.Slots[0].EndTime);
        Assert.Equal("15:40", satResponse.Slots[5].StartTime);
        Assert.Equal("16:00", satResponse.Slots[5].EndTime);
        Assert.All(satResponse.Slots, s => Assert.Equal(SlotSelectionStatus.Available, s.Status));

        var sunResponse = await scheduling.GetStudentDayTwentyMinuteSlotsAsync(student1.Id, targetSunday, enroll1.Id);
        Assert.Equal(5, sunResponse.Slots.Count);
        Assert.Equal("15:20", sunResponse.Slots[^1].StartTime);
        Assert.Equal("15:40", sunResponse.Slots[^1].EndTime);

        // Reject out-of-range or unaligned booking attempts on backend
        var outOfRange = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetSaturday, new TimeOnly(16, 0), enroll1.Id, skip: false);
        Assert.False(outOfRange.Success);

        var unaligned = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetSaturday, new TimeOnly(14, 5), enroll1.Id, skip: false);
        Assert.False(unaligned.Success);

        var partialRemainder = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetSunday, new TimeOnly(15, 40), enroll1.Id, skip: false);
        Assert.False(partialRemainder.Success);
    }

    [Fact]
    public async Task JalaliCalendar_ShowsOnlyTeacherAvailableDays_AndMarksFullCapacityDaysUnselectable()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, student2, enroll1, enroll2) = await TestFixtureFactory.SeedActorsAsync(db);

        // Find a future day that falls inside the current or next Jalali month (say 4 days ahead)
        var targetDate = jalali.TodayIran().AddDays(4);
        var targetJalali = jalali.ToJalali(targetDate);

        // Teacher only available on targetDate's weekday for 40 minutes (2 slots: 14:00-14:20, 14:20-14:40)
        Assert.True((await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, null, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(14, 40), 20, 1, true, null, null)).Success);

        // Month calendar before booking: targetDate must be Available with 2 slots; another weekday must be NoAvailability
        var calBefore = await scheduling.GetStudentCalendarMonthAsync(student1.Id, targetJalali.Year, targetJalali.Month, enroll1.Id);
        var targetIso = targetDate.ToString("yyyy-MM-dd");
        var targetDayCell = calBefore.Days.Single(d => d.IsCurrentMonth && d.GregorianDateIso == targetIso);
        Assert.Equal(CalendarDayStatus.Available, targetDayCell.Status);
        Assert.True(targetDayCell.IsSelectable);
        Assert.Equal(2, targetDayCell.AvailableSlotsCount);

        var futureOtherWeekday = calBefore.Days.First(d =>
            d.IsCurrentMonth
            && d.Status != CalendarDayStatus.Past
            && d.DayOfWeekName != targetJalali.DayOfWeekName);
        Assert.Equal(CalendarDayStatus.NoAvailability, futureOtherWeekday.Status);
        Assert.False(futureOtherWeekday.IsSelectable);

        // First cell in grid must always be Saturday (شنبه), last column Friday (جمعه)
        Assert.Equal("شنبه", calBefore.Days[0].DayOfWeekName);
        Assert.Equal("جمعه", calBefore.Days[6].DayOfWeekName);

        // Book both slots on targetDate
        Assert.True((await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetDate, new TimeOnly(14, 0), enroll1.Id, false)).Success);
        Assert.True((await scheduling.BookStudentTwentyMinuteClassTimeAsync(student2.Id, targetDate, new TimeOnly(14, 20), enroll2.Id, false)).Success);

        // Now targetDate must appear as FullCapacity and NOT selectable
        var calAfter = await scheduling.GetStudentCalendarMonthAsync(student1.Id, targetJalali.Year, targetJalali.Month, enroll1.Id);
        var fullDayCell = calAfter.Days.Single(d => d.IsCurrentMonth && d.GregorianDateIso == targetIso);
        Assert.Equal(CalendarDayStatus.FullCapacity, fullDayCell.Status);
        Assert.False(fullDayCell.IsSelectable);
        Assert.Equal(0, fullDayCell.AvailableSlotsCount);
    }

    [Fact]
    public async Task DuplicateAndOverlappingBookings_AreRejectedWithRequiredPersianMessage()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, student2, enroll1, enroll2) = await TestFixtureFactory.SeedActorsAsync(db);

        var targetDate = jalali.TodayIran().AddDays(3);

        // Teacher1: 14:00 - 16:00
        Assert.True((await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, null, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 1, true, null, null)).Success);

        // Teacher2: 14:00 - 16:00 (with Violin in Room 2)
        Assert.True((await availability.SaveRuleAsync(
            teacher2.Id, UserRole.Teacher, teacher2.Id, null, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 2, true, null, null)).Success);

        // Student1 books Teacher1 at 14:00-14:20
        var first = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetDate, new TimeOnly(14, 0), enroll1.Id, false);
        Assert.True(first.Success);
        Assert.NotNull(first.SessionId);

        var savedSession = await db.ClassSessions.FindAsync(first.SessionId!.Value);
        Assert.NotNull(savedSession);
        Assert.Equal(20, savedSession!.DurationMinutes);
        Assert.Equal(SessionBookingStatus.Booked, savedSession.BookingStatus);
        Assert.Contains(await db.SchedulingHistories.ToListAsync(), h => h.ClassSessionId == savedSession.Id && h.ActionType == "StudentSelfBook");
        Assert.Contains(await db.AuditLogs.ToListAsync(), a => a.Action == "SelectClassTimeBook" && a.UserId == student1.Id);

        // Student2 attempts to book same 14:00-14:20 -> MUST fail with exact Persian message
        var second = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student2.Id, targetDate, new TimeOnly(14, 0), enroll2.Id, false);
        Assert.False(second.Success);
        Assert.True(second.IsConflict);
        Assert.Equal("متأسفانه این زمان توسط هنرجوی دیگری انتخاب شده است. لطفاً زمان دیگری را انتخاب کنید.", second.Message);

        // Student2's view of day slots must mark 14:00-14:20 as BookedByOther & disabled
        var s2Slots = await scheduling.GetStudentDayTwentyMinuteSlotsAsync(student2.Id, targetDate, enroll2.Id);
        var slot1400 = s2Slots.Slots.Single(s => s.StartTime == "14:00");
        Assert.Equal(SlotSelectionStatus.BookedByOther, slot1400.Status);
        Assert.Equal("رزرو شده", slot1400.StatusLabel);
        Assert.False(slot1400.IsSelectable);

        // Teacher1 also has an existing 45-min class at 15:30-16:15 -> overlapping 20-min slots (15:20, 15:40) must be disabled
        db.ClassSessions.Add(new ClassSession
        {
            TeacherId = teacher1.Id,
            StudentId = student2.Id,
            EnrollmentId = enroll2.Id,
            RoomId = 1,
            InstrumentId = 2,
            SessionDate = targetDate,
            StartTime = new TimeOnly(15, 30),
            EndTime = new TimeOnly(16, 15),
            DurationMinutes = 45,
            BookingStatus = SessionBookingStatus.Booked,
            AttendanceStatus = AttendanceStatus.Pending,
            SessionFee = 500000m,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var overlapAttempt = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetDate, new TimeOnly(15, 20), enroll1.Id, false);
        Assert.False(overlapAttempt.Success);
        Assert.True(overlapAttempt.IsConflict);

        // Student conflict: give Student1 a second active enrollment with Teacher2, verify Student1 cannot book 14:00 with Teacher2 too
        var secondEnroll = new StudentEnrollment
        {
            StudentId = student1.Id,
            TeacherId = teacher2.Id,
            InstrumentId = 1, // Violin
            TotalSessions = 8,
            RemainingSessions = 8,
            SessionFee = 500000m,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.StudentEnrollments.Add(secondEnroll);
        await db.SaveChangesAsync();

        var studentConflictAttempt = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetDate, new TimeOnly(14, 0), secondEnroll.Id, false);
        Assert.False(studentConflictAttempt.Success);
        Assert.True(studentConflictAttempt.IsConflict);
    }

    [Fact]
    public async Task TeacherCannotDeleteOrShrinkAvailabilityContainingBookedTwentyMinuteSlot_AndSkipPreservesOnboarding()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var targetDate = jalali.TodayIran().AddDays(5);
        var rule = await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, null, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);
        Assert.True(rule.Success);

        var booked = await scheduling.BookStudentTwentyMinuteClassTimeAsync(student1.Id, targetDate, new TimeOnly(15, 0), enroll1.Id, false);
        Assert.True(booked.Success);

        // Deleting rule with booked 20-min slot must fail
        var del = await availability.DeleteRuleAsync(teacher1.Id, UserRole.Teacher, rule.CreatedId!.Value);
        Assert.False(del.Success);

        // Narrowing EffectiveEndDate to before booked date must fail
        var narrowDate = await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, rule.CreatedId!.Value, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, targetDate.AddDays(-1));
        Assert.False(narrowDate.Success);

        // Adding Unavailable exception overlapping 15:00-15:20 must fail
        var exFail = await availability.AddExceptionAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, targetDate,
            AvailabilityExceptionType.Unavailable, new TimeOnly(14, 40), new TimeOnly(15, 30), null, "مرخصی");
        Assert.False(exFail.Success);

        // Student without enrollment sees HasAssignedTeacher == false, and Skip still succeeds
        var unEnrolled = new User
        {
            PhoneNumber = "09120000099",
            FirstName = "نوید",
            LastName = "تازه",
            Role = UserRole.Student,
            ReferralCode = "NEW1",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.Users.Add(unEnrolled);
        await db.SaveChangesAsync();

        var pageVm = await scheduling.BuildSelectClassTimePageAsync(unEnrolled.Id);
        Assert.False(pageVm.HasAssignedTeacher);

        var skipRes = await scheduling.BookStudentTwentyMinuteClassTimeAsync(unEnrolled.Id, null, null, null, skip: true);
        Assert.True(skipRes.Success);
        Assert.Contains(await db.StudentClassTimeSelections.ToListAsync(), s => s.StudentId == unEnrolled.Id && s.Status == ClassTimeSelectionStatus.Skipped);
    }

    [Fact]
    public void JalaliDateService_AddPersianMonths_HandlesYearBoundary()
    {
        var jalali = new JalaliDateService();
        Assert.Equal((1406, 1), jalali.AddPersianMonths(1405, 12, 1));
        Assert.Equal((1404, 12), jalali.AddPersianMonths(1405, 1, -1));
    }

    [Fact]
    public async Task TeacherAvailabilityExceptions_CustomHoursAndPartialUnavailable_UpdateTwentyMinuteSlots()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var targetDate = jalali.TodayIran().AddDays(6);

        // Regular schedule: 14:00 - 16:00
        Assert.True((await availability.SaveRuleAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, null, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 1, true, null, null)).Success);

        // Partial unavailable 14:20 - 15:00 -> removes 14:20 and 14:40 slots
        Assert.True((await availability.AddExceptionAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, targetDate,
            AvailabilityExceptionType.Unavailable, new TimeOnly(14, 20), new TimeOnly(15, 0), null, "جلسه شخصی")).Success);

        var slotsAfterPartial = await scheduling.GetStudentDayTwentyMinuteSlotsAsync(student1.Id, targetDate, enroll1.Id);
        Assert.Equal(4, slotsAfterPartial.Slots.Count); // 14:00, 15:00, 15:20, 15:40
        Assert.DoesNotContain(slotsAfterPartial.Slots, s => s.StartTime is "14:20" or "14:40");

        // Another date with NO regular rule gets CustomHours 10:00 - 11:00 -> 3 slots (10:00, 10:20, 10:40)
        var customDate = targetDate.AddDays(1);
        Assert.True((await availability.AddExceptionAsync(
            teacher1.Id, UserRole.Teacher, teacher1.Id, customDate,
            AvailabilityExceptionType.CustomHours, new TimeOnly(10, 0), new TimeOnly(11, 0), 1, "ساعت فوق‌العاده")).Success);

        var customSlots = await scheduling.GetStudentDayTwentyMinuteSlotsAsync(student1.Id, customDate, enroll1.Id);
        Assert.Equal(3, customSlots.Slots.Count);
        Assert.Equal("10:00", customSlots.Slots[0].StartTime);
        Assert.Equal("10:40", customSlots.Slots[2].StartTime);
    }
}
