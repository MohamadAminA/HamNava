using System.ComponentModel.DataAnnotations;
using HamNavaMusic.Models.Entities;

namespace HamNavaMusic.Models.ViewModels;

public class PhoneStepViewModel
{
    [Required(ErrorMessage = "لطفاً شماره موبایل خود را وارد کنید.")]
    [Display(Name = "شماره موبایل")]
    public string PhoneNumber { get; set; } = string.Empty;
}

public class VerifyOtpViewModel
{
    [Required]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "لطفاً کد تأیید ۴ رقمی را وارد کنید.")]
    public string Code { get; set; } = string.Empty;
}

public class RegisterViewModel
{
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام الزامی است.")]
    [MaxLength(100, ErrorMessage = "نام نمی‌تواند بیشتر از ۱۰۰ کاراکتر باشد.")]
    [Display(Name = "نام")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام خانوادگی الزامی است.")]
    [MaxLength(100, ErrorMessage = "نام خانوادگی نمی‌تواند بیشتر از ۱۰۰ کاراکتر باشد.")]
    [Display(Name = "نام خانوادگی")]
    public string LastName { get; set; } = string.Empty;

    [Display(Name = "جنسیت")]
    public Gender Gender { get; set; } = Gender.Unspecified;

    [EmailAddress(ErrorMessage = "فرمت ایمیل واردشده معتبر نیست.")]
    [MaxLength(200)]
    [Display(Name = "ایمیل (اختیاری)")]
    public string? Email { get; set; }

    [MaxLength(16)]
    [Display(Name = "کد معرف (اختیاری)")]
    public string? ReferralCode { get; set; }

    [Display(Name = "ساز مورد علاقه (اختیاری)")]
    public int? PreferredInstrumentId { get; set; }

    public List<InstrumentCardViewModel> Instruments { get; set; } = new();
}

public class InstrumentCardViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string EnglishName { get; set; } = string.Empty;
    public string? ImagePath { get; set; }
    public bool IsSelected { get; set; }
}

public class SelectInstrumentViewModel
{
    public int? SelectedInstrumentId { get; set; }
    public List<InstrumentCardViewModel> Instruments { get; set; } = new();
}

public class ClassTimeSlotViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string DayOfWeekLabel { get; set; } = string.Empty;
    public string TimeRangeLabel { get; set; } = string.Empty;
    public int RemainingCapacity { get; set; }
    public bool IsAvailable { get; set; }
    public bool IsSelected { get; set; }
}

public class SelectClassTimeViewModel
{
    public int? SelectedClassTimeId { get; set; }
    public List<ClassTimeSlotViewModel> Slots { get; set; } = new();
}
