using System.Globalization;

namespace HamNavaMusic.Application.Common;

public static class PersianTextHelper
{
    public static string ToPersianDigits(int number)
        => ToPersianDigits(number.ToString(CultureInfo.InvariantCulture));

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
