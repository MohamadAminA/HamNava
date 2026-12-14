using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Infrastructure.Services;

public class SmsService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav,
    IOptions<SmsProviderOptions> providerOptions,
    IOptions<SmsSettings> smsSettings,
    bool isDevelopment = true,
    string? contentRootPath = null,
    ILogger<SmsService>? logger = null,
    IKavenegarSmsClient? kavenegarClient = null) : ISmsService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;
    private readonly SmsProviderOptions _provider = providerOptions.Value;
    private readonly SmsSettings _smsSettings = smsSettings.Value;
    private readonly bool _isDevelopment = isDevelopment;
    private readonly string? _contentRootPath = contentRootPath;
    private readonly ILogger<SmsService>? _logger = logger;
    private readonly IKavenegarSmsClient? _kavenegarClient = kavenegarClient;

    public async Task<List<TeacherSmsStudentOptionDto>> GetTeacherAuthorizedStudentsAsync(
        int teacherId,
        CancellationToken ct = default)
    {
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Student)
            .Include(e => e.Instrument)
            .Where(e => e.TeacherId == teacherId && e.Student.IsActive)
            .OrderByDescending(e => e.IsActive)
            .ThenBy(e => e.Student.FirstName)
            .ThenBy(e => e.Student.LastName)
            .ToListAsync(ct);

        return enrollments
            .GroupBy(e => e.StudentId)
            .Select(g =>
            {
                var first = g.First();
                return new TeacherSmsStudentOptionDto(
                    first.StudentId,
                    first.Student.FullName,
                    JalaliDateService.ToPersianDigits(first.Student.PhoneNumber),
                    first.Instrument.Name,
                    g.Any(x => x.IsActive));
            })
            .ToList();
    }

    public async Task<List<SmsTemplateItemDto>> GetTemplatesForTeacherAsync(
        int teacherId,
        CancellationToken ct = default)
    {
        var templates = await _db.SmsTemplates
            .AsNoTracking()
            .Where(t => t.IsActive && (t.OwnerTeacherId == null || t.OwnerTeacherId == teacherId))
            .OrderBy(t => t.OwnerTeacherId == null ? 0 : 1)
            .ThenBy(t => t.Title)
            .ToListAsync(ct);

        return templates.Select(t => new SmsTemplateItemDto(
            t.Id,
            t.Title,
            t.Body,
            t.Category,
            t.OwnerTeacherId,
            t.IsActive)).ToList();
    }

    public async Task<ServiceResult> SaveTemplateAsync(
        int actorUserId,
        UserRole actorRole,
        SaveSmsTemplateRequestDto req,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.Body))
            return new ServiceResult(false, "عنوان و متن قالب پیامک الزامی است.");

        if (actorRole != UserRole.Admin && actorRole != UserRole.Teacher)
            return new ServiceResult(false, "عدم دسترسی.");

        SmsTemplate entity;
        if (req.Id is > 0)
        {
            entity = await _db.SmsTemplates.FirstOrDefaultAsync(t => t.Id == req.Id.Value, ct)
                ?? throw new InvalidOperationException("Template not found.");

            if (actorRole == UserRole.Teacher && entity.OwnerTeacherId != actorUserId)
                return new ServiceResult(false, "شما فقط مجاز به ویرایش قالب‌های شخصی خود هستید.");
        }
        else
        {
            entity = new SmsTemplate
            {
                OwnerTeacherId = actorRole == UserRole.Teacher ? actorUserId : null,
                CreatedAt = DateTimeOffset.UtcNow
            };
            _db.SmsTemplates.Add(entity);
        }

        entity.Title = req.Title.Trim();
        entity.Body = req.Body.Trim();
        entity.Category = req.Category?.Trim();
        entity.IsActive = req.IsActive;

        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, "قالب پیامک با موفقیت ذخیره شد.", entity.Id);
    }

    public async Task<TeacherSmsSendBatchResultDto> SendTeacherSmsAsync(
        int teacherId,
        SendTeacherSmsRequestDto req,
        CancellationToken ct = default)
    {
        var setting = await _db.AcademySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new AcademySetting();
        if (!setting.TeacherSmsEnabled)
            return new TeacherSmsSendBatchResultDto(false, "ارسال پیامک توسط اساتید در تنظیمات سیستم غیرفعال است.");

        if (string.IsNullOrWhiteSpace(req.MessageBody))
            return new TeacherSmsSendBatchResultDto(false, "متن پیامک نمی‌تواند خالی باشد.");

        var distinctIds = (req.StudentIds ?? []).Where(id => id > 0).Distinct().ToList();
        if (distinctIds.Count == 0)
            return new TeacherSmsSendBatchResultDto(false, "حداقل یک هنرجو برای ارسال پیامک انتخاب کنید.");

        if (distinctIds.Count > setting.TeacherSmsMaxRecipientsPerBatch)
            return new TeacherSmsSendBatchResultDto(false,
                $"حداکثر تعداد گیرندگان در هر ارسال گروهی {PersianTextHelper.ToPersianDigits(setting.TeacherSmsMaxRecipientsPerBatch)} نفر است.");

        // Check daily teacher SMS quota
        var todayIran = _jalali.TodayIran();
        var todayStartUtc = new DateTimeOffset(todayIran.ToDateTime(TimeOnly.MinValue), TimeSpan.FromMinutes(210)).ToUniversalTime();
        var sentToday = await _db.SmsMessageLogs
            .CountAsync(l => l.SenderUserId == teacherId && l.CreatedAt >= todayStartUtc && l.Status != SmsDeliveryStatus.Failed, ct);

        if (sentToday + distinctIds.Count > setting.TeacherSmsDailyLimit)
            return new TeacherSmsSendBatchResultDto(false,
                $"سقف ارسال روزانه پیامک شما ({PersianTextHelper.ToPersianDigits(setting.TeacherSmsDailyLimit)} پیامک) تکمیل شده است.");

        // Strictly scope to teacher's authorized students
        var authorizedStudentIds = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.TeacherId == teacherId && distinctIds.Contains(e.StudentId))
            .Select(e => e.StudentId)
            .Distinct()
            .ToListAsync(ct);

        if (authorizedStudentIds.Count != distinctIds.Count)
            return new TeacherSmsSendBatchResultDto(false, "برخی از هنرجویان انتخاب‌شده جزو هنرجویان مجاز شما نیستند.");

        var students = await _db.Users
            .AsNoTracking()
            .Where(u => authorizedStudentIds.Contains(u.Id) && u.IsActive)
            .ToListAsync(ct);

        var batchId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var batchMode = distinctIds.Count > 1 ? "Group" : "Individual";
        var sentCount = 0;
        var failedCount = 0;

        foreach (var student in students)
        {
            var personalized = req.MessageBody.Trim()
                .Replace("{StudentName}", student.FullName, StringComparison.OrdinalIgnoreCase)
                .Replace("{FirstName}", student.FirstName, StringComparison.OrdinalIgnoreCase);

            var validPhone = PhoneNumberNormalizer.IsValidIranianMobile(student.PhoneNumber);
            var status = SmsDeliveryStatus.Failed;
            string providerResp;

            if (!validPhone)
            {
                providerResp = "شماره موبایل گیرنده معتبر نیست.";
                failedCount++;
            }
            else if (!_smsSettings.Enabled
                || string.Equals(_provider.ProviderName, "Development", StringComparison.OrdinalIgnoreCase)
                || (_isDevelopment && string.IsNullOrWhiteSpace(_provider.ProviderName)))
            {
                status = SmsDeliveryStatus.Simulated;
                providerResp = $"ارسال آزمایشی (Development) — {_provider.ProviderName}";
                sentCount++;
                await AppendDevSmsLogAsync(student.PhoneNumber, personalized, ct);
            }
            else if (string.Equals(_provider.ProviderName, "Kavenegar", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(_provider.ApiKey))
                {
                    providerResp = "کلید API کاوه‌نگار پیکربندی نشده است.";
                    failedCount++;
                }
                else if (_kavenegarClient is null)
                {
                    providerResp = "کلاینت سرویس پیامک کاوه‌نگار ثبت نشده است.";
                    failedCount++;
                }
                else
                {
                    var normalizedPhone = PhoneNumberNormalizer.Normalize(student.PhoneNumber);
                    var sendResult = await _kavenegarClient.SendSmsAsync(
                        normalizedPhone,
                        personalized,
                        _provider.SenderNumber,
                        ct);

                    if (sendResult.Success)
                    {
                        status = SmsDeliveryStatus.Sent;
                        var rawResp = sendResult.MessageId.HasValue
                            ? $"کاوه‌نگار (شناسه: {sendResult.MessageId.Value}) — {sendResult.DeliveryStatusText ?? sendResult.Message}"
                            : sendResult.Message;
                        providerResp = TruncateProviderResponse(rawResp);
                        sentCount++;
                    }
                    else
                    {
                        status = SmsDeliveryStatus.Failed;
                        providerResp = TruncateProviderResponse(sendResult.Message);
                        failedCount++;
                    }
                }
            }
            else
            {
                providerResp = TruncateProviderResponse($"ارائه‌دهنده پیامک '{_provider.ProviderName}' پشتیبانی نمی‌شود.");
                failedCount++;
            }

            if (status == SmsDeliveryStatus.Failed)
            {
                _logger?.LogWarning(
                    "SMS delivery failed {EventKind} SmsSection={SmsSection} BatchMode={BatchMode} BatchId={BatchId} TeacherId={TeacherId} StudentId={StudentId} PhoneNumber={PhoneNumber} Reason={Reason}",
                    "SmsFailed",
                    "TeacherSms (پیامک اساتید)",
                    batchMode,
                    batchId,
                    teacherId,
                    student.Id,
                    student.PhoneNumber,
                    providerResp);
            }
            else
            {
                _logger?.LogInformation(
                    "SMS dispatched {EventKind} SmsSection={SmsSection} BatchMode={BatchMode} BatchId={BatchId} TeacherId={TeacherId} StudentId={StudentId} PhoneNumber={PhoneNumber} SmsStatus={SmsStatus}",
                    "SmsSent",
                    "TeacherSms (پیامک اساتید)",
                    batchMode,
                    batchId,
                    teacherId,
                    student.Id,
                    student.PhoneNumber,
                    status.ToString());
            }

            _db.SmsMessageLogs.Add(new SmsMessageLog
            {
                BatchId = batchId,
                SenderUserId = teacherId,
                RecipientUserId = student.Id,
                RecipientName = student.FullName,
                PhoneNumber = student.PhoneNumber,
                MessageBody = personalized,
                TemplateId = req.TemplateId,
                Status = status,
                ProviderResponse = providerResp,
                CreatedAt = now
            });
        }

        await _db.SaveChangesAsync(ct);
        await _nav.LogAuditAsync(teacherId, UserRole.Teacher, "SendTeacherSms", nameof(SmsMessageLog),
            batchId.ToString(), $"Requested={students.Count}, Sent={sentCount}, Failed={failedCount}", null, ct);

        return new TeacherSmsSendBatchResultDto(
            sentCount > 0,
            sentCount > 0
                ? $"پیامک برای {PersianTextHelper.ToPersianDigits(sentCount)} هنرجو ثبت و ارسال شد."
                : "ارسال پیامک با خطا مواجه شد.",
            batchId,
            students.Count,
            sentCount,
            failedCount);
    }

    public async Task<List<SmsHistoryItemDto>> GetTeacherSmsHistoryAsync(int teacherId, CancellationToken ct = default)
    {
        var logs = await _db.SmsMessageLogs
            .AsNoTracking()
            .Include(l => l.Template)
            .Where(l => l.SenderUserId == teacherId)
            .OrderByDescending(l => l.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        return logs.Select(l => new SmsHistoryItemDto(
            l.Id,
            l.BatchId,
            l.RecipientName ?? "هنرجو",
            JalaliDateService.ToPersianDigits(l.PhoneNumber),
            l.MessageBody,
            l.Template?.Title,
            l.Status,
            l.Status switch
            {
                SmsDeliveryStatus.Sent => "ارسال‌شده",
                SmsDeliveryStatus.Simulated => "ارسال آزمایشی (توسعه)",
                SmsDeliveryStatus.Failed => "ناموفق",
                _ => "نامشخص"
            },
            l.ProviderResponse,
            _jalali.FormatJalaliDateTime(l.CreatedAt))).ToList();
    }

    private async Task AppendDevSmsLogAsync(string phone, string body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_contentRootPath)) return;
        try
        {
            var dir = Path.Combine(_contentRootPath, "App_Data");
            Directory.CreateDirectory(dir);
            var line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] TO={phone} | {body}{Environment.NewLine}";
            await File.AppendAllTextAsync(Path.Combine(dir, "dev-sms-log.txt"), line, ct);
        }
        catch
        {
            // ignore dev log errors
        }
    }

    private static string TruncateProviderResponse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var trimmed = value.Trim();
        return trimmed.Length <= 300 ? trimmed : trimmed[..300];
    }
}
