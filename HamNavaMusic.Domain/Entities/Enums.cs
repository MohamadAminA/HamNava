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
