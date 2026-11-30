using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record EducationalMediaItemDto(
    int Id,
    int TeacherId,
    string TeacherName,
    int? StudentId,
    string? StudentName,
    int? InstrumentId,
    string? InstrumentName,
    int? ClassSessionId,
    string Title,
    string? Description,
    string? LessonTopic,
    EducationalMediaType MediaType,
    string MediaTypeLabel,
    EducationalMediaVisibility Visibility,
    string VisibilityLabel,
    string OriginalFileName,
    string ContentType,
    long FileSizeBytes,
    bool IsVisible,
    string CreatedAtJalali);

public record UploadEducationalMediaRequestDto(
    int? StudentId,
    int? InstrumentId,
    int? ClassSessionId,
    string Title,
    string? Description,
    string? LessonTopic,
    EducationalMediaVisibility Visibility,
    bool IsVisible);

public record UpdateEducationalMediaRequestDto(
    int Id,
    int? StudentId,
    int? InstrumentId,
    string Title,
    string? Description,
    string? LessonTopic,
    EducationalMediaVisibility Visibility,
    bool IsVisible);

public record EducationalMediaFileAccessDto(
    bool Authorized,
    string? PhysicalPath,
    string? ContentType,
    string? OriginalFileName);

public interface IEducationalMediaService
{
    Task<List<EducationalMediaItemDto>> GetTeacherMediaAsync(int teacherId, CancellationToken ct = default);
    Task<List<EducationalMediaItemDto>> GetStudentAuthorizedMediaAsync(int studentId, int? instrumentIdFilter = null, CancellationToken ct = default);

    Task<ServiceResult> UploadByTeacherAsync(
        int teacherId,
        UploadEducationalMediaRequestDto req,
        Stream fileStream,
        string originalFileName,
        string contentType,
        long fileLength,
        string contentRootPath,
        CancellationToken ct = default);

    Task<ServiceResult> UpdateMetadataByTeacherAsync(
        int teacherId,
        UpdateEducationalMediaRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> ToggleVisibilityByTeacherAsync(
        int teacherId,
        int mediaId,
        CancellationToken ct = default);

    Task<ServiceResult> DeleteByTeacherAsync(
        int teacherId,
        int mediaId,
        string contentRootPath,
        CancellationToken ct = default);

    Task<EducationalMediaFileAccessDto> AuthorizeFileAccessAsync(
        int mediaId,
        int actorUserId,
        UserRole actorRole,
        string contentRootPath,
        CancellationToken ct = default);
}
