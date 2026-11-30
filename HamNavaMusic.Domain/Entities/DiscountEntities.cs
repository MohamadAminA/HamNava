using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HamNavaMusic.Domain.Entities;

public class DiscountCode
{
    public int Id { get; set; }

    [Required, MaxLength(32)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    public DiscountValueType DiscountType { get; set; } = DiscountValueType.Percent;

    [Column(TypeName = "numeric(18,2)")]
    public decimal DiscountValue { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal? MaxDiscountAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal MinPurchaseAmount { get; set; }

    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }

    public int? UsageLimit { get; set; }
    public int PerUserUsageLimit { get; set; } = 1;
    public int UsedCount { get; set; } = 0;

    public bool IsActive { get; set; } = true;
    public bool IsApproved { get; set; } = true;

    public bool IsBirthdayGenerated { get; set; } = false;
    public int? BirthdayCycleYear { get; set; }

    public int? OwnerTeacherId { get; set; }
    public User? OwnerTeacher { get; set; }

    [Column(TypeName = "numeric(5,2)")]
    public decimal? TeacherCommissionPercent { get; set; }

    public int? TargetUserId { get; set; }
    public User? TargetUser { get; set; }

    [MaxLength(200)]
    public string? AllowedPlanIdsCsv { get; set; }

    [MaxLength(200)]
    public string? AllowedInstrumentIdsCsv { get; set; }

    [MaxLength(400)]
    public string? AllowedUserIdsCsv { get; set; }

    public int? CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<DiscountRedemption> Redemptions { get; set; } = new List<DiscountRedemption>();
}

public class DiscountRedemption
{
    public int Id { get; set; }

    public int DiscountCodeId { get; set; }
    public DiscountCode DiscountCode { get; set; } = null!;

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    public int EnrollmentId { get; set; }
    public StudentEnrollment Enrollment { get; set; } = null!;

    [Column(TypeName = "numeric(18,2)")]
    public decimal OriginalAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal DiscountAppliedAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal FinalAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal TeacherCommissionAmount { get; set; }

    public DateTimeOffset RedeemedAt { get; set; }
}
