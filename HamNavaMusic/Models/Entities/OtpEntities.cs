using System.ComponentModel.DataAnnotations;

namespace HamNavaMusic.Models.Entities;

public class OtpVerification
{
    public int Id { get; set; }

    [Required, MaxLength(11)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, MaxLength(128)]
    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public int FailedAttempts { get; set; }
    public bool IsUsed { get; set; }
}

public class OtpRequestLog
{
    public int Id { get; set; }

    [Required, MaxLength(11)]
    public string PhoneNumber { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }
    public OtpRequestStatus RequestStatus { get; set; }
}
