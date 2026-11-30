using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Controllers;
using HamNavaMusic.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HamNavaMusic.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class SettingsController(
    IAcademyManagementService management,
    IPricingService pricing) : BaseDashboardController
{
    private readonly IAcademyManagementService _management = management;
    private readonly IPricingService _pricing = pricing;

    public sealed record PlanIdDto(int PlanId);

    public sealed record TeacherPlanKeyDto(int TeacherId, int PlanId);

    [HttpGet]
    public async Task<IActionResult> Index(string tab = "general", int? teacherId = null,
        CancellationToken ct = default)
    {
        var vm = new AdminSettingsPageViewModel
        {
            Settings = await _management.GetSettingsAsync(ct),
            ActiveTab = string.Equals(tab, "pricing", StringComparison.OrdinalIgnoreCase)
                ? "pricing"
                : string.Equals(tab, "policies", StringComparison.OrdinalIgnoreCase)
                    ? "policies"
                    : "general",
            Plans = await _pricing.GetAllPlansAsync(includeInactive: true, ct),
            Teachers = await _management.GetUsersByRoleAsync(UserRole.Teacher, ct),
            TeacherOverrides = await _pricing.GetTeacherPricingOverridesAsync(teacherId, ct),
            SelectedTeacherId = teacherId,
            ReferrerUsers = await _management.GetAllActiveUsersAsync(ct)
        };
        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveUserReferrerAmount(int targetUserId, decimal? fixedAmount, CancellationToken ct)
    {
        var res = await _management.SetUserCustomReferrerAmountAsync(CurrentUserId, targetUserId, fixedAmount, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index), new { tab = "general" });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index([Bind(Prefix = "Settings")] AcademySetting settings, CancellationToken ct)
    {
        var current = await _management.GetSettingsAsync(ct);
        settings.BirthdayDiscountEnabled = current.BirthdayDiscountEnabled;
        settings.BirthdayDiscountType = current.BirthdayDiscountType;
        settings.BirthdayDiscountValue = current.BirthdayDiscountValue;
        settings.BirthdayDiscountMaxAmount = current.BirthdayDiscountMaxAmount;
        settings.BirthdayDiscountMinPurchaseAmount = current.BirthdayDiscountMinPurchaseAmount;
        settings.BirthdayDiscountValidDaysBefore = current.BirthdayDiscountValidDaysBefore;
        settings.BirthdayDiscountValidDaysAfter = current.BirthdayDiscountValidDaysAfter;
        settings.BirthdayDiscountActiveStudentsOnly = current.BirthdayDiscountActiveStudentsOnly;
        settings.AllowTeacherDiscountCodes = current.AllowTeacherDiscountCodes;
        settings.TeacherDiscountRequireApproval = current.TeacherDiscountRequireApproval;
        settings.TeacherDiscountMaxPercent = current.TeacherDiscountMaxPercent;
        settings.TeacherDiscountMaxFixedAmount = current.TeacherDiscountMaxFixedAmount;
        settings.TeacherDiscountMaxUsageLimit = current.TeacherDiscountMaxUsageLimit;
        settings.TeacherDiscountCommissionPercent = current.TeacherDiscountCommissionPercent;
        settings.TeacherSmsEnabled = current.TeacherSmsEnabled;
        settings.TeacherSmsMaxRecipientsPerBatch = current.TeacherSmsMaxRecipientsPerBatch;
        settings.TeacherSmsDailyLimit = current.TeacherSmsDailyLimit;
        settings.AllowTeacherWithdrawalRequests = current.AllowTeacherWithdrawalRequests;
        settings.MinTeacherWithdrawalAmount = current.MinTeacherWithdrawalAmount;
        settings.AllowReferrerWithdrawalRequests = current.AllowReferrerWithdrawalRequests;
        settings.MinReferrerWithdrawalAmount = current.MinReferrerWithdrawalAmount;

        var res = await _management.UpdateSettingsAsync(CurrentUserId, settings, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index), new { tab = "general" });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePolicies([Bind(Prefix = "Settings")] AcademySetting policyInput, CancellationToken ct)
    {
        var current = await _management.GetSettingsAsync(ct);
        current.BirthdayDiscountEnabled = policyInput.BirthdayDiscountEnabled;
        current.BirthdayDiscountType = policyInput.BirthdayDiscountType;
        current.BirthdayDiscountValue = policyInput.BirthdayDiscountValue;
        current.BirthdayDiscountMaxAmount = policyInput.BirthdayDiscountMaxAmount;
        current.BirthdayDiscountMinPurchaseAmount = policyInput.BirthdayDiscountMinPurchaseAmount;
        current.BirthdayDiscountValidDaysBefore = policyInput.BirthdayDiscountValidDaysBefore;
        current.BirthdayDiscountValidDaysAfter = policyInput.BirthdayDiscountValidDaysAfter;
        current.BirthdayDiscountActiveStudentsOnly = policyInput.BirthdayDiscountActiveStudentsOnly;
        current.AllowTeacherDiscountCodes = policyInput.AllowTeacherDiscountCodes;
        current.TeacherDiscountRequireApproval = policyInput.TeacherDiscountRequireApproval;
        current.TeacherDiscountMaxPercent = policyInput.TeacherDiscountMaxPercent;
        current.TeacherDiscountMaxFixedAmount = policyInput.TeacherDiscountMaxFixedAmount;
        current.TeacherDiscountMaxUsageLimit = policyInput.TeacherDiscountMaxUsageLimit;
        current.TeacherDiscountCommissionPercent = policyInput.TeacherDiscountCommissionPercent;
        current.TeacherSmsEnabled = policyInput.TeacherSmsEnabled;
        current.TeacherSmsMaxRecipientsPerBatch = policyInput.TeacherSmsMaxRecipientsPerBatch;
        current.TeacherSmsDailyLimit = policyInput.TeacherSmsDailyLimit;
        current.AllowTeacherWithdrawalRequests = policyInput.AllowTeacherWithdrawalRequests;
        current.MinTeacherWithdrawalAmount = policyInput.MinTeacherWithdrawalAmount;
        current.AllowReferrerWithdrawalRequests = policyInput.AllowReferrerWithdrawalRequests;
        current.MinReferrerWithdrawalAmount = policyInput.MinReferrerWithdrawalAmount;

        var res = await _management.UpdateSettingsAsync(CurrentUserId, current, ct);
        TempData[res.Success ? "SuccessMessage" : "ErrorMessage"] = res.Message;
        return RedirectToAction(nameof(Index), new { tab = "policies" });
    }

    [HttpGet]
    public async Task<IActionResult> GetTeacherPlans(int teacherId, CancellationToken ct)
    {
        var plans = await _pricing.GetActivePlansForTeacherAsync(teacherId > 0 ? teacherId : null, ct);
        return Ok(new { success = true, plans });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePlan([FromBody] SaveEnrollmentPlanRequestDto req, CancellationToken ct)
    {
        var res = await _pricing.SavePlanAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePlanActive([FromBody] PlanIdDto req, CancellationToken ct)
    {
        var res = await _pricing.TogglePlanActiveAsync(CurrentUserId, req.PlanId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePlan([FromBody] PlanIdDto req, CancellationToken ct)
    {
        var res = await _pricing.DeletePlanAsync(CurrentUserId, req.PlanId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTeacherPricing([FromBody] SaveTeacherPlanPricingRequestDto req,
        CancellationToken ct)
    {
        var res = await _pricing.SaveTeacherPlanPricingAsync(CurrentUserId, req, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message, id = res.CreatedId })
            : BadRequest(new { success = false, message = res.Message });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteTeacherPricing([FromBody] TeacherPlanKeyDto req, CancellationToken ct)
    {
        var res = await _pricing.DeleteTeacherPlanPricingAsync(CurrentUserId, req.TeacherId, req.PlanId, ct);
        return res.Success
            ? Ok(new { success = true, message = res.Message })
            : BadRequest(new { success = false, message = res.Message });
    }
}
