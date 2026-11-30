using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record SmsTemplateItemDto(
    int Id,
    string Title,
    string Body,
    string? Category,
    int? OwnerTeacherId,
    bool IsActive);

public record SmsHistoryItemDto(
    int Id,
    Guid BatchId,
    string RecipientName,
    string PhoneNumber,
    string MessageBody,
    string? TemplateTitle,
    SmsDeliveryStatus Status,
    string StatusLabel,
    string? ProviderResponse,
    string CreatedAtJalali);

public record TeacherSmsStudentOptionDto(
    int StudentId,
    string FullName,
    string PhoneNumber,
    string InstrumentName,
    bool IsActiveEnrollment);

public record SendTeacherSmsRequestDto(
    List<int> StudentIds,
    string MessageBody,
    int? TemplateId = null);

public record SaveSmsTemplateRequestDto(
    int? Id,
    string Title,
    string Body,
    string? Category,
    bool IsActive = true);

public record TeacherSmsSendBatchResultDto(
    bool Success,
    string Message,
    Guid? BatchId = null,
    int TotalRequested = 0,
    int SentCount = 0,
    int FailedCount = 0);

public interface ISmsService
{
    Task<List<TeacherSmsStudentOptionDto>> GetTeacherAuthorizedStudentsAsync(int teacherId, CancellationToken ct = default);
    Task<List<SmsTemplateItemDto>> GetTemplatesForTeacherAsync(int teacherId, CancellationToken ct = default);
    Task<ServiceResult> SaveTemplateAsync(int actorUserId, UserRole actorRole, SaveSmsTemplateRequestDto req, CancellationToken ct = default);

    Task<TeacherSmsSendBatchResultDto> SendTeacherSmsAsync(
        int teacherId,
        SendTeacherSmsRequestDto req,
        CancellationToken ct = default);

    Task<List<SmsHistoryItemDto>> GetTeacherSmsHistoryAsync(int teacherId, CancellationToken ct = default);
}
