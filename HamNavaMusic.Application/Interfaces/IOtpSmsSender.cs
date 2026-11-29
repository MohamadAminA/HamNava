using HamNavaMusic.Application.Configuration;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record SmsSendResult(bool Success, bool IsSimulated, string Message);

public interface IOtpSmsSender
{
    Task<SmsSendResult> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default);
}

/// <summary>
/// Development/testing SMS adapter. Never claims a real SMS was sent and never logs OTPs in Production.
/// Replace or register a real provider (e.g. Kavenegar, Melipayamak, Faraz SMS) via DI in Production.
/// </summary>