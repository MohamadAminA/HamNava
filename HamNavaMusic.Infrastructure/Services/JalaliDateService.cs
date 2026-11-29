using System.Globalization;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;

namespace HamNavaMusic.Infrastructure.Services;

public class JalaliDateService : IJalaliDateService
{
    private static readonly PersianCalendar PersianCal = new();

    private static readonly string[] PersianMonths =
    [
        "",
        "فروردین", "اردیبهشت", "خرداد",
        "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر",
        "دی", "بهمن", "اسفند"
    ];

    private static readonly TimeZoneInfo IranTimeZone = ResolveIranTimeZone();

    private static TimeZoneInfo ResolveIranTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Iran Standard Time");
        }
        catch
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran");
            }
            catch
            {
                return TimeZoneInfo.CreateCustomTimeZone("Iran Standard Time", TimeSpan.FromHours(3.5), "Iran", "Iran");
            }
        }
    }

    public DateTimeOffset NowIran() => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, IranTimeZone);

    public DateOnly TodayIran() => DateOnly.FromDateTime(NowIran().DateTime);

    public DateTimeOffset ToIranTime(DateTimeOffset utcOffset) => TimeZoneInfo.ConvertTime(utcOffset, IranTimeZone);

    public JalaliDateParts ToJalali(DateOnly gregorianDate)
    {
        var dt = gregorianDate.ToDateTime(new TimeOnly(12, 0));
        var year = PersianCal.GetYear(dt);
        var month = PersianCal.GetMonth(dt);
        var day = PersianCal.GetDayOfMonth(dt);
        return new JalaliDateParts(
            year,
            month,
            day,
            GetPersianMonthName(month),
            GetPersianDayOfWeekName(gregorianDate.DayOfWeek),
            gregorianDate);
    }

    public JalaliDateParts ToJalali(DateTimeOffset dateTimeOffset)
    {
        var iran = ToIranTime(dateTimeOffset);
        return ToJalali(DateOnly.FromDateTime(iran.DateTime));
    }

    public bool TryParseJalali(string? jalaliInput, out DateOnly gregorianDate)
    {
        gregorianDate = default;
        if (string.IsNullOrWhiteSpace(jalaliInput))
            return false;

        var normalized = PhoneNumberNormalizer.ToEnglishDigits(jalaliInput).Trim().Replace('-', '/');
        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 3)
            return false;

        if (!int.TryParse(parts[0], out var year) ||
            !int.TryParse(parts[1], out var month) ||
            !int.TryParse(parts[2], out var day))
        {
            return false;
        }

        if (year < 1300 || year > 1500 || month < 1 || month > 12)
            return false;

        var maxDays = PersianCal.GetDaysInMonth(year, month);
        if (day < 1 || day > maxDays)
            return false;

        var dt = PersianCal.ToDateTime(year, month, day, 0, 0, 0, 0);
        gregorianDate = DateOnly.FromDateTime(dt);
        return true;
    }

    public DateOnly GetStartOfPersianWeek(DateOnly date)
    {
        // Persian week starts on Saturday
        var offset = ((int)date.DayOfWeek + 1) % 7;
        return date.AddDays(-offset);
    }

    public DateOnly GetStartOfPersianMonth(int jalaliYear, int jalaliMonth)
    {
        var dt = PersianCal.ToDateTime(jalaliYear, jalaliMonth, 1, 0, 0, 0, 0);
        return DateOnly.FromDateTime(dt);
    }

    public DateOnly GetEndOfPersianMonth(int jalaliYear, int jalaliMonth)
    {
        var days = GetDaysInPersianMonth(jalaliYear, jalaliMonth);
        var dt = PersianCal.ToDateTime(jalaliYear, jalaliMonth, days, 0, 0, 0, 0);
        return DateOnly.FromDateTime(dt);
    }

    public int GetDaysInPersianMonth(int jalaliYear, int jalaliMonth)
        => PersianCal.GetDaysInMonth(jalaliYear, jalaliMonth);

    public (int Year, int Month) AddPersianMonths(int jalaliYear, int jalaliMonth, int monthOffset)
    {
        var totalMonths = (jalaliYear * 12) + (jalaliMonth - 1) + monthOffset;
        var nextYear = Math.DivRem(totalMonths, 12, out var remainder);
        if (remainder < 0)
        {
            remainder += 12;
            nextYear--;
        }
        return (nextYear, remainder + 1);
    }

    public string FormatJalaliDate(DateOnly date, bool persianDigits = true)
    {
        var parts = ToJalali(date);
        return persianDigits ? parts.FormattedPersianDigits : parts.Formatted;
    }

    public string FormatJalaliDateTime(DateTimeOffset dateTimeOffset, bool persianDigits = true)
    {
        var iran = ToIranTime(dateTimeOffset);
        var j = ToJalali(DateOnly.FromDateTime(iran.DateTime));
        var formatted = $"{j.Formatted} {iran:HH:mm}";
        return persianDigits ? ToPersianDigits(formatted) : formatted;
    }

    public string GetPersianDayOfWeekName(DayOfWeek dayOfWeek) => dayOfWeek switch
    {
        DayOfWeek.Saturday => "شنبه",
        DayOfWeek.Sunday => "یکشنبه",
        DayOfWeek.Monday => "دوشنبه",
        DayOfWeek.Tuesday => "سه‌شنبه",
        DayOfWeek.Wednesday => "چهارشنبه",
        DayOfWeek.Thursday => "پنج‌شنبه",
        DayOfWeek.Friday => "جمعه",
        _ => ""
    };

    public string GetPersianMonthName(int jalaliMonth)
        => jalaliMonth is >= 1 and <= 12 ? PersianMonths[jalaliMonth] : string.Empty;

    public string FormatTime(TimeOnly time, bool persianDigits = true)
    {
        var text = time.ToString("HH:mm");
        return persianDigits ? ToPersianDigits(text) : text;
    }

    public static string ToPersianDigits(int number) => ToPersianDigits(number.ToString(CultureInfo.InvariantCulture));

    public static string ToPersianDigits(string input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        Span<char> buffer = stackalloc char[input.Length];
        for (var i = 0; i < input.Length; i++)
        {
            var ch = input[i];
            buffer[i] = ch is >= '0' and <= '9'
                ? (char)('\u06F0' + (ch - '0'))
                : ch;
        }
        return new string(buffer);
    }
}