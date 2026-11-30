using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;

namespace HamNavaMusic.Application.Interfaces;

public enum OtpErrorKind
{
    None = 0,
    InvalidPhone = 1,
    RateLimited = 2,
    DailyLimitExceeded = 3,
    InvalidCode = 4,
    Expired = 5,
    MaxAttemptsReached = 6,
    AccountDisabled = 7,
    ServerError = 8
}

public record OtpRequestResult(
    bool Success,
    string NormalizedPhone,
    bool IsExistingUser,
    int CooldownSeconds,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None,
    bool RequiresOtp = true,
    bool NeedsRegistration = false,
    User? User = null);

public record OtpVerifyResult(
    bool Success,
    string NormalizedPhone,
    bool NeedsRegistration,
    User? User,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None);

public record OperationResult(bool Success, string Message, User? User = null);

public interface IAuthService
{
    Task<OtpRequestResult> RequestOtpAsync(string rawPhone, CancellationToken ct = default);
    Task<OtpVerifyResult> VerifyOtpAsync(string rawPhone, string rawCode, CancellationToken ct = default);
    Task<OperationResult> RegisterStudentAsync(RegisterViewModel model, string verifiedPhone, CancellationToken ct = default);
    Task<List<InstrumentCardViewModel>> GetActiveInstrumentsAsync(int? selectedUserId = null, CancellationToken ct = default);
    Task<OperationResult> SaveStudentInstrumentAsync(int studentId, int? instrumentId, CancellationToken ct = default);
    Task<List<ClassTimeSlotViewModel>> GetAvailableClassTimesAsync(int studentId, CancellationToken ct = default);
    Task<OperationResult> SaveStudentClassTimeAsync(int studentId, int? classTimeId, bool skip, CancellationToken ct = default);
    string CreateRegistrationToken(string normalizedPhone);
    bool ValidateRegistrationToken(string token, out string normalizedPhone);
    Task<bool> RecordReferralLinkVisitAsync(string referralCode, string visitorKey, string? ipAddress, CancellationToken ct = default);
}