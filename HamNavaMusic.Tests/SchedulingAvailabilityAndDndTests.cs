using HamNavaMusic.Infrastructure.Services;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HamNavaMusic.Tests;

public class SchedulingAvailabilityAndDndTests
{
    [Fact]
    public async Task WeeklyAvailability_GeneratesExactSlots_AndExcludesIncompleteTrailingIntervals()
    {
        var (db, jalali, _, availability, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, _, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var nextSat = jalali.TodayIran().AddDays(1);
        while (nextSat.DayOfWeek != DayOfWeek.Saturday) nextSat = nextSat.AddDays(1);

        // 14:00 to 16:30 with 60 min duration -> 14:00-15:00, 15:00-16:00 (16:00-16:30 is 30m < 60m -> excluded!)
        var save = await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, DayOfWeek.Saturday,
            new TimeOnly(14, 0), new TimeOnly(16, 30), 60, 1, true, null, null);
        Assert.True(save.Success);

        var slots = await availability.GenerateBookableSlotsAsync(teacher1.Id, nextSat, 2);
        Assert.Equal(2, slots.Count);
        Assert.Equal(new TimeOnly(14, 0), slots[0].StartTime);
        Assert.Equal(new TimeOnly(15, 0), slots[0].EndTime);
        Assert.Equal(new TimeOnly(15, 0), slots[1].StartTime);
        Assert.Equal(new TimeOnly(16, 0), slots[1].EndTime);
    }

    [Fact]
    public async Task BookedRule_CannotBeDeletedOrModifiedDirectly()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var targetDate = jalali.TodayIran().AddDays(2);
        var ruleRes = await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 1, true, null, null);
        Assert.True(ruleRes.Success);

        // Student books 14:00
        var bookRes = await scheduling.BookStudentSlotAsync(student1.Id, targetDate, new TimeOnly(14, 0), 1);
        Assert.True(bookRes.Success);

        // Teacher tries to delete the rule -> MUST FAIL
        var delRes = await availability.DeleteRuleAsync(teacher1.Id, UserRole.Teacher, ruleRes.CreatedId!.Value);
        Assert.False(delRes.Success);

        // Teacher tries to shrink the rule window excluding 14:00 -> MUST FAIL
        var editRes = await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, ruleRes.CreatedId!.Value, targetDate.DayOfWeek,
            new TimeOnly(15, 0), new TimeOnly(16, 0), 45, 1, true, null, null);
        Assert.False(editRes.Success);
    }

    [Fact]
    public async Task StudentBooking_OnlyUsesCurrentTeacher_AndPreventsSimultaneousDoubleBooking()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, student2, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var targetDate = jalali.TodayIran().AddDays(3);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, targetDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(16, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher2.Id, UserRole.Teacher, teacher2.Id, null, targetDate.DayOfWeek,
            new TimeOnly(10, 0), new TimeOnly(12, 0), 45, 1, true, null, null);

        // Student1's context must point ONLY to Teacher1 (never Teacher2)
        var ctx = await scheduling.GetStudentBookingContextAsync(student1.Id);
        Assert.Equal(teacher1.Id, ctx.TeacherId);

        // Student1 cannot book Teacher2's 10:00 slot
        var wrongTeacher = await scheduling.BookStudentSlotAsync(student1.Id, targetDate, new TimeOnly(10, 0));
        Assert.False(wrongTeacher.Success);

        // Student1 books 14:00
        var firstBook = await scheduling.BookStudentSlotAsync(student1.Id, targetDate, new TimeOnly(14, 0));
        Assert.True(firstBook.Success);

        // Student2 attempts to book same 14:00 slot -> MUST FAIL
        var secondBook = await scheduling.BookStudentSlotAsync(student2.Id, targetDate, new TimeOnly(14, 0));
        Assert.False(secondBook.Success);

        // One-student-per-class: assigning student2 to student1's booked session -> MUST FAIL
        var doubleAssign = await scheduling.AssignStudentToSessionAsync(teacher1.Id, UserRole.Teacher, firstBook.CreatedId!.Value, student2.Id);
        Assert.False(doubleAssign.Success);
    }

    [Fact]
    public async Task DragAndDropRescheduling_ValidatesAvailabilityConflictsAndOwnership()
    {
        var (db, jalali, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, student2, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var day1 = jalali.TodayIran().AddDays(2);
        var day2 = jalali.TodayIran().AddDays(4);

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, day1.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(17, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, day2.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(17, 0), 45, 1, true, null, null);

        var s1 = await scheduling.BookStudentSlotAsync(student1.Id, day1, new TimeOnly(14, 0));
        var s2 = await scheduling.BookStudentSlotAsync(student2.Id, day2, new TimeOnly(14, 45));
        Assert.True(s1.Success && s2.Success);

        // 1. Unauthorized teacher cannot move Teacher1's session
        var unauthMove = await scheduling.RescheduleSessionAsync(teacher2.Id, UserRole.Teacher, s1.CreatedId!.Value, day2, new TimeOnly(14, 0), 1, "test");
        Assert.False(unauthMove.Success);

        // 2. Moving to occupied slot (day2 14:45) -> MUST FAIL
        var occupiedMove = await scheduling.RescheduleSessionAsync(teacher1.Id, UserRole.Teacher, s1.CreatedId!.Value, day2, new TimeOnly(14, 45), 1, "test");
        Assert.False(occupiedMove.Success);

        // 3. Moving outside teacher availability (day2 20:00) -> MUST FAIL
        var outOfAvailMove = await scheduling.RescheduleSessionAsync(teacher1.Id, UserRole.Teacher, s1.CreatedId!.Value, day2, new TimeOnly(20, 0), 1, "test");
        Assert.False(outOfAvailMove.Success);

        // 4. Valid move to day2 14:00 -> SUCCEEDS and records SchedulingHistory
        var validMove = await scheduling.RescheduleSessionAsync(teacher1.Id, UserRole.Teacher, s1.CreatedId!.Value, day2, new TimeOnly(14, 0), 1, "تغییر با Drag & Drop");
        Assert.True(validMove.Success);

        var movedSession = await db.ClassSessions.FindAsync(s1.CreatedId!.Value);
        Assert.Equal(day2, movedSession!.SessionDate);
        Assert.Equal(new TimeOnly(14, 0), movedSession.StartTime);
        Assert.Contains(await db.SchedulingHistories.ToListAsync(), h => h.ClassSessionId == s1.CreatedId!.Value && h.ActionType == "Rescheduled");
    }
}
