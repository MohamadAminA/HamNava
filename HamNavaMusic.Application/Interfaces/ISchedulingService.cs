using System.Data;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Application.Interfaces;

public record CalendarSessionDto(
    int Id,
    int TeacherId,
    string TeacherName,
    int? StudentId,
    string? StudentName,
    int? EnrollmentId,
    int? RoomId,
    string? RoomName,
    int? InstrumentId,
    string? InstrumentName,
    DateOnly SessionDate,
    string JalaliDate,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int DurationMinutes,
    SessionType SessionType,
    string SessionTypeLabel,
    SessionBookingStatus BookingStatus,
    string BookingStatusLabel,
    AttendanceStatus AttendanceStatus,
    string AttendanceStatusLabel,
    int? OriginalSessionId,
    string? AttendanceNotes,
    string LastModifiedJalali,
    bool CanEditAttendance,
    bool CanReschedule);

public record CalendarFilterOptionsDto(
    List<LookupItemDto> Teachers,
    List<LookupItemDto> Students,
    List<LookupItemDto> Instruments,
    List<LookupItemDto> Rooms);

public record LookupItemDto(int Id, string Name, string? Extra = null);

public record StudentBookingContextDto(
    bool HasActiveEnrollment,
    int? EnrollmentId,
    int? TeacherId,
    string? TeacherName,
    int? InstrumentId,
    string? InstrumentName,
    int RemainingSessions,
    int MaxAuthorizedAbsences,
    int UsedAuthorizedAbsences,
    int MaxReschedules,
    int UsedReschedules,
    List<CalendarSessionDto> UpcomingSessions,
    string? PlanName = null,
    int DurationMinutes = 20,
    decimal SessionFee = 0m,
    decimal TotalAmount = 0m,
    decimal PaidAmount = 0m);

public record ClassTimeBookingResult(
    bool Success,
    bool IsConflict,
    string Message,
    int? SessionId = null,
    DateOnly? SessionDate = null,
    TimeOnly? StartTime = null,
    TimeOnly? EndTime = null);

public record StudentDaySlotsResponseDto(
    bool Success,
    bool HasAssignedTeacher,
    string DateIso,
    string DateLongFa,
    string? Message,
    List<TwentyMinuteSlotViewModel> Slots);

public record ActiveWeeklyScheduleDto(
    int Id,
    int TeacherId,
    string TeacherName,
    string InstrumentName,
    DayOfWeek DayOfWeek,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int DurationMinutes,
    DateOnly StartDate,
    string StartDateJalali,
    string? RoomName);

public record WeeklySelectTimeSlotDto(
    int TeacherId,
    string TeacherName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string StartTimeFa,
    string EndTimeFa,
    int DurationMinutes,
    int? RoomId,
    string? RoomName,
    int? TeacherAvailabilityId);

public record WeeklySelectTimeDayDto(
    DateOnly Date,
    string JalaliDate,
    string JalaliDateFa,
    string DayNumberFa,
    string DayOfWeekName,
    string MonthName,
    bool IsToday,
    bool IsPast,
    bool IsSelectable,
    string? UnavailableReason,
    List<WeeklySelectTimeSlotDto> Slots);

public record WeeklySelectTimeWeekResponseDto(
    bool Success,
    bool HasActiveEnrollment,
    int? TeacherId,
    string? TeacherName,
    int? InstrumentId,
    string? InstrumentName,
    int RemainingSessions,
    ActiveWeeklyScheduleDto? ActiveSchedule,
    string WeekTitle,
    string AnchorJalali,
    string TodayJalali,
    string PrevWeekJalali,
    string NextWeekJalali,
    bool CanGoPrevWeek,
    List<WeeklySelectTimeDayDto> Days,
    string? PlanName = null,
    int DurationMinutes = 20,
    decimal SessionFee = 0m,
    string? PaymentTypeLabel = null,
    decimal TotalAmount = 0m,
    decimal PaidAmount = 0m);

public record CalendarWeeklyLessonDto(
    int WeeklyScheduleId,
    int? SessionId,
    int? TeacherAvailabilityId,
    int TeacherId,
    string TeacherName,
    int StudentId,
    string StudentName,
    int? InstrumentId,
    string? InstrumentName,
    int? RoomId,
    string? RoomName,
    DayOfWeek DayOfWeek,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string StartTimeFa,
    string EndTimeFa,
    int DurationMinutes,
    string DurationMinutesFa,
    int LatestAttendanceStatus,
    string LatestAttendanceStatusLabel,
    bool CanManage);

public record CalendarAvailabilityBlockDto(
    int Id,
    int TeacherId,
    string TeacherName,
    DayOfWeek DayOfWeek,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string StartTimeFa,
    string EndTimeFa,
    int DurationMinutes,
    string DurationMinutesFa,
    int? RoomId,
    string? RoomName,
    bool IsActive,
    List<CalendarWeeklyLessonDto> Lessons);

public record CalendarWeekdayColumnDto(
    DayOfWeek DayOfWeek,
    string DayOfWeekName,
    List<CalendarAvailabilityBlockDto> AvailabilityBlocks,
    List<CalendarWeeklyLessonDto> UnmatchedLessons);

public record CalendarWeeklyBoardDto(
    bool Success,
    List<CalendarWeekdayColumnDto> Days);

public interface ISchedulingService
{
    Task<CalendarWeeklyBoardDto> GetWeeklyCalendarBoardAsync(
        int currentUserId,
        UserRole currentRole,
        int? teacherId = null,
        int? studentId = null,
        int? instrumentId = null,
        CancellationToken ct = default);

    Task<ServiceResult> MoveWeeklyScheduleAsync(
        int actorUserId,
        UserRole actorRole,
        int weeklyScheduleId,
        DayOfWeek targetDayOfWeek,
        TimeOnly targetStartTime,
        int? targetRoomId,
        string? reason,
        CancellationToken ct = default,
        int? sessionId = null);

    Task<List<CalendarSessionDto>> GetCalendarSessionsAsync(
        int currentUserId,
        UserRole currentRole,
        DateOnly startDate,
        DateOnly endDate,
        int? teacherId = null,
        int? studentId = null,
        int? instrumentId = null,
        AttendanceStatus? attendanceStatus = null,
        SessionType? sessionType = null,
        CancellationToken ct = default);

    Task<CalendarFilterOptionsDto> GetFilterOptionsAsync(int currentUserId, UserRole currentRole,
        CancellationToken ct = default);

    Task<CalendarSessionDto?> GetSessionDetailsAsync(int sessionId, int currentUserId, UserRole currentRole,
        CancellationToken ct = default);

    Task<ServiceResult> RescheduleSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        DateOnly targetDate,
        TimeOnly targetStartTime,
        int? targetRoomId,
        string? reason,
        bool requireTeacherAvailability = true,
        CancellationToken ct = default,
        int? targetTeacherId = null);

    Task<ServiceResult> CreateOpenSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int teacherId,
        DateOnly date,
        TimeOnly startTime,
        int durationMinutes,
        int? roomId,
        int? instrumentId,
        SessionType sessionType = SessionType.Regular,
        int? originalSessionId = null,
        CancellationToken ct = default);

    Task<ServiceResult> AssignStudentToSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        int studentId,
        SessionType? sessionType = null,
        int? originalSessionId = null,
        CancellationToken ct = default);

    Task<ServiceResult> RemoveStudentFromSessionAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        string? reason,
        CancellationToken ct = default);

    Task<StudentBookingContextDto> GetStudentBookingContextAsync(int studentId, CancellationToken ct = default);

    Task<ServiceResult> BookStudentSlotAsync(
        int studentId,
        DateOnly date,
        TimeOnly startTime,
        int? preferredRoomId = null,
        CancellationToken ct = default);

    Task<SelectClassTimeViewModel> BuildSelectClassTimePageAsync(
        int studentId,
        int? enrollmentId = null,
        int? jalaliYear = null,
        int? jalaliMonth = null,
        DateOnly? selectedDate = null,
        CancellationToken ct = default);

    Task<JalaliCalendarMonthViewModel> GetStudentCalendarMonthAsync(
        int studentId,
        int jalaliYear,
        int jalaliMonth,
        int? enrollmentId = null,
        DateOnly? selectedDate = null,
        CancellationToken ct = default);

    Task<StudentDaySlotsResponseDto> GetStudentDayTwentyMinuteSlotsAsync(
        int studentId,
        DateOnly date,
        int? enrollmentId = null,
        CancellationToken ct = default);

    Task<ClassTimeBookingResult> BookStudentTwentyMinuteClassTimeAsync(
        int studentId,
        DateOnly? sessionDate,
        TimeOnly? startTime,
        int? enrollmentId,
        bool skip,
        CancellationToken ct = default);

    Task<WeeklySelectTimeWeekResponseDto> GetStudentWeeklySelectTimeAsync(
        int studentId,
        string? jalaliDate = null,
        CancellationToken ct = default);

    Task<ServiceResult> RegisterStudentWeeklyScheduleAsync(
        int studentId,
        DateOnly startDate,
        TimeOnly startTime,
        int? preferredRoomId = null,
        CancellationToken ct = default);

    Task<ClassSession?> EnsureWeeklyOccurrenceSessionAsync(
        int weeklyScheduleId,
        DateOnly sessionDate,
        CancellationToken ct = default);

    Task<SelectClassTimeWeeklyViewModel> BuildOnboardingWeeklySelectTimeAsync(
        int studentId,
        CancellationToken ct = default);

    Task<ServiceResult> BookOnboardingWeeklyClassTimeAsync(
        int studentId,
        int teacherId,
        DayOfWeek dayOfWeek,
        TimeOnly startTime,
        int? roomId = null,
        CancellationToken ct = default);
}