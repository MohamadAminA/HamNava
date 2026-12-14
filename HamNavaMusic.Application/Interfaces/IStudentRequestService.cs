using System.Data;
using HamNavaMusic.Domain.Entities;

using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Application.Interfaces;

public record StudentRequestItemDto(
    int Id,
    int StudentId,
    string StudentName,
    int TeacherId,
    string TeacherName,
    int? ProposedTeacherId,
    string? ProposedTeacherName,
    int ClassSessionId,
    string? InstrumentName,
    string OriginalJalaliDate,
    TimeOnly OriginalStartTime,
    TimeOnly OriginalEndTime,
    StudentRequestType RequestType,
    string RequestTypeLabel,
    StudentRequestStatus Status,
    string StatusLabel,
    DateOnly? ProposedDate,
    string? ProposedJalaliDate,
    TimeOnly? ProposedStartTime,
    TimeOnly? ProposedEndTime,
    string? ProposedRoomName,
    string Reason,
    string? ReviewerNotes,
    string CreatedAtJalali,
    string? ReviewedAtJalali,
    bool CanCancel,
    bool CanReview,
    DateOnly OriginalSessionDate = default);

public record AbsenceEligibleSessionDto(
    int Id,
    DateOnly SessionDate,
    string JalaliDate,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int DurationMinutes,
    string InstrumentName,
    string TeacherName,
    AttendanceStatus AttendanceStatus,
    string AttendanceStatusLabel,
    SessionBookingStatus BookingStatus,
    bool IsSelectable,
    string? IneligibleReason,
    bool HasActiveRequest);

public record RescheduleAvailableSlotDto(
    int TeacherId,
    string TeacherName,
    DateOnly Date,
    string JalaliDate,
    string DayOfWeekName,
    TimeOnly IntervalStart,
    TimeOnly IntervalEnd,
    TimeOnly ActualClassEnd,
    int DurationMinutes,
    int? RoomId,
    string? RoomName);

public record MakeupClassItemDto(
    int SessionId,
    int TeacherId,
    string TeacherName,
    string? InstrumentName,
    DateOnly SessionDate,
    string JalaliDate,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int DurationMinutes,
    int? RoomId,
    string? RoomName,
    SessionBookingStatus BookingStatus,
    AttendanceStatus AttendanceStatus,
    string StatusLabel,
    bool CanCancel);

public interface IStudentRequestService
{
    Task<List<StudentRequestItemDto>> GetRequestsAsync(int currentUserId, UserRole currentRole, StudentRequestStatus? statusFilter = null, CancellationToken ct = default);
    Task<List<AbsenceEligibleSessionDto>> GetAbsenceSessionsForNextMonthAsync(int studentId, CancellationToken ct = default);
    Task<ServiceResult> SubmitAuthorizedAbsenceRequestAsync(int studentId, int sessionId, string? reason, CancellationToken ct = default);
    Task<ServiceResult> SubmitAuthorizedAbsenceRequestsAsync(int studentId, IReadOnlyList<int> sessionIds, string? reason, CancellationToken ct = default);
    Task<List<RescheduleAvailableSlotDto>> GetAvailableRescheduleSlotsAsync(int studentId, int sessionId, DateOnly date, CancellationToken ct = default);
    Task<List<RescheduleAvailableSlotDto>> GetAvailableRescheduleSlotsAsync(int studentId, int sessionId, DateOnly date, bool ownTeacherOnly, CancellationToken ct = default);
    Task<Dictionary<string, int>> GetRescheduleSlotCountsByDateAsync(int studentId, int sessionId, DateOnly rangeStart, DateOnly rangeEnd, CancellationToken ct = default);
    Task<ServiceResult> SubmitRescheduleRequestAsync(int studentId, int sessionId, DateOnly proposedDate, TimeOnly proposedStartTime, int? proposedRoomId, string? reason, CancellationToken ct = default);
    Task<ServiceResult> SubmitRescheduleRequestAsync(int studentId, int sessionId, int? proposedTeacherId, DateOnly proposedDate, TimeOnly proposedStartTime, int? proposedRoomId, string? reason, CancellationToken ct = default);
    Task<List<RescheduleAvailableSlotDto>> GetAvailableMakeupSlotsAsync(int studentId, DateOnly date, CancellationToken ct = default);
    Task<List<MakeupClassItemDto>> GetStudentMakeupClassesAsync(int studentId, CancellationToken ct = default);
    Task<ServiceResult> BookMakeupClassAsync(int studentId, DateOnly proposedDate, TimeOnly proposedStartTime, int? proposedRoomId, CancellationToken ct = default);
    Task<ServiceResult> CancelMakeupClassAsync(int studentId, int sessionId, CancellationToken ct = default);
    Task<ServiceResult> TeacherAddMakeupClassAsync(int actorUserId, UserRole actorRole, int studentId, DateOnly date, TimeOnly startTime, int? durationMinutes, int? roomId, CancellationToken ct = default);
    Task<ServiceResult> TeacherDeleteMakeupClassAsync(int actorUserId, UserRole actorRole, int sessionId, CancellationToken ct = default);
    Task<ServiceResult> CancelRequestAsync(int studentId, int requestId, CancellationToken ct = default);
    Task<ServiceResult> ReviewRequestAsync(int reviewerUserId, UserRole reviewerRole, int requestId, bool approve, string? reviewerNotes, CancellationToken ct = default);
}