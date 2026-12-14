using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HamNavaMusic.Infrastructure.Services;

public class CertificateService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav) : ICertificateService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;

    private static readonly string ResolvedFontFamily;

    static CertificateService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        if (TryRegisterSystemFont(@"C:\Windows\Fonts\tahoma.ttf"))
        {
            TryRegisterSystemFont(@"C:\Windows\Fonts\tahomabd.ttf");
            ResolvedFontFamily = "Tahoma";
        }
        else if (TryRegisterSystemFont("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"))
        {
            TryRegisterSystemFont("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf");
            ResolvedFontFamily = "DejaVu Sans";
        }
        else
        {
            TryRegisterSystemFont(@"C:\Windows\Fonts\arial.ttf");
            ResolvedFontFamily = "Arial";
        }
    }

    private static bool TryRegisterSystemFont(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                using var fs = File.OpenRead(path);
                FontManager.RegisterFontFromStream(fs);
                return true;
            }
        }
        catch
        {
            // Ignore if font cannot be loaded
        }

        return false;
    }

    public async Task<List<CourseCertificateItemDto>> GetStudentCertificatesAsync(int studentId, CancellationToken ct = default)
    {
        var items = await _db.CourseCertificates
            .AsNoTracking()
            .Include(c => c.Student)
            .Include(c => c.Teacher)
            .Include(c => c.Instrument)
            .Where(c => c.StudentId == studentId)
            .OrderByDescending(c => c.IssuedAt)
            .ToListAsync(ct);

        return items.Select(MapDto).ToList();
    }

    public async Task<List<EligibleCertificateEnrollmentDto>> GetStudentEligibilityAsync(int studentId, CancellationToken ct = default)
    {
        var enrollments = await _db.StudentEnrollments
            .AsNoTracking()
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .Where(e => e.StudentId == studentId)
            .OrderByDescending(e => e.CreatedAt)
            .ToListAsync(ct);

        var existingCerts = await _db.CourseCertificates
            .AsNoTracking()
            .Where(c => c.StudentId == studentId)
            .ToDictionaryAsync(c => c.EnrollmentId, c => c.Id, ct);

        var result = new List<EligibleCertificateEnrollmentDto>(enrollments.Count);
        foreach (var e in enrollments)
        {
            var presentCount = await _db.ClassSessions.CountAsync(
                s => s.EnrollmentId == e.Id && s.AttendanceStatus == AttendanceStatus.Present, ct);

            var (eligible, reason) = EvaluateEligibility(e, presentCount);
            existingCerts.TryGetValue(e.Id, out var existingId);

            result.Add(new EligibleCertificateEnrollmentDto(
                e.Id,
                $"دوره آموزش {e.Instrument.Name} ({e.PlanNameSnapshot ?? $"{e.DurationMinutes} دقیقه"})",
                e.Teacher.FullName,
                e.Instrument.Name,
                e.TotalSessions,
                presentCount,
                e.RemainingSessions,
                eligible,
                reason,
                existingId > 0 ? existingId : null));
        }

        return result;
    }

    public async Task<List<CourseCertificateItemDto>> GetAllCertificatesAsync(CancellationToken ct = default)
    {
        var items = await _db.CourseCertificates
            .AsNoTracking()
            .Include(c => c.Student)
            .Include(c => c.Teacher)
            .Include(c => c.Instrument)
            .OrderByDescending(c => c.IssuedAt)
            .Take(200)
            .ToListAsync(ct);

        return items.Select(MapDto).ToList();
    }

    public async Task<ServiceResult> IssueCertificateAsync(
        int actorUserId,
        UserRole actorRole,
        int enrollmentId,
        string? notes = null,
        CancellationToken ct = default)
    {
        var enrollment = await _db.StudentEnrollments
            .Include(e => e.Student)
            .Include(e => e.Teacher)
            .Include(e => e.Instrument)
            .FirstOrDefaultAsync(e => e.Id == enrollmentId, ct);

        if (enrollment is null)
            return new ServiceResult(false, "دوره آموزشی مورد نظر یافت نشد.");

        if (actorRole == UserRole.Student && enrollment.StudentId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به دریافت گواهینامه دوره‌های خودتان هستید.");

        if (actorRole == UserRole.Teacher && enrollment.TeacherId != actorUserId)
            return new ServiceResult(false, "شما فقط مجاز به صدور گواهینامه برای هنرجویان خودتان هستید.");

        var existing = await _db.CourseCertificates.FirstOrDefaultAsync(c => c.EnrollmentId == enrollmentId, ct);
        if (existing is not null)
            return new ServiceResult(true, "گواهینامه این دوره قبلاً صادر شده است.", existing.Id);

        var presentCount = await _db.ClassSessions.CountAsync(
            s => s.EnrollmentId == enrollmentId && s.AttendanceStatus == AttendanceStatus.Present, ct);

        var (eligible, reason) = EvaluateEligibility(enrollment, presentCount);
        if (!eligible)
            return new ServiceResult(false, $"شرایط صدور گواهینامه احراز نشده است: {reason}");

        var now = DateTimeOffset.UtcNow;
        var today = _jalali.TodayIran();
        var jYear = _jalali.ToJalali(today).Year;
        var totalCerts = await _db.CourseCertificates.CountAsync(ct);

        var certNumber = $"HNC-{jYear}-{(totalCerts + 1):D5}";
        var verifyCode = $"HN{Guid.NewGuid().ToString("N")[..10].ToUpperInvariant()}";
        var totalHours = Math.Round((decimal)(presentCount * Math.Max(20, enrollment.DurationMinutes)) / 60m, 1);

        var cert = new CourseCertificate
        {
            CertificateNumber = certNumber,
            VerificationCode = verifyCode,
            StudentId = enrollment.StudentId,
            TeacherId = enrollment.TeacherId,
            InstrumentId = enrollment.InstrumentId,
            EnrollmentId = enrollment.Id,
            CourseTitle = $"دوره تخصصی آموزش {enrollment.Instrument.Name}",
            CompletedSessionsCount = presentCount,
            TotalHours = totalHours,
            CompletionDate = today,
            IssuedAt = now,
            IssuedByUserId = actorUserId,
            IsRevoked = false,
            Notes = notes?.Trim()
        };

        _db.CourseCertificates.Add(cert);
        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(enrollment.StudentId, "صدور گواهینامه پایان دوره",
            $"گواهینامه دوره «{cert.CourseTitle}» با شماره {cert.CertificateNumber} صادر شد و آماده دانلود است.",
            "Certificate", "/Student/Dashboard/Certificates", ct);

        await _nav.LogAuditAsync(actorUserId, actorRole, "IssueCertificate", nameof(CourseCertificate),
            cert.Id.ToString(), $"Enrollment={enrollmentId}, Number={certNumber}", null, ct);

        return new ServiceResult(true, $"گواهینامه با شماره {cert.CertificateNumber} با موفقیت صادر شد.", cert.Id);
    }

    public async Task<ServiceResult> ToggleCertificateRevokeAsync(int adminUserId, int certificateId, CancellationToken ct = default)
    {
        var cert = await _db.CourseCertificates.FirstOrDefaultAsync(c => c.Id == certificateId, ct);
        if (cert is null) return new ServiceResult(false, "گواهینامه یافت نشد.");

        cert.IsRevoked = !cert.IsRevoked;
        await _db.SaveChangesAsync(ct);
        return new ServiceResult(true, cert.IsRevoked ? "گواهینامه ابطال شد." : "اعتبار گواهینامه مجدداً فعال شد.");
    }

    public async Task<CertificateVerificationDto> VerifyByCodeAsync(string? code, CancellationToken ct = default)
    {
        var normalized = string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalized))
            return new CertificateVerificationDto(false, false, "لطفاً کد استعلام یا شماره گواهینامه را وارد کنید.", null);

        var cert = await _db.CourseCertificates
            .AsNoTracking()
            .Include(c => c.Student)
            .Include(c => c.Teacher)
            .Include(c => c.Instrument)
            .FirstOrDefaultAsync(c => c.VerificationCode == normalized || c.CertificateNumber == normalized, ct);

        if (cert is null)
            return new CertificateVerificationDto(false, false, "گواهینامه‌ای با این کد یا شماره در سامانه هم‌نوا ثبت نشده است.", null);

        if (cert.IsRevoked)
            return new CertificateVerificationDto(true, false, "این گواهینامه توسط مدیریت آموزشگاه باطل شده است.", MapDto(cert));

        return new CertificateVerificationDto(true, true, "این گواهینامه معتبر و صادرشده از طرف آکادمی موسیقی هم‌نوا است.", MapDto(cert));
    }

    public async Task<(bool Success, string? FileName, byte[]? PdfBytes, string? Error)> GenerateCertificatePdfAsync(
        int certificateId,
        int actorUserId,
        UserRole actorRole,
        CancellationToken ct = default)
    {
        var cert = await _db.CourseCertificates
            .AsNoTracking()
            .Include(c => c.Student)
            .Include(c => c.Teacher)
            .Include(c => c.Instrument)
            .FirstOrDefaultAsync(c => c.Id == certificateId, ct);

        if (cert is null)
            return (false, null, null, "گواهینامه یافت نشد.");

        if (actorRole == UserRole.Student && cert.StudentId != actorUserId)
            return (false, null, null, "شما فقط مجاز به دانلود گواهینامه خودتان هستید.");

        if (actorRole == UserRole.Teacher && cert.TeacherId != actorUserId)
            return (false, null, null, "عدم دسترسی.");

        if (cert.IsRevoked)
            return (false, null, null, "این گواهینامه ابطال شده و قابل دانلود نیست.");

        var dto = MapDto(cert);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(28);
                page.PageColor("#FDF9F3");
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(x => x.FontFamily(ResolvedFontFamily).FontSize(13).FontColor("#2E1A0F"));

                page.Content().Border(4).BorderColor("#1F5758").Padding(14).Border(1.5f).BorderColor("#C28B4E").Padding(28).Column(col =>
                {
                    col.Spacing(14);

                    col.Item().AlignCenter().Text("آکادمی موسیقی هم‌نوا").FontSize(26).Bold().FontColor("#1F5758");
                    col.Item().AlignCenter().Text("گواهینامه رسمی پایان دوره آموزشی").FontSize(18).Bold().FontColor("#C28B4E");
                    col.Item().PaddingVertical(6).LineHorizontal(1).LineColor("#E2C9AE");

                    col.Item().AlignCenter().Text($"بدین‌وسیله گواهی می‌شود هنرجو گرامی «{dto.StudentName}»").FontSize(16).Bold();
                    col.Item().AlignCenter().Text($"«{dto.CourseTitle}» (ساز {dto.InstrumentName}) را زیر نظر استاد «{dto.TeacherName}»").FontSize(14);
                    col.Item().AlignCenter().Text($"با گذراندن {PersianTextHelper.ToPersianDigits(dto.CompletedSessionsCount)} جلسه حضور موفق (معادل {PersianTextHelper.ToPersianDigits(dto.TotalHours.ToString("0.#"))} ساعت آموزشی) با موفقیت به پایان رسانده است.").FontSize(13);

                    col.Item().PaddingTop(18).Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"شماره گواهینامه: {dto.CertificateNumber}").FontSize(11).FontColor("#5B4334");
                            c.Item().Text($"کد استعلام اصالت: {dto.VerificationCode}").FontSize(11).Bold().FontColor("#1F5758");
                        });
                        row.RelativeItem().AlignLeft().Column(c =>
                        {
                            c.Item().Text($"تاریخ اتمام دوره: {dto.CompletionDateJalali}").FontSize(11).FontColor("#5B4334");
                            c.Item().Text($"تاریخ صدور: {dto.IssuedAtJalali}").FontSize(11).FontColor("#5B4334");
                        });
                    });
                });
            });
        });

        var bytes = document.GeneratePdf();
        var fileName = $"HamNava-Certificate-{dto.CertificateNumber}.pdf";
        return (true, fileName, bytes, null);
    }

    private static (bool Eligible, string Reason) EvaluateEligibility(StudentEnrollment enrollment, int presentCount)
    {
        if (enrollment.TotalSessions <= 0)
            return (false, "تعداد جلسات دوره نامعتبر است.");

        if (enrollment.RemainingSessions > 0)
            return (false, $"هنوز {PersianTextHelper.ToPersianDigits(enrollment.RemainingSessions)} جلسه از دوره باقی مانده است.");

        if (presentCount <= 0)
            return (false, "حداقل یک جلسه حضور ثبت‌شده برای صدور گواهینامه الزامی است.");

        var minRequiredPresent = Math.Max(1, enrollment.TotalSessions - enrollment.MaxAuthorizedAbsences);
        if (presentCount < minRequiredPresent)
            return (false, $"حداقل {PersianTextHelper.ToPersianDigits(minRequiredPresent)} جلسه حضور موفق برای دریافت گواهینامه نیاز است.");

        return (true, "تمامی شرایط پایان دوره احراز شده است.");
    }

    private CourseCertificateItemDto MapDto(CourseCertificate c) => new(
        c.Id,
        c.CertificateNumber,
        c.VerificationCode,
        c.StudentId,
        c.Student.FullName,
        c.TeacherId,
        c.Teacher.FullName,
        c.InstrumentId,
        c.Instrument.Name,
        c.EnrollmentId,
        c.CourseTitle,
        c.CompletedSessionsCount,
        c.TotalHours,
        _jalali.FormatJalaliDate(c.CompletionDate),
        _jalali.FormatJalaliDateTime(c.IssuedAt),
        c.IsRevoked,
        c.Notes);
}
