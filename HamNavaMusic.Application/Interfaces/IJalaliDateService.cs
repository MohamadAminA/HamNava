using System.Globalization;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public sealed record JalaliDateParts(
    int Year,
    int Month,
    int Day,
    string MonthName,
    string DayOfWeekName,
    DateOnly GregorianDate)
{
    public string Formatted => $"{Year:0000}/{Month:00}/{Day:00}";
    public string FormattedPersianDigits => PersianTextHelper.ToPersianDigits(Formatted);
    public string LongFormattedPersian => $"{DayOfWeekName} {PersianTextHelper.ToPersianDigits(Day)} {MonthName} {PersianTextHelper.ToPersianDigits(Year)}";
}

public interface IJalaliDateService
{
    DateOnly TodayIran();
    DateTimeOffset NowIran();
    DateTimeOffset ToIranTime(DateTimeOffset utcOffset);
    JalaliDateParts ToJalali(DateOnly gregorianDate);
    JalaliDateParts ToJalali(DateTimeOffset dateTimeOffset);
    bool TryParseJalali(string? jalaliInput, out DateOnly gregorianDate);
    DateOnly GetStartOfPersianWeek(DateOnly date);
    DateOnly GetStartOfPersianMonth(int jalaliYear, int jalaliMonth);
    DateOnly GetEndOfPersianMonth(int jalaliYear, int jalaliMonth);
    int GetDaysInPersianMonth(int jalaliYear, int jalaliMonth);
    (int Year, int Month) AddPersianMonths(int jalaliYear, int jalaliMonth, int monthOffset);
    string FormatJalaliDate(DateOnly date, bool persianDigits = true);
    string FormatJalaliDateTime(DateTimeOffset dateTimeOffset, bool persianDigits = true);
    string GetPersianDayOfWeekName(DayOfWeek dayOfWeek);
    string GetPersianMonthName(int jalaliMonth);
    string FormatTime(TimeOnly time, bool persianDigits = true);
}