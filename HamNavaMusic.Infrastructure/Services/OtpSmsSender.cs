using HamNavaMusic.Application.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;

namespace HamNavaMusic.Infrastructure.Services;

public class DevelopmentOtpSmsSender(
    IOptions<SmsProviderOptions> options,
    bool isDevelopment = true,
    string? contentRootPath = null,
    ILogger<DevelopmentOtpSmsSender>? logger = null) : IOtpSmsSender
{
    private readonly SmsProviderOptions _options = options.Value;
    private readonly bool _isDevelopment = isDevelopment;
    private readonly string _contentRootPath = contentRootPath ?? Directory.GetCurrentDirectory();
    private readonly ILogger<DevelopmentOtpSmsSender>? _logger = logger;

    public async Task<SmsSendResult> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default)
    {
        if (_isDevelopment)
        {
            // Controlled dev-only inspection file outside wwwroot; never exposed in HTTP/HTML or Production logs.
            var appDataDir = Path.Combine(_contentRootPath, "App_Data");
            Directory.CreateDirectory(appDataDir);
            var devFile = Path.Combine(appDataDir, "dev-last-otp.txt");
            var line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] Phone={phoneNumber} | OTP={otpCode} | Provider={_options.ProviderName}{Environment.NewLine}";
            await File.WriteAllTextAsync(devFile, line, cancellationToken);
            System.Diagnostics.Debug.WriteLine($"[DEV OTP] {phoneNumber} -> {otpCode}");
        }

        _logger?.LogInformation(
            "SMS dispatched {EventKind} SmsSection={SmsSection} PhoneNumber={PhoneNumber} Provider={ProviderName} SmsStatus={SmsStatus} IsSimulated={IsSimulated}",
            "SmsSent",
            "OTP (احراز هویت)",
            phoneNumber,
            _options.ProviderName,
            "Simulated",
            true);

        return new SmsSendResult(
            Success: true,
            IsSimulated: true,
            Message: "ارسال شبیه‌سازی‌شده در محیط توسعه انجام شد.");
    }
}

public class KavenegarOtpSmsSender(
    IKavenegarSmsClient kavenegarClient,
    IOptions<SmsProviderOptions> options,
    ILogger<KavenegarOtpSmsSender>? logger = null) : IOtpSmsSender
{
    private readonly IKavenegarSmsClient _kavenegarClient = kavenegarClient;
    private readonly SmsProviderOptions _options = options.Value;
    private readonly ILogger<KavenegarOtpSmsSender>? _logger = logger;

    public async Task<SmsSendResult> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default)
    {
        var normalizedPhone = PhoneNumberNormalizer.Normalize(phoneNumber);
        var result = await _kavenegarClient.SendVerifyLookupAsync(
            normalizedPhone,
            otpCode,
            _options.VerifyTemplateName,
            cancellationToken: cancellationToken);

        if (result.Success)
        {
            _logger?.LogInformation(
                "SMS dispatched {EventKind} SmsSection={SmsSection} PhoneNumber={PhoneNumber} Provider={ProviderName} Template={Template} MessageId={MessageId} SmsStatus={SmsStatus} IsSimulated={IsSimulated}",
                "SmsSent",
                "OTP (احراز هویت)",
                normalizedPhone,
                "Kavenegar",
                _options.VerifyTemplateName,
                result.MessageId,
                "Sent",
                false);
        }
        else
        {
            _logger?.LogWarning(
                "SMS delivery failed {EventKind} SmsSection={SmsSection} PhoneNumber={PhoneNumber} Provider={ProviderName} Template={Template} StatusCode={StatusCode} Reason={Reason}",
                "SmsFailed",
                "OTP (احراز هویت)",
                normalizedPhone,
                "Kavenegar",
                _options.VerifyTemplateName,
                result.StatusCode,
                result.Message);
        }

        return new SmsSendResult(
            Success: result.Success,
            IsSimulated: false,
            Message: result.Message);
    }
}