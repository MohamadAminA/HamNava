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
    ServerError = 8,
    InvalidEmail = 9,
    MethodDisabled = 10,
    DuplicateTarget = 11
}

public record OtpRequestResult(
    bool Success,
    string NormalizedTarget,
    OtpChannel Channel,
    bool IsExistingUser,
    int CooldownSeconds,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None,
    bool RequiresOtp = true,
    bool NeedsRegistration = false,
    User? User = null);

public record OtpVerifyResult(
    bool Success,
    string NormalizedTarget,
    OtpChannel Channel,
    bool NeedsRegistration,
    User? User,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None);

public record SecondaryOtpRequestResult(
    bool Success,
    string NormalizedTarget,
    OtpChannel Channel,
    int CooldownSeconds,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None,
    bool RequiresOtp = true,
    string? VerificationToken = null);

public record SecondaryOtpVerifyResult(
    bool Success,
    string NormalizedTarget,
    OtpChannel Channel,
    string? VerificationToken,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None);

public record OperationResult(bool Success, string Message, User? User = null);

public record ContactChangeOtpRequestResult(
    bool Success,
    string NormalizedTarget,
    OtpChannel Channel,
    int CooldownSeconds,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None,
    bool RequiresOtp = true,
    User? User = null);

public record ContactChangeOtpVerifyResult(
    bool Success,
    string NormalizedTarget,
    OtpChannel Channel,
    User? User,
    string Message,
    OtpErrorKind ErrorKind = OtpErrorKind.None);

public interface IAuthService
{
    Task<OtpRequestResult> RequestOtpAsync(string rawIdentifier, CancellationToken ct = default);
    Task<OtpVerifyResult> VerifyOtpAsync(string rawIdentifier, string rawCode, CancellationToken ct = default);
    Task<SecondaryOtpRequestResult> RequestSecondaryOtpAsync(string registrationToken, string rawTarget, OtpChannel expectedChannel, CancellationToken ct = default);
    Task<SecondaryOtpVerifyResult> VerifySecondaryOtpAsync(string registrationToken, string rawTarget, OtpChannel expectedChannel, string rawCode, CancellationToken ct = default);
    Task<ContactChangeOtpRequestResult> RequestContactChangeOtpAsync(int userId, string rawTarget, OtpChannel channel, CancellationToken ct = default);
    Task<ContactChangeOtpVerifyResult> VerifyContactChangeOtpAsync(int userId, string rawTarget, OtpChannel channel, string rawCode, CancellationToken ct = default);
    Task<OperationResult> RegisterStudentAsync(RegisterViewModel model, OtpChannel primaryChannel, string verifiedPrimaryTarget, string? secondaryVerificationToken, CancellationToken ct = default);
    Task<List<InstrumentCardViewModel>> GetActiveInstrumentsAsync(int? selectedUserId = null, CancellationToken ct = default);
    Task<OperationResult> SaveStudentInstrumentAsync(int studentId, int? instrumentId, CancellationToken ct = default);
    Task<List<ClassTimeSlotViewModel>> GetAvailableClassTimesAsync(int studentId, CancellationToken ct = default);
    Task<OperationResult> SaveStudentClassTimeAsync(int studentId, int? classTimeId, bool skip, CancellationToken ct = default);
    string CreateRegistrationToken(OtpChannel channel, string normalizedTarget);
    bool ValidateRegistrationToken(string token, out OtpChannel channel, out string normalizedTarget);
    bool ValidateSecondaryVerificationToken(string token, OtpChannel expectedChannel, out string normalizedTarget);
    Task<bool> RecordReferralLinkVisitAsync(string referralCode, string visitorKey, string? ipAddress, CancellationToken ct = default);
    Task RecordUserLoginAsync(int userId, UserRole role, CancellationToken ct = default);
}
