using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HamNavaMusic.Tests;

public class OnboardingSelectClassTimeTests
{
    [Fact]
    public async Task OnboardingWeeklySelectTime_RequiresInstrument_AndFiltersTeachersByInstrument()
    {
        var (db, _, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var now = DateTimeOffset.UtcNow;

        var tPiano = new User { PhoneNumber = "09121110001", FirstName = "استاد", LastName = "پیانو", Role = UserRole.Teacher, ReferralCode = "TP1", CreatedAt = now, UpdatedAt = now };
        var tViolin = new User { PhoneNumber = "09121110002", FirstName = "استاد", LastName = "ویولن", Role = UserRole.Teacher, ReferralCode = "TV1", CreatedAt = now, UpdatedAt = now };
        var newStudent = new User { PhoneNumber = "09121110003", FirstName = "هنرجوی", LastName = "جدید", Role = UserRole.Student, ReferralCode = "NS1", CreatedAt = now, UpdatedAt = now };
        db.Users.AddRange(tPiano, tViolin, newStudent);
        await db.SaveChangesAsync();

        // tPiano teaches Piano (InstrumentId=2), tViolin teaches Violin (InstrumentId=1)
        db.TeacherInstruments.AddRange(
            new TeacherInstrument { TeacherId = tPiano.Id, InstrumentId = 2, CreatedAt = now },
            new TeacherInstrument { TeacherId = tViolin.Id, InstrumentId = 1, CreatedAt = now });
        await db.SaveChangesAsync();

        await availability.SaveRuleAsync(tPiano.Id, UserRole.Teacher, tPiano.Id, null, DayOfWeek.Saturday,
            new TimeOnly(14, 0), new TimeOnly(14, 40), 20, 1, true, null, null);
        await availability.SaveRuleAsync(tViolin.Id, UserRole.Teacher, tViolin.Id, null, DayOfWeek.Saturday,
            new TimeOnly(14, 0), new TimeOnly(15, 0), 20, 2, true, null, null);

        // 1. Without selected instrument -> HasSelectedInstrument is false
        var noInstVm = await scheduling.BuildOnboardingWeeklySelectTimeAsync(newStudent.Id);
        Assert.False(noInstVm.HasSelectedInstrument);

        // 2. Select Piano (2) -> only tPiano slots appear across Saturday-Thursday (6 columns, no Friday)
        db.StudentInstruments.Add(new StudentInstrument { StudentId = newStudent.Id, InstrumentId = 2, CreatedAt = now });
        await db.SaveChangesAsync();

        var vm = await scheduling.BuildOnboardingWeeklySelectTimeAsync(newStudent.Id);
        Assert.True(vm.HasSelectedInstrument);
        Assert.Equal(2, vm.InstrumentId);
        Assert.Equal(6, vm.Weekdays.Count);
        Assert.DoesNotContain(vm.Weekdays, d => d.DayOfWeek == DayOfWeek.Friday);

        var sat = vm.Weekdays.Single(d => d.DayOfWeek == DayOfWeek.Saturday);
        Assert.Single(sat.TeacherGroups);
        Assert.Equal(tPiano.Id, sat.TeacherGroups[0].TeacherId);
        Assert.Equal(2, sat.TeacherGroups[0].Slots.Count); // 14:00-14:20, 14:20-14:40
        Assert.All(vm.Teachers, t => Assert.Equal(tPiano.Id, t.TeacherId));
    }

    [Fact]
    public async Task BookOnboardingWeeklyClassTime_CreatesEnrollmentWithConfiguredFreeSessions_AndWeeklySchedule()
    {
        var (db, _, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var now = DateTimeOffset.UtcNow;

        var setting = await db.AcademySettings.FirstAsync();
        setting.NewStudentFreeSessionsCount = 3; // Configured by Admin
        await db.SaveChangesAsync();

        var teacher = new User { PhoneNumber = "09122220001", FirstName = "مهدی", LastName = "فرزانه", Role = UserRole.Teacher, ReferralCode = "TF1", CreatedAt = now, UpdatedAt = now };
        var student = new User { PhoneNumber = "09122220002", FirstName = "نگار", LastName = "احمدی", Role = UserRole.Student, ReferralCode = "NS2", CreatedAt = now, UpdatedAt = now };
        var otherStudent = new User { PhoneNumber = "09122220003", FirstName = "کیان", LastName = "رضایی", Role = UserRole.Student, ReferralCode = "OS2", CreatedAt = now, UpdatedAt = now };
        db.Users.AddRange(teacher, student, otherStudent);
        await db.SaveChangesAsync();

        db.TeacherInstruments.Add(new TeacherInstrument { TeacherId = teacher.Id, InstrumentId = 2, CreatedAt = now });
        db.StudentInstruments.Add(new StudentInstrument { StudentId = student.Id, InstrumentId = 2, CreatedAt = now });
        await db.SaveChangesAsync();

        await availability.SaveRuleAsync(teacher.Id, UserRole.Teacher, teacher.Id, null, DayOfWeek.Monday,
            new TimeOnly(16, 0), new TimeOnly(17, 0), 20, 1, true, null, null);

        // Pre-occupy 16:00-16:20 with another student's weekly schedule -> must not appear as free
        db.StudentWeeklySchedules.Add(new StudentWeeklySchedule
        {
            StudentId = otherStudent.Id,
            TeacherId = teacher.Id,
            InstrumentId = 2,
            RoomId = 1,
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(16, 0),
            EndTime = new TimeOnly(16, 20),
            DurationMinutes = 20,
            StartDate = DateOnly.FromDateTime(DateTime.UtcNow),
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        });
        await db.SaveChangesAsync();

        var vmBefore = await scheduling.BuildOnboardingWeeklySelectTimeAsync(student.Id);
        var monSlots = vmBefore.Weekdays.Single(d => d.DayOfWeek == DayOfWeek.Monday).TeacherGroups[0].Slots;
        Assert.DoesNotContain(monSlots, s => s.StartTime == "16:00");
        Assert.Contains(monSlots, s => s.StartTime == "16:20");

        // Trying to book occupied 16:00 fails
        var occupiedRes = await scheduling.BookOnboardingWeeklyClassTimeAsync(
            student.Id, teacher.Id, DayOfWeek.Monday, new TimeOnly(16, 0));
        Assert.False(occupiedRes.Success);

        // Booking free 16:20 succeeds immediately without approval
        var bookRes = await scheduling.BookOnboardingWeeklyClassTimeAsync(
            student.Id, teacher.Id, DayOfWeek.Monday, new TimeOnly(16, 20));
        Assert.True(bookRes.Success);

        var createdEnrollment = await db.StudentEnrollments
            .FirstOrDefaultAsync(e => e.StudentId == student.Id && e.IsActive);
        Assert.NotNull(createdEnrollment);
        Assert.Equal(teacher.Id, createdEnrollment!.TeacherId);
        Assert.Equal(2, createdEnrollment.InstrumentId);
        Assert.Equal(20, createdEnrollment.DurationMinutes);
        Assert.Equal(3, createdEnrollment.TotalSessions);
        Assert.Equal(3, createdEnrollment.RemainingSessions);
        Assert.Equal(0m, createdEnrollment.SessionFee);
        Assert.Equal(0m, createdEnrollment.TotalAmount);

        var createdWeekly = await db.StudentWeeklySchedules
            .FirstOrDefaultAsync(ws => ws.StudentId == student.Id && ws.IsActive);
        Assert.NotNull(createdWeekly);
        Assert.Equal(DayOfWeek.Monday, createdWeekly!.DayOfWeek);
        Assert.Equal(new TimeOnly(16, 20), createdWeekly.StartTime);
        Assert.Equal(new TimeOnly(16, 40), createdWeekly.EndTime);
        Assert.Equal(20, createdWeekly.DurationMinutes);
        Assert.Equal(DayOfWeek.Monday, createdWeekly.StartDate.DayOfWeek);
    }

    [Fact]
    public async Task ChangeWeeklyClassTime_AllowsSwitchingBetweenInstrumentTeachers_AndNotifiesAdminTeacherAndStudent()
    {
        var (db, _, _, availability, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, teacher2, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);
        var now = DateTimeOffset.UtcNow;

        // Both teacher1 and teacher2 teach Piano (InstrumentId=2)
        db.TeacherInstruments.AddRange(
            new TeacherInstrument { TeacherId = teacher1.Id, InstrumentId = 2, CreatedAt = now },
            new TeacherInstrument { TeacherId = teacher2.Id, InstrumentId = 2, CreatedAt = now });
        await db.SaveChangesAsync();

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, DayOfWeek.Saturday,
            new TimeOnly(14, 0), new TimeOnly(15, 0), 20, 1, true, null, null);
        await availability.SaveRuleAsync(teacher2.Id, UserRole.Teacher, teacher2.Id, null, DayOfWeek.Tuesday,
            new TimeOnly(17, 0), new TimeOnly(18, 0), 20, 1, true, null, null);

        // Initial selection with teacher1
        var initRes = await scheduling.BookOnboardingWeeklyClassTimeAsync(
            student1.Id, teacher1.Id, DayOfWeek.Saturday, new TimeOnly(14, 0));
        Assert.True(initRes.Success);

        // View shows BOTH teachers and marks current selection
        var vm = await scheduling.BuildOnboardingWeeklySelectTimeAsync(student1.Id);
        Assert.NotNull(vm.CurrentSchedule);
        Assert.Equal(teacher1.Id, vm.CurrentSchedule!.TeacherId);
        Assert.Equal(DayOfWeek.Saturday, vm.CurrentSchedule.DayOfWeek);
        Assert.Equal(2, vm.Teachers.Count);

        // Switch to teacher2 on Tuesday 17:00
        var switchRes = await scheduling.BookOnboardingWeeklyClassTimeAsync(
            student1.Id, teacher2.Id, DayOfWeek.Tuesday, new TimeOnly(17, 0));
        Assert.True(switchRes.Success);

        var updatedEnroll = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(teacher2.Id, updatedEnroll!.TeacherId);

        // Notifications must exist for student1, teacher2, teacher1 (previous), and admin
        var notifications = await db.UserNotifications.ToListAsync();
        Assert.Contains(notifications, n => n.UserId == student1.Id && n.Title == "تغییر زمان کلاس");
        Assert.Contains(notifications, n => n.UserId == teacher2.Id && n.Title == "تغییر زمان کلاس هنرجو");
        Assert.Contains(notifications, n => n.UserId == teacher1.Id && n.Title == "تغییر استاد/زمان کلاس هنرجو");
        Assert.Contains(notifications, n => n.UserId == admin.Id && n.Title == "تغییر زمان کلاس هنرجو");
    }
}
