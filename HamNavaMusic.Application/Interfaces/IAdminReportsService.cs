using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public enum ReportGranularity
{
    Daily = 1,
    Weekly = 2,
    Monthly = 3
}

public record ReportChartSeriesDto(
    string Key,
    string Label,
    string Color,
    List<decimal> Values);

public record ReportChartDto(
    string Key,
    string Title,
    string Unit,
    bool IsCurrency,
    decimal SummaryValue,
    string SummaryLabel,
    List<ReportChartSeriesDto> Series);

public record RecentLoginItemDto(
    int UserId,
    string FullName,
    UserRole Role,
    string RoleLabel,
    string LoggedInJalali);

public record AdminReportsResponseDto(
    string FromJalali,
    string ToJalali,
    string Granularity,
    List<string> Labels,
    List<ReportChartDto> Charts,
    List<RecentLoginItemDto> RecentLogins);

public interface IAdminReportsService
{
    Task<AdminReportsResponseDto> GetReportsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        ReportGranularity granularity,
        CancellationToken ct = default);
}
