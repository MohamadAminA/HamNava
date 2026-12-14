namespace HamNavaMusic.Application.Interfaces;

public record EmailSendResult(bool Success, string Message);

public interface IOtpEmailSender
{
    Task<EmailSendResult> SendOtpAsync(string email, string otpCode, CancellationToken cancellationToken = default);
}
