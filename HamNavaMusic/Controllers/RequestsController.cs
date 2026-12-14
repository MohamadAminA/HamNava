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
            PreviousAbsenceRequests = allRequests
                .Where(r => r.RequestType == StudentRequestType.AuthorizedAbsence)
                .OrderByDescending(r => r.OriginalSessionDate)
                .ThenByDescending(r => r.OriginalStartTime)
                .ThenByDescending(r => r.Id)
                .ToList(),
            TodayJalali = _jalali.FormatJalaliDate(today, persianDigits: false)
        };

        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> Reschedule(int? sessionId = null, CancellationToken ct = default)
    {
        var studentId = GetUserId();
        var today = _jalali.TodayIran();
        var ctx = await _scheduling.GetStudentBookingContextAsync(studentId, ct);
        var makeupClasses = await _requests.GetStudentMakeupClassesAsync(studentId, ct);

        var vm = new RescheduleRequestPageViewModel
        {
            StudentContext = ctx,
            MakeupClasses = makeupClasses,
            HasActiveEnrollment = ctx.HasActiveEnrollment,
            TeacherId = ctx.TeacherId ?? 0,
            TeacherName = ctx.TeacherName,
            InstrumentName = ctx.InstrumentName,
            DurationMinutes = ctx.DurationMinutes > 0 ? ctx.DurationMinutes : 20,
            TodayJalali = _jalali.FormatJalaliDate(today, persianDigits: false)
        };

        return View(vm);
    }

    [HttpGet]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> GetRescheduleWeek(int? sessionId = null, string? jalaliDate = null, CancellationToken ct = default)
    {
        var studentId = GetUserId();
        var ctx = await _scheduling.GetStudentBookingContextAsync(studentId, ct);
        if (!ctx.HasActiveEnrollment)
            return NotFound(new { success = false, message = "ثبت‌نام فعالی برای شما یافت نشد." });

        var today = _jalali.TodayIran();
        var currentWeekStart = _jalali.GetStartOfPersianWeek(today);
        var minWeekStart = currentWeekStart;

        Task<List<RescheduleAvailableSlotDto>> GetSlotsForDateAsync(DateOnly d)
            => sessionId.HasValue && sessionId.Value != 0
                ? _requests.GetAvailableRescheduleSlotsAsync(studentId, sessionId.Value, d, ownTeacherOnly: true, ct)
                : _requests.GetAvailableMakeupSlotsAsync(studentId, d, ct);

        if (today >= currentWeekStart.AddDays(6))
        {
            minWeekStart = currentWeekStart.AddDays(7);
        }
        else if (today == currentWeekStart.AddDays(5))
        {
            var fridaySlots = await GetSlotsForDateAsync(currentWeekStart.AddDays(6));
            if (fridaySlots.Count == 0)
                minWeekStart = currentWeekStart.AddDays(7);
        }

        var anchor = _jalali.TryParseJalali(jalaliDate, out var parsed) ? parsed : minWeekStart;
        var weekStart = _jalali.GetStartOfPersianWeek(anchor);
        if (weekStart < minWeekStart)
            weekStart = minWeekStart;

        var days = new List<object>();
        var lastShownDate = weekStart.AddDays(5);

        for (var i = 0; i < 7; i++)
        {
            var d = weekStart.AddDays(i);
            var isPastOrToday = d <= today;
            var daySlots = isPastOrToday ? [] : await GetSlotsForDateAsync(d);

            if (i == 6 && daySlots.Count == 0)
                continue;

            if (i == 6)
                lastShownDate = d;

            var jd = _jalali.ToJalali(d);

            days.Add(new
            {
                jalaliDate = jd.Formatted,
                jalaliDateFa = jd.FormattedPersianDigits,
                dayNumberFa = PersianTextHelper.ToPersianDigits(jd.Day),
                dayOfWeekName = jd.DayOfWeekName,
                monthName = jd.MonthName,
                isToday = d == today,
                isPastOrToday,
                isSelectable = !isPastOrToday,
                slots = daySlots.Select(s => new
                {
                    teacherId = s.TeacherId,
                    teacherName = s.TeacherName,
                    jalaliDate = jd.Formatted,
                    jalaliDateFa = jd.FormattedPersianDigits,
                    dayOfWeekName = s.DayOfWeekName,
                    startTime = s.IntervalStart.ToString("HH:mm"),
                    startTimeFa = _jalali.FormatTime(s.IntervalStart),
                    actualClassEnd = s.ActualClassEnd.ToString("HH:mm"),
                    actualClassEndFa = _jalali.FormatTime(s.ActualClassEnd),
                    timeRangeFa = $"{_jalali.FormatTime(s.IntervalStart)} تا {_jalali.FormatTime(s.ActualClassEnd)}",
                    roomId = s.RoomId,
                    roomName = s.RoomName,
                    durationMinutes = s.DurationMinutes,
                    durationMinutesFa = PersianTextHelper.ToPersianDigits(s.DurationMinutes)
                })
            });
        }

        var jStart = _jalali.ToJalali(weekStart);
        var jEnd = _jalali.ToJalali(lastShownDate);
        var weekTitle = $"هفته {PersianTextHelper.ToPersianDigits(jStart.Day)} {jStart.MonthName} تا {PersianTextHelper.ToPersianDigits(jEnd.Day)} {jEnd.MonthName} {PersianTextHelper.ToPersianDigits(jEnd.Year)}";
        var duration = ctx.DurationMinutes > 0 ? ctx.DurationMinutes : 20;

        return Ok(new
        {
            success = true,
            durationMinutes = duration,
            durationMinutesFa = PersianTextHelper.ToPersianDigits(duration),
            weekTitle,
            weekStartJalali = _jalali.FormatJalaliDate(weekStart, persianDigits: false),
            prevWeekJalali = _jalali.FormatJalaliDate(weekStart.AddDays(-7), persianDigits: false),
            nextWeekJalali = _jalali.FormatJalaliDate(weekStart.AddDays(7), persianDigits: false),
            canGoPrevWeek = weekStart > minWeekStart,
            days
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> BookMakeup([FromBody] BookMakeupRequestDto req, CancellationToken ct)
    {
        if (!_jalali.TryParseJalali(req.ProposedJalaliDate, out var proposedDate))
            return BadRequest(new { success = false, message = "تاریخ انتخاب‌شده معتبر نیست." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.ProposedStartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var proposedStart))
            return BadRequest(new { success = false, message = "ساعت انتخاب‌شده معتبر نیست." });

        var res = await _requests.BookMakeupClassAsync(
            GetUserId(), proposedDate, proposedStart, req.ProposedRoomId, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = nameof(UserRole.Student))]
    public async Task<IActionResult> CancelMakeup([FromBody] CancelMakeupRequestDto req, CancellationToken ct)
    {
        var res = await _requests.CancelMakeupClassAsync(GetUserId(), req.SessionId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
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
            return BadRequest(new { success = false, message = "فرمت تاریخ معتبر نیست." });

        if (date <= _jalali.TodayIran())
            return Ok(new { success = true, slots = Array.Empty<object>(), message = "تنها روزهای آینده قابل انتخاب هستند." });

        var slots = await _requests.GetAvailableRescheduleSlotsAsync(studentId, sessionId, date, ownTeacherOnly: true, ct);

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
