namespace HamNavaMusic.Application.Interfaces;

public record ProfileImageResult(bool Success, string Message, string? ImagePath = null);

public interface IProfileImageService
{
    Task<ProfileImageResult> UploadProfileImageAsync(
        int userId,
        Stream fileStream,
        string originalFileName,
        long fileLength,
        string webRootPath,
        CancellationToken ct = default);

    Task<ProfileImageResult> DeleteProfileImageAsync(
        int userId,
        string webRootPath,
        CancellationToken ct = default);
}
