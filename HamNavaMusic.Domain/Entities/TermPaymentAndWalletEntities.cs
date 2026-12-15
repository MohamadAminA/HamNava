using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HamNavaMusic.Domain.Entities;

public class TermPaymentOrder
{
    public int Id { get; set; }

    [Required, MaxLength(40)]
    public string OrderNumber { get; set; } = string.Empty;

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int InstrumentId { get; set; }
    public Instrument Instrument { get; set; } = null!;

    public int EnrollmentPlanId { get; set; }
    public EnrollmentPlan EnrollmentPlan { get; set; } = null!;

    [Required, MaxLength(120)]
    public string PlanNameSnapshot { get; set; } = string.Empty;

    public int DurationMinutes { get; set; }
    public EnrollmentPaymentType PaymentType { get; set; } = EnrollmentPaymentType.Standard;
    public int PeriodMonths { get; set; } = 1;
    public DateOnly PeriodStartDate { get; set; }
    public DateOnly PeriodEndDate { get; set; }

    [Required, MaxLength(200)]
    public string ScheduledDaysJson { get; set; } = "[]";

    public int CalculatedSessions { get; set; }
    public int? ApprovedSessions { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal PricePerSession { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal StandardTotalAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal PlanDiscountAmount { get; set; }

    public int? AppliedDiscountCodeId { get; set; }
    public DiscountCode? AppliedDiscountCodeEntity { get; set; }

    [MaxLength(32)]
    public string? AppliedDiscountCode { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal PromoDiscountAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal TotalAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal WalletUsedAmount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal PayableAmount { get; set; }

    public TermOrderPaymentMethod? PaymentMethod { get; set; }
    public TermPaymentOrderStatus Status { get; set; } = TermPaymentOrderStatus.AwaitingPaymentMethod;

    [MaxLength(120)]
    public string? ZarinpalAuthority { get; set; }

    [MaxLength(120)]
    public string? ZarinpalRefId { get; set; }

    [MaxLength(400)]
    public string? ReceiptImagePath { get; set; }

    public DateTimeOffset? ReceiptUploadedAt { get; set; }

    public int? ReviewerUserId { get; set; }
    public User? ReviewerUser { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    [MaxLength(500)]
    public string? ReviewerNotes { get; set; }

    public int? CreatedEnrollmentId { get; set; }
    public StudentEnrollment? CreatedEnrollment { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class StudentWalletTransaction
{
    public int Id { get; set; }

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public StudentWalletTransactionType TransactionType { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal Amount { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal BalanceAfter { get; set; }

    [MaxLength(400)]
    public string? Description { get; set; }

    public int? TermPaymentOrderId { get; set; }
    public TermPaymentOrder? TermPaymentOrder { get; set; }

    public int? CreatedByUserId { get; set; }
    public User? CreatedByUser { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
