using System.ComponentModel.DataAnnotations;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Application.ViewModels;

public class AccountSettingsViewModel
{
    [Required(ErrorMessage = "شماره موبایل الزامی است.")]
    [MaxLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    public string SavedPhoneNumber { get; set; } = string.Empty;
    public string? SavedEmail { get; set; }
    public bool CanEditBankInfo { get; set; }
    public string RoleDisplayName { get; set; } = string.Empty;
    public string ReferralCode { get; set; } = string.Empty;
    public string? ProfileImagePath { get; set; }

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

    [MaxLength(16)]
    public string? BirthDateJalali { get; set; }

    [MaxLength(20)]
    public string? BankCardNumber { get; set; }

    [MaxLength(34)]
    public string? BankIban { get; set; }

    [MaxLength(150)]
    public string? BankAccountHolderName { get; set; }
}

public class AdminSettingsPageViewModel
{
    public AcademySetting Settings { get; set; } = new();
    public string ActiveTab { get; set; } = "general";
    public List<EnrollmentPlanDto> Plans { get; set; } = [];
    public List<User> Teachers { get; set; } = [];
    public List<TeacherPlanPricingOverrideDto> TeacherOverrides { get; set; } = [];
    public int? SelectedTeacherId { get; set; }
    public List<User> ReferrerUsers { get; set; } = [];
}

public class AdminStudentsPageViewModel
{
    public List<User> Students { get; set; } = [];
    public List<User> Teachers { get; set; } = [];
    public List<Instrument> Instruments { get; set; } = [];
    public List<AdminEnrollmentListItemDto> Enrollments { get; set; } = [];
    public List<EnrollmentPlanDto> Plans { get; set; } = [];
    public Dictionary<int, List<int>> TeacherInstrumentIds { get; set; } = [];
    public AcademySetting Settings { get; set; } = new();
    public string TodayJalali { get; set; } = string.Empty;
}

public class StudentEnrollmentPageViewModel
{
    public List<User> Teachers { get; set; } = [];
    public List<Instrument> Instruments { get; set; } = [];
    public Dictionary<int, List<int>> TeacherInstrumentIds { get; set; } = [];
    public Dictionary<int, List<DayOfWeek>> TeacherAvailableDays { get; set; } = [];
    public List<ResolvedTeacherPlanDto> InitialPlans { get; set; } = [];
    public int? SelectedTeacherId { get; set; }
    public int? SelectedInstrumentId { get; set; }
    public int? SelectedPlanId { get; set; }
    public int? SelectedPaymentType { get; set; }
    public string TodayJalali { get; set; } = string.Empty;
    public AdminEnrollmentListItemDto? CurrentEnrollment { get; set; }
    public StudentEnrollInitContextDto? TermContext { get; set; }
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
    public List<EnrollmentPaymentItemDto> EnrollmentPayments { get; set; } = [];
    public List<StudentBalanceSummaryDto> StudentBalances { get; set; } = [];
    public decimal TeacherTotal { get; set; }
    public decimal AcademyTotal { get; set; }
    public decimal ReferrerTotal { get; set; }
    public decimal NetTotal { get; set; }
    public decimal TotalTeachersPayable { get; set; }
    public decimal TotalEnrolledTuition { get; set; }
    public decimal TotalCollectedTuition { get; set; }
    public decimal TotalStudentOutstandingBalance { get; set; }
    public decimal TotalDiscountsGranted { get; set; }
    public List<TermOrderReviewItemDto> CardReceipts { get; set; } = [];
    public List<User> Students { get; set; } = [];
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
    public CalendarSessionDto? TargetSession { get; set; }
    public List<MakeupClassItemDto> MakeupClasses { get; set; } = [];
    public bool HasActiveEnrollment { get; set; }
    public int TeacherId { get; set; }
    public string? TeacherName { get; set; }
    public string? InstrumentName { get; set; }
    public int DurationMinutes { get; set; } = 20;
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

public record BookMakeupRequestDto(
    string ProposedJalaliDate,
    string ProposedStartTime,
    int? ProposedRoomId);

public record CancelMakeupRequestDto(int SessionId);

public record TeacherAddMakeupRequestDto(
    int StudentId,
    string JalaliDate,
    string StartTime,
    int? DurationMinutes,
    int? RoomId);

public record TeacherDeleteMakeupRequestDto(int SessionId);

public record ReviewStudentRequestDto(int RequestId, bool Approve, string? ReviewerNotes);

public class HomePageViewModel
{
    public List<ResolvedTeacherPlanDto> Plans { get; set; } = [];
    public int? SelectedTeacherId { get; set; }
    public string? SelectedTeacherName { get; set; }
    public List<LookupItemDto> TeachersWithOverrides { get; set; } = [];
    public bool HasTeacherSpecificPricing => TeachersWithOverrides.Count > 0;
    public string UpfrontTabLabel { get; set; } = "پرداخت سه‌ماهه";
    public string MonthlyTabLabel { get; set; } = "پرداخت ماهانه";
    public bool HasMultipleUpfrontPeriods { get; set; }

    public PublicSiteSetting SiteSetting { get; set; } = new();
    public List<PublicContentItem> WorldItems { get; set; } = [];
    public List<PublicContentItem> TeacherItems { get; set; } = [];
    public List<PublicContentItem> StudentItems { get; set; } = [];
    public List<PublicContentItem> BlogItems { get; set; } = [];
    public List<PublicContentItem> PromoBanners { get; set; } = [];
}

public class ContactChangeOtpRequestViewModel
{
    [Required]
    public string Channel { get; set; } = string.Empty;

    [Required]
    public string Target { get; set; } = string.Empty;
}

public class ContactChangeOtpVerifyViewModel
{
    [Required]
    public string Channel { get; set; } = string.Empty;

    [Required]
    public string Target { get; set; } = string.Empty;

    [Required]
    public string Code { get; set; } = string.Empty;
}
