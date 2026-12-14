using System.Data;
using HamNavaMusic.Domain.Entities;

using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Application.Interfaces;

public record AttendanceSessionItemDto(
    int SessionId,
    int TeacherId,
    string TeacherName,
    int? StudentId,
    string StudentName,
    string InstrumentName,
    DateOnly SessionDate,
    string JalaliDate,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int DurationMinutes,
    SessionType SessionType,
    string SessionTypeLabel,
    SessionBookingStatus BookingStatus,
    AttendanceStatus AttendanceStatus,
    string AttendanceStatusLabel,
    bool IsRecorded,
    string? LastModifiedJalali,
    string? Notes,
    bool IsFinanciallySettled,
    bool SessionConsumed,
    bool AbsenceQuotaConsumed);

public record AttendanceHistoryItemDto(
    int Id,
    int ClassSessionId,
    AttendanceStatus PreviousStatus,
    string PreviousStatusLabel,
    AttendanceStatus NewStatus,
    string NewStatusLabel,
    string ChangedByName,
    string ChangedByRoleLabel,
    string ChangedAtJalali,
    string? Reason);

public interface IAttendanceService
{
    Task<List<AttendanceSessionItemDto>> GetAttendanceSessionsAsync(
        int currentUserId,
        UserRole currentRole,
        string scope = "all",
        bool onlyUnrecorded = false,
        int? teacherIdFilter = null,
        int? studentIdFilter = null,
        AttendanceStatus? statusFilter = null,
        CancellationToken ct = default);

    Task<List<AttendanceHistoryItemDto>> GetSessionHistoryAsync(
        int sessionId,
        int currentUserId,
        UserRole currentRole,
        CancellationToken ct = default);

    Task<ServiceResult> RecordOrUpdateAttendanceAsync(
        int actorUserId,
        UserRole actorRole,
        int sessionId,
        AttendanceStatus newStatus,
        string? reason,
        string? notes,
        CancellationToken ct = default);

    Task<ServiceResult> ApplyStudentAuthorizedAbsenceChangeAsync(
        int studentId,
        int sessionId,
        AttendanceStatus newStatus,
        string? reason,
        string? notes,
        CancellationToken ct = default);
}