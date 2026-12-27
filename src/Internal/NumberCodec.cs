using System.Globalization;
using System.Numerics;

namespace JsoncMorph.Internal;

internal static class NumberCodec
{
    private const NumberStyles SignedIntegerStyles = NumberStyles.AllowLeadingSign;
    private const NumberStyles UnsignedIntegerStyles = NumberStyles.None;
    private const NumberStyles FloatNumberStyles =
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    public static int ParseInt32(string raw)
    {
        if (TryParseFastDecimalInt32(raw, out var fast))
        {
            return fast;
        }

        ValidateNotDoubleSigned(raw);
        if (TryExtractHex(raw, out var isNegative, out var hexStart))
        {
            var magnitude = ParseHexUInt64(raw, hexStart);
            if (!isNegative)
            {
                if (magnitude > int.MaxValue)
                {
                    throw new OverflowException($"Value '{raw}' is outside the range of an Int32.");
                }
                return (int)magnitude;
            }

            if (magnitude == 0x8000_0000UL)
            {
                return int.MinValue;
            }
            if (magnitude > 0x8000_0000UL)
            {
                throw new OverflowException($"Value '{raw}' is outside the range of an Int32.");
            }
            return -(int)magnitude;
        }

        var normalized = NormalizeDecimal(raw);
        return int.Parse(normalized, SignedIntegerStyles, CultureInfo.InvariantCulture);
    }

    public static long ParseInt64(string raw)
    {
        if (TryParseFastDecimalInt64(raw, out var fast))
        {
            return fast;
        }

        ValidateNotDoubleSigned(raw);
        if (TryExtractHex(raw, out var isNegative, out var hexStart))
        {
            var magnitude = ParseHexUInt64(raw, hexStart);
            if (!isNegative)
            {
                if (magnitude > long.MaxValue)
                {
                    throw new OverflowException($"Value '{raw}' is outside the range of an Int64.");
                }
                return (long)magnitude;
            }

            if (magnitude == 0x8000_0000_0000_0000UL)
            {
                return long.MinValue;
            }
            if (magnitude > 0x8000_0000_0000_0000UL)
            {
                throw new OverflowException($"Value '{raw}' is outside the range of an Int64.");
            }
            return -(long)magnitude;
        }

        var normalized = NormalizeDecimal(raw);
        return long.Parse(normalized, SignedIntegerStyles, CultureInfo.InvariantCulture);
    }

    public static ulong ParseUInt64(string raw)
    {
        ValidateNotDoubleSigned(raw);
        if (TryExtractHex(raw, out var isNegative, out var hexStart))
        {
            var magnitude = ParseHexUInt64(raw, hexStart);
            if (isNegative && magnitude != 0)
            {
                throw new OverflowException($"Value '{raw}' is outside the range of a UInt64.");
            }
            return magnitude;
        }

        var normalized = NormalizeDecimal(raw);
        return ulong.Parse(normalized, UnsignedIntegerStyles, CultureInfo.InvariantCulture);
    }

    public static double ParseDouble(string raw)
    {
        switch (raw)
        {
            case "Infinity":
            case "+Infinity":
                return double.PositiveInfinity;
            case "-Infinity":
                return double.NegativeInfinity;
            case "NaN":
            case "+NaN":
            case "-NaN":
                return double.NaN;
        }

        ValidateNotDoubleSigned(raw);
        if (TryExtractHex(raw, out var isNegative, out var hexStart))
        {
            if (TryParseHexUInt64(raw, hexStart, out var magnitude))
            {
                return isNegative ? -(double)magnitude : (double)magnitude;
            }

            var big = ParseHexBigInteger(raw, hexStart);
            return isNegative ? -(double)big : (double)big;
        }

        var normalized = NormalizeDecimal(raw);
        return double.Parse(normalized, FloatNumberStyles, CultureInfo.InvariantCulture);
    }

    public static decimal ParseDecimal(string raw)
    {
        ValidateNotDoubleSigned(raw);
        if (TryExtractHex(raw, out var isNegative, out var hexStart))
        {
            if (TryParseHexUInt64(raw, hexStart, out var magnitude))
            {
                return isNegative ? -(decimal)magnitude : (decimal)magnitude;
            }

            var big = ParseHexBigInteger(raw, hexStart);
            return isNegative ? -(decimal)big : (decimal)big;
        }

        var normalized = NormalizeDecimal(raw);
        return decimal.Parse(normalized, FloatNumberStyles, CultureInfo.InvariantCulture);
    }

    public static string ToStrictJsonNumber(string raw)
    {
        switch (raw)
        {
            case "Infinity":
            case "+Infinity":
                return "\"Infinity\"";
            case "-Infinity":
                return "\"-Infinity\"";
            case "NaN":
            case "+NaN":
            case "-NaN":
                return "\"NaN\"";
        }

        ValidateNotDoubleSigned(raw);
        if (TryExtractHex(raw, out var isNegative, out var hexStart))
        {
            if (TryParseHexUInt64(raw, hexStart, out var magnitude))
            {
                if (isNegative)
                {
                    return magnitude == 0
                        ? "-0"
                        : "-" + magnitude.ToString(CultureInfo.InvariantCulture);
                }

                return magnitude.ToString(CultureInfo.InvariantCulture);
            }

            var big = ParseHexBigInteger(raw, hexStart);
            if (isNegative)
            {
                return big.IsZero
                    ? "-0"
                    : "-" + big.ToString(CultureInfo.InvariantCulture);
            }

            return big.ToString(CultureInfo.InvariantCulture);
        }

        return NormalizeDecimal(raw);
    }

    // assumes the slice was already validated as a number literal by Scanner.ScanNumberEnd
    public static bool IsAlreadyStrictJsonNumber(string text, int start, int length)
    {
        if (length == 0)
        {
            return false;
        }

        var first = text[start];
        if (first is '+' or '.' or 'I' or 'N')
        {
            return false;
        }

        var i = first == '-' ? start + 1 : start;
        var end = start + length;
        if (i >= end)
        {
            return false;
        }

        var d0 = text[i];
        if (d0 is '.' or 'I' or 'N' or '+' or '-')
        {
            return false;
        }

        if (d0 == '0' && i + 1 < end && (text[i + 1] == 'x' || text[i + 1] == 'X'))
        {
            return false;
        }

        // check for trailing bare decimal point (e.g. 5. or 5.e3)
        for (var j = i; j < end; j++)
        {
            if (text[j] == '.')
            {
                return j + 1 < end && (uint)(text[j + 1] - '0') <= 9u;
            }
        }

        return true;
    }

    private static bool TryParseFastDecimalInt32(string raw, out int value)
    {
        value = 0;
        var len = raw.Length;
        if (len == 0 || len > 10)
        {
            return false;
        }

        var isNegative = raw[0] == '-';
        var start = isNegative ? 1 : 0;
        var digitCount = len - start;
        if (digitCount == 0 || digitCount > 9)
        {
            return false;
        }

        var acc = 0;
        for (var i = start; i < len; i++)
        {
            var d = (uint)(raw[i] - '0');
            if (d > 9u)
            {
                return false;
            }
            acc = (acc * 10) + (int)d;
        }

        value = isNegative ? -acc : acc;
        return true;
    }

    private static bool TryParseFastDecimalInt64(string raw, out long value)
    {
        value = 0;
        var len = raw.Length;
        if (len == 0 || len > 19)
        {
            return false;
        }

        var isNegative = raw[0] == '-';
        var start = isNegative ? 1 : 0;
        var digitCount = len - start;
        if (digitCount == 0 || digitCount > 18)
        {
            return false;
        }

        long acc = 0;
        for (var i = start; i < len; i++)
        {
            var d = (uint)(raw[i] - '0');
            if (d > 9u)
            {
                return false;
            }
            acc = (acc * 10) + d;
        }

        value = isNegative ? -acc : acc;
        return true;
    }

    private static void ValidateNotDoubleSigned(string raw)
    {
        if (raw.Length >= 2 && (raw[0] == '+' || raw[0] == '-') && (raw[1] == '+' || raw[1] == '-'))
        {
            throw new FormatException($"Invalid numeric literal '{raw}'.");
        }
    }

    private static bool TryExtractHex(string raw, out bool isNegative, out int hexStart)
    {
        isNegative = raw.Length > 0 && raw[0] == '-';
        var offset = raw.Length > 0 && (raw[0] == '-' || raw[0] == '+') ? 1 : 0;
        if (raw.Length - offset > 2 && raw[offset] == '0' && (raw[offset + 1] == 'x' || raw[offset + 1] == 'X'))
        {
            hexStart = offset + 2;
            return true;
        }

        hexStart = 0;
        return false;
    }

    private static ulong ParseHexUInt64(string raw, int hexStart)
    {
        if (TryParseHexUInt64(raw, hexStart, out var value))
        {
            return value;
        }

        // validate syntax before reporting overflow so invalid digits throw FormatException
        ValidateHexDigits(raw, hexStart);
        throw new OverflowException($"Value '{raw}' is outside the range of a 64-bit integer.");
    }

    private static bool TryParseHexUInt64(string raw, int hexStart, out ulong value)
    {
        value = 0;
        if (hexStart >= raw.Length)
        {
            return false;
        }

        for (var i = hexStart; i < raw.Length; i++)
        {
            if (!TryHexDigit(raw[i], out var digit))
            {
                return false;
            }

            if (value > (ulong.MaxValue >> 4))
            {
                return false;
            }

            value = (value << 4) | (uint)digit;
        }

        return true;
    }

    private static BigInteger ParseHexBigInteger(string raw, int hexStart)
    {
        ValidateHexDigits(raw, hexStart);
        // prepend a zero nibble so BigInteger treats the hex literal as unsigned
        return BigInteger.Parse(
            "0" + raw.Substring(hexStart),
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture);
    }

    private static void ValidateHexDigits(string raw, int hexStart)
    {
        if (hexStart >= raw.Length)
        {
            throw new FormatException($"Invalid hexadecimal literal '{raw}'.");
        }

        for (var i = hexStart; i < raw.Length; i++)
        {
            if (!TryHexDigit(raw[i], out _))
            {
                throw new FormatException($"Invalid hexadecimal literal '{raw}'.");
            }
        }
    }

    private static bool TryHexDigit(char c, out int value)
    {
        switch (c)
        {
            case >= '0' and <= '9':
                value = c - '0';
                return true;
            case >= 'a' and <= 'f':
                value = c - 'a' + 10;
                return true;
            case >= 'A' and <= 'F':
                value = c - 'A' + 10;
                return true;
            default:
                value = 0;
                return false;
        }
    }

    private static string NormalizeDecimal(string raw)
    {
        var text = raw.Length > 0 && raw[0] == '+' ? raw.Substring(1) : raw;
        var dot = text.IndexOf('.');
        if (dot < 0)
        {
            return text;
        }

        var hasDigitBefore = dot > 0 && text[dot - 1] is >= '0' and <= '9';
        var hasDigitAfter = dot + 1 < text.Length && text[dot + 1] is >= '0' and <= '9';
        if (hasDigitBefore && hasDigitAfter)
        {
            return text;
        }

        var prefix = text.Substring(0, dot);
        var suffix = text.Substring(dot + 1);
        return hasDigitBefore
            ? prefix + ".0" + suffix
            : prefix + "0." + suffix;
    }
}
