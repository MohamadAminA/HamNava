using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Infrastructure.Services;

public class SmtpOtpEmailSender(
    IOptions<EmailSettings> options,
    ILogger<SmtpOtpEmailSender>? logger = null,
    string? contentRootPath = null) : IOtpEmailSender
{
    private const string LogoContentId = "hamnava-logo";
    private readonly EmailSettings _settings = options.Value;
    private readonly ILogger<SmtpOtpEmailSender>? _logger = logger;
    private readonly string? _contentRootPath = contentRootPath;

    public async Task<EmailSendResult> SendOtpAsync(string email, string otpCode, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.FromEmail) ||
            string.IsNullOrWhiteSpace(_settings.FromPassword) ||
            string.IsNullOrWhiteSpace(_settings.SmtpHost))
        {
            _logger?.LogError("EmailSettings is incomplete (FromEmail, FromPassword, or SmtpHost is missing).");
            return new EmailSendResult(false, "تنظیمات ارسال ایمیل در سرور کامل نیست.");
        }

        try
        {
            var logoPath = ResolveLogoFilePath();
            var hasInlineLogo = logoPath is not null;
            var htmlBody = BuildOtpHtmlBody(otpCode, hasInlineLogo);

            using var message = new MailMessage
            {
                From = new MailAddress(_settings.FromEmail.Trim(), "آموزشگاه هم‌نوا", Encoding.UTF8),
                Subject = $"کد تأیید هم‌نوا: {otpCode}",
                SubjectEncoding = Encoding.UTF8,
                BodyEncoding = Encoding.UTF8,
                IsBodyHtml = true
            };
            message.To.Add(new MailAddress(email.Trim()));

            var htmlView = AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, MediaTypeNames.Text.Html);
            if (hasInlineLogo && logoPath is not null)
            {
                var logoResource = new LinkedResource(logoPath, "image/png")
                {
                    ContentId = LogoContentId,
                    TransferEncoding = TransferEncoding.Base64
                };
                logoResource.ContentType.Name = "logo-header.png";
                htmlView.LinkedResources.Add(logoResource);
            }
            message.AlternateViews.Add(htmlView);

            using var client = new SmtpClient(_settings.SmtpHost.Trim(), _settings.SmtpPort)
            {
                EnableSsl = _settings.EnableSsl,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(_settings.FromEmail.Trim(), _settings.FromPassword),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = _settings.Timeout > 0 ? _settings.Timeout : 30000
            };

            await client.SendMailAsync(message, cancellationToken);

            _logger?.LogInformation(
                "Email OTP dispatched {EventKind} RecipientEmail={RecipientEmail} SmtpHost={SmtpHost}",
                "EmailOtpSent",
                email,
                _settings.SmtpHost);

            return new EmailSendResult(true, "ایمیل کد تأیید با موفقیت ارسال شد.");
        }
        catch (Exception ex)
        {
            _logger?.LogError(
                ex,
                "Email OTP delivery failed {EventKind} RecipientEmail={RecipientEmail} SmtpHost={SmtpHost}",
                "EmailOtpFailed",
                email,
                _settings.SmtpHost);

            return new EmailSendResult(false, "خطا در ارسال ایمیل کد تأیید.");
        }
    }

    private string? ResolveLogoFilePath()
    {
        var candidates = new[]
        {
            string.IsNullOrWhiteSpace(_contentRootPath)
                ? null
                : Path.Combine(_contentRootPath, "wwwroot", "assets", "media", "logo", "logo header.png"),
            Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "assets", "media", "logo", "logo header.png"),
            Path.Combine(AppContext.BaseDirectory, "wwwroot", "assets", "media", "logo", "logo header.png")
        };

        return candidates.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path));
    }

    public static string BuildOtpHtmlBody(string otpCode, bool hasInlineLogo = true)
    {
        var safeCode = WebUtility.HtmlEncode(otpCode);
        var logoCell = hasInlineLogo
            ? $"""
               <td style="vertical-align:middle;padding-left:10px;">
                   <img src="cid:{LogoContentId}" alt="هم‌نوا" width="38" height="38" style="display:block;width:38px;height:38px;border-radius:11px;object-fit:contain;background-color:#FFFFFF;padding:3px;border:1px solid #E2D9D0;" />
               </td>
               """
            : string.Empty;

        return $"""
            <!DOCTYPE html>
            <html lang="fa" dir="rtl">
            <head>
                <meta charset="utf-8" />
                <meta name="viewport" content="width=device-width, initial-scale=1.0" />
                <meta name="color-scheme" content="light only" />
                <meta name="supported-color-schemes" content="light only" />
            </head>
            <body bgcolor="#FFFFFF" style="margin:0;padding:24px;background-color:#FFFFFF;font-family:Tahoma,Arial,sans-serif;color:#000000;direction:rtl;">
                <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" bgcolor="#FFFFFF" style="background-color:#FFFFFF;width:100%;">
                    <tr>
                        <td align="center" bgcolor="#FFFFFF" style="background-color:#FFFFFF;padding:8px 0;">
                            <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" style="max-width:480px;margin:0 auto;background-color:#FFFFFF;border:1px solid #E5E7EB;border-radius:20px;">
                                <tr>
                                    <td bgcolor="#FFFFFF" style="background-color:#FFFFFF;padding:28px 24px;text-align:center;border-radius:20px;color:#000000;">
                                        <table role="presentation" cellpadding="0" cellspacing="0" border="0" align="center" style="margin:0 auto 22px auto;direction:rtl;">
                                            <tr>
                                                {logoCell}
                                                <td style="vertical-align:middle;">
                                                    <span style="font-size:18px;font-weight:bold;color:#000000;line-height:1.2;">آموزشگاه هم‌نوا</span>
                                                </td>
                                            </tr>
                                        </table>
                                        <p style="font-size:15px;line-height:1.8;margin:0 0 18px;color:#000000;">
                                            کد تأیید ۴ رقمی شما در سامانه آموزشگاه موسیقی هم‌نوا:
                                        </p>
                                        <div style="display:inline-block;padding:14px 32px;background-color:#FFFFFF;border:1.5px solid #000000;border-radius:14px;font-size:28px;font-weight:bold;letter-spacing:8px;color:#000000;direction:ltr;">
                                            {safeCode}
                                        </div>
                                        <p style="font-size:13px;line-height:1.7;margin:20px 0 0;color:#000000;">
                                            این کد تا ۵ دقیقه معتبر است. لطفاً آن را در اختیار دیگران قرار ندهید.
                                        </p>
                                    </td>
                                </tr>
                            </table>
                        </td>
                    </tr>
                </table>
            </body>
            </html>
            """;
    }
}
