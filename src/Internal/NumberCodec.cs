using System.Globalization;

namespace JsoncMorph.Internal;

internal static class NumberCodec
{
    public static int ParseInt32(string raw)
    {
        if (TryParseHexInt64(raw, out var hexVal))
        {
            return checked((int)hexVal);
        }

        var normalized = NormalizeDecimal(raw);
        return int.Parse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }

    public static long ParseInt64(string raw)
    {
        if (TryParseHexInt64(raw, out var hexVal))
        {
            return hexVal;
        }

        var normalized = NormalizeDecimal(raw);
        return long.Parse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture);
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

        if (TryParseHexInt64(raw, out var hexVal))
        {
            return hexVal;
        }

        var normalized = NormalizeDecimal(raw);
        return double.Parse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    public static decimal ParseDecimal(string raw)
    {
        if (TryParseHexInt64(raw, out var hexVal))
        {
            return hexVal;
        }

        var normalized = NormalizeDecimal(raw);
        return decimal.Parse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture);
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

        if (TryParseHexNumberString(raw, out var hexDecimal))
        {
            return hexDecimal;
        }

        return NormalizeDecimal(raw);
    }

    private static bool TryParseHexInt64(string raw, out long value)
    {
        var isNegative = raw.Length > 0 && raw[0] == '-';
        var offset = raw.Length > 0 && (raw[0] == '-' || raw[0] == '+') ? 1 : 0;
        if (raw.Length - offset > 2 && raw[offset] == '0' && (raw[offset + 1] == 'x' || raw[offset + 1] == 'X'))
        {
            var hexPart = raw.Substring(offset + 2);
            var parsed = long.Parse(hexPart, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            value = isNegative ? checked(-parsed) : parsed;
            return true;
        }

        value = 0;
        return false;
    }

    private static bool TryParseHexNumberString(string raw, out string decimalText)
    {
        var isNegative = raw.Length > 0 && raw[0] == '-';
        var offset = raw.Length > 0 && (raw[0] == '-' || raw[0] == '+') ? 1 : 0;
        if (raw.Length - offset > 2 && raw[offset] == '0' && (raw[offset + 1] == 'x' || raw[offset + 1] == 'X'))
        {
            var hexPart = raw.Substring(offset + 2);
            if (!isNegative && ulong.TryParse(hexPart, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var unsignedVal))
            {
                decimalText = unsignedVal.ToString(CultureInfo.InvariantCulture);
                return true;
            }

            if (long.TryParse(hexPart, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var signedVal))
            {
                decimalText = (-signedVal).ToString(CultureInfo.InvariantCulture);
                return true;
            }
        }

        decimalText = string.Empty;
        return false;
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
