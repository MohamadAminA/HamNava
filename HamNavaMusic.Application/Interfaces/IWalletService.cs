using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record EligibleSessionIncomeDto(
    int SessionId,
    string SessionJalaliDate,
    string TimeRange,
    string StudentName,
    string InstrumentName,
    string AttendanceStatusLabel,
    decimal SessionFee,
    decimal TeacherShareAmount);

public record WithdrawalRequestItemDto(
    int Id,
    int UserId,
    string UserName,
    UserRole UserRole,
    string RoleDisplayName,
    decimal RequestedAmount,
    string? BankCardNumber,
    string? BankIban,
    string? AccountHolderName,
    string? Description,
    WithdrawalRequestStatus Status,
    string StatusLabel,
    string? RejectionReason,
    string? AdminNotes,
    string? ProcessedByName,
    string? ProcessedAtJalali,
    string CreatedAtJalali);

public record UserWalletOverviewDto(
    int UserId,
    UserRole Role,
    decimal TotalEarned,
    decimal PendingProjectedAmount,
    decimal TotalSettled,
    decimal ReservedWithdrawalAmount,
    decimal AvailableBalance,
    decimal MinWithdrawalAmount,
    bool CanRequestWithdrawal,
    string? BankCardNumber,
    string? BankIban,
    string? BankAccountHolderName,
    List<FinancialTransactionItemDto> Transactions,
    List<TeacherPayoutItemDto> TeacherPayouts,
    List<ReferrerPayoutItemDto> ReferrerPayouts,
    List<WithdrawalRequestItemDto> WithdrawalRequests,
    List<EligibleSessionIncomeDto> EligibleSessions,
    decimal TeacherSharePercent = 0m);

public record ReferrerPayoutItemDto(
    int Id,
    int ReferrerId,
    string ReferrerName,
    decimal Amount,
    bool IsFullSettlement,
    string? Description,
    string PaidByName,
    string PaidAtJalali);

public record SubmitWithdrawalRequestDto(
    decimal Amount,
    string? BankCardNumber,
    string? BankIban,
    string? AccountHolderName,
    string? Description);

public record ProcessWithdrawalRequestDto(
    int RequestId,
    string Action, // "approve", "pay", "reject"
    string? Notes);

public interface IWalletService
{
    Task<UserWalletOverviewDto> GetWalletOverviewAsync(int userId, UserRole role, CancellationToken ct = default);

    Task<ServiceResult> SubmitWithdrawalRequestAsync(
        int userId,
        UserRole role,
        SubmitWithdrawalRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> CancelWithdrawalRequestAsync(
        int userId,
        int requestId,
        CancellationToken ct = default);

    Task<List<WithdrawalRequestItemDto>> GetAllWithdrawalRequestsAsync(
        UserRole? roleFilter = null,
        WithdrawalRequestStatus? statusFilter = null,
        CancellationToken ct = default);

    Task<ServiceResult> ProcessWithdrawalRequestAsync(
        int adminUserId,
        ProcessWithdrawalRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> RecordReferrerPayoutAsync(
        int adminUserId,
        int referrerId,
        decimal? amount,
        bool fullSettlement,
        string? description,
        CancellationToken ct = default);
}
