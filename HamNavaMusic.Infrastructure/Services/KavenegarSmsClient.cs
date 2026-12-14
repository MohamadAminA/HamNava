using System.Net;
using System.Text.Json;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Infrastructure.Services;

/// <summary>
/// Kavenegar REST API v1 client (https://kavenegar.com/rest.html).
/// Uses form-urlencoded POST requests for verify/lookup and sms/send.
/// </summary>
public class KavenegarSmsClient(
    HttpClient httpClient,
    IOptions<SmsProviderOptions> options,
    ILogger<KavenegarSmsClient>? logger = null) : IKavenegarSmsClient
{
    private readonly HttpClient _httpClient = httpClient;
    private readonly SmsProviderOptions _options = options.Value;
    private readonly ILogger<KavenegarSmsClient>? _logger = logger;

    public async Task<KavenegarSendResult> SendVerifyLookupAsync(
        string receptor,
        string token,
        string template,
        string? token2 = null,
        string? token3 = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return new KavenegarSendResult(false, 401, Message: "کلید API کاوه‌نگار پیکربندی نشده است.");

        if (string.IsNullOrWhiteSpace(receptor))
            return new KavenegarSendResult(false, 411, Message: "شماره گیرنده نمی‌تواند خالی باشد.");

        if (string.IsNullOrWhiteSpace(token))
            return new KavenegarSendResult(false, 400, Message: "مقدار توکن (کد تأیید) نمی‌تواند خالی باشد.");

        var effectiveTemplate = string.IsNullOrWhiteSpace(template)
            ? _options.VerifyTemplateName
            : template.Trim();

        if (string.IsNullOrWhiteSpace(effectiveTemplate))
            return new KavenegarSendResult(false, 424, Message: "نام الگوی اعتبارسنجی کاوه‌نگار تنظیم نشده است.");

        var form = new List<KeyValuePair<string, string>>
        {
            new("receptor", receptor.Trim()),
            new("token", token.Trim()),
            new("template", effectiveTemplate),
            new("type", "sms")
        };

        if (!string.IsNullOrWhiteSpace(token2))
            form.Add(new("token2", token2.Trim()));
        if (!string.IsNullOrWhiteSpace(token3))
            form.Add(new("token3", token3.Trim()));

        return await PostSendEndpointAsync("verify/lookup.json", form, cancellationToken);
    }

    public async Task<KavenegarSendResult> SendSmsAsync(
        string receptor,
        string message,
        string? sender = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return new KavenegarSendResult(false, 401, Message: "کلید API کاوه‌نگار پیکربندی نشده است.");

        if (string.IsNullOrWhiteSpace(receptor))
            return new KavenegarSendResult(false, 411, Message: "شماره گیرنده نمی‌تواند خالی باشد.");

        if (string.IsNullOrWhiteSpace(message))
            return new KavenegarSendResult(false, 400, Message: "متن پیامک نمی‌تواند خالی باشد.");

        var form = new List<KeyValuePair<string, string>>
        {
            new("receptor", receptor.Trim()),
            new("message", message.Trim())
        };

        var effectiveSender = string.IsNullOrWhiteSpace(sender) ? _options.SenderNumber : sender;
        if (!string.IsNullOrWhiteSpace(effectiveSender))
            form.Add(new("sender", effectiveSender.Trim()));

        return await PostSendEndpointAsync("sms/send.json", form, cancellationToken);
    }

    public async Task<KavenegarAccountInfoResult> GetAccountInfoAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            return new KavenegarAccountInfoResult(false, 401, Message: "کلید API کاوه‌نگار پیکربندی نشده است.");

        const string endpoint = "account/info.json";
        try
        {
            using var response = await _httpClient.GetAsync(BuildEndpointUri(endpoint), cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            var (retStatus, retMessage, entry) = ParseKavenegarEnvelope(body, response.StatusCode);
            var ok = response.IsSuccessStatusCode && retStatus == 200;

            if (!ok)
            {
                _logger?.LogWarning(
                    "Kavenegar {Endpoint} returned failure StatusCode={StatusCode} ApiMessage={ApiMessage}",
                    endpoint,
                    retStatus,
                    retMessage);
                return new KavenegarAccountInfoResult(false, retStatus, Message: FormatApiError(retStatus, retMessage));
            }

            long? remainCredit = TryGetInt64(entry, "remaincredit");
            long? expireDate = TryGetInt64(entry, "expiredate");
            string? accountType = TryGetString(entry, "type");

            return new KavenegarAccountInfoResult(
                true,
                retStatus,
                remainCredit,
                expireDate,
                accountType,
                retMessage ?? "تأیید شد");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            _logger?.LogWarning("Kavenegar {Endpoint} request timed out", endpoint);
            return new KavenegarAccountInfoResult(false, 408,
                Message: "زمان انتظار پاسخ از سرور کاوه‌نگار به پایان رسید.");
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogError(ex, "Kavenegar {Endpoint} HTTP request failed", endpoint);
            return new KavenegarAccountInfoResult(false, 503, Message: "خطا در برقراری ارتباط با سرویس کاوه‌نگار.");
        }
        catch (JsonException ex)
        {
            _logger?.LogError(ex, "Kavenegar {Endpoint} returned invalid JSON", endpoint);
            return new KavenegarAccountInfoResult(false, 502, Message: "پاسخ نامعتبر از سرور کاوه‌نگار دریافت شد.");
        }
    }

    private async Task<KavenegarSendResult> PostSendEndpointAsync(
        string endpoint,
        List<KeyValuePair<string, string>> formFields,
        CancellationToken cancellationToken)
    {
        try
        {
            using var content = new FormUrlEncodedContent(formFields);
            using var response = await _httpClient.PostAsync(BuildEndpointUri(endpoint), content, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            var (retStatus, retMessage, entry) = ParseKavenegarEnvelope(body, response.StatusCode);
            var ok = response.IsSuccessStatusCode && retStatus == 200;

            if (!ok)
            {
                _logger?.LogWarning(
                    "Kavenegar {Endpoint} returned failure StatusCode={StatusCode} ApiMessage={ApiMessage}",
                    endpoint,
                    retStatus,
                    retMessage);

                return new KavenegarSendResult(
                    Success: false,
                    StatusCode: retStatus,
                    Message: FormatApiError(retStatus, retMessage));
            }

            long? messageId = TryGetInt64(entry, "messageid");
            int? deliveryStatus = TryGetInt32(entry, "status");
            string? deliveryStatusText = TryGetString(entry, "statustext");
            int? cost = TryGetInt32(entry, "cost");

            var summary = messageId.HasValue
                ? $"ارسال از طریق کاوه‌نگار (شناسه: {messageId.Value})"
                : "ارسال از طریق کاوه‌نگار انجام شد.";

            return new KavenegarSendResult(
                Success: true,
                StatusCode: retStatus,
                MessageId: messageId,
                DeliveryStatus: deliveryStatus,
                DeliveryStatusText: deliveryStatusText,
                Cost: cost,
                Message: summary);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TaskCanceledException)
        {
            _logger?.LogWarning("Kavenegar {Endpoint} request timed out", endpoint);
            return new KavenegarSendResult(false, 408, Message: "زمان انتظار پاسخ از سرور کاوه‌نگار به پایان رسید.");
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogError(ex, "Kavenegar {Endpoint} HTTP request failed", endpoint);
            return new KavenegarSendResult(false, 503, Message: "خطا در برقراری ارتباط با سرویس کاوه‌نگار.");
        }
        catch (JsonException ex)
        {
            _logger?.LogError(ex, "Kavenegar {Endpoint} returned invalid JSON", endpoint);
            return new KavenegarSendResult(false, 502, Message: "پاسخ نامعتبر از سرور کاوه‌نگار دریافت شد.");
        }
    }

    private Uri BuildEndpointUri(string endpoint)
    {
        var baseUrl = string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? "https://api.kavenegar.com/v1"
            : _options.BaseUrl.Trim().TrimEnd('/');

        var apiKey = Uri.EscapeDataString(_options.ApiKey.Trim());
        return new Uri($"{baseUrl}/{apiKey}/{endpoint}", UriKind.Absolute);
    }

    private static (int Status, string? Message, JsonElement? Entry) ParseKavenegarEnvelope(
        string body,
        HttpStatusCode httpStatus)
    {
        if (string.IsNullOrWhiteSpace(body))
            return ((int)httpStatus, httpStatus.ToString(), null);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        int status = (int)httpStatus;
        string? message = null;

        if (TryGetPropertyIgnoreCase(root, "return", out var retEl) && retEl.ValueKind == JsonValueKind.Object)
        {
            status = TryGetInt32(retEl, "status") ?? status;
            message = TryGetString(retEl, "message");
        }

        JsonElement? entry = null;
        if (TryGetPropertyIgnoreCase(root, "entries", out var entriesEl))
        {
            if (entriesEl.ValueKind == JsonValueKind.Array && entriesEl.GetArrayLength() > 0)
            {
                var first = entriesEl[0];
                if (first.ValueKind == JsonValueKind.Object)
                    entry = first.Clone();
            }
            else if (entriesEl.ValueKind == JsonValueKind.Object)
            {
                entry = entriesEl.Clone();
            }
        }

        return (status, message, entry);
    }

    private static string FormatApiError(int statusCode, string? apiMessage)
    {
        if (!string.IsNullOrWhiteSpace(apiMessage))
            return $"خطای کاوه‌نگار ({statusCode}): {apiMessage}";

        return statusCode switch
        {
            401 => "خطای کاوه‌نگار (401): کلید API نامعتبر یا غیرفعال است.",
            411 => "خطای کاوه‌نگار (411): شماره گیرنده نامعتبر است.",
            412 => "خطای کاوه‌نگار (412): شماره فرستنده نامعتبر است.",
            418 => "خطای کاوه‌نگار (418): اعتبار حساب کاوه‌نگار کافی نیست.",
            424 => "خطای کاوه‌نگار (424): الگوی پیامک در پنل کاوه‌نگار یافت نشد یا تأیید نشده است.",
            _ => $"خطای کاوه‌نگار ({statusCode}): ارسال پیامک انجام نشد."
        };
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string? TryGetString(JsonElement? obj, string name)
    {
        if (obj is null || !TryGetPropertyIgnoreCase(obj.Value, name, out var el))
            return null;

        return el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
    }

    private static int? TryGetInt32(JsonElement? obj, string name)
    {
        if (obj is null || !TryGetPropertyIgnoreCase(obj.Value, name, out var el))
            return null;

        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var val))
            return val;

        return int.TryParse(el.ToString(), out var parsed) ? parsed : null;
    }

    private static long? TryGetInt64(JsonElement? obj, string name)
    {
        if (obj is null || !TryGetPropertyIgnoreCase(obj.Value, name, out var el))
            return null;

        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var val))
            return val;

        return long.TryParse(el.ToString(), out var parsed) ? parsed : null;
    }
}
