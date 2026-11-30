using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record EnrollmentPlanDto(
    int Id,
    string Name,
    int DurationMinutes,
    decimal StandardPricePerSession,
    decimal DiscountedPricePerSession,
    int UpfrontPaymentPeriodMonths,
    int DisplayOrder,
    bool IsActive,
    int UsageCount,
    string? Description = null,
    string? FeaturesText = null,
    IReadOnlyList<string>? Features = null,
    bool IsPopular = false,
    string? PopularBadgeText = null,
    int DiscountPercentage = 0);

public record TeacherPlanPricingOverrideDto(
    int Id,
    int TeacherId,
    string TeacherName,
    int EnrollmentPlanId,
    string PlanName,
    int SystemDurationMinutes,
    decimal SystemStandardPricePerSession,
    decimal SystemDiscountedPricePerSession,
    int SystemUpfrontPaymentPeriodMonths,
    int? CustomDurationMinutes,
    decimal? CustomStandardPricePerSession,
    decimal? CustomDiscountedPricePerSession,
    int? CustomUpfrontPaymentPeriodMonths,
    int EffectiveDurationMinutes,
    decimal EffectiveStandardPricePerSession,
    decimal EffectiveDiscountedPricePerSession,
    int EffectiveUpfrontPaymentPeriodMonths,
    bool IsActive);

public record ResolvedTeacherPlanDto(
    int PlanId,
    string PlanName,
    int DurationMinutes,
    decimal StandardPricePerSession,
    decimal DiscountedPricePerSession,
    int UpfrontPaymentPeriodMonths,
    int DisplayOrder,
    bool HasTeacherOverride,
    int SystemDurationMinutes,
    decimal SystemStandardPricePerSession,
    decimal SystemDiscountedPricePerSession,
    int SystemUpfrontPaymentPeriodMonths,
    string? Description = null,
    IReadOnlyList<string>? Features = null,
    bool IsPopular = false,
    string? PopularBadgeText = null,
    int DiscountPercentage = 0);

public record EnrollmentQuoteRequestDto(
    int PlanId,
    int? TeacherId,
    EnrollmentPaymentType PaymentType,
    int? PeriodMonths,
    DateOnly? PeriodStartDate,
    List<DayOfWeek>? ScheduledDaysOfWeek,
    int? ManualSessionCount = null);

public record EnrollmentQuoteDto(
    bool Success,
    string? ErrorMessage,
    int PlanId,
    string PlanName,
    int? TeacherId,
    bool HasTeacherOverride,
    int DurationMinutes,
    EnrollmentPaymentType PaymentType,
    int PeriodMonths,
    DateOnly PeriodStartDate,
    DateOnly PeriodEndDate,
    string PeriodStartJalali,
    string PeriodEndJalali,
    int SessionCount,
    decimal StandardPricePerSession,
    decimal DiscountedPricePerSession,
    decimal AppliedPricePerSession,
    decimal StandardTotalAmount,
    decimal DiscountAmount,
    decimal FinalTotalAmount,
    List<string> ScheduledDatesJalali);

public record SaveEnrollmentPlanRequestDto(
    int? Id,
    string Name,
    int DurationMinutes,
    decimal StandardPricePerSession,
    decimal DiscountedPricePerSession,
    int UpfrontPaymentPeriodMonths,
    int DisplayOrder,
    bool IsActive,
    string? Description = null,
    string? FeaturesText = null,
    bool IsPopular = false,
    string? PopularBadgeText = null);

public record SaveTeacherPlanPricingRequestDto(
    int TeacherId,
    int EnrollmentPlanId,
    int? CustomDurationMinutes,
    decimal? CustomStandardPricePerSession,
    decimal? CustomDiscountedPricePerSession,
    int? CustomUpfrontPaymentPeriodMonths,
    bool IsActive = true);

public record SaveStudentEnrollmentRequestDto(
    int? EnrollmentId,
    int StudentId,
    int TeacherId,
    int InstrumentId,
    int PlanId,
    EnrollmentPaymentType PaymentType,
    int? PeriodMonths,
    string? PeriodStartJalali,
    List<DayOfWeek>? ScheduledDaysOfWeek,
    int? ManualTotalSessions,
    int MaxAbsences,
    int MaxReschedules,
    bool IsActive = true,
    decimal? InitialPaidAmount = null,
    string? PaymentMethod = null,
    string? ReferenceCode = null,
    string? Notes = null,
    string? WeeklyStartTime = null,
    int? WeeklyRoomId = null,
    string? DiscountCode = null);

public record StudentSelfEnrollRequestDto(
    int TeacherId,
    int InstrumentId,
    int PlanId,
    EnrollmentPaymentType PaymentType,
    int? PeriodMonths,
    string? PeriodStartJalali,
    List<DayOfWeek> ScheduledDaysOfWeek,
    bool RecordInitialPayment = false,
    string? PaymentMethod = null,
    string? ReferenceCode = null,
    string? DiscountCode = null);

public record RecordEnrollmentPaymentRequestDto(
    int EnrollmentId,
    decimal Amount,
    string? PaymentMethod,
    string? ReferenceCode,
    string? Notes);

public record EnrollmentPaymentItemDto(
    int Id,
    string InvoiceNumber,
    int EnrollmentId,
    int StudentId,
    string StudentName,
    string TeacherName,
    string InstrumentName,
    decimal Amount,
    EnrollmentPaymentType PaymentType,
    string PaymentTypeLabel,
    string PlanName,
    int DurationMinutes,
    int PeriodMonths,
    int SessionCount,
    decimal PricePerSession,
    decimal TotalEnrollmentAmount,
    decimal DiscountAmount,
    string PaymentMethod,
    string? ReferenceCode,
    string? Notes,
    string PaidByName,
    string PaidAtJalali,
    string? AppliedDiscountCode = null,
    decimal PromoDiscountAmount = 0m);

public record StudentBalanceSummaryDto(
    int StudentId,
    string StudentName,
    string StudentPhone,
    int ActiveEnrollmentsCount,
    decimal TotalEnrolledAmount,
    decimal TotalDiscountAmount,
    decimal TotalPaidAmount,
    decimal RemainingBalance);

public interface IPricingService
{
    Task<List<EnrollmentPlanDto>> GetAllPlansAsync(bool includeInactive = true, CancellationToken ct = default);
    Task<List<ResolvedTeacherPlanDto>> GetActivePlansForTeacherAsync(int? teacherId, CancellationToken ct = default);
    Task<ResolvedTeacherPlanDto?> ResolvePlanForTeacherAsync(int planId, int? teacherId, CancellationToken ct = default);
    Task<List<TeacherPlanPricingOverrideDto>> GetTeacherPricingOverridesAsync(int? teacherId = null, CancellationToken ct = default);
    Task<ServiceResult> SavePlanAsync(int adminUserId, SaveEnrollmentPlanRequestDto req, CancellationToken ct = default);
    Task<ServiceResult> TogglePlanActiveAsync(int adminUserId, int planId, CancellationToken ct = default);
    Task<ServiceResult> DeletePlanAsync(int adminUserId, int planId, CancellationToken ct = default);
    Task<ServiceResult> SaveTeacherPlanPricingAsync(int adminUserId, SaveTeacherPlanPricingRequestDto req, CancellationToken ct = default);
    Task<ServiceResult> DeleteTeacherPlanPricingAsync(int adminUserId, int teacherId, int planId, CancellationToken ct = default);
    (DateOnly PeriodStart, DateOnly PeriodEnd, int SessionCount, List<DateOnly> Dates) CalculateScheduledSessionsForPeriod(
        DateOnly startDate,
        int periodMonths,
        IReadOnlyCollection<DayOfWeek> scheduledDaysOfWeek);
    Task<EnrollmentQuoteDto> CalculateEnrollmentQuoteAsync(
        EnrollmentQuoteRequestDto req,
        bool allowManualSessionCount = false,
        CancellationToken ct = default);
    Task<decimal> GetFallbackSessionFeeAsync(int? teacherId = null, CancellationToken ct = default);
    Task<int> GetFallbackDurationMinutesAsync(int? teacherId = null, CancellationToken ct = default);
}
