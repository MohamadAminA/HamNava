using System.ComponentModel.DataAnnotations;

namespace HamNavaMusic.Domain.Entities;

public class OtpVerification
{
    public int Id { get; set; }

    [Required, MaxLength(200)]
    public string Target { get; set; } = string.Empty;

    public OtpChannel Channel { get; set; } = OtpChannel.Sms;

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

    [Required, MaxLength(200)]
    public string Target { get; set; } = string.Empty;

    public OtpChannel Channel { get; set; } = OtpChannel.Sms;

    public DateTimeOffset RequestedAt { get; set; }
    public OtpRequestStatus RequestStatus { get; set; }
}

/// <summary>
/// Compact append-only login record (UserId + compact Role flag + timestamp; name resolved via User FK).
/// </summary>
public class UserLoginLog
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public UserRole Role { get; set; }
    public DateTimeOffset LoggedInAt { get; set; }
}
