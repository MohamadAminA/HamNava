using System.Globalization;
using System.Security.Claims;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

[Authorize(Roles = "Admin,Teacher,Student")]
public class RequestsController(
    IStudentRequestService requests,
    ISchedulingService scheduling,
    IJalaliDateService jalali) : Controller
{
    private readonly IStudentRequestService _requests = requests;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly IJalaliDateService _jalali = jalali;

    [HttpGet]
    public async Task<IActionResult> Index(StudentRequestStatus? status = null, CancellationToken ct = default)
    {
        var role = GetUserRole();
        if (role == UserRole.Student)
            return RedirectToAction(nameof(Absence));

        var userId = GetUserId();
        var today = _jalali.TodayIran();

        var vm = new RequestsPageViewModel
        {
            CurrentRole = role,
            Requests = await _requests.GetRequestsAsync(userId, role, status, ct),
            TodayJalali = _jalali.FormatJalaliDate(today, persianDigits: false)
        };

        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> Absence(CancellationToken ct = default)
    {
        var studentId = GetUserId();
        var today = _jalali.TodayIran();
        var allRequests = await _requests.GetRequestsAsync(studentId, UserRole.Student, null, ct);

        var vm = new AbsenceRequestPageViewModel
        {
            StudentContext = await _scheduling.GetStudentBookingContextAsync(studentId, ct),
            NextMonthSessions = await _requests.GetAbsenceSessionsForNextMonthAsync(studentId, ct),
            PreviousAbsenceRequests = allRequests.Where(r => r.RequestType == StudentRequestType.AuthorizedAbsence).ToList(),
            TodayJalali = _jalali.FormatJalaliDate(today, persianDigits: false)
        };

        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> Reschedule(CancellationToken ct = default)
    {
        var studentId = GetUserId();
        var today = _jalali.TodayIran();
        var nowIran = _jalali.NowIran();
        var ctx = await _scheduling.GetStudentBookingContextAsync(studentId, ct);
        var allRequests = await _requests.GetRequestsAsync(studentId, UserRole.Student, null, ct);
        var rescheduleRequests = allRequests.Where(r => r.RequestType == StudentRequestType.Reschedule).ToList();

        var upcoming = ctx.UpcomingSessions
            .Where(s => s.BookingStatus == SessionBookingStatus.Booked
                        && s.AttendanceStatus == AttendanceStatus.Pending
                        && new DateTimeOffset(s.SessionDate.ToDateTime(s.StartTime), nowIran.Offset) > nowIran)
            .OrderBy(s => s.SessionDate)
            .ThenBy(s => s.StartTime)
            .ToList();

        var vm = new RescheduleRequestPageViewModel
        {
            StudentContext = ctx,
            UpcomingSessions = upcoming,
            PreviousRescheduleRequests = rescheduleRequests,
            ActivePendingRequest = rescheduleRequests.FirstOrDefault(r => r.Status == StudentRequestStatus.PendingReview),
            TodayJalali = _jalali.FormatJalaliDate(today, persianDigits: false)
        };

        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> GetRescheduleWeek(int sessionId, CancellationToken ct = default)
    {
        var studentId = GetUserId();
        var session = await _scheduling.GetSessionDetailsAsync(sessionId, studentId, UserRole.Student, ct);
        if (session is null)
            return NotFound(new { success = false, message = "جلسه یافت نشد." });

        var today = _jalali.TodayIran();
        var days = new List<object>();

        for (var i = 0; i < 7; i++)
        {
            var d = today.AddDays(i);
            var jd = _jalali.ToJalali(d);
            var daySlots = await _requests.GetAvailableRescheduleSlotsAsync(studentId, sessionId, d, ct);

            days.Add(new
            {
                jalaliDate = jd.Formatted,
                jalaliDateFa = jd.FormattedPersianDigits,
                dayNumberFa = PersianTextHelper.ToPersianDigits(jd.Day),
                dayOfWeekName = jd.DayOfWeekName,
                monthName = jd.MonthName,
                isToday = d == today,
                slots = daySlots.Select(s => new
                {
                    teacherId = s.TeacherId,
                    teacherName = s.TeacherName,
                    isDifferentTeacher = s.TeacherId != session.TeacherId,
                    jalaliDate = jd.Formatted,
                    jalaliDateFa = s.JalaliDate,
                    dayOfWeekName = s.DayOfWeekName,
                    startTime = s.IntervalStart.ToString("HH:mm"),
                    startTimeFa = _jalali.FormatTime(s.IntervalStart),
                    actualClassEnd = s.ActualClassEnd.ToString("HH:mm"),
                    actualClassEndFa = _jalali.FormatTime(s.ActualClassEnd),
                    roomId = s.RoomId,
                    roomName = s.RoomName,
                    durationMinutes = s.DurationMinutes,
                    durationMinutesFa = PersianTextHelper.ToPersianDigits(s.DurationMinutes)
                })
            });
        }

        return Ok(new
        {
            success = true,
            durationMinutes = session.DurationMinutes,
            durationMinutesFa = PersianTextHelper.ToPersianDigits(session.DurationMinutes),
            days
        });
    }

    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> GetRescheduleSlots(int sessionId, string jalaliDate, CancellationToken ct)
    {
        var studentId = GetUserId();
        var session = await _scheduling.GetSessionDetailsAsync(sessionId, studentId, UserRole.Student, ct);
        if (session is null)
            return NotFound(new { success = false, message = "جلسه یافت نشد." });

        if (!_jalali.TryParseJalali(jalaliDate, out var date))
            return BadRequest(new { success = false, message = "فرمت تاریخ جلالی معتبر نیست." });

        if (date < _jalali.TodayIran())
            return Ok(new { success = true, slots = Array.Empty<object>(), message = "تاریخ پیشنهادی نمی‌تواند در گذشته باشد." });

        var slots = await _requests.GetAvailableRescheduleSlotsAsync(studentId, sessionId, date, ct);

        var dto = slots.Select(s => new
        {
            teacherId = s.TeacherId,
            teacherName = s.TeacherName,
            jalaliDate = _jalali.FormatJalaliDate(s.Date, persianDigits: false),
            jalaliDateFa = s.JalaliDate,
            dayOfWeekName = s.DayOfWeekName,
            startTime = s.IntervalStart.ToString("HH:mm"),
            endTime = s.IntervalEnd.ToString("HH:mm"),
            actualClassEnd = s.ActualClassEnd.ToString("HH:mm"),
            startTimeFa = _jalali.FormatTime(s.IntervalStart),
            endTimeFa = _jalali.FormatTime(s.IntervalEnd),
            actualClassEndFa = _jalali.FormatTime(s.ActualClassEnd),
            roomId = s.RoomId,
            roomName = s.RoomName,
            durationMinutes = s.DurationMinutes,
            durationMinutesFa = PersianTextHelper.ToPersianDigits(s.DurationMinutes)
        });

        return Ok(new { success = true, slots = dto });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> SubmitAbsence([FromBody] SubmitAbsenceRequestDto req, CancellationToken ct)
    {
        var res = await _requests.SubmitAuthorizedAbsenceRequestAsync(GetUserId(), req.SessionId, req.Reason, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> SubmitAbsenceBatch([FromBody] SubmitAbsenceRequestsBatchDto req, CancellationToken ct)
    {
        var res = await _requests.SubmitAuthorizedAbsenceRequestsAsync(GetUserId(), req.SessionIds ?? [], req.Reason, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> SubmitReschedule([FromBody] SubmitRescheduleRequestDto req, CancellationToken ct)
    {
        if (!_jalali.TryParseJalali(req.ProposedJalaliDate, out var proposedDate))
            return BadRequest(new { success = false, message = "تاریخ پیشنهادی معتبر نیست." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.ProposedStartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var proposedStart))
            return BadRequest(new { success = false, message = "ساعت پیشنهادی معتبر نیست." });

        var res = await _requests.SubmitRescheduleRequestAsync(
            GetUserId(), req.SessionId, req.ProposedTeacherId, proposedDate, proposedStart, req.ProposedRoomId, req.Reason, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> Cancel([FromBody] CancelStudentRequestDto req, CancellationToken ct)
    {
        var res = await _requests.CancelRequestAsync(GetUserId(), req.RequestId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Teacher")]
    public async Task<IActionResult> Review([FromBody] ReviewStudentRequestDto req, CancellationToken ct)
    {
        var res = await _requests.ReviewRequestAsync(GetUserId(), GetUserRole(), req.RequestId, req.Approve, req.ReviewerNotes, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    private int GetUserId()
        => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private UserRole GetUserRole()
        => Enum.TryParse<UserRole>(User.FindFirstValue(ClaimTypes.Role), out var r) ? r : UserRole.Student;
}
