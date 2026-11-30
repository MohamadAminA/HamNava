using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record SavePublicContentItemRequestDto(
    int? Id,
    PublicContentSectionType SectionType,
    string Title,
    string? Subtitle,
    string? Description,
    string? BadgeText,
    string? ImagePath,
    string? VideoPath,
    string? AltText,
    string? LinkUrl,
    string? Category,
    int DisplayOrder,
    bool IsVisible);

public record PublicMediaUploadResult(
    bool Success,
    string Message,
    string? RelativePath = null);

public interface IPublicContentService
{
    Task<PublicSiteSetting> GetSiteSettingAsync(CancellationToken ct = default);
    Task<ServiceResult> UpdateSiteSettingAsync(int adminUserId, PublicSiteSetting updated, CancellationToken ct = default);

    Task<List<PublicContentItem>> GetContentItemsAsync(
        PublicContentSectionType? sectionType = null,
        bool onlyVisible = false,
        CancellationToken ct = default);

    Task<ServiceResult> SaveContentItemAsync(int adminUserId, SavePublicContentItemRequestDto req, CancellationToken ct = default);
    Task<ServiceResult> ToggleContentVisibilityAsync(int adminUserId, int itemId, CancellationToken ct = default);
    Task<ServiceResult> MoveContentOrderAsync(int adminUserId, int itemId, int delta, CancellationToken ct = default);
    Task<ServiceResult> DeleteContentItemAsync(int adminUserId, int itemId, CancellationToken ct = default);

    Task<PublicMediaUploadResult> UploadPublicMediaAsync(
        Stream fileStream,
        string originalFileName,
        long fileLength,
        string webRootPath,
        string subFolder,
        bool isVideo,
        CancellationToken ct = default);

    Task<ServiceResult> SubmitContactMessageAsync(string fullName, string phoneNumber, string message, CancellationToken ct = default);
    Task<List<ContactMessage>> GetContactMessagesAsync(CancellationToken ct = default);
    Task<ServiceResult> MarkContactMessageReviewedAsync(int adminUserId, int id, CancellationToken ct = default);
}
