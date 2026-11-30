using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Application.Interfaces;

public record GeneratedSlotDto(
    int? TeacherAvailabilityId,
    int TeacherId,
    string TeacherName,
    DateOnly Date,
    string JalaliDate,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int DurationMinutes,
    int? RoomId,
    string? RoomName,
    bool IsBooked,
    int? ExistingSessionId,
    string? BookedStudentName);

public record AvailabilityRuleDto(
    int Id,
    int TeacherId,
    string TeacherName,
    DayOfWeek DayOfWeek,
    string DayOfWeekName,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int SessionDurationMinutes,
    int? RoomId,
    string? RoomName,
    bool IsActive,
    string? EffectiveStartJalali,
    string? EffectiveEndJalali,
    int ActiveBookedCount);

public record AvailabilityExceptionDto(
    int Id,
    int TeacherId,
    string TeacherName,
    DateOnly ExceptionDate,
    string ExceptionDateJalali,
    string DayOfWeekName,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    AvailabilityExceptionType ExceptionType,
    int? RoomId,
    string? RoomName,
    string? Description);

public record ServiceResult(bool Success, string Message, int? CreatedId = null);

public interface ITeacherAvailabilityService
{
    Task<List<AvailabilityRuleDto>> GetRulesAsync(int? teacherId, CancellationToken ct = default);
    Task<List<AvailabilityExceptionDto>> GetExceptionsAsync(int? teacherId, CancellationToken ct = default);

    Task<ServiceResult> SaveRuleAsync(int actorUserId, UserRole actorRole, int teacherId, int? ruleId,
        DayOfWeek dayOfWeek, TimeOnly startTime, TimeOnly endTime, int durationMinutes, int? roomId, bool isActive,
        DateOnly? effectiveStart, DateOnly? effectiveEnd, CancellationToken ct = default);

    Task<ServiceResult> ToggleRuleActiveAsync(int actorUserId, UserRole actorRole, int ruleId,
        CancellationToken ct = default);

    Task<ServiceResult> DeleteRuleAsync(int actorUserId, UserRole actorRole, int ruleId,
        CancellationToken ct = default);

    Task<ServiceResult> AddExceptionAsync(int actorUserId, UserRole actorRole, int teacherId, DateOnly exceptionDate,
        AvailabilityExceptionType exceptionType, TimeOnly? startTime, TimeOnly? endTime, int? roomId,
        string? description, CancellationToken ct = default);

    Task<ServiceResult> DeleteExceptionAsync(int actorUserId, UserRole actorRole, int exceptionId,
        CancellationToken ct = default);

    Task<List<GeneratedSlotDto>> GenerateBookableSlotsAsync(int teacherId, DateOnly date, int? instrumentId = null,
        int? requiredDurationMinutes = null, bool includeBooked = false, CancellationToken ct = default,
        int? sliceDurationMinutes = null);

    Task<List<GeneratedSlotDto>> GenerateRescheduleTwentyMinuteSlotsAsync(int teacherId, DateOnly date,
        int? instrumentId, int requiredDurationMinutes, int? excludeSessionId = null, CancellationToken ct = default);

    Task<bool> IsTimeWithinTeacherAvailabilityAsync(int teacherId, DateOnly date, TimeOnly startTime, TimeOnly endTime,
        int? roomId, int? excludeSessionId = null, CancellationToken ct = default);
}