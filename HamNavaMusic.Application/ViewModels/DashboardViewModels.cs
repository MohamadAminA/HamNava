using System.ComponentModel.DataAnnotations;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Application.ViewModels;

public class AccountSettingsViewModel
{
    public string PhoneNumber { get; set; } = string.Empty;
    public string RoleDisplayName { get; set; } = string.Empty;
    public string ReferralCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام الزامی است.")]
    [MaxLength(100)]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [MaxLength(100)]
    public string LastName { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "فرمت ایمیل معتبر نیست.")]
    [MaxLength(200)]
    public string? Email { get; set; }

    public Gender Gender { get; set; }

    [MaxLength(300)]
    public string? Bio { get; set; }
}

public class AdminStudentsPageViewModel
{
    public List<User> Students { get; set; } = [];
    public List<User> Teachers { get; set; } = [];
    public List<Instrument> Instruments { get; set; } = [];
    public List<AdminEnrollmentListItemDto> Enrollments { get; set; } = [];
    public AcademySetting Settings { get; set; } = new();
}

public class AdminTeachersPageViewModel
{
    public List<User> Teachers { get; set; } = [];
    public List<Room> Rooms { get; set; } = [];
    public List<Instrument> Instruments { get; set; } = [];
    public Dictionary<int, List<int>> TeacherInstrumentIds { get; set; } = [];
}

public class AdminFinancePageViewModel
{
    public List<FinancialTransactionItemDto> Transactions { get; set; } = [];
    public List<TeacherBalanceSummaryDto> TeacherBalances { get; set; } = [];
    public List<TeacherPayoutItemDto> TeacherPayouts { get; set; } = [];
    public decimal TeacherTotal { get; set; }
    public decimal AcademyTotal { get; set; }
    public decimal ReferrerTotal { get; set; }
    public decimal NetTotal { get; set; }
    public decimal TotalTeachersPayable { get; set; }
}

public record RecordTeacherPayoutRequestDto(
    int TeacherId,
    decimal? Amount,
    bool FullSettlement,
    string? Description);

public class CalendarPageViewModel
{
    public UserRole CurrentRole { get; set; }
    public int CurrentUserId { get; set; }
    public string InitialView { get; set; } = "week";
    public string TodayJalali { get; set; } = string.Empty;
    public string SelectedJalaliDate { get; set; } = string.Empty;
    public CalendarFilterOptionsDto Filters { get; set; } = new([], [], [], []);
}

public class AvailabilityPageViewModel
{
    public UserRole CurrentRole { get; set; }
    public int SelectedTeacherId { get; set; }
    public List<LookupItemDto> Teachers { get; set; } = [];
    public List<LookupItemDto> Rooms { get; set; } = [];
    public List<AvailabilityRuleDto> Rules { get; set; } = [];
    public List<AvailabilityExceptionDto> Exceptions { get; set; } = [];
    public string TodayJalali { get; set; } = string.Empty;
}

public class AttendancePageViewModel
{
    public UserRole CurrentRole { get; set; }
    public string Scope { get; set; } = "all";
    public bool OnlyUnrecorded { get; set; }
    public int? TeacherIdFilter { get; set; }
    public int? StudentIdFilter { get; set; }
    public AttendanceStatus? StatusFilter { get; set; }
    public CalendarFilterOptionsDto Filters { get; set; } = new([], [], [], []);
    public List<AttendanceSessionItemDto> Sessions { get; set; } = [];
}

public class RequestsPageViewModel
{
    public UserRole CurrentRole { get; set; }
    public List<StudentRequestItemDto> Requests { get; set; } = [];
    public StudentBookingContextDto? StudentContext { get; set; }
    public List<CalendarSessionDto> EligibleSessionsForRequest { get; set; } = [];
    public string TodayJalali { get; set; } = string.Empty;
}

public class AbsenceRequestPageViewModel
{
    public StudentBookingContextDto? StudentContext { get; set; }
    public List<AbsenceEligibleSessionDto> NextMonthSessions { get; set; } = [];
    public List<StudentRequestItemDto> PreviousAbsenceRequests { get; set; } = [];
    public string TodayJalali { get; set; } = string.Empty;
    public int AbsenceNoticeDeadlineHours { get; set; } = 24;
}

public class RescheduleRequestPageViewModel
{
    public StudentBookingContextDto? StudentContext { get; set; }
    public List<CalendarSessionDto> UpcomingSessions { get; set; } = [];
    public List<StudentRequestItemDto> PreviousRescheduleRequests { get; set; } = [];
    public StudentRequestItemDto? ActivePendingRequest { get; set; }
    public string TodayJalali { get; set; } = string.Empty;
}

// JSON AJAX Request DTOs
public record MoveSessionRequestDto(
    int SessionId,
    string TargetJalaliDate,
    string TargetStartTime,
    int? TargetRoomId,
    string? Reason);

public record CreateOpenSessionRequestDto(
    int? TeacherId,
    string JalaliDate,
    string StartTime,
    int DurationMinutes,
    int? RoomId,
    int? InstrumentId,
    SessionType SessionType = SessionType.Regular,
    int? OriginalSessionId = null);

public record AssignStudentRequestDto(
    int SessionId,
    int StudentId,
    SessionType? SessionType = null,
    int? OriginalSessionId = null);

public record RemoveStudentRequestDto(int SessionId, string? Reason);

public record RecordAttendanceRequestDto(
    int SessionId,
    AttendanceStatus NewStatus,
    string? Reason,
    string? Notes);

public record SaveAvailabilityRuleRequestDto(
    int? RuleId,
    int? TeacherId,
    DayOfWeek DayOfWeek,
    string StartTime,
    string EndTime,
    int DurationMinutes,
    int? RoomId,
    bool IsActive,
    string? EffectiveStartJalali,
    string? EffectiveEndJalali);

public record SaveAvailabilityIntervalItemDto(
    string StartTime,
    string EndTime,
    int DurationMinutes,
    int? RoomId);

public record SaveAvailabilityRulesBatchDto(
    int? TeacherId,
    DayOfWeek DayOfWeek,
    string? EffectiveStartJalali,
    string? EffectiveEndJalali,
    List<SaveAvailabilityIntervalItemDto> Intervals);

public record ToggleOrDeleteRuleDto(int RuleId);

public record AddAvailabilityExceptionRequestDto(
    int? TeacherId,
    string ExceptionJalaliDate,
    AvailabilityExceptionType ExceptionType,
    string? StartTime,
    string? EndTime,
    int? RoomId,
    string? Description);

public record DeleteExceptionDto(int ExceptionId);

public record BookSlotRequestDto(string JalaliDate, string StartTime, int? RoomId);

public record RegisterWeeklyScheduleRequestDto(string JalaliDate, string StartTime, int? RoomId);

public record SubmitAbsenceRequestDto(int SessionId, string? Reason);

public record SubmitAbsenceRequestsBatchDto(List<int> SessionIds, string? Reason);

public record SubmitRescheduleRequestDto(
    int SessionId,
    string ProposedJalaliDate,
    string ProposedStartTime,
    int? ProposedRoomId,
    string? Reason,
    int? ProposedTeacherId = null);

public record CancelStudentRequestDto(int RequestId);

public record ReviewStudentRequestDto(int RequestId, bool Approve, string? ReviewerNotes);
