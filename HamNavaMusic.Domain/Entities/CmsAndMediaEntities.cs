using System.ComponentModel.DataAnnotations;

namespace HamNavaMusic.Domain.Entities;

public class PublicSiteSetting
{
    public int Id { get; set; }

    [Required, MaxLength(150)]
    public string HeroTitle { get; set; } = "آکادمی موسیقی هم نوا";

    [Required, MaxLength(500)]
    public string HeroSubtitle { get; set; } = "خوش اومدی، اینجا هم نواست.\nجایی برای یادگیری موسیقی، آشنایی با سازها و پیدا کردن مسیر خودت.";

    [Required, MaxLength(80)]
    public string HeroCtaText { get; set; } = "شروع جلسه رایگان";

    [Required, MaxLength(200)]
    public string HeroCtaUrl { get; set; } = "#free-session";

    [Required, MaxLength(300)]
    public string HeroBackgroundImagePath { get; set; } = "/assets/media/img/hero-background.png";

    [MaxLength(40)]
    public string HeroStudentsCountText { get; set; } = "+۱۲۵";

    [MaxLength(40)]
    public string HeroTeachersCountText { get; set; } = "+۱۵";

    [MaxLength(40)]
    public string HeroInstrumentsCountText { get; set; } = "+۱۰";

    public bool ShowFreeTrialBanner { get; set; } = true;

    [MaxLength(120)]
    public string FreeTrialBadgeText { get; set; } = "هدیه شروع یادگیری در آکادمی هم نوا";

    [MaxLength(250)]
    public string FreeTrialHeading { get; set; } = "۶ جلسه اول رایگان؛ یک ماه و نیم شروع رایگان با همنوا!";

    [MaxLength(500)]
    public string FreeTrialDescription { get; set; } = "«بدون پرداخت هزینه، موسیقی رو شروع کنین، با فضای آموزش و اساتید آشنا شین و مسیر یادگیری رو بدون هزینه شروع کنین.»";

    [MaxLength(80)]
    public string FreeTrialCtaText { get; set; } = "شروع جلسات رایگان";

    public bool ShowCtaBanner { get; set; } = true;

    [MaxLength(150)]
    public string CtaHeading { get; set; } = "آیا آماده شروع هستی؟";

    [MaxLength(350)]
    public string CtaSubtext { get; set; } = "همین حالا می‌توانید برای جلسه مشاوره و تعیین سطح رایگان خود اقدام کنید.";

    [MaxLength(80)]
    public string CtaButtonText { get; set; } = "ثبت‌نام در کلاس‌ها";

    [MaxLength(200)]
    public string CtaButtonUrl { get; set; } = "/Account/Login";

    [MaxLength(350)]
    public string FooterSubtitle { get; set; } = "آموزش حرفه‌ای موسیقی برای علاقه‌مندان";

    [MaxLength(400)]
    public string AddressText { get; set; } = "خیابان چهارباغ پایین، بعد از بانک ملی، نرسیده به دروازه دولت، طبقه بالا پاساژ عبداللهی، واحد ۴";

    [MaxLength(40)]
    public string PrimaryPhone { get; set; } = "0913 456 9176";

    [MaxLength(40)]
    public string SecondaryPhone { get; set; } = "0901 334 8988";

    [MaxLength(300)]
    public string MapNeshanUrl { get; set; } = "https://nshn.ir/2bZ3fpyxnbVZ";

    [MaxLength(300)]
    public string InstagramUrl { get; set; } = "https://www.instagram.com/mr.amin_piano";

    [MaxLength(300)]
    public string? TelegramUrl { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

public class PublicContentItem
{
    public int Id { get; set; }

    public PublicContentSectionType SectionType { get; set; }

    [Required, MaxLength(180)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(200)]
    public string? Subtitle { get; set; }

    [MaxLength(2000)]
    public string? Description { get; set; }

    [MaxLength(80)]
    public string? BadgeText { get; set; }

    [MaxLength(300)]
    public string? ImagePath { get; set; }

    [MaxLength(300)]
    public string? VideoPath { get; set; }

    [MaxLength(220)]
    public string? AltText { get; set; }

    [MaxLength(300)]
    public string? LinkUrl { get; set; }

    [MaxLength(80)]
    public string? Category { get; set; }

    public int DisplayOrder { get; set; } = 1;
    public bool IsVisible { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class ContactMessage
{
    public int Id { get; set; }

    [Required, MaxLength(120)]
    public string FullName { get; set; } = string.Empty;

    [Required, MaxLength(30)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, MaxLength(2000)]
    public string Message { get; set; } = string.Empty;

    public bool IsReviewed { get; set; } = false;
    public DateTimeOffset CreatedAt { get; set; }
}

public class EducationalMedia
{
    public int Id { get; set; }

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int? StudentId { get; set; }
    public User? Student { get; set; }

    public int? EnrollmentId { get; set; }
    public StudentEnrollment? Enrollment { get; set; }

    public int? InstrumentId { get; set; }
    public Instrument? Instrument { get; set; }

    public int? ClassSessionId { get; set; }
    public ClassSession? ClassSession { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string? Description { get; set; }

    [MaxLength(200)]
    public string? LessonTopic { get; set; }

    public EducationalMediaType MediaType { get; set; }
    public EducationalMediaVisibility Visibility { get; set; } = EducationalMediaVisibility.AssignedStudentOnly;

    [Required, MaxLength(400)]
    public string StorageRelativePath { get; set; } = string.Empty;

    [Required, MaxLength(255)]
    public string OriginalFileName { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string ContentType { get; set; } = string.Empty;

    public long FileSizeBytes { get; set; }

    public bool IsVisible { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
