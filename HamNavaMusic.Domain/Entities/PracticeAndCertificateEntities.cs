using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HamNavaMusic.Domain.Entities;

public class PracticeAssignment
{
    public int Id { get; set; }

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int? EnrollmentId { get; set; }
    public StudentEnrollment? Enrollment { get; set; }

    public int? InstrumentId { get; set; }
    public Instrument? Instrument { get; set; }

    public int? ClassSessionId { get; set; }
    public ClassSession? ClassSession { get; set; }

    [Required, MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(200)]
    public string? LessonTopic { get; set; }

    [Required, MaxLength(3000)]
    public string Instructions { get; set; } = string.Empty;

    [MaxLength(2000)]
    public string? PracticeNotes { get; set; }

    public DateOnly? DueDate { get; set; }

    public PracticeAssignmentStatus Status { get; set; } = PracticeAssignmentStatus.Pending;

    public int StudentProgressPercent { get; set; } = 0;

    [MaxLength(2000)]
    public string? StudentNotes { get; set; }

    public DateTimeOffset? StudentSubmittedAt { get; set; }

    [MaxLength(2000)]
    public string? TeacherFeedback { get; set; }

    public DateTimeOffset? TeacherReviewedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class CourseCertificate
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string CertificateNumber { get; set; } = string.Empty;

    [Required, MaxLength(24)]
    public string VerificationCode { get; set; } = string.Empty;

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int InstrumentId { get; set; }
    public Instrument Instrument { get; set; } = null!;

    public int EnrollmentId { get; set; }
    public StudentEnrollment Enrollment { get; set; } = null!;

    [Required, MaxLength(200)]
    public string CourseTitle { get; set; } = string.Empty;

    public int CompletedSessionsCount { get; set; }

    [Column(TypeName = "numeric(6,1)")]
    public decimal TotalHours { get; set; }

    public DateOnly CompletionDate { get; set; }
    public DateTimeOffset IssuedAt { get; set; }

    public int? IssuedByUserId { get; set; }
    public User? IssuedByUser { get; set; }

    public bool IsRevoked { get; set; } = false;

    [MaxLength(500)]
    public string? Notes { get; set; }
}
