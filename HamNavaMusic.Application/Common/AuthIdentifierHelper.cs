using System.Net.Mail;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Common;

public static class AuthIdentifierHelper
{
    public static OtpChannel DetectChannel(string? rawIdentifier)
    {
        var trimmed = (rawIdentifier ?? string.Empty).Trim();
        return trimmed.Contains('@', StringComparison.Ordinal)
            ? OtpChannel.Email
            : OtpChannel.Sms;
    }

    public static string NormalizeEmail(string? rawEmail)
        => (rawEmail ?? string.Empty).Trim().ToLowerInvariant();

    public static bool IsValidEmail(string? normalizedEmail)
    {
        if (string.IsNullOrWhiteSpace(normalizedEmail) || normalizedEmail.Length > 200)
            return false;

        if (normalizedEmail.Any(char.IsWhiteSpace))
            return false;

        if (!MailAddress.TryCreate(normalizedEmail, out var addr))
            return false;

        var atIndex = addr.Address.LastIndexOf('@');
        if (atIndex <= 0 || atIndex >= addr.Address.Length - 1)
            return false;

        var host = addr.Address[(atIndex + 1)..];
        return host.Contains('.', StringComparison.Ordinal) &&
               !host.StartsWith('.') &&
               !host.EndsWith('.');
    }
}
