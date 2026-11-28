using System.ComponentModel.DataAnnotations;

namespace HamNavaMusic.Models.Entities;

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

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<StudentInstrument> StudentInstruments { get; set; } = new List<StudentInstrument>();
    public ICollection<StudentClassTimeSelection> ClassTimeSelections { get; set; } = new List<StudentClassTimeSelection>();
}
