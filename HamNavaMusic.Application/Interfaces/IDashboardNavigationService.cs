using System.Security.Claims;
using HamNavaMusic.Domain.Entities;

using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Application.Interfaces;

public record SidebarMenuItem(
    string Key,
    string Title,
    string Area,
    string Controller,
    string Action,
    string IconSvgPath,
    int? BadgeCount = null);

public record NotificationItemDto(
    int Id,
    string Title,
    string Message,
    string Category,
    string? ActionUrl,
    bool IsRead,
    string CreatedAtJalali);

public record DashboardShellViewModel(
    int UserId,
    string FullName,
    string PhoneNumber,
    UserRole Role,
    string RoleDisplayName,
    string? AvatarPath,
    string PageTitle,
    string SectionTitle,
    string ActiveMenuKey,
    IReadOnlyList<SidebarMenuItem> MenuItems,
    IReadOnlyList<NotificationItemDto> Notifications,
    int UnreadNotificationCount);

public interface IDashboardNavigationService
{
    Task<DashboardShellViewModel> BuildShellAsync(ClaimsPrincipal principal, string activeMenuKey, string pageTitle, string sectionTitle, CancellationToken ct = default);
    Task NotifyUserAsync(int userId, string title, string message, string category = "System", string? actionUrl = null, CancellationToken ct = default);
    Task MarkNotificationReadAsync(int userId, int notificationId, CancellationToken ct = default);
    Task MarkAllNotificationsReadAsync(int userId, CancellationToken ct = default);
    Task LogAuditAsync(int? userId, UserRole? role, string action, string entityName, string? entityId, string? details, string? ipAddress = null, CancellationToken ct = default);
}