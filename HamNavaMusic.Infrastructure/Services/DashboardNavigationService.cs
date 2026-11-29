using System.Security.Claims;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;

namespace HamNavaMusic.Infrastructure.Services;

public class DashboardNavigationService(
    HamNavaDbContext db,
    IJalaliDateService jalali) : IDashboardNavigationService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;

    public async Task<DashboardShellViewModel> BuildShellAsync(
        ClaimsPrincipal principal,
        string activeMenuKey,
        string pageTitle,
        string sectionTitle,
        CancellationToken ct = default)
    {
        var userIdRaw = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var userId = int.TryParse(userIdRaw, out var parsed) ? parsed : 0;

        var user = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId, ct);

        var role = user?.Role ?? UserRole.Student;
        var fullName = user?.FullName ?? principal.Identity?.Name ?? "کاربر هم‌نوا";
        var phone = user?.PhoneNumber ?? string.Empty;

        var notifications = await _db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(8)
            .ToListAsync(ct);

        var unreadCount = await _db.UserNotifications
            .CountAsync(n => n.UserId == userId && !n.IsRead, ct);

        var pendingRequestsCount = role switch
        {
            UserRole.Admin => await _db.StudentRequests.CountAsync(r => r.Status == StudentRequestStatus.PendingReview, ct),
            UserRole.Teacher => await _db.StudentRequests.CountAsync(r => (r.ProposedTeacherId ?? r.TeacherId) == userId && r.Status == StudentRequestStatus.PendingReview, ct),
            _ => 0
        };

        var today = _jalali.TodayIran();
        var pendingAttendanceCount = role switch
        {
            UserRole.Admin => await _db.ClassSessions.CountAsync(s => s.BookingStatus == SessionBookingStatus.Booked && s.AttendanceStatus == AttendanceStatus.Pending && s.SessionDate <= today, ct),
            UserRole.Teacher => await _db.ClassSessions.CountAsync(s => s.TeacherId == userId && s.BookingStatus == SessionBookingStatus.Booked && s.AttendanceStatus == AttendanceStatus.Pending && s.SessionDate <= today, ct),
            _ => 0
        };

        var menuItems = BuildMenuForRole(role, pendingAttendanceCount, pendingRequestsCount);

        var notificationDtos = notifications.Select(n => new NotificationItemDto(
            n.Id,
            n.Title,
            n.Message,
            n.Category,
            n.ActionUrl,
            n.IsRead,
            _jalali.FormatJalaliDateTime(n.CreatedAt))).ToList();

        return new DashboardShellViewModel(
            userId,
            fullName,
            JalaliDateService.ToPersianDigits(phone),
            role,
            GetRoleDisplayName(role),
            user?.ProfileImagePath,
            pageTitle,
            sectionTitle,
            activeMenuKey,
            menuItems,
            notificationDtos,
            unreadCount);
    }

    public async Task NotifyUserAsync(
        int userId,
        string title,
        string message,
        string category = "System",
        string? actionUrl = null,
        CancellationToken ct = default)
    {
        _db.UserNotifications.Add(new UserNotification
        {
            UserId = userId,
            Title = title,
            Message = message,
            Category = category,
            ActionUrl = actionUrl,
            IsRead = false,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task MarkNotificationReadAsync(int userId, int notificationId, CancellationToken ct = default)
    {
        var item = await _db.UserNotifications
            .FirstOrDefaultAsync(n => n.Id == notificationId && n.UserId == userId, ct);
        if (item is not null && !item.IsRead)
        {
            item.IsRead = true;
            await _db.SaveChangesAsync(ct);
        }
    }

    public async Task MarkAllNotificationsReadAsync(int userId, CancellationToken ct = default)
    {
        var unread = await _db.UserNotifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ToListAsync(ct);
        if (unread.Count == 0) return;

        foreach (var item in unread)
            item.IsRead = true;

        await _db.SaveChangesAsync(ct);
    }

    public async Task LogAuditAsync(
        int? userId,
        UserRole? role,
        string action,
        string entityName,
        string? entityId,
        string? details,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            UserRole = role,
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            Details = details,
            IpAddress = ipAddress,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }

    public static string GetRoleDisplayName(UserRole role) => role switch
    {
        UserRole.Admin => "مدیر آموزشگاه",
        UserRole.Teacher => "استاد",
        UserRole.Student => "هنرجو",
        UserRole.Referrer => "همکار معرف",
        _ => "کاربر"
    };

    private static IReadOnlyList<SidebarMenuItem> BuildMenuForRole(UserRole role, int pendingAttendanceCount, int pendingRequestsCount)
    {
        return role switch
        {
            UserRole.Admin =>
            [
                new("dashboard", "داشبورد مدیریت", "Admin", "Dashboard", "Index", "M3 13h8V3H3v10zm0 8h8v-6H3v6zm10 0h8V11h-8v10zm0-18v6h8V3h-8z"),
                new("calendar", "تقویم جلالی و زمان‌بندی", "", "Calendar", "Index", "M19 4h-1V2h-2v2H8V2H6v2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2zm0 16H5V10h14v10z"),
                new("attendance", "مدیریت حضور و غیاب", "", "Attendance", "Index", "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z", pendingAttendanceCount > 0 ? pendingAttendanceCount : null),
                new("availability", "مدیریت زمان‌های آزاد اساتید", "", "Availability", "Index", "M11.99 2C6.47 2 2 6.48 2 12s4.47 10 9.99 10C17.52 22 22 17.52 22 12S17.52 2 11.99 2zM12 20c-4.42 0-8-3.58-8-8s3.58-8 8-8 8 3.58 8 8-3.58 8-8 8zm.5-13H11v6l5.25 3.15.75-1.23-4.5-2.67z"),
                new("requests", "درخواست‌های هنرجویان", "", "Requests", "Index", "M20 2H4c-1.1 0-2 .9-2 2v18l4-4h14c1.1 0 2-.9 2-2V4c0-1.1-.9-2-2-2zm0 14H6l-2 2V4h16v12z", pendingRequestsCount > 0 ? pendingRequestsCount : null),
                new("students", "مدیریت هنرجویان و ثبت‌نام‌ها", "Admin", "Students", "Index", "M16 11c1.66 0 2.99-1.34 2.99-3S17.66 5 16 5c-1.66 0-3 1.34-3 3s1.34 3 3 3zm-8 0c1.66 0 2.99-1.34 2.99-3S9.66 5 8 5C6.34 5 5 6.34 5 8s1.34 3 3 3zm0 2c-2.33 0-7 1.17-7 3.5V19h14v-2.5c0-2.33-4.67-3.5-7-3.5zm8 0c-.29 0-.62.02-.97.05 1.16.84 1.97 1.97 1.97 3.45V19h6v-2.5c0-2.33-4.67-3.5-7-3.5z"),
                new("teachers", "مدیریت اساتید و اتاق‌ها", "Admin", "Teachers", "Index", "M12 3L1 9l4 2.18v6L12 21l7-3.82v-6l2-1.09V17h2V9L12 3zm6.82 6L12 12.72 5.18 9 12 5.28 18.82 9zM17 15.99l-5 2.73-5-2.73v-3.72L12 15l5-2.73v3.72z"),
                new("finance", "تراکنش‌های مالی و سهم‌ها", "Admin", "Finance", "Index", "M11.8 10.9c-2.27-.59-3-1.2-3-2.15 0-1.09 1.01-1.85 2.7-1.85 1.78 0 2.44.85 2.5 2.1h2.21c-.07-1.72-1.12-3.3-3.21-3.81V3h-3v2.16c-1.94.42-3.5 1.68-3.5 3.61 0 2.31 1.91 3.46 4.7 4.13 2.5.6 3 1.48 3 2.41 0 .69-.49 1.79-2.7 1.79-2.06 0-2.87-.92-2.98-2.1h-2.2c.12 2.19 1.76 3.42 3.68 3.83V21h3v-2.15c1.95-.37 3.5-1.5 3.5-3.55 0-2.84-2.43-3.81-4.7-4.4z"),
                new("settings", "تنظیمات سیستم", "Admin", "Settings", "Index", "M19.14 12.94c.04-.31.06-.63.06-.94 0-.31-.02-.63-.06-.94l2.03-1.58c.18-.14.23-.41.12-.61l-1.92-3.32c-.12-.22-.37-.29-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54c-.04-.24-.24-.41-.48-.41h-3.84c-.24 0-.43.17-.47.41l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.74 8.87c-.12.21-.08.47.12.61l2.03 1.58c-.04.31-.06.63-.06.94s.02.63.06.94l-2.03 1.58c-.18.14-.23.41-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.48.41h3.84c.24 0 .44-.17.47-.41l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z"),
                new("account", "تنظیمات حساب کاربری", "", "Dashboard", "AccountSettings", "M12 12c2.21 0 4-1.79 4-4s-1.79-4-4-4-4 1.79-4 4 1.79 4 4 4zm0 2c-2.67 0-8 1.34-8 4v2h16v-2c0-2.66-5.33-4-8-4z")
            ],
            UserRole.Teacher =>
            [
                new("dashboard", "داشبورد استاد", "Teacher", "Dashboard", "Index", "M3 13h8V3H3v10zm0 8h8v-6H3v6zm10 0h8V11h-8v10zm0-18v6h8V3h-8z"),
                new("calendar", "تقویم کلاس‌ها", "", "Calendar", "Index", "M19 4h-1V2h-2v2H8V2H6v2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2zm0 16H5V10h14v10z"),
                new("attendance", "ثبت حضور و غیاب", "", "Attendance", "Index", "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z", pendingAttendanceCount > 0 ? pendingAttendanceCount : null),
                new("availability", "زمان‌های آزاد من", "", "Availability", "Index", "M11.99 2C6.47 2 2 6.48 2 12s4.47 10 9.99 10C17.52 22 22 17.52 22 12S17.52 2 11.99 2zM12 20c-4.42 0-8-3.58-8-8s3.58-8 8-8 8 3.58 8 8-3.58 8-8 8zm.5-13H11v6l5.25 3.15.75-1.23-4.5-2.67z"),
                new("students", "هنرجویان من", "Teacher", "Dashboard", "Students", "M16 11c1.66 0 2.99-1.34 2.99-3S17.66 5 16 5c-1.66 0-3 1.34-3 3s1.34 3 3 3zm-8 0c1.66 0 2.99-1.34 2.99-3S9.66 5 8 5C6.34 5 5 6.34 5 8s1.34 3 3 3zm0 2c-2.33 0-7 1.17-7 3.5V19h14v-2.5c0-2.33-4.67-3.5-7-3.5z"),
                new("requests", "درخواست‌های هنرجویان", "", "Requests", "Index", "M20 2H4c-1.1 0-2 .9-2 2v18l4-4h14c1.1 0 2-.9 2-2V4c0-1.1-.9-2-2-2zm0 14H6l-2 2V4h16v12z", pendingRequestsCount > 0 ? pendingRequestsCount : null),
                new("makeups", "جلسات جبرانی", "Teacher", "Dashboard", "MakeUpClasses", "M17.65 6.35A7.958 7.958 0 0012 4c-4.42 0-7.99 3.58-7.99 8s3.57 8 7.99 8c3.73 0 6.84-2.55 7.73-6h-2.08A5.99 5.99 0 0112 18c-3.31 0-6-2.69-6-6s2.69-6 6-6c1.66 0 3.14.69 4.22 1.78L13 11h7V4l-2.35 2.35z"),
                new("account", "تنظیمات حساب کاربری", "", "Dashboard", "AccountSettings", "M12 12c2.21 0 4-1.79 4-4s-1.79-4-4-4-4 1.79-4 4 1.79 4 4 4zm0 2c-2.67 0-8 1.34-8 4v2h16v-2c0-2.66-5.33-4-8-4z")
            ],
            UserRole.Student =>
            [
                new("dashboard", "داشبورد هنرجو", "Student", "Dashboard", "Index", "M3 13h8V3H3v10zm0 8h8v-6H3v6zm10 0h8V11h-8v10zm0-18v6h8V3h-8z"),
                new("calendar", "تقویم و برنامه کلاسی", "", "Calendar", "Index", "M19 4h-1V2h-2v2H8V2H6v2H5c-1.1 0-2 .9-2 2v14c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2V6c0-1.1-.9-2-2-2zm0 16H5V10h14v10z"),
                new("book", "انتخاب زمان کلاس", "Student", "Dashboard", "SelectTime", "M12 2C6.5 2 2 6.5 2 12s4.5 10 10 10 10-4.5 10-10S17.5 2 12 2zm4.2 14.2L11 13V7h1.5v5.2l4.5 2.7-.8 1.3z"),
                new("requests-absence", "درخواست غیبت موجه", "", "Requests", "Absence", "M14 2H6c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V8l-6-6zm2 16H8v-2h8v2zm0-4H8v-2h8v2zm-3-5V3.5L18.5 9H13z"),
                new("requests-reschedule", "تغییر زمان کلاس", "", "Requests", "Reschedule", "M17.65 6.35A7.958 7.958 0 0012 4c-4.42 0-7.99 3.58-7.99 8s3.57 8 7.99 8c3.73 0 6.84-2.55 7.73-6h-2.08A5.99 5.99 0 0112 18c-3.31 0-6-2.69-6-6s2.69-6 6-6c1.66 0 3.14.69 4.22 1.78L13 11h7V4l-2.35 2.35z"),
                new("attendance", "سوابق حضور و غیاب", "Student", "Dashboard", "AttendanceHistory", "M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z"),
                new("account", "تنظیمات حساب کاربری", "", "Dashboard", "AccountSettings", "M12 12c2.21 0 4-1.79 4-4s-1.79-4-4-4-4 1.79-4 4 1.79 4 4 4zm0 2c-2.67 0-8 1.34-8 4v2h16v-2c0-2.66-5.33-4-8-4z")
            ],
            UserRole.Referrer =>
            [
                new("dashboard", "داشبورد همکار معرف", "Referrer", "Dashboard", "Index", "M3 13h8V3H3v10zm0 8h8v-6H3v6zm10 0h8V11h-8v10zm0-18v6h8V3h-8z"),
                new("referrals", "هنرجویان معرفی‌شده", "Referrer", "Dashboard", "Students", "M16 11c1.66 0 2.99-1.34 2.99-3S17.66 5 16 5c-1.66 0-3 1.34-3 3s1.34 3 3 3zm-8 0c1.66 0 2.99-1.34 2.99-3S9.66 5 8 5C6.34 5 5 6.34 5 8s1.34 3 3 3zm0 2c-2.33 0-7 1.17-7 3.5V19h14v-2.5c0-2.33-4.67-3.5-7-3.5z"),
                new("commissions", "گزارش پورسانت‌ها", "Referrer", "Dashboard", "Commissions", "M11.8 10.9c-2.27-.59-3-1.2-3-2.15 0-1.09 1.01-1.85 2.7-1.85 1.78 0 2.44.85 2.5 2.1h2.21c-.07-1.72-1.12-3.3-3.21-3.81V3h-3v2.16c-1.94.42-3.5 1.68-3.5 3.61 0 2.31 1.91 3.46 4.7 4.13 2.5.6 3 1.48 3 2.41 0 .69-.49 1.79-2.7 1.79-2.06 0-2.87-.92-2.98-2.1h-2.2c.12 2.19 1.76 3.42 3.68 3.83V21h3v-2.15c1.95-.37 3.5-1.5 3.5-3.55 0-2.84-2.43-3.81-4.7-4.4z"),
                new("account", "تنظیمات حساب کاربری", "", "Dashboard", "AccountSettings", "M12 12c2.21 0 4-1.79 4-4s-1.79-4-4-4-4 1.79-4 4 1.79 4 4 4zm0 2c-2.67 0-8 1.34-8 4v2h16v-2c0-2.66-5.33-4-8-4z")
            ],
            _ => []
        };
    }
}