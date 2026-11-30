using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HamNavaMusic.Domain.Entities;

public class WithdrawalRequest
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public UserRole UserRole { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal RequestedAmount { get; set; }

    [MaxLength(20)]
    public string? BankCardNumber { get; set; }

    [MaxLength(34)]
    public string? BankIban { get; set; }

    [MaxLength(150)]
    public string? AccountHolderName { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    public WithdrawalRequestStatus Status { get; set; } = WithdrawalRequestStatus.Pending;

    [MaxLength(500)]
    public string? RejectionReason { get; set; }

    [MaxLength(500)]
    public string? AdminNotes { get; set; }

    public int? ProcessedByUserId { get; set; }
    public User? ProcessedByUser { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }

    public int? TeacherPayoutId { get; set; }
    public TeacherPayout? TeacherPayout { get; set; }

    public int? ReferrerPayoutId { get; set; }
    public ReferrerPayout? ReferrerPayout { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class ReferrerPayout
{
    public int Id { get; set; }

    public int ReferrerId { get; set; }
    public User Referrer { get; set; } = null!;

    [Column(TypeName = "numeric(18,2)")]
    public decimal Amount { get; set; }

    public bool IsFullSettlement { get; set; } = false;

    [MaxLength(300)]
    public string? Description { get; set; }

    public int PaidByUserId { get; set; }
    public User PaidByUser { get; set; } = null!;

    public DateTimeOffset PaidAt { get; set; }
}

public class SmsTemplate
{
    public int Id { get; set; }

    [Required, MaxLength(120)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(1000)]
    public string Body { get; set; } = string.Empty;

    [MaxLength(60)]
    public string? Category { get; set; }

    public int? OwnerTeacherId { get; set; }
    public User? OwnerTeacher { get; set; }

    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

public class SmsMessageLog
{
    public int Id { get; set; }
    public Guid BatchId { get; set; }

    public int SenderUserId { get; set; }
    public User SenderUser { get; set; } = null!;

    public int? RecipientUserId { get; set; }
    public User? RecipientUser { get; set; }

    [MaxLength(150)]
    public string? RecipientName { get; set; }

    [Required, MaxLength(20)]
    public string PhoneNumber { get; set; } = string.Empty;

    [Required, MaxLength(1000)]
    public string MessageBody { get; set; } = string.Empty;

    public int? TemplateId { get; set; }
    public SmsTemplate? Template { get; set; }

    public SmsDeliveryStatus Status { get; set; }

    [MaxLength(300)]
    public string? ProviderResponse { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public class ReferralLinkVisit
{
    public int Id { get; set; }

    public int ReferrerUserId { get; set; }
    public User ReferrerUser { get; set; } = null!;

    [Required, MaxLength(64)]
    public string VisitorSessionKey { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? IpAddress { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
