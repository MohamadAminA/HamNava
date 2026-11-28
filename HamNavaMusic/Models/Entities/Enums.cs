namespace HamNavaMusic.Models.Entities;

public enum UserRole
{
    Student = 1,
    Teacher = 2,
    Admin = 3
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
