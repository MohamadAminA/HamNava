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
}

public class SmsProviderOptions
{
    public const string SectionName = "SmsProviderOptions";

    public string ProviderName { get; set; } = "Development";
    public string ApiKey { get; set; } = string.Empty;
    public string SenderNumber { get; set; } = string.Empty;
}

public class SmsSettings
{
    public const string SectionName = "SmsSettings";

    public bool Enabled { get; set; } = true;
}
