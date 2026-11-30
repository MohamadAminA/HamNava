using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record RentalInventoryUnitDto(
    int Id,
    int RentalInstrumentId,
    string SerialNumber,
    string? AssetCode,
    RentalUnitCondition ConditionStatus,
    string ConditionLabel,
    RentalUnitAvailability AvailabilityStatus,
    string AvailabilityLabel,
    string? Notes,
    string? CurrentStudentName,
    string? ActiveDueDateJalali);

public record RentalInstrumentItemDto(
    int Id,
    int? InstrumentId,
    string? InstrumentName,
    string Title,
    string? BrandModel,
    string? Description,
    string? ImagePath,
    decimal DailyRate,
    decimal MonthlyRate,
    decimal DepositAmount,
    int MinRentalDays,
    int MaxRentalDays,
    string? ConditionsText,
    bool IsActive,
    int TotalUnits,
    int AvailableUnits,
    int ReservedUnits,
    int RentedUnits,
    int UnavailableUnits,
    List<RentalInventoryUnitDto> Units);

public record InstrumentRentalItemDto(
    int Id,
    int RentalInstrumentId,
    string InstrumentTitle,
    string? BrandModel,
    string? ImagePath,
    int? RentalInventoryUnitId,
    string? UnitSerialNumber,
    int StudentId,
    string StudentName,
    string StudentPhone,
    int? TeacherId,
    string? TeacherName,
    RentalRequestStatus Status,
    string StatusLabel,
    string RequestedStartJalali,
    string RequestedEndJalali,
    int DurationDays,
    string? ActualStartJalali,
    string? DueDateJalali,
    string? ReturnedDateJalali,
    decimal RentalFee,
    decimal DepositAmount,
    bool IsPaid,
    string? StudentNotes,
    string? TeacherNotes,
    string? AdminNotes,
    string? ReturnConditionNotes,
    bool RenewalPending,
    int? RenewalRequestedDays,
    string? RenewalNote,
    string CreatedAtJalali);

public record SaveRentalInstrumentRequestDto(
    int? Id,
    int? InstrumentId,
    string Title,
    string? BrandModel,
    string? Description,
    string? ImagePath,
    decimal DailyRate,
    decimal MonthlyRate,
    decimal DepositAmount,
    int MinRentalDays,
    int MaxRentalDays,
    string? ConditionsText,
    bool IsActive);

public record SaveRentalUnitRequestDto(
    int? Id,
    int RentalInstrumentId,
    string SerialNumber,
    string? AssetCode,
    RentalUnitCondition ConditionStatus,
    RentalUnitAvailability AvailabilityStatus,
    string? Notes);

public record SubmitRentalRequestDto(
    int RentalInstrumentId,
    string StartJalaliDate,
    int DurationDays,
    string? StudentNotes);

public record ReviewRentalRequestDto(
    int RentalId,
    string Action, // "forward", "approve", "reject", "handover", "return", "approve_renewal", "reject_renewal", "cancel"
    int? UnitId = null,
    string? Notes = null,
    RentalUnitCondition? ReturnCondition = null,
    bool MarkPaid = false);

public interface IRentalService
{
    Task<List<RentalInstrumentItemDto>> GetRentalCatalogAsync(
        bool onlyActive = false,
        DateOnly? checkStartDate = null,
        DateOnly? checkEndDate = null,
        CancellationToken ct = default);

    Task<List<InstrumentRentalItemDto>> GetRentalsAsync(
        int actorUserId,
        UserRole actorRole,
        RentalRequestStatus? statusFilter = null,
        CancellationToken ct = default);

    Task<ServiceResult> SaveRentalInstrumentAsync(
        int adminUserId,
        SaveRentalInstrumentRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> SaveRentalUnitAsync(
        int adminUserId,
        SaveRentalUnitRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> SubmitStudentRentalRequestAsync(
        int studentId,
        SubmitRentalRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> RequestRentalRenewalAsync(
        int studentId,
        int rentalId,
        int extraDays,
        string? note,
        CancellationToken ct = default);

    Task<ServiceResult> ProcessRentalActionAsync(
        int actorUserId,
        UserRole actorRole,
        ReviewRentalRequestDto req,
        CancellationToken ct = default);
}
