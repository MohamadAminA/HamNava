using System.ComponentModel.DataAnnotations;

namespace HamNavaMusic.Domain.Entities;

public class User
{
    public int Id { get; set; }

    [Required, MaxLength(11)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string FirstName { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string LastName { get; set; } = string.Empty;

    [MaxLength(200)]
    public string? Email { get; set; }

    public Gender Gender { get; set; } = Gender.Unspecified;

    public UserRole Role { get; set; } = UserRole.Student;

    public bool IsActive { get; set; } = true;

    [Required, MaxLength(16)]
    public string ReferralCode { get; set; } = string.Empty;

    public int? ReferredByUserId { get; set; }
    public User? ReferredByUser { get; set; }

    [MaxLength(300)]
    public string? ProfileImagePath { get; set; }

    public decimal? CustomReferrerFixedAmount { get; set; }

    public decimal WalletBalance { get; set; } = 0m;

    [MaxLength(300)]
    public string? Bio { get; set; }

    public DateOnly? BirthDate { get; set; }

    [MaxLength(20)]
    public string? BankCardNumber { get; set; }

    [MaxLength(34)]
    public string? BankIban { get; set; }

    [MaxLength(150)]
    public string? BankAccountHolderName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public string FullName => $"{FirstName} {LastName}".Trim();

    public ICollection<StudentInstrument> StudentInstruments { get; set; } = new List<StudentInstrument>();
    public ICollection<StudentClassTimeSelection> ClassTimeSelections { get; set; } = new List<StudentClassTimeSelection>();
    public ICollection<TeacherInstrument> TeacherInstruments { get; set; } = new List<TeacherInstrument>();
    public ICollection<StudentEnrollment> StudentEnrollments { get; set; } = new List<StudentEnrollment>();
    public ICollection<StudentEnrollment> TeacherEnrollments { get; set; } = new List<StudentEnrollment>();
    public ICollection<TeacherAvailability> TeacherAvailabilities { get; set; } = new List<TeacherAvailability>();
    public ICollection<TeacherAvailabilityException> TeacherAvailabilityExceptions { get; set; } = new List<TeacherAvailabilityException>();
    public ICollection<ClassSession> TeacherSessions { get; set; } = new List<ClassSession>();
    public ICollection<ClassSession> StudentSessions { get; set; } = new List<ClassSession>();
    public ICollection<UserNotification> Notifications { get; set; } = new List<UserNotification>();
}
