using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record ZarinpalRequestResult(
    bool Success,
    string? Authority = null,
    string? StartPayUrl = null,
    string? ErrorMessage = null);

public record ZarinpalVerifyResult(
    bool Success,
    string? RefId = null,
    int Code = 0,
    string? ErrorMessage = null);

public interface IZarinpalGatewayClient
{
    bool IsEnabled { get; }
    Task<ZarinpalRequestResult> RequestPaymentAsync(
        decimal amountToman,
        string description,
        string callbackUrl,
        string? mobile,
        string? email,
        CancellationToken ct = default);

    Task<ZarinpalVerifyResult> VerifyPaymentAsync(
        decimal amountToman,
        string authority,
        CancellationToken ct = default);
}

public record TermPlanCardDto(
    int PlanId,
    string PlanName,
    int DurationMinutes,
    EnrollmentPaymentType PaymentType,
    int PeriodMonths,
    decimal PricePerSession,
    bool IsPopular,
    string? PopularBadgeText,
    bool IsCurrentPlan);

public record StudentEnrollInitContextDto(
    bool HasPriorInfo,
    string? RedirectReasonMessage,
    int? TeacherId,
    string? TeacherName,
    int? InstrumentId,
    string? InstrumentName,
    List<DayOfWeek> ScheduledDaysOfWeek,
    int? CurrentPlanId,
    EnrollmentPaymentType? CurrentPaymentType,
    int RemainingSessions,
    List<TermPlanCardDto> PlanCards,
    string TodayJalali,
    decimal StudentWalletBalance);

public record CreateTermOrderRequestDto(
    int PlanId,
    EnrollmentPaymentType PaymentType,
    string? DiscountCode);

public record TermOrderCheckoutDto(
    int OrderId,
    string OrderNumber,
    string PlanName,
    int DurationMinutes,
    EnrollmentPaymentType PaymentType,
    int PeriodMonths,
    string PeriodStartJalali,
    string PeriodEndJalali,
    int SessionCount,
    decimal TotalAmount,
    decimal PromoDiscountAmount,
    string? AppliedDiscountCode,
    decimal StudentWalletBalance,
    decimal WalletUsedAmount,
    decimal PayableAmount,
    bool ZarinpalEnabled,
    TermOrderPaymentMethod? PaymentMethod,
    TermPaymentOrderStatus Status,
    string? ReceiptImagePath,
    string? ReviewerNotes,
    string TeacherName,
    string InstrumentName,
    string? ZarinpalRefId);

public record TermOrderReviewItemDto(
    int OrderId,
    string OrderNumber,
    int StudentId,
    string StudentName,
    string StudentPhone,
    int TeacherId,
    string TeacherName,
    string InstrumentName,
    string PlanName,
    int DurationMinutes,
    EnrollmentPaymentType PaymentType,
    int PeriodMonths,
    int CalculatedSessions,
    int? ApprovedSessions,
    decimal TotalAmount,
    decimal WalletUsedAmount,
    decimal PayableAmount,
    TermPaymentOrderStatus Status,
    string StatusLabel,
    string? ReceiptImagePath,
    string? ReceiptUploadedAtJalali,
    string? ReviewerName,
    string? ReviewedAtJalali,
    string? ReviewerNotes,
    string CreatedAtJalali);

public record ReviewCardReceiptRequestDto(
    int OrderId,
    bool Approve,
    int? EditedSessionCount,
    string? Notes);

public record StudentWalletTransactionDto(
    int Id,
    StudentWalletTransactionType TransactionType,
    string TypeLabel,
    decimal Amount,
    decimal BalanceAfter,
    string? Description,
    string CreatedByName,
    string CreatedAtJalali);

public record AdjustStudentSessionsRequestDto(
    int StudentId,
    int? EnrollmentId,
    int SessionDelta,
    string? Reason);

public record AddStudentWalletCreditRequestDto(
    int StudentId,
    decimal Amount,
    string? Description);

public record AddManualStudentPaymentRequestDto(
    int StudentId,
    int? EnrollmentId,
    decimal Amount,
    string PaymentMethod,
    string? ReferenceCode,
    string? Notes);

public interface ITermPaymentService
{
    Task<StudentEnrollInitContextDto> GetStudentEnrollContextAsync(
        int studentId,
        int? preferredPlanId = null,
        int? preferredPaymentType = null,
        CancellationToken ct = default);

    Task<EnrollmentQuoteDto> CalculateStudentTermQuoteAsync(
        int studentId,
        int planId,
        EnrollmentPaymentType paymentType,
        CancellationToken ct = default);

    Task<ServiceResult> CreateTermOrderAsync(
        int studentId,
        CreateTermOrderRequestDto req,
        CancellationToken ct = default);

    Task<TermOrderCheckoutDto?> GetTermOrderForCheckoutAsync(
        int orderId,
        int studentId,
        CancellationToken ct = default);

    Task<ServiceResult> CompleteOrderWithWalletOnlyAsync(
        int orderId,
        int studentId,
        CancellationToken ct = default);

    Task<ZarinpalRequestResult> InitiateZarinpalPaymentAsync(
        int orderId,
        int studentId,
        bool useWallet,
        string callbackUrl,
        CancellationToken ct = default);

    Task<ServiceResult> VerifyZarinpalCallbackAsync(
        int orderId,
        int studentId,
        string authority,
        string status,
        CancellationToken ct = default);

    Task<ServiceResult> SubmitCardToCardReceiptAsync(
        int orderId,
        int studentId,
        bool useWallet,
        Stream fileStream,
        string originalFileName,
        long fileLength,
        string webRootPath,
        CancellationToken ct = default);

    Task<List<TermOrderReviewItemDto>> GetCardReceiptsForReviewerAsync(
        int actorUserId,
        UserRole actorRole,
        CancellationToken ct = default);

    Task<List<TermOrderReviewItemDto>> GetStudentTermOrdersAsync(
        int studentId,
        CancellationToken ct = default);

    Task<ServiceResult> ReviewCardReceiptAsync(
        int actorUserId,
        UserRole actorRole,
        ReviewCardReceiptRequestDto req,
        CancellationToken ct = default);

    Task<List<StudentWalletTransactionDto>> GetStudentWalletTransactionsAsync(
        int studentId,
        CancellationToken ct = default);

    Task<ServiceResult> AdjustStudentSessionsAsync(
        int actorUserId,
        UserRole actorRole,
        AdjustStudentSessionsRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> AddStudentWalletCreditAsync(
        int actorUserId,
        UserRole actorRole,
        AddStudentWalletCreditRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> AddManualStudentPaymentAsync(
        int actorUserId,
        UserRole actorRole,
        AddManualStudentPaymentRequestDto req,
        CancellationToken ct = default);
}
