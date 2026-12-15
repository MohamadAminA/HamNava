using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Infrastructure.Services;

public class ZarinpalGatewayClient(
    HttpClient httpClient,
    IOptions<ZarinpalSettings> options,
    ILogger<ZarinpalGatewayClient>? logger = null) : IZarinpalGatewayClient
{
    private readonly HttpClient _http = httpClient;
    private readonly ZarinpalSettings _settings = options.Value;
    private readonly ILogger<ZarinpalGatewayClient> _logger = logger ?? NullLogger<ZarinpalGatewayClient>.Instance;

    public bool IsEnabled => _settings.Enabled;

    private string BaseHost => _settings.Sandbox
        ? "https://sandbox.zarinpal.com"
        : "https://payment.zarinpal.com";

    public async Task<ZarinpalRequestResult> RequestPaymentAsync(
        decimal amountToman,
        string description,
        string callbackUrl,
        string? mobile,
        string? email,
        CancellationToken ct = default)
    {
        if (!_settings.Enabled)
            return new ZarinpalRequestResult(false, ErrorMessage: "درگاه زرین‌پال در تنظیمات سیستم غیرفعال است.");

        if (string.IsNullOrWhiteSpace(_settings.MerchantId))
            return new ZarinpalRequestResult(false, ErrorMessage: "کد پذیرنده (MerchantId) زرین‌پال در تنظیمات وارد نشده است.");

        var amount = (long)Math.Round(amountToman, 0, MidpointRounding.AwayFromZero);
        if (amount <= 0)
            return new ZarinpalRequestResult(false, ErrorMessage: "مبلغ پرداختی برای درگاه باید بزرگتر از صفر باشد.");

        var payload = new
        {
            merchant_id = _settings.MerchantId.Trim(),
            amount,
            currency = "IRT",
            description,
            callback_url = callbackUrl,
            metadata = new
            {
                mobile = string.IsNullOrWhiteSpace(mobile) ? null : mobile,
                email = string.IsNullOrWhiteSpace(email) ? null : email
            }
        };

        try
        {
            var res = await _http.PostAsJsonAsync($"{BaseHost}/pg/v4/payment/request.json", payload, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            var parsed = JsonSerializer.Deserialize<ZarinpalRequestApiResponse>(body);

            if (res.IsSuccessStatusCode && parsed?.Data?.Code == 100 && !string.IsNullOrWhiteSpace(parsed.Data.Authority))
            {
                var authority = parsed.Data.Authority!;
                var startUrl = $"{BaseHost}/pg/StartPay/{authority}";
                return new ZarinpalRequestResult(true, authority, startUrl);
            }

            var errMsg = parsed?.Errors?.Message ?? $"خطا در اتصال به درگاه زرین‌پال (کد: {parsed?.Data?.Code ?? (int)res.StatusCode}).";
            _logger.LogWarning("Zarinpal request failed: Status={StatusCode}, Body={Body}", res.StatusCode, body);
            return new ZarinpalRequestResult(false, ErrorMessage: errMsg);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Zarinpal request exception");
            return new ZarinpalRequestResult(false, ErrorMessage: "خطا در برقراری ارتباط با درگاه پرداخت زرین‌پال.");
        }
    }

    public async Task<ZarinpalVerifyResult> VerifyPaymentAsync(
        decimal amountToman,
        string authority,
        CancellationToken ct = default)
    {
        if (!_settings.Enabled || string.IsNullOrWhiteSpace(_settings.MerchantId))
            return new ZarinpalVerifyResult(false, ErrorMessage: "درگاه زرین‌پال پیکربندی نشده است.");

        var amount = (long)Math.Round(amountToman, 0, MidpointRounding.AwayFromZero);
        var payload = new
        {
            merchant_id = _settings.MerchantId.Trim(),
            amount,
            authority
        };

        try
        {
            var res = await _http.PostAsJsonAsync($"{BaseHost}/pg/v4/payment/verify.json", payload, ct);
            var body = await res.Content.ReadAsStringAsync(ct);
            var parsed = JsonSerializer.Deserialize<ZarinpalVerifyApiResponse>(body);

            var code = parsed?.Data?.Code ?? 0;
            if (res.IsSuccessStatusCode && (code == 100 || code == 101))
            {
                return new ZarinpalVerifyResult(true, parsed?.Data?.RefId.ToString(), code);
            }

            var errMsg = parsed?.Errors?.Message ?? $"تأیید تراکنش زرین‌پال ناموفق بود (کد: {code}).";
            _logger.LogWarning("Zarinpal verify failed: Status={StatusCode}, Body={Body}", res.StatusCode, body);
            return new ZarinpalVerifyResult(false, Code: code, ErrorMessage: errMsg);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Zarinpal verify exception for authority {Authority}", authority);
            return new ZarinpalVerifyResult(false, ErrorMessage: "خطا در تأیید تراکنش با درگاه زرین‌پال.");
        }
    }

    private sealed class ZarinpalRequestApiResponse
    {
        [JsonPropertyName("data")]
        public ZarinpalRequestData? Data { get; set; }

        [JsonPropertyName("errors")]
        public ZarinpalErrorData? Errors { get; set; }
    }

    private sealed class ZarinpalRequestData
    {
        [JsonPropertyName("code")]
        public int Code { get; set; }

        [JsonPropertyName("authority")]
        public string? Authority { get; set; }
    }

    private sealed class ZarinpalVerifyApiResponse
    {
        [JsonPropertyName("data")]
        public ZarinpalVerifyData? Data { get; set; }

        [JsonPropertyName("errors")]
        public ZarinpalErrorData? Errors { get; set; }
    }

    private sealed class ZarinpalVerifyData
    {
        [JsonPropertyName("code")]
        public int Code { get; set; }

        [JsonPropertyName("ref_id")]
        public long RefId { get; set; }
    }

    private sealed class ZarinpalErrorData
    {
        [JsonPropertyName("code")]
        public int Code { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }
    }
}
