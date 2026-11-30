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
public class CalendarController(
    ISchedulingService scheduling,
    IAttendanceService attendance,
    IJalaliDateService jalali) : Controller
{
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly IAttendanceService _attendance = attendance;
    private readonly IJalaliDateService _jalali = jalali;

    [HttpGet]
    public async Task<IActionResult> Index(string view = "week", string? date = null, CancellationToken ct = default)
    {
        var today = _jalali.TodayIran();
        var selected = _jalali.TryParseJalali(date, out var parsed) ? parsed : today;

        var vm = new CalendarPageViewModel
        {
            CurrentRole = GetUserRole(),
            CurrentUserId = GetUserId(),
            InitialView = view is "day" or "week" or "month" or "list" ? view : "week",
            TodayJalali = _jalali.FormatJalaliDate(today, persianDigits: false),
            SelectedJalaliDate = _jalali.FormatJalaliDate(selected, persianDigits: false),
            Filters = await _scheduling.GetFilterOptionsAsync(GetUserId(), GetUserRole(), ct)
        };
        return View(vm);
    }

    [HttpGet]
    public async Task<IActionResult> GetEvents(
        string view = "week",
        string? jalaliDate = null,
        int? teacherId = null,
        int? studentId = null,
        int? instrumentId = null,
        AttendanceStatus? status = null,
        SessionType? sessionType = null,
        CancellationToken ct = default)
    {
        var anchor = _jalali.TryParseJalali(jalaliDate, out var parsed) ? parsed : _jalali.TodayIran();
        var jAnchor = _jalali.ToJalali(anchor);
        var today = _jalali.TodayIran();

        DateOnly rangeStart;
        DateOnly rangeEnd;
        string periodTitle;

        if (view == "day")
        {
            rangeStart = anchor;
            rangeEnd = anchor;
            periodTitle = jAnchor.LongFormattedPersian;
        }
        else if (view == "month")
        {
            var monthStart = _jalali.GetStartOfPersianMonth(jAnchor.Year, jAnchor.Month);
            var monthEnd = _jalali.GetEndOfPersianMonth(jAnchor.Year, jAnchor.Month);
            rangeStart = monthStart;
            rangeEnd = monthEnd;
            periodTitle = $"{jAnchor.MonthName} {PersianTextHelper.ToPersianDigits(jAnchor.Year)}";
        }
        else if (view == "list")
        {
            rangeStart = anchor.AddDays(-7);
            rangeEnd = anchor.AddDays(30);
            periodTitle = $"فهرست کلاس‌ها از {_jalali.FormatJalaliDate(rangeStart)} تا {_jalali.FormatJalaliDate(rangeEnd)}";
        }
        else
        {
            rangeStart = _jalali.GetStartOfPersianWeek(anchor);
            rangeEnd = rangeStart.AddDays(6);
            var jStart = _jalali.ToJalali(rangeStart);
            var jEnd = _jalali.ToJalali(rangeEnd);
            periodTitle = $"هفته {PersianTextHelper.ToPersianDigits(jStart.Day)} {jStart.MonthName} تا {PersianTextHelper.ToPersianDigits(jEnd.Day)} {jEnd.MonthName} {PersianTextHelper.ToPersianDigits(jEnd.Year)}";
        }

        var sessions = await _scheduling.GetCalendarSessionsAsync(
            GetUserId(), GetUserRole(), rangeStart, rangeEnd, teacherId, studentId, instrumentId, status, sessionType, ct);

        var activeDates = sessions.Select(s => s.SessionDate).ToHashSet();

        var days = new List<object>();
        for (var d = rangeStart; d <= rangeEnd; d = d.AddDays(1))
        {
            if (!activeDates.Contains(d))
                continue;

            var jd = _jalali.ToJalali(d);
            days.Add(new
            {
                gregorianDate = d.ToString("yyyy-MM-dd"),
                jalaliDate = jd.Formatted,
                jalaliDateFa = jd.FormattedPersianDigits,
                dayNumberFa = PersianTextHelper.ToPersianDigits(jd.Day),
                dayOfWeekName = jd.DayOfWeekName,
                monthName = jd.MonthName,
                isCurrentMonth = jd.Month == jAnchor.Month && jd.Year == jAnchor.Year,
                isToday = d == today
            });
        }

        var events = sessions.Select(s => new
        {
            s.Id,
            s.TeacherId,
            s.TeacherName,
            s.StudentId,
            s.StudentName,
            s.RoomId,
            s.RoomName,
            s.InstrumentId,
            s.InstrumentName,
            jalaliDate = _jalali.FormatJalaliDate(s.SessionDate, persianDigits: false),
            jalaliDateFa = s.JalaliDate,
            s.DayOfWeekName,
            startTime = s.StartTime.ToString("HH:mm"),
            endTime = s.EndTime.ToString("HH:mm"),
            startTimeFa = _jalali.FormatTime(s.StartTime),
            endTimeFa = _jalali.FormatTime(s.EndTime),
            durationMinutesFa = PersianTextHelper.ToPersianDigits(s.DurationMinutes),
            s.DurationMinutes,
            sessionType = (int)s.SessionType,
            s.SessionTypeLabel,
            bookingStatus = (int)s.BookingStatus,
            s.BookingStatusLabel,
            attendanceStatus = (int)s.AttendanceStatus,
            s.AttendanceStatusLabel,
            s.AttendanceNotes,
            s.LastModifiedJalali,
            s.CanEditAttendance,
            s.CanReschedule
        });

        return Ok(new
        {
            success = true,
            view,
            anchorJalali = jAnchor.Formatted,
            anchorGregorian = anchor.ToString("yyyy-MM-dd"),
            todayJalali = _jalali.FormatJalaliDate(today, persianDigits: false),
            periodTitle,
            days,
            events
        });
    }

    [HttpGet]
    public async Task<IActionResult> GetWeeklyBoard(
        int? teacherId = null,
        int? studentId = null,
        int? instrumentId = null,
        CancellationToken ct = default)
    {
        var board = await _scheduling.GetWeeklyCalendarBoardAsync(
            GetUserId(), GetUserRole(), teacherId, studentId, instrumentId, ct);

        return Ok(new
        {
            success = board.Success,
            days = board.Days.Select(d => new
            {
                dayOfWeek = (int)d.DayOfWeek,
                d.DayOfWeekName,
                availabilityBlocks = d.AvailabilityBlocks.Select(b => new
                {
                    b.Id,
                    b.TeacherId,
                    b.TeacherName,
                    dayOfWeek = (int)b.DayOfWeek,
                    b.DayOfWeekName,
                    startTime = b.StartTime.ToString("HH:mm"),
                    endTime = b.EndTime.ToString("HH:mm"),
                    b.StartTimeFa,
                    b.EndTimeFa,
                    b.DurationMinutes,
                    b.DurationMinutesFa,
                    b.RoomId,
                    b.RoomName,
                    b.IsActive,
                    lessons = b.Lessons.Select(MapLessonJson)
                }),
                unmatchedLessons = d.UnmatchedLessons.Select(MapLessonJson)
            })
        });

        static object MapLessonJson(CalendarWeeklyLessonDto l) => new
        {
            l.WeeklyScheduleId,
            l.SessionId,
            l.TeacherAvailabilityId,
            l.TeacherId,
            l.TeacherName,
            l.StudentId,
            l.StudentName,
            l.InstrumentId,
            l.InstrumentName,
            l.RoomId,
            l.RoomName,
            dayOfWeek = (int)l.DayOfWeek,
            l.DayOfWeekName,
            startTime = l.StartTime.ToString("HH:mm"),
            endTime = l.EndTime.ToString("HH:mm"),
            l.StartTimeFa,
            l.EndTimeFa,
            l.DurationMinutes,
            l.DurationMinutesFa,
            l.LatestAttendanceStatus,
            l.LatestAttendanceStatusLabel,
            l.CanManage
        };
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Teacher")]
    public async Task<IActionResult> MoveWeeklySchedule([FromBody] MoveWeeklyScheduleRequestDto req, CancellationToken ct)
    {
        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.TargetStartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var targetTime))
            return BadRequest(new { success = false, message = "ساعت شروع مقصد نامعتبر است." });

        var res = await _scheduling.MoveWeeklyScheduleAsync(
            GetUserId(), GetUserRole(), req.WeeklyScheduleId, req.TargetDayOfWeek, targetTime, req.TargetRoomId, req.Reason, ct, req.SessionId);

        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet]
    public async Task<IActionResult> GetSessionDetails(int id, CancellationToken ct)
    {
        var details = await _scheduling.GetSessionDetailsAsync(id, GetUserId(), GetUserRole(), ct);
        if (details is null)
            return NotFound(new { success = false, message = "جلسه یافت نشد یا دسترسی مجاز نیست." });

        var history = await _attendance.GetSessionHistoryAsync(id, GetUserId(), GetUserRole(), ct);
        return Ok(new
        {
            success = true,
            session = new
            {
                details.Id,
                details.TeacherId,
                details.TeacherName,
                details.StudentId,
                details.StudentName,
                details.RoomId,
                details.RoomName,
                details.InstrumentId,
                details.InstrumentName,
                jalaliDate = details.JalaliDate,
                jalaliDateEn = _jalali.FormatJalaliDate(details.SessionDate, persianDigits: false),
                details.DayOfWeekName,
                startTime = details.StartTime.ToString("HH:mm"),
                endTime = details.EndTime.ToString("HH:mm"),
                startTimeFa = _jalali.FormatTime(details.StartTime),
                endTimeFa = _jalali.FormatTime(details.EndTime),
                details.DurationMinutes,
                details.SessionTypeLabel,
                details.BookingStatus,
                details.BookingStatusLabel,
                attendanceStatus = (int)details.AttendanceStatus,
                details.AttendanceStatusLabel,
                details.AttendanceNotes,
                details.LastModifiedJalali,
                details.CanEditAttendance,
                details.CanReschedule
            },
            history
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Teacher")]
    public async Task<IActionResult> Reschedule([FromBody] MoveSessionRequestDto req, CancellationToken ct)
    {
        if (!_jalali.TryParseJalali(req.TargetJalaliDate, out var targetDate))
            return BadRequest(new { success = false, message = "تاریخ مقصد نامعتبر است." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.TargetStartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var targetTime))
            return BadRequest(new { success = false, message = "ساعت شروع مقصد نامعتبر است." });

        var res = await _scheduling.RescheduleSessionAsync(
            GetUserId(), GetUserRole(), req.SessionId, targetDate, targetTime, req.TargetRoomId, req.Reason, requireTeacherAvailability: true, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Teacher")]
    public async Task<IActionResult> CreateOpenSession([FromBody] CreateOpenSessionRequestDto req, CancellationToken ct)
    {
        if (!_jalali.TryParseJalali(req.JalaliDate, out var date))
            return BadRequest(new { success = false, message = "تاریخ انتخاب‌شده معتبر نیست." });

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
            return BadRequest(new { success = false, message = "ساعت شروع معتبر نیست." });

        var teacherId = GetUserRole() == UserRole.Admin && req.TeacherId.HasValue ? req.TeacherId.Value : GetUserId();
        var res = await _scheduling.CreateOpenSessionAsync(
            GetUserId(), GetUserRole(), teacherId, date, startTime, req.DurationMinutes, req.RoomId, req.InstrumentId, req.SessionType, req.OriginalSessionId, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Teacher")]
    public async Task<IActionResult> AssignStudent([FromBody] AssignStudentRequestDto req, CancellationToken ct)
    {
        var res = await _scheduling.AssignStudentToSessionAsync(GetUserId(), GetUserRole(), req.SessionId, req.StudentId, req.SessionType, req.OriginalSessionId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "Admin,Teacher")]
    public async Task<IActionResult> RemoveStudent([FromBody] RemoveStudentRequestDto req, CancellationToken ct)
    {
        var res = await _scheduling.RemoveStudentFromSessionAsync(GetUserId(), GetUserRole(), req.SessionId, req.Reason, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    private int GetUserId()
        => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private UserRole GetUserRole()
        => Enum.TryParse<UserRole>(User.FindFirstValue(ClaimTypes.Role), out var r) ? r : UserRole.Student;
}

public record MoveWeeklyScheduleRequestDto(
    int WeeklyScheduleId,
    DayOfWeek TargetDayOfWeek,
    string TargetStartTime,
    int? TargetRoomId = null,
    string? Reason = null,
    int? SessionId = null);
