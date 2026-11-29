using System.Text;
using System.Text.RegularExpressions;

namespace HamNavaMusic.Application.Common;

public static partial class PhoneNumberNormalizer
{
    [GeneratedRegex(@"^09\d{9}$")]
    private static partial Regex IranianMobileRegex();

    public static string ToEnglishDigits(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch is >= '\u06F0' and <= '\u06F9') // Persian ۰-۹
                sb.Append((char)('0' + (ch - '\u06F0')));
            else if (ch is >= '\u0660' and <= '\u0669') // Arabic ٠-٩
                sb.Append((char)('0' + (ch - '\u0660')));
            else
                sb.Append(ch);
        }
        return sb.ToString();
    }

    public static string Normalize(string? rawPhone)
    {
        var english = ToEnglishDigits(rawPhone);
        var digitsOnly = new string(english.Where(char.IsDigit).ToArray());

        if (digitsOnly.StartsWith("0098", StringComparison.Ordinal) && digitsOnly.Length == 14)
            digitsOnly = "0" + digitsOnly[4..];
        else if (digitsOnly.StartsWith("98", StringComparison.Ordinal) && digitsOnly.Length == 12)
            digitsOnly = "0" + digitsOnly[2..];
        else if (digitsOnly.StartsWith("9", StringComparison.Ordinal) && digitsOnly.Length == 10)
            digitsOnly = "0" + digitsOnly;

        return digitsOnly;
    }

    public static bool IsValidIranianMobile(string? normalizedPhone)
        => !string.IsNullOrEmpty(normalizedPhone) && IranianMobileRegex().IsMatch(normalizedPhone);
}
