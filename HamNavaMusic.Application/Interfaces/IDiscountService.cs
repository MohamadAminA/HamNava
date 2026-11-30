using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record DiscountCodeItemDto(
    int Id,
    string Code,
    string Title,
    string? Description,
    DiscountValueType DiscountType,
    string DiscountTypeLabel,
    decimal DiscountValue,
    decimal? MaxDiscountAmount,
    decimal MinPurchaseAmount,
    string? ValidFromJalali,
    string? ValidToJalali,
    int? UsageLimit,
    int PerUserUsageLimit,
    int UsedCount,
    bool IsActive,
    bool IsApproved,
    bool IsBirthdayGenerated,
    int? BirthdayCycleYear,
    int? OwnerTeacherId,
    string? OwnerTeacherName,
    decimal? TeacherCommissionPercent,
    int? TargetUserId,
    string? TargetUserName,
    string? AllowedPlanIdsCsv,
    string? AllowedInstrumentIdsCsv,
    string? AllowedUserIdsCsv,
    decimal TotalDiscountImpact,
    decimal TotalTeacherCommission,
    string CreatedAtJalali);

public record DiscountRedemptionItemDto(
    int Id,
    int DiscountCodeId,
    string Code,
    string CodeTitle,
    int UserId,
    string UserName,
    string UserPhone,
    int EnrollmentId,
    decimal OriginalAmount,
    decimal DiscountAppliedAmount,
    decimal FinalAmount,
    decimal TeacherCommissionAmount,
    string RedeemedAtJalali);

public record SaveDiscountCodeRequestDto(
    int? Id,
    string Code,
    string Title,
    string? Description,
    DiscountValueType DiscountType,
    decimal DiscountValue,
    decimal? MaxDiscountAmount,
    decimal MinPurchaseAmount,
    string? ValidFromJalali,
    string? ValidToJalali,
    int? UsageLimit,
    int PerUserUsageLimit,
    bool IsActive,
    int[]? AllowedPlanIds = null,
    int[]? AllowedInstrumentIds = null,
    int[]? AllowedUserIds = null,
    decimal? TeacherCommissionPercent = null);

public record DiscountPreviewResultDto(
    bool Success,
    string? ErrorMessage,
    int? DiscountCodeId,
    string? NormalizedCode,
    string? Title,
    decimal OriginalAmount,
    decimal DiscountAmount,
    decimal FinalAmount,
    bool IsBirthdayDiscount = false);

public record BirthdayDiscountOverviewDto(
    int TotalGeneratedCount,
    int RedeemedCount,
    int UnusedActiveCount,
    int ExpiredUnusedCount,
    decimal TotalBirthdayDiscountImpact,
    List<DiscountCodeItemDto> GeneratedCodes);

public interface IDiscountService
{
    Task<List<DiscountCodeItemDto>> GetDiscountCodesAsync(
        int? ownerTeacherId = null,
        bool? isBirthdayGenerated = null,
        CancellationToken ct = default);

    Task<List<DiscountRedemptionItemDto>> GetRedemptionsAsync(
        int? discountCodeId = null,
        int? ownerTeacherId = null,
        CancellationToken ct = default);

    Task<ServiceResult> SaveAdminDiscountCodeAsync(
        int adminUserId,
        SaveDiscountCodeRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> ToggleDiscountCodeActiveAsync(
        int actorUserId,
        UserRole actorRole,
        int discountCodeId,
        CancellationToken ct = default);

    Task<ServiceResult> SetDiscountCodeApprovalAsync(
        int adminUserId,
        int discountCodeId,
        bool approved,
        CancellationToken ct = default);

    Task<ServiceResult> SaveTeacherDiscountCodeAsync(
        int teacherId,
        SaveDiscountCodeRequestDto req,
        CancellationToken ct = default);

    Task<DiscountPreviewResultDto> PreviewDiscountAsync(
        string? rawCode,
        int studentId,
        int planId,
        int instrumentId,
        decimal originalAmount,
        CancellationToken ct = default);

    Task<ServiceResult> RecordRedemptionAsync(
        int discountCodeId,
        int userId,
        int enrollmentId,
        decimal originalAmount,
        decimal discountAppliedAmount,
        CancellationToken ct = default);

    Task<DiscountCodeItemDto?> EnsureStudentBirthdayDiscountAsync(
        int studentId,
        CancellationToken ct = default);

    Task<ServiceResult> GenerateDueBirthdayDiscountsAsync(
        int? adminUserId = null,
        CancellationToken ct = default);

    Task<BirthdayDiscountOverviewDto> GetBirthdayDiscountOverviewAsync(CancellationToken ct = default);
}
