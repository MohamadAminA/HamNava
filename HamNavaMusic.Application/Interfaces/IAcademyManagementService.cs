using HamNavaMusic.Domain.Entities;

using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Application.Interfaces;

public record AdminOverviewDto(
    int TotalStudents,
    int TotalTeachers,
    int TodaySessionsCount,
    int PendingAttendanceCount,
    int PendingRequestsCount,
    decimal TotalSettledRevenue,
    int MonthlyCompletedClassesCount,
    int MonthlyAuthorizedAbsencesCount,
    int MonthlyUnauthorizedAbsencesCount,
    int MonthlyTotalAbsencesCount,
    decimal TeachersPayableBalance,
    string CurrentJalaliMonthName,
    List<CalendarSessionDto> TodaySessions,
    List<StudentRequestItemDto> RecentRequests);

public record TeacherOverviewDto(
    int ActiveStudentsCount,
    int TodaySessionsCount,
    int PendingAttendanceCount,
    int PendingRequestsCount,
    decimal TotalEarnedShare,
    decimal TotalSettledPayouts,
    decimal RemainingPayableBalance,
    List<CalendarSessionDto> TodaySessions,
    List<StudentRequestItemDto> RecentRequests);

public record TeacherBalanceSummaryDto(
    int TeacherId,
    string TeacherName,
    decimal TotalEarned,
    decimal TotalPaid,
    decimal RemainingBalance);

public record TeacherPayoutItemDto(
    int Id,
    int TeacherId,
    string TeacherName,
    decimal Amount,
    bool IsFullSettlement,
    string? Description,
    string PaidByName,
    string PaidAtJalali);

public record StudentOverviewDto(
    StudentBookingContextDto BookingContext,
    int PresentCount,
    int AuthorizedAbsenceCount,
    int UnauthorizedAbsenceCount,
    int PendingRequestsCount,
    List<StudentRequestItemDto> RecentRequests);

public record ReferrerOverviewDto(
    string ReferralCode,
    int ReferredStudentsCount,
    decimal TotalCommissionEarned,
    List<ReferredStudentItemDto> ReferredStudents,
    List<ReferrerCommissionItemDto> Commissions);

public record ReferredStudentItemDto(
    int StudentId,
    string FullName,
    string PhoneNumber,
    string JoinedJalali,
    bool IsActive,
    string? CurrentInstrument,
    string? CurrentTeacher);

public record ReferrerCommissionItemDto(
    int TransactionId,
    int ClassSessionId,
    string SessionJalaliDate,
    string StudentName,
    decimal Amount,
    bool IsAdjustment,
    string CreatedAtJalali,
    string? Description);

public record AdminEnrollmentListItemDto(
    int EnrollmentId,
    int StudentId,
    string StudentName,
    string StudentPhone,
    int TeacherId,
    string TeacherName,
    int InstrumentId,
    string InstrumentName,
    int TotalSessions,
    int RemainingSessions,
    int UsedAuthorizedAbsences,
    int MaxAuthorizedAbsences,
    int UsedReschedules,
    int MaxReschedules,
    decimal SessionFee,
    bool IsActive);

public record FinancialTransactionItemDto(
    int Id,
    int ClassSessionId,
    string SessionJalaliDate,
    string RecipientName,
    FinancialTransactionType TransactionType,
    string TransactionTypeLabel,
    decimal Amount,
    bool IsAdjustment,
    string? Description,
    string CreatedAtJalali);

public interface IAcademyManagementService
{
    Task<AdminOverviewDto> GetAdminOverviewAsync(CancellationToken ct = default);
    Task<TeacherOverviewDto> GetTeacherOverviewAsync(int teacherId, CancellationToken ct = default);
    Task<StudentOverviewDto> GetStudentOverviewAsync(int studentId, CancellationToken ct = default);
    Task<ReferrerOverviewDto> GetReferrerOverviewAsync(int referrerId, CancellationToken ct = default);
    Task<List<AdminEnrollmentListItemDto>> GetEnrollmentsAsync(int? teacherId = null, CancellationToken ct = default);
    Task<List<User>> GetUsersByRoleAsync(UserRole role, CancellationToken ct = default);
    Task<List<Room>> GetRoomsAsync(CancellationToken ct = default);
    Task<List<Instrument>> GetInstrumentsAsync(CancellationToken ct = default);
    Task<AcademySetting> GetSettingsAsync(CancellationToken ct = default);
    Task<ServiceResult> UpdateSettingsAsync(int adminUserId, AcademySetting updated, CancellationToken ct = default);
    Task<ServiceResult> CreateOrUpdateEnrollmentAsync(int adminUserId, int? enrollmentId, int studentId, int teacherId, int instrumentId, int totalSessions, decimal sessionFee, int maxAbsences, int maxReschedules, bool isActive, CancellationToken ct = default);
    Task<ServiceResult> CreateUserAsync(int adminUserId, string phone, string firstName, string lastName, UserRole role, string? email, Gender gender, CancellationToken ct = default);
    Task<ServiceResult> SaveRoomAsync(int adminUserId, int? roomId, string name, string code, int capacity, bool isActive, int[] instrumentIds, string? notes, CancellationToken ct = default);
    Task<Dictionary<int, List<int>>> GetTeacherInstrumentIdsMapAsync(CancellationToken ct = default);
    Task<ServiceResult> SaveTeacherInstrumentsAsync(int adminUserId, int teacherId, int[] instrumentIds, CancellationToken ct = default);
    Task<List<FinancialTransactionItemDto>> GetFinancialTransactionsAsync(int? userId = null, CancellationToken ct = default);
    Task<List<TeacherBalanceSummaryDto>> GetTeacherBalanceSummariesAsync(CancellationToken ct = default);
    Task<List<TeacherPayoutItemDto>> GetTeacherPayoutsAsync(int? teacherId = null, CancellationToken ct = default);
    Task<ServiceResult> RecordTeacherPayoutAsync(int adminUserId, int teacherId, decimal? amount, bool fullSettlement, string? description, CancellationToken ct = default);
    Task<User?> GetUserProfileAsync(int userId, CancellationToken ct = default);
    Task<ServiceResult> UpdateUserProfileAsync(int userId, string firstName, string lastName, string? email, Gender gender, string? bio, CancellationToken ct = default);
}