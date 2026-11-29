using System.Globalization;
using System.Security.Claims;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Controllers;

[Authorize(Roles = "Admin,Teacher")]
public class AvailabilityController(
    ITeacherAvailabilityService availability,
    ISchedulingService scheduling,
    IJalaliDateService jalali) : Controller
{
    private readonly ITeacherAvailabilityService _availability = availability;
    private readonly ISchedulingService _scheduling = scheduling;
    private readonly IJalaliDateService _jalali = jalali;

    [HttpGet]
    public async Task<IActionResult> Index(int? teacherId = null, CancellationToken ct = default)
    {
        var role = GetUserRole();
        var currentUserId = GetUserId();
        var filters = await _scheduling.GetFilterOptionsAsync(currentUserId, role, ct);

        var targetTeacherId = role == UserRole.Admin
            ? (teacherId ?? filters.Teachers.FirstOrDefault()?.Id ?? 0)
            : currentUserId;

        var vm = new AvailabilityPageViewModel
        {
            CurrentRole = role,
            SelectedTeacherId = targetTeacherId,
            Teachers = filters.Teachers,
            Rooms = filters.Rooms,
            Rules = targetTeacherId > 0 ? await _availability.GetRulesAsync(targetTeacherId, ct) : [],
            Exceptions = targetTeacherId > 0 ? await _availability.GetExceptionsAsync(targetTeacherId, ct) : [],
            TodayJalali = _jalali.FormatJalaliDate(_jalali.TodayIran(), persianDigits: false)
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRule([FromBody] SaveAvailabilityRuleRequestDto req, CancellationToken ct)
    {
        var role = GetUserRole();
        var currentUserId = GetUserId();
        var teacherId = role == UserRole.Admin && req.TeacherId.HasValue ? req.TeacherId.Value : currentUserId;

        if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime) ||
            !TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.EndTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var endTime))
        {
            return BadRequest(new { success = false, message = "فرمت ساعت شروع یا پایان نامعتبر است (مثال 14:00)." });
        }

        DateOnly? effStart = null;
        DateOnly? effEnd = null;
        if (!string.IsNullOrWhiteSpace(req.EffectiveStartJalali))
        {
            if (!_jalali.TryParseJalali(req.EffectiveStartJalali, out var parsedStart))
                return BadRequest(new { success = false, message = "تاریخ شروع اعتبار نامعتبر است." });
            effStart = parsedStart;
        }
        if (!string.IsNullOrWhiteSpace(req.EffectiveEndJalali))
        {
            if (!_jalali.TryParseJalali(req.EffectiveEndJalali, out var parsedEnd))
                return BadRequest(new { success = false, message = "تاریخ پایان اعتبار نامعتبر است." });
            effEnd = parsedEnd;
        }

        var res = await _availability.SaveRuleAsync(
            currentUserId, role, teacherId, req.RuleId, req.DayOfWeek, startTime, endTime,
            req.DurationMinutes, req.RoomId, req.IsActive, effStart, effEnd, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRulesBatch([FromBody] SaveAvailabilityRulesBatchDto req, CancellationToken ct)
    {
        var role = GetUserRole();
        var currentUserId = GetUserId();
        var teacherId = role == UserRole.Admin && req.TeacherId.HasValue ? req.TeacherId.Value : currentUserId;

        if (req.Intervals is null || req.Intervals.Count == 0)
            return BadRequest(new { success = false, message = "لطفاً حداقل یک بازه زمانی اضافه کنید." });

        DateOnly? effStart = null;
        DateOnly? effEnd = null;
        if (!string.IsNullOrWhiteSpace(req.EffectiveStartJalali))
        {
            if (!_jalali.TryParseJalali(req.EffectiveStartJalali, out var parsedStart))
                return BadRequest(new { success = false, message = "تاریخ شروع دوره هفتگی نامعتبر است." });
            effStart = parsedStart;
        }
        if (!string.IsNullOrWhiteSpace(req.EffectiveEndJalali))
        {
            if (!_jalali.TryParseJalali(req.EffectiveEndJalali, out var parsedEnd))
                return BadRequest(new { success = false, message = "تاریخ پایان دوره هفتگی نامعتبر است." });
            effEnd = parsedEnd;
        }

        var savedCount = 0;
        foreach (var item in req.Intervals)
        {
            if (!TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(item.StartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime) ||
                !TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(item.EndTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var endTime))
            {
                return BadRequest(new { success = false, message = "فرمت ساعت شروع یا پایان در یکی از بازه‌ها نامعتبر است." });
            }

            var res = await _availability.SaveRuleAsync(
                currentUserId, role, teacherId, null, req.DayOfWeek, startTime, endTime,
                item.DurationMinutes, item.RoomId, true, effStart, effEnd, ct);

            if (!res.Success)
                return BadRequest(new { success = false, message = res.Message });

            savedCount++;
        }

        return Ok(new
        {
            success = true,
            message = $"{PersianTextHelper.ToPersianDigits(savedCount)} بازه زمانی هفتگی با موفقیت ثبت شد."
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleRule([FromBody] ToggleOrDeleteRuleDto req, CancellationToken ct)
    {
        var res = await _availability.ToggleRuleActiveAsync(GetUserId(), GetUserRole(), req.RuleId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRule([FromBody] ToggleOrDeleteRuleDto req, CancellationToken ct)
    {
        var res = await _availability.DeleteRuleAsync(GetUserId(), GetUserRole(), req.RuleId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddException([FromBody] AddAvailabilityExceptionRequestDto req, CancellationToken ct)
    {
        var role = GetUserRole();
        var currentUserId = GetUserId();
        var teacherId = role == UserRole.Admin && req.TeacherId.HasValue ? req.TeacherId.Value : currentUserId;

        if (!_jalali.TryParseJalali(req.ExceptionJalaliDate, out var exDate))
            return BadRequest(new { success = false, message = "تاریخ استثنا معتبر نیست." });

        TimeOnly? start = null;
        TimeOnly? end = null;
        if (!string.IsNullOrWhiteSpace(req.StartTime) && TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.StartTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var s))
            start = s;
        if (!string.IsNullOrWhiteSpace(req.EndTime) && TimeOnly.TryParseExact(PhoneNumberNormalizer.ToEnglishDigits(req.EndTime), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var e))
            end = e;

        var res = await _availability.AddExceptionAsync(
            currentUserId, role, teacherId, exDate, req.ExceptionType, start, end, req.RoomId, req.Description, ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteException([FromBody] DeleteExceptionDto req, CancellationToken ct)
    {
        var res = await _availability.DeleteExceptionAsync(GetUserId(), GetUserRole(), req.ExceptionId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpGet]
    public async Task<IActionResult> PreviewSlots(int? teacherId, string jalaliDate, CancellationToken ct)
    {
        var role = GetUserRole();
        var currentUserId = GetUserId();
        var targetTeacherId = role == UserRole.Admin && teacherId.HasValue ? teacherId.Value : currentUserId;

        if (!_jalali.TryParseJalali(jalaliDate, out var date))
            return BadRequest(new { success = false, message = "تاریخ معتبر نیست." });

        var slots = await _availability.GenerateBookableSlotsAsync(targetTeacherId, date, null, null, includeBooked: true, ct);
        var dto = slots.Select(s => new
        {
            s.JalaliDate,
            s.DayOfWeekName,
            startTimeFa = _jalali.FormatTime(s.StartTime),
            endTimeFa = _jalali.FormatTime(s.EndTime),
            s.DurationMinutes,
            s.RoomName,
            s.IsBooked,
            s.BookedStudentName
        });
        return Ok(new { success = true, slots = dto });
    }

    private int GetUserId()
        => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    private UserRole GetUserRole()
        => Enum.TryParse<UserRole>(User.FindFirstValue(ClaimTypes.Role), out var r) ? r : UserRole.Teacher;
}
