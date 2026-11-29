using HamNavaMusic.Application.Configuration;
using Microsoft.Extensions.Options;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;

namespace HamNavaMusic.Infrastructure.Services;

public class DevelopmentOtpSmsSender(
    IOptions<SmsProviderOptions> options,
    bool isDevelopment = true,
    string? contentRootPath = null) : IOtpSmsSender
{
    private readonly SmsProviderOptions _options = options.Value;
    private readonly bool _isDevelopment = isDevelopment;
    private readonly string _contentRootPath = contentRootPath ?? Directory.GetCurrentDirectory();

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

        return new SmsSendResult(
            Success: true,
            IsSimulated: true,
            Message: "ارسال شبیه‌سازی‌شده در محیط توسعه انجام شد.");
    }
}