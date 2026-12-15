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

        // Immediate reschedule to farDate2 14:45 (no approval required)
        var reschedReq = await requests.SubmitRescheduleRequestAsync(
            student1.Id, farBook.CreatedId!.Value, farDate2, new TimeOnly(14, 45), 1, "تداخل با امتحان دانشگاه");
        Assert.True(reschedReq.Success);

        // Session immediately moved to farDate2 14:45 & reschedule quota incremented
        var updatedSession = await db.ClassSessions.FindAsync(farBook.CreatedId!.Value);
        Assert.Equal(farDate2, updatedSession!.SessionDate);
        Assert.Equal(new TimeOnly(14, 45), updatedSession.StartTime);

        var enroll = await db.StudentEnrollments.FindAsync(updatedSession.EnrollmentId);
        Assert.Equal(1, enroll!.UsedReschedules);

        var completedReq = await db.StudentRequests.FindAsync(reschedReq.CreatedId!.Value);
        Assert.Equal(StudentRequestStatus.Completed, completedReq!.Status);

        // Re-reviewing an already completed reschedule is rejected
        var dupReview = await requests.ReviewRequestAsync(teacher2.Id, UserRole.Teacher, reschedReq.CreatedId!.Value, true, "ok");
        Assert.False(dupReview.Success);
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

        // Book another slot (Pending) and verify RemoveStudentFromSession preserves student account and history
        var booked2 = await scheduling.BookStudentSlotAsync(student1.Id, futureDay, new TimeOnly(16, 15));
        Assert.True(booked2.Success);

        var rem = await scheduling.RemoveStudentFromSessionAsync(teacher1.Id, UserRole.Teacher, booked2.CreatedId!.Value, "آزادسازی تست");
        Assert.True(rem.Success);
        Assert.NotNull(await db.Users.FindAsync(student1.Id));
        var sessionAfterRem = await db.ClassSessions.FindAsync(booked2.CreatedId!.Value);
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

        // 1. Absence request is auto-approved immediately without teacher review
        var multiAbs = await requests.SubmitAuthorizedAbsenceRequestsAsync(student1.Id, [b1.CreatedId!.Value, b2.CreatedId!.Value], null);
        Assert.True(multiAbs.Success);

        var s1 = await db.ClassSessions.FindAsync(b1.CreatedId!.Value);
        Assert.Equal(AttendanceStatus.AuthorizedAbsence, s1!.AttendanceStatus);

        // Duplicate active/approved absence request must be prevented
        var dupAbs = await requests.SubmitAuthorizedAbsenceRequestsAsync(student1.Id, [b1.CreatedId!.Value], "تست تکراری");
        Assert.False(dupAbs.Success);

        // Cancel absence for b1 before class starts -> reverts attendance & quota, allows re-selection and reschedule
        var b1Req = db.StudentRequests.First(r => r.ClassSessionId == b1.CreatedId!.Value && r.RequestType == StudentRequestType.AuthorizedAbsence);
        var cancelBeforeClass = await requests.CancelRequestAsync(student1.Id, b1Req.Id);
        Assert.True(cancelBeforeClass.Success);

        var s1AfterCancel = await db.ClassSessions.FindAsync(b1.CreatedId!.Value);
        Assert.Equal(AttendanceStatus.Pending, s1AfterCancel!.AttendanceStatus);
        Assert.False(s1AfterCancel.AbsenceQuotaConsumed);

        // 2. Duration-matched reschedule slots for qualified teachers (45-min class -> 45-min intervals)
        var slotsDay3 = await requests.GetAvailableRescheduleSlotsAsync(student1.Id, b1.CreatedId!.Value, day3);
        Assert.Contains(slotsDay3, s => s.TeacherId == teacher2.Id && s.IntervalStart == new TimeOnly(14, 0) && s.ActualClassEnd == new TimeOnly(14, 45));
        Assert.Contains(slotsDay3, s => s.TeacherId == teacher2.Id && s.IntervalStart == new TimeOnly(14, 45) && s.ActualClassEnd == new TimeOnly(15, 30));
        // 15:30 + 45 = 16:15 > 16:00 -> must NOT be available
        Assert.DoesNotContain(slotsDay3, s => s.TeacherId == teacher2.Id && s.IntervalStart == new TimeOnly(15, 30));

        // 3. Immediate cross-teacher reschedule: first move applies right away, second move also applies right away
        var firstResched = await requests.SubmitRescheduleRequestAsync(
            student1.Id, b1.CreatedId!.Value, teacher2.Id, day3, new TimeOnly(14, 0), 1, "جابه‌جایی اول");
        Assert.True(firstResched.Success);

        var firstMoved = await db.ClassSessions.FindAsync(b1.CreatedId!.Value);
        Assert.Equal(teacher2.Id, firstMoved!.TeacherId);
        Assert.Equal(day3, firstMoved.SessionDate);
        Assert.Equal(new TimeOnly(14, 0), firstMoved.StartTime);

        var secondResched = await requests.SubmitRescheduleRequestAsync(
            student1.Id, b1.CreatedId!.Value, teacher2.Id, day3, new TimeOnly(14, 45), 1, "جابه‌جایی دوم");
        Assert.True(secondResched.Success);

        var movedSession = await db.ClassSessions.FindAsync(b1.CreatedId!.Value);
        Assert.Equal(teacher2.Id, movedSession!.TeacherId);
        Assert.Equal(day3, movedSession.SessionDate);
        Assert.Equal(new TimeOnly(14, 45), movedSession.StartTime);
        Assert.Equal(new TimeOnly(15, 30), movedSession.EndTime);

        var secondReqEntity = await db.StudentRequests.FindAsync(secondResched.CreatedId!.Value);
        Assert.Equal(StudentRequestStatus.Completed, secondReqEntity!.Status);

        var secondApproval = await requests.ReviewRequestAsync(admin.Id, UserRole.Admin, secondResched.CreatedId!.Value, true, "تأیید تکراری");
        Assert.False(secondApproval.Success);
    }

    [Fact]
    public async Task AuthorizedAbsence_AutoApproves_AllowsCancelBeforeClassOnly_AndRestoresQuotaAndSelectability()
    {
        var (db, jalali, _, availability, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        enroll1.MaxAuthorizedAbsences = 1;
        await db.SaveChangesAsync();

        var day1 = jalali.TodayIran().AddDays(3);
        var day2 = jalali.TodayIran().AddDays(6);

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, day1.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(17, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, day2.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(17, 0), 45, 1, true, null, null);

        var b1 = await scheduling.BookStudentSlotAsync(student1.Id, day1, new TimeOnly(14, 0));
        var b2 = await scheduling.BookStudentSlotAsync(student1.Id, day2, new TimeOnly(14, 0));
        Assert.True(b1.Success && b2.Success);

        // Submit absence for day2 (auto-approved, consumes the 1 quota)
        var sub = await requests.SubmitAuthorizedAbsenceRequestAsync(student1.Id, b2.CreatedId!.Value, "سفر");
        Assert.True(sub.Success);

        var updatedEnroll = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(1, updatedEnroll!.UsedAuthorizedAbsences);

        // Both day1 (quota exhausted) and day2 (already requested) are not selectable
        var nextMonth = await requests.GetAbsenceSessionsForNextMonthAsync(student1.Id);
        Assert.All(nextMonth, s => Assert.False(s.IsSelectable));

        // Request list shows CanCancel = true before class starts
        var reqList = await requests.GetRequestsAsync(student1.Id, UserRole.Student);
        var reqDto = Assert.Single(reqList);
        Assert.Equal(StudentRequestStatus.Completed, reqDto.Status);
        Assert.True(reqDto.CanCancel);
        Assert.Equal(day2, reqDto.OriginalSessionDate);

        // Cancel before class -> quota restored, session selectable again
        var cancelRes = await requests.CancelRequestAsync(student1.Id, reqDto.Id);
        Assert.True(cancelRes.Success);

        updatedEnroll = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(0, updatedEnroll!.UsedAuthorizedAbsences);

        nextMonth = await requests.GetAbsenceSessionsForNextMonthAsync(student1.Id);
        Assert.Contains(nextMonth, s => s.Id == b2.CreatedId!.Value && s.IsSelectable);
        Assert.Contains(nextMonth, s => s.Id == b1.CreatedId!.Value && s.IsSelectable);

        // Re-submit on day1, then simulate class time has already started/passed -> cancellation must be blocked
        var subDay1 = await requests.SubmitAuthorizedAbsenceRequestAsync(student1.Id, b1.CreatedId!.Value, null);
        Assert.True(subDay1.Success);

        var pastSession = await db.ClassSessions.FindAsync(b1.CreatedId!.Value);
        pastSession!.SessionDate = jalali.TodayIran().AddDays(-1);
        await db.SaveChangesAsync();

        var afterClassList = await requests.GetRequestsAsync(student1.Id, UserRole.Student);
        var pastReqDto = afterClassList.First(r => r.Id == subDay1.CreatedId!.Value);
        Assert.False(pastReqDto.CanCancel);

        var cancelAfterStart = await requests.CancelRequestAsync(student1.Id, subDay1.CreatedId!.Value);
        Assert.False(cancelAfterStart.Success);

        // Ordering check: newest session date (day2) first, older session date (yesterday) second
        var ordered = afterClassList
            .Where(r => r.RequestType == StudentRequestType.AuthorizedAbsence)
            .OrderByDescending(r => r.OriginalSessionDate)
            .ThenByDescending(r => r.OriginalStartTime)
            .ThenByDescending(r => r.Id)
            .ToList();
        Assert.Equal(day2, ordered[0].OriginalSessionDate);
        Assert.Equal(jalali.TodayIran().AddDays(-1), ordered[1].OriginalSessionDate);
    }

    [Fact]
    public async Task RescheduleSlots_OwnTeacherOnly_ExcludesTodayPastAndOtherTeachers()
    {
        var (db, jalali, _, availability, scheduling, _, requests) = TestFixtureFactory.CreateContext();
        var (_, teacher1, teacher2, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        db.TeacherInstruments.Add(new TeacherInstrument
        {
            TeacherId = teacher2.Id,
            InstrumentId = 2,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var today = jalali.TodayIran();
        var yesterday = today.AddDays(-1);
        var tomorrow = today.AddDays(1);
        var bookedDate = today.AddDays(3);

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, today.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(22, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, tomorrow.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher2.Id, UserRole.Teacher, teacher2.Id, null, tomorrow.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, bookedDate.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 45, 1, true, null, null);

        var booked = await scheduling.BookStudentSlotAsync(student1.Id, bookedDate, new TimeOnly(14, 0));
        Assert.True(booked.Success);
        var sessionId = booked.CreatedId!.Value;

        // Today and past days must return no slots
        var todaySlots = await requests.GetAvailableRescheduleSlotsAsync(student1.Id, sessionId, today, ownTeacherOnly: true);
        var pastSlots = await requests.GetAvailableRescheduleSlotsAsync(student1.Id, sessionId, yesterday, ownTeacherOnly: true);
        Assert.Empty(todaySlots);
        Assert.Empty(pastSlots);

        // Tomorrow with ownTeacherOnly=true returns only teacher1 (student's own teacher)
        var tomorrowOwnSlots = await requests.GetAvailableRescheduleSlotsAsync(student1.Id, sessionId, tomorrow, ownTeacherOnly: true);
        Assert.NotEmpty(tomorrowOwnSlots);
        Assert.All(tomorrowOwnSlots, s => Assert.Equal(teacher1.Id, s.TeacherId));

        // Submitting for today or past must fail; submitting for tomorrow succeeds
        var todaySubmit = await requests.SubmitRescheduleRequestAsync(
            student1.Id, sessionId, teacher1.Id, today, new TimeOnly(14, 0), 1, null);
        Assert.False(todaySubmit.Success);

        var pastSubmit = await requests.SubmitRescheduleRequestAsync(
            student1.Id, sessionId, teacher1.Id, yesterday, new TimeOnly(14, 0), 1, null);
        Assert.False(pastSubmit.Success);

        var tomorrowSubmit = await requests.SubmitRescheduleRequestAsync(
            student1.Id, sessionId, teacher1.Id, tomorrow, new TimeOnly(14, 0), 1, null);
        Assert.True(tomorrowSubmit.Success, tomorrowSubmit.Message);
    }

    [Fact]
    public async Task MakeupClasses_StudentBookCancelNotifiesAll_AppearsInUpcomingAndAttendance_AndTeacherAddDeleteUnlimited()
    {
        var (db, jalali, _, availability, scheduling, attendance, requests) = TestFixtureFactory.CreateContext();
        var (admin, teacher1, teacher2, _, student1, _, enroll1, _) = await TestFixtureFactory.SeedActorsAsync(db);

        enroll1.MaxReschedules = 1;
        enroll1.DurationMinutes = 20;
        await db.SaveChangesAsync();

        var today = jalali.TodayIran();
        var tomorrow = today.AddDays(1);
        var dayAfter = today.AddDays(2);

        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, today.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 20, 1, true, null, null);
        await availability.SaveRuleAsync(teacher1.Id, UserRole.Teacher, teacher1.Id, null, tomorrow.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 20, 1, true, null, null);
        await availability.SaveRuleAsync(teacher2.Id, UserRole.Teacher, teacher2.Id, null, tomorrow.DayOfWeek,
            new TimeOnly(14, 0), new TimeOnly(18, 0), 20, 1, true, null, null);

        // Today/past slots blocked; tomorrow only shows teacher1
        Assert.Empty(await requests.GetAvailableMakeupSlotsAsync(student1.Id, today));
        var tomorrowSlots = await requests.GetAvailableMakeupSlotsAsync(student1.Id, tomorrow);
        Assert.NotEmpty(tomorrowSlots);
        Assert.All(tomorrowSlots, s => Assert.Equal(teacher1.Id, s.TeacherId));

        // Student cannot book today
        var bookToday = await requests.BookMakeupClassAsync(student1.Id, today, new TimeOnly(14, 0), 1);
        Assert.False(bookToday.Success);

        // Student books tomorrow 14:00 (consumes 1/1 quota even without prior absence)
        var bookOk = await requests.BookMakeupClassAsync(student1.Id, tomorrow, new TimeOnly(14, 0), 1);
        Assert.True(bookOk.Success, bookOk.Message);
        var makeupId = bookOk.CreatedId!.Value;

        var updatedEnroll = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(1, updatedEnroll!.UsedReschedules);

        // Notifications sent to student, teacher, and admin
        var dateFa = jalali.FormatJalaliDate(tomorrow);
        Assert.Contains(db.UserNotifications, n => n.UserId == student1.Id && n.Message.Contains(dateFa));
        Assert.Contains(db.UserNotifications, n => n.UserId == teacher1.Id && n.Message.Contains(dateFa));
        Assert.Contains(db.UserNotifications, n => n.UserId == admin.Id && n.Message.Contains(dateFa));

        // Quota exhausted -> second student booking blocked
        var bookSecond = await requests.BookMakeupClassAsync(student1.Id, tomorrow, new TimeOnly(14, 20), 1);
        Assert.False(bookSecond.Success);

        // Appears in student makeup list, student upcoming sessions, and attendance list
        var studentMakeups = await requests.GetStudentMakeupClassesAsync(student1.Id);
        Assert.Contains(studentMakeups, m => m.SessionId == makeupId && m.CanCancel);

        var ctx = await scheduling.GetStudentBookingContextAsync(student1.Id);
        Assert.Contains(ctx.UpcomingSessions, s => s.Id == makeupId && s.SessionType == SessionType.MakeUp);

        var attList = await attendance.GetAttendanceSessionsAsync(teacher1.Id, UserRole.Teacher, "all", false, null, student1.Id, null);
        Assert.Contains(attList, a => a.SessionId == makeupId && a.SessionType == SessionType.MakeUp);

        // Teacher can add makeup class even with student quota exhausted AND without availability rule on dayAfter
        var teacherAdd = await requests.TeacherAddMakeupClassAsync(
            teacher1.Id, UserRole.Teacher, student1.Id, dayAfter, new TimeOnly(19, 0), 30, 1);
        Assert.True(teacherAdd.Success, teacherAdd.Message);
        var teacherMakeupId = teacherAdd.CreatedId!.Value;

        // Teacher-added makeup does not consume student quota
        updatedEnroll = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(1, updatedEnroll!.UsedReschedules);

        // Student cancels own makeup -> restores quota and removes from upcoming & default attendance
        var cancelStudent = await requests.CancelMakeupClassAsync(student1.Id, makeupId);
        Assert.True(cancelStudent.Success, cancelStudent.Message);

        updatedEnroll = await db.StudentEnrollments.FindAsync(enroll1.Id);
        Assert.Equal(0, updatedEnroll!.UsedReschedules);

        ctx = await scheduling.GetStudentBookingContextAsync(student1.Id);
        Assert.DoesNotContain(ctx.UpcomingSessions, s => s.Id == makeupId);

        attList = await attendance.GetAttendanceSessionsAsync(teacher1.Id, UserRole.Teacher, "all", false, null, student1.Id, null);
        Assert.DoesNotContain(attList, a => a.SessionId == makeupId);
        Assert.Contains(attList, a => a.SessionId == teacherMakeupId && a.SessionType == SessionType.MakeUp);

        // Teacher deletes teacher-added makeup -> removed from upcoming & default attendance
        var teacherDel = await requests.TeacherDeleteMakeupClassAsync(teacher1.Id, UserRole.Teacher, teacherMakeupId);
        Assert.True(teacherDel.Success, teacherDel.Message);

        attList = await attendance.GetAttendanceSessionsAsync(teacher1.Id, UserRole.Teacher, "all", false, null, student1.Id, null);
        Assert.DoesNotContain(attList, a => a.SessionId == teacherMakeupId);
    }

    [Fact]
    public async Task StudentBookingContext_UpcomingSessions_OnlyIncludesNextTwoWeeks()
    {
        var (db, jalali, _, _, scheduling, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, inst1, enroll1) = await TestFixtureFactory.SeedActorsAsync(db);

        var today = jalali.TodayIran();
        var withinTwoWeeks = today.AddDays(10);
        var onDay14 = today.AddDays(14);
        var beyondTwoWeeks = today.AddDays(15);
        var farSession = today.AddDays(22);

        db.ClassSessions.AddRange(
            new ClassSession
            {
                EnrollmentId = enroll1.Id,
                TeacherId = teacher1.Id,
                StudentId = student1.Id,
                InstrumentId = inst1.Id,
                SessionDate = withinTwoWeeks,
                StartTime = new TimeOnly(10, 0),
                EndTime = new TimeOnly(10, 20),
                DurationMinutes = 20,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            },
            new ClassSession
            {
                EnrollmentId = enroll1.Id,
                TeacherId = teacher1.Id,
                StudentId = student1.Id,
                InstrumentId = inst1.Id,
                SessionDate = onDay14,
                StartTime = new TimeOnly(11, 0),
                EndTime = new TimeOnly(11, 20),
                DurationMinutes = 20,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            },
            new ClassSession
            {
                EnrollmentId = enroll1.Id,
                TeacherId = teacher1.Id,
                StudentId = student1.Id,
                InstrumentId = inst1.Id,
                SessionDate = beyondTwoWeeks,
                StartTime = new TimeOnly(12, 0),
                EndTime = new TimeOnly(12, 20),
                DurationMinutes = 20,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            },
            new ClassSession
            {
                EnrollmentId = enroll1.Id,
                TeacherId = teacher1.Id,
                StudentId = student1.Id,
                InstrumentId = inst1.Id,
                SessionDate = farSession,
                StartTime = new TimeOnly(13, 0),
                EndTime = new TimeOnly(13, 20),
                DurationMinutes = 20,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });

        // Also add a recurring weekly schedule and verify projected occurrences stop at today + 14
        db.StudentWeeklySchedules.Add(new StudentWeeklySchedule
        {
            EnrollmentId = enroll1.Id,
            TeacherId = teacher1.Id,
            StudentId = student1.Id,
            InstrumentId = inst1.Id,
            DayOfWeek = today.AddDays(3).DayOfWeek,
            StartTime = new TimeOnly(16, 0),
            EndTime = new TimeOnly(16, 20),
            DurationMinutes = 20,
            StartDate = today,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });

        await db.SaveChangesAsync();

        var ctx = await scheduling.GetStudentBookingContextAsync(student1.Id);
        Assert.NotEmpty(ctx.UpcomingSessions);
        Assert.All(ctx.UpcomingSessions, s => Assert.InRange(s.SessionDate, today, onDay14));
        Assert.Contains(ctx.UpcomingSessions, s => s.SessionDate == withinTwoWeeks);
        Assert.Contains(ctx.UpcomingSessions, s => s.SessionDate == onDay14);
        Assert.DoesNotContain(ctx.UpcomingSessions, s => s.SessionDate == beyondTwoWeeks || s.SessionDate == farSession);
    }
}
