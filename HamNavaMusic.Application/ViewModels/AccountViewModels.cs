using System.ComponentModel.DataAnnotations;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.ViewModels;

public class PhoneStepViewModel
{
    [Required(ErrorMessage = "لطفاً شماره موبایل خود را وارد کنید.")]
    [Display(Name = "شماره موبایل")]
    public string PhoneNumber { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public class VerifyOtpViewModel
{
    [Required]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "لطفاً کد تأیید ۴ رقمی را وارد کنید.")]
    public string Code { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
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

    [MaxLength(16)]
    [Display(Name = "تاریخ تولد جلالی (اختیاری)")]
    public string? BirthDateJalali { get; set; }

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

public enum CalendarDayStatus
{
    OutOfMonth = 0,
    Past = 1,
    NoAvailability = 2,
    FullCapacity = 3,
    Available = 4
}

public enum SlotSelectionStatus
{
    Available = 1,
    BookedByOther = 2,
    SelectedByCurrentStudent = 3,
    StudentConflict = 4
}

public class SelectClassTimeEnrollmentOptionViewModel
{
    public int EnrollmentId { get; set; }
    public int TeacherId { get; set; }
    public string TeacherName { get; set; } = string.Empty;
    public string? TeacherImagePath { get; set; }
    public int InstrumentId { get; set; }
    public string InstrumentName { get; set; } = string.Empty;
    public int RemainingSessions { get; set; }
}

public class JalaliCalendarDayViewModel
{
    public string GregorianDateIso { get; set; } = string.Empty;
    public string JalaliDate { get; set; } = string.Empty;
    public string JalaliDateFa { get; set; } = string.Empty;
    public int JalaliDay { get; set; }
    public string JalaliDayFa { get; set; } = string.Empty;
    public string DayOfWeekName { get; set; } = string.Empty;
    public bool IsCurrentMonth { get; set; }
    public bool IsToday { get; set; }
    public bool IsSelected { get; set; }
    public bool IsSelectable { get; set; }
    public CalendarDayStatus Status { get; set; }
    public int AvailableSlotsCount { get; set; }
    public int BookedSlotsCount { get; set; }
    public bool HasStudentBooking { get; set; }
}

public class TwentyMinuteSlotViewModel
{
    public string StartTime { get; set; } = string.Empty;
    public string EndTime { get; set; } = string.Empty;
    public string TimeRangeFa { get; set; } = string.Empty;
    public string StartTimeFa { get; set; } = string.Empty;
    public string EndTimeFa { get; set; } = string.Empty;
    public int? RoomId { get; set; }
    public string? RoomName { get; set; }
    public int? TeacherAvailabilityId { get; set; }
    public SlotSelectionStatus Status { get; set; }
    public string StatusLabel { get; set; } = string.Empty;
    public bool IsSelectable { get; set; }
    public bool IsCurrentStudentBooking { get; set; }
}

public class JalaliCalendarMonthOptionViewModel
{
    public int Year { get; set; }
    public int Month { get; set; }
    public string LabelFa { get; set; } = string.Empty;
}

public class JalaliCalendarMonthViewModel
{
    public int JalaliYear { get; set; }
    public int JalaliMonth { get; set; }
    public string JalaliYearFa { get; set; } = string.Empty;
    public string JalaliMonthName { get; set; } = string.Empty;
    public string MonthTitleFa { get; set; } = string.Empty;
    public bool CanGoPrevMonth { get; set; }
    public bool CanGoNextMonth { get; set; }
    public int PrevYear { get; set; }
    public int PrevMonth { get; set; }
    public int NextYear { get; set; }
    public int NextMonth { get; set; }
    public List<JalaliCalendarMonthOptionViewModel> MonthOptions { get; set; } = [];
    public List<JalaliCalendarDayViewModel> Days { get; set; } = [];
    public string? FirstAvailableDateIso { get; set; }
    public string? FirstAvailableDateFa { get; set; }
}

public class SelectClassTimeViewModel
{
    public int? EnrollmentId { get; set; }
    public bool HasAssignedTeacher { get; set; }
    public int? TeacherId { get; set; }
    public string? TeacherName { get; set; }
    public string? TeacherImagePath { get; set; }
    public int? InstrumentId { get; set; }
    public string? InstrumentName { get; set; }
    public int RemainingSessions { get; set; }
    public List<SelectClassTimeEnrollmentOptionViewModel> Enrollments { get; set; } = [];

    public int SlotDurationMinutes { get; set; } = 20;
    public string TodayDateIso { get; set; } = string.Empty;
    public string TodayJalaliFa { get; set; } = string.Empty;
    public int CurrentJalaliYear { get; set; }
    public int CurrentJalaliMonth { get; set; }

    public JalaliCalendarMonthViewModel Calendar { get; set; } = new();

    public string? SelectedDateIso { get; set; }
    public string? SelectedDateLongFa { get; set; }
    public string? SelectedStartTime { get; set; }
    public string? SelectedEndTime { get; set; }
    public List<TwentyMinuteSlotViewModel> SelectedDaySlots { get; set; } = [];

    public string? ExistingBookingSummaryFa { get; set; }
    public string? StatusMessage { get; set; }
    public string? ErrorMessage { get; set; }

    // Legacy compatibility fields (unused by redesigned calendar UI)
    public int? SelectedClassTimeId { get; set; }
    public List<ClassTimeSlotViewModel> Slots { get; set; } = new();
}

public class BookTwentyMinuteClassTimeRequestDto
{
    public int? EnrollmentId { get; set; }
    public string SelectedDateIso { get; set; } = string.Empty;
    public string SelectedStartTime { get; set; } = string.Empty;
}
