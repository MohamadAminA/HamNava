using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class FinanceController(
    IAcademyManagementService management,
    IWalletService wallet,
    ITermPaymentService termPayments) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly IWalletService _wallet = wallet;
    private readonly ITermPaymentService _termPayments = termPayments;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var txs = await _management.GetFinancialTransactionsAsync(null, ct);
        var balances = await _management.GetTeacherBalanceSummariesAsync(ct);
        var payouts = await _management.GetTeacherPayoutsAsync(null, ct);
        var enrollmentPayments = await _management.GetEnrollmentPaymentsAsync(null, null, ct);
        var studentBalances = await _management.GetStudentBalanceSummariesAsync(ct);
        var withdrawalRequests = await _wallet.GetAllWithdrawalRequestsAsync(null, null, ct);
        var cardReceipts = await _termPayments.GetCardReceiptsForReviewerAsync(CurrentUserId, UserRole.Admin, ct);
        var students = await _management.GetUsersByRoleAsync(UserRole.Student, ct);

        ViewBag.WithdrawalRequests = withdrawalRequests;

        var vm = new AdminFinancePageViewModel
        {
            Transactions = txs,
            TeacherBalances = balances,
            TeacherPayouts = payouts,
            EnrollmentPayments = enrollmentPayments,
            StudentBalances = studentBalances,
            CardReceipts = cardReceipts,
            Students = students,
            TeacherTotal =
                txs.Where(t => t.TransactionType == FinancialTransactionType.TeacherShare).Sum(t => t.Amount),
            AcademyTotal =
                txs.Where(t => t.TransactionType == FinancialTransactionType.AcademyShare).Sum(t => t.Amount),
            ReferrerTotal = txs.Where(t => t.TransactionType == FinancialTransactionType.ReferrerShare)
                .Sum(t => t.Amount),
            NetTotal = txs.Sum(t => t.Amount),
            TotalTeachersPayable = balances.Sum(b => b.RemainingBalance),
            TotalEnrolledTuition = studentBalances.Sum(b => b.TotalEnrolledAmount),
            TotalCollectedTuition = studentBalances.Sum(b => b.TotalPaidAmount),
            TotalStudentOutstandingBalance = studentBalances.Sum(b => b.RemainingBalance),
            TotalDiscountsGranted = studentBalances.Sum(b => b.TotalDiscountAmount)
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayout([FromBody] RecordTeacherPayoutRequestDto req, CancellationToken ct)
    {
        var res = await _management.RecordTeacherPayoutAsync(
            CurrentUserId,
            req.TeacherId,
            req.Amount,
            req.FullSettlement,
            req.Description,
            ct);

        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessWithdrawal([FromBody] ProcessWithdrawalRequestDto req, CancellationToken ct)
    {
        var res = await _wallet.ProcessWithdrawalRequestAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewCardReceipt([FromBody] ReviewCardReceiptRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.ReviewCardReceiptAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddStudentWalletCredit([FromBody] AddStudentWalletCreditRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AddStudentWalletCreditAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddManualStudentPayment([FromBody] AddManualStudentPaymentRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AddManualStudentPaymentAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AdjustStudentSessions([FromBody] AdjustStudentSessionsRequestDto req, CancellationToken ct)
    {
        var res = await _termPayments.AdjustStudentSessionsAsync(CurrentUserId, UserRole.Admin, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }
}
