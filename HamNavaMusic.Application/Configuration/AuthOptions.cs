namespace HamNavaMusic.Application.Configuration;

public class OtpOptions
{
    public const string SectionName = "OtpOptions";

    public string HmacSecret { get; set; } = string.Empty;
    public int CodeLength { get; set; } = 4;
    public int ExpirationMinutes { get; set; } = 5;
    public int FirstResendCooldownSeconds { get; set; } = 30;
    public int SubsequentResendCooldownSeconds { get; set; } = 120;
    public int DailyRequestLimit { get; set; } = 10;
    public int MaxFailedAttempts { get; set; } = 10;
    public bool ValidateCode { get; set; } = true;
}

public class SmsProviderOptions
{
    public const string SectionName = SmsSettings.SectionName;

    public string ProviderName { get; set; } = "Development";
    public string ApiKey { get; set; } = string.Empty;
    public string SenderNumber { get; set; } = string.Empty;
    public string VerifyTemplateName { get; set; } = "verify";
    public string BaseUrl { get; set; } = "https://api.kavenegar.com/v1";
}

public class SmsSettings
{
    public const string SectionName = "SmsSettings";

    public bool Enabled { get; set; } = true;
}

public class EmailSettings
{
    public const string SectionName = "EmailSettings";

    public bool Enabled { get; set; } = true;
    public string FromEmail { get; set; } = string.Empty;
    public string FromPassword { get; set; } = string.Empty;
    public string ToEmail { get; set; } = string.Empty;
    public string SmtpHost { get; set; } = "smtp.gmail.com";
    public int SmtpPort { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public int Timeout { get; set; } = 30000;
}

public class ZarinpalSettings
{
    public const string SectionName = "ZarinpalSettings";

    public bool Enabled { get; set; } = false;
    public string MerchantId { get; set; } = string.Empty;
    public bool Sandbox { get; set; } = true;
    public string CallbackBaseUrl { get; set; } = string.Empty;
}
