using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HamNavaMusic.Domain.Entities;

public class RentalInstrument
{
    public int Id { get; set; }

    public int? InstrumentId { get; set; }
    public Instrument? Instrument { get; set; }

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? BrandModel { get; set; }

    [MaxLength(1500)]
    public string? Description { get; set; }

    [MaxLength(300)]
    public string? ImagePath { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal DailyRate { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal MonthlyRate { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal DepositAmount { get; set; }

    public int MinRentalDays { get; set; } = 7;
    public int MaxRentalDays { get; set; } = 90;

    [MaxLength(1000)]
    public string? ConditionsText { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<RentalInventoryUnit> Units { get; set; } = new List<RentalInventoryUnit>();
    public ICollection<InstrumentRental> Rentals { get; set; } = new List<InstrumentRental>();
}

public class RentalInventoryUnit
{
    public int Id { get; set; }

    public int RentalInstrumentId { get; set; }
    public RentalInstrument RentalInstrument { get; set; } = null!;

    [Required, MaxLength(80)]
    public string SerialNumber { get; set; } = string.Empty;

    [MaxLength(50)]
    public string? AssetCode { get; set; }

    public RentalUnitCondition ConditionStatus { get; set; } = RentalUnitCondition.Good;
    public RentalUnitAvailability AvailabilityStatus { get; set; } = RentalUnitAvailability.Available;

    [MaxLength(500)]
    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<InstrumentRental> Rentals { get; set; } = new List<InstrumentRental>();
}

public class InstrumentRental
{
    public int Id { get; set; }

    public int RentalInstrumentId { get; set; }
    public RentalInstrument RentalInstrument { get; set; } = null!;

    public int? RentalInventoryUnitId { get; set; }
    public RentalInventoryUnit? RentalInventoryUnit { get; set; }

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int? TeacherId { get; set; }
    public User? Teacher { get; set; }

    public RentalRequestStatus Status { get; set; } = RentalRequestStatus.PendingTeacherReview;

    public DateOnly RequestedStartDate { get; set; }
    public DateOnly RequestedEndDate { get; set; }
    public int DurationDays { get; set; }

    public DateOnly? ActualStartDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? ReturnedDate { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal RentalFee { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal DepositAmount { get; set; }

    public bool IsPaid { get; set; } = false;

    [MaxLength(600)]
    public string? StudentNotes { get; set; }

    [MaxLength(600)]
    public string? TeacherNotes { get; set; }

    [MaxLength(600)]
    public string? AdminNotes { get; set; }

    [MaxLength(600)]
    public string? ReturnConditionNotes { get; set; }

    public int? ReviewedByTeacherId { get; set; }
    public User? ReviewedByTeacher { get; set; }

    public int? ReviewedByAdminId { get; set; }
    public User? ReviewedByAdmin { get; set; }

    public int? RenewalRequestedDays { get; set; }
    public bool RenewalPending { get; set; } = false;

    [MaxLength(400)]
    public string? RenewalNote { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
