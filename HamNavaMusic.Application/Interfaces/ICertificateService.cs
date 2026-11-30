using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record CourseCertificateItemDto(
    int Id,
    string CertificateNumber,
    string VerificationCode,
    int StudentId,
    string StudentName,
    int TeacherId,
    string TeacherName,
    int InstrumentId,
    string InstrumentName,
    int EnrollmentId,
    string CourseTitle,
    int CompletedSessionsCount,
    decimal TotalHours,
    string CompletionDateJalali,
    string IssuedAtJalali,
    bool IsRevoked,
    string? Notes);

public record EligibleCertificateEnrollmentDto(
    int EnrollmentId,
    string CourseTitle,
    string TeacherName,
    string InstrumentName,
    int TotalSessions,
    int CompletedPresentSessions,
    int RemainingSessions,
    bool IsEligible,
    string EligibilityReason,
    int? ExistingCertificateId);

public record CertificateVerificationDto(
    bool Found,
    bool IsValid,
    string StatusMessage,
    CourseCertificateItemDto? Certificate);

public interface ICertificateService
{
    Task<List<CourseCertificateItemDto>> GetStudentCertificatesAsync(int studentId, CancellationToken ct = default);
    Task<List<EligibleCertificateEnrollmentDto>> GetStudentEligibilityAsync(int studentId, CancellationToken ct = default);
    Task<List<CourseCertificateItemDto>> GetAllCertificatesAsync(CancellationToken ct = default);

    Task<ServiceResult> IssueCertificateAsync(
        int actorUserId,
        UserRole actorRole,
        int enrollmentId,
        string? notes = null,
        CancellationToken ct = default);

    Task<ServiceResult> ToggleCertificateRevokeAsync(int adminUserId, int certificateId, CancellationToken ct = default);
    Task<CertificateVerificationDto> VerifyByCodeAsync(string? code, CancellationToken ct = default);
    Task<(bool Success, string? FileName, byte[]? PdfBytes, string? Error)> GenerateCertificatePdfAsync(
        int certificateId,
        int actorUserId,
        UserRole actorRole,
        CancellationToken ct = default);
}
