namespace HamNavaMusic.Domain.Entities;

public enum UserRole
{
    Student = 1,
    Teacher = 2,
    Admin = 3,
    Referrer = 4
}

public enum Gender
{
    Unspecified = 0,
    Female = 1,
    Male = 2
}

public enum OtpChannel
{
    Sms = 1,
    Email = 2
}

public enum OtpRequestStatus
{
    Sent = 1,
    RateLimited = 2,
    DailyLimitExceeded = 3,
    Failed = 4
}

public enum ClassTimeSelectionStatus
{
    Selected = 1,
    Skipped = 2,
    Cancelled = 3
}

public enum SessionType
{
    Regular = 1,
    MakeUp = 2,
    Trial = 3
}

public enum SessionBookingStatus
{
    Open = 1,
    Booked = 2,
    Cancelled = 3
}

public enum AttendanceStatus
{
    Pending = 0,
    Present = 1,
    AuthorizedAbsence = 2,
    UnauthorizedAbsence = 3,
    ClassHoliday = 4,
    ClassCancelled = 5
}

public enum AvailabilityExceptionType
{
    Unavailable = 1,
    CustomHours = 2
}

public enum StudentRequestType
{
    AuthorizedAbsence = 1,
    Reschedule = 2
}

public enum StudentRequestStatus
{
    PendingReview = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4,
    Completed = 5,
    Superseded = 6
}

public enum FinancialTransactionType
{
    TeacherShare = 1,
    AcademyShare = 2,
    ReferrerShare = 3,
    AdjustmentReversal = 4
}

public enum ReferrerShareType
{
    Percent = 1,
    FixedAmount = 2
}

public enum EnrollmentPaymentType
{
    Standard = 1,
    Upfront = 2
}

public enum DiscountValueType
{
    Percent = 1,
    FixedAmount = 2
}

public enum PublicContentSectionType
{
    WorldShowcase = 1,
    HomepageTeacher = 2,
    StudentShowcase = 3,
    BlogArticle = 4,
    GalleryMedia = 5,
    PromotionalBanner = 6
}

public enum RentalUnitCondition
{
    Good = 1,
    MinorWear = 2,
    Damaged = 3,
    UnderMaintenance = 4
}

public enum RentalUnitAvailability
{
    Available = 1,
    Reserved = 2,
    Rented = 3,
    Unavailable = 4
}

public enum RentalRequestStatus
{
    PendingTeacherReview = 1,
    ForwardedToAdmin = 2,
    Approved = 3,
    Active = 4,
    Returned = 5,
    Rejected = 6,
    Cancelled = 7
}

public enum PracticeAssignmentStatus
{
    Pending = 1,
    InProgress = 2,
    Submitted = 3,
    NeedsRevision = 4,
    Completed = 5
}

public enum EducationalMediaType
{
    Image = 1,
    Video = 2
}

public enum EducationalMediaVisibility
{
    PrivateDraft = 0,
    AssignedStudentOnly = 1,
    TeacherStudents = 2,
    InstrumentEnrolledStudents = 3
}

public enum WithdrawalRequestStatus
{
    Pending = 1,
    Approved = 2,
    Paid = 3,
    Rejected = 4,
    Cancelled = 5
}

public enum SmsDeliveryStatus
{
    Sent = 1,
    Simulated = 2,
    Failed = 3
}

public enum TermOrderPaymentMethod
{
    Zarinpal = 1,
    CardToCard = 2,
    WalletOnly = 3
}

public enum TermPaymentOrderStatus
{
    AwaitingPaymentMethod = 1,
    PendingGateway = 2,
    PendingCardReview = 3,
    Approved = 4,
    Rejected = 5,
    Cancelled = 6
}

public enum StudentWalletTransactionType
{
    ManualCredit = 1,
    TermPaymentDebit = 2,
    Adjustment = 3
}
