using HamNavaMusic.Configuration;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Services;

public record SmsSendResult(bool Success, bool IsSimulated, string Message);

public interface IOtpSmsSender
{
    Task<SmsSendResult> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default);
}

/// <summary>
/// Development/testing SMS adapter. Never claims a real SMS was sent and never logs OTPs in Production.
/// Replace or register a real provider (e.g. Kavenegar, Melipayamak, Faraz SMS) via DI in Production.
/// </summary>
public class DevelopmentOtpSmsSender(
    IWebHostEnvironment environment,
    IOptions<SmsProviderOptions> options) : IOtpSmsSender
{
    private readonly IWebHostEnvironment _environment = environment;
    private readonly SmsProviderOptions _options = options.Value;

    public async Task<SmsSendResult> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default)
    {
        if (_environment.IsDevelopment())
        {
            // Controlled dev-only inspection file outside wwwroot; never exposed in HTTP/HTML or Production logs.
            var appDataDir = Path.Combine(_environment.ContentRootPath, "App_Data");
            Directory.CreateDirectory(appDataDir);
            var devFile = Path.Combine(appDataDir, "dev-last-otp.txt");
            var line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] Phone={phoneNumber} | OTP={otpCode} | Provider={_options.ProviderName}{Environment.NewLine}";
            await File.WriteAllTextAsync(devFile, line, cancellationToken);
            System.Diagnostics.Debug.WriteLine($"[DEV OTP] {phoneNumber} -> {otpCode}");
        }

        return new SmsSendResult(
            Success: true,
            IsSimulated: true,
            Message: "ارسال شبیه‌سازی‌شده در محیط توسعه انجام شد.");
    }
}
