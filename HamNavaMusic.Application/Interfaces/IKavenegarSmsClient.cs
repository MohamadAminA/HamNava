namespace HamNavaMusic.Application.Interfaces;

public record KavenegarSendResult(
    bool Success,
    int StatusCode,
    long? MessageId = null,
    int? DeliveryStatus = null,
    string? DeliveryStatusText = null,
    int? Cost = null,
    string Message = "");

public record KavenegarAccountInfoResult(
    bool Success,
    int StatusCode,
    long? RemainCreditRials = null,
    long? ExpireDateUnix = null,
    string? AccountType = null,
    string Message = "");

public interface IKavenegarSmsClient
{
    Task<KavenegarSendResult> SendVerifyLookupAsync(
        string receptor,
        string token,
        string template,
        string? token2 = null,
        string? token3 = null,
        CancellationToken cancellationToken = default);

    Task<KavenegarSendResult> SendSmsAsync(
        string receptor,
        string message,
        string? sender = null,
        CancellationToken cancellationToken = default);

    Task<KavenegarAccountInfoResult> GetAccountInfoAsync(
        CancellationToken cancellationToken = default);
}
