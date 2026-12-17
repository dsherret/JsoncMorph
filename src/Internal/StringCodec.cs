using System.Text;

namespace JsoncMorph.Internal;

internal static class StringCodec
{
    public static string DecodeString(
        string text,
        int startIndex,
        bool allowExtendedEscapes,
        out int endIndex)
    {
        var quote = text[startIndex];
        var isDoubleQuote = quote == '"';
        var contentStart = startIndex + 1;

        // fast path for strings with no escape sequences
        for (var i = contentStart; i < text.Length; i++)
        {
            var c = text[i];
            if (c == quote)
            {
                endIndex = i + 1;
                return text.Substring(contentStart, i - contentStart);
            }

            if (c == '\\')
            {
                return DecodeEscapedString(text, startIndex, i, quote, isDoubleQuote, allowExtendedEscapes, out endIndex);
            }
        }

        throw JsoncParseException.Create(
            text,
            new TextSpan(startIndex, text.Length),
            JsoncParseErrorKind.UnterminatedStringLiteral);
    }

    public static string DecodeRawString(string rawValue)
    {
        if (rawValue.Length < 2 || (rawValue[0] != '"' && rawValue[0] != '\''))
        {
            throw JsoncParseException.Create(
                rawValue,
                new TextSpan(0, rawValue.Length),
                JsoncParseErrorKind.UnterminatedStringLiteral);
        }

        // the scanner already validated this text, or the caller set it raw, so decode leniently
        return DecodeString(rawValue, 0, allowExtendedEscapes: true, out _);
    }

    public static bool TryDecodeRawString(string rawValue, out string? decoded)
    {
        try
        {
            decoded = DecodeRawString(rawValue);
            return true;
        }
        catch (JsoncParseException)
        {
            decoded = null;
            return false;
        }
    }

    public static string EncodeString(string value, char quoteChar = '"')
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append(quoteChar);
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (ch == quoteChar)
            {
                sb.Append('\\');
                sb.Append(quoteChar);
            }
            else
            {
                switch (ch)
                {
                    case '\\':
                        sb.Append(@"\\");
                        break;
                    case '\b':
                        sb.Append(@"\b");
                        break;
                    case '\f':
                        sb.Append(@"\f");
                        break;
                    case '\n':
                        sb.Append(@"\n");
                        break;
                    case '\r':
                        sb.Append(@"\r");
                        break;
                    case '\t':
                        sb.Append(@"\t");
                        break;
                    default:
                        if (char.IsControl(ch))
                        {
                            sb.Append("\\u");
                            sb.Append(((int)ch).ToString("x4"));
                        }
                        else
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }
        }

        sb.Append(quoteChar);
        return sb.ToString();
    }

    private static string DecodeEscapedString(
        string text,
        int tokenStart,
        int firstBackslash,
        char quote,
        bool isDoubleQuote,
        bool allowExtendedEscapes,
        out int endIndex)
    {
        var sb = new StringBuilder(Math.Max(16, firstBackslash - tokenStart));
        var segmentStart = tokenStart + 1;
        var i = firstBackslash;

        while (i < text.Length)
        {
            var c = text[i];
            if (c == quote)
            {
                if (i > segmentStart)
                {
                    sb.Append(text, segmentStart, i - segmentStart);
                }

                endIndex = i + 1;
                return sb.ToString();
            }

            if (c == '\\')
            {
                var escapeStart = i;
                if (escapeStart > segmentStart)
                {
                    sb.Append(text, segmentStart, escapeStart - segmentStart);
                }

                i++;
                if (i >= text.Length)
                {
                    break;
                }

                var escaped = text[i];
                if (allowExtendedEscapes && TryDecodeExtendedEscape(text, ref i, escaped, escapeStart, sb))
                {
                    i++;
                    segmentStart = i;
                    continue;
                }

                switch (escaped)
                {
                    case '"':
                        if (!isDoubleQuote)
                        {
                            throw CreateEscapeError(text, escapeStart, i, JsoncParseErrorKind.InvalidEscapeInSingleQuoteString);
                        }
                        sb.Append('"');
                        i++;
                        break;
                    case '\'':
                        if (isDoubleQuote)
                        {
                            throw CreateEscapeError(text, escapeStart, i, JsoncParseErrorKind.InvalidEscapeInDoubleQuoteString);
                        }
                        sb.Append('\'');
                        i++;
                        break;
                    case '\\':
                    case '/':
                        sb.Append(escaped);
                        i++;
                        break;
                    case 'b':
                        sb.Append('\b');
                        i++;
                        break;
                    case 'f':
                        sb.Append('\f');
                        i++;
                        break;
                    case 'n':
                        sb.Append('\n');
                        i++;
                        break;
                    case 'r':
                        sb.Append('\r');
                        i++;
                        break;
                    case 't':
                        sb.Append('\t');
                        i++;
                        break;
                    case 'u':
                        DecodeUnicodeEscape(text, ref i, escapeStart, sb);
                        i++;
                        break;
                    default:
                        throw CreateEscapeError(text, escapeStart, i, JsoncParseErrorKind.InvalidEscape);
                }

                segmentStart = i;
            }
            else
            {
                i++;
            }
        }

        throw JsoncParseException.Create(
            text,
            new TextSpan(tokenStart, text.Length),
            JsoncParseErrorKind.UnterminatedStringLiteral);
    }

    private static bool TryDecodeExtendedEscape(
        string text,
        ref int index,
        char escaped,
        int escapeStart,
        StringBuilder sb)
    {
        switch (escaped)
        {
            case 'v':
                sb.Append('\v');
                return true;
            case '0':
                // \0 must not be followed by an ASCII digit, which would make it an octal escape
                if (index + 1 < text.Length && IsAsciiDigit(text[index + 1]))
                {
                    throw CreateEscapeError(text, escapeStart, index, JsoncParseErrorKind.InvalidEscape);
                }
                sb.Append('\0');
                return true;
            case 'x':
            {
                var value = 0;
                for (var d = 0; d < 2; d++)
                {
                    index++;
                    if (index >= text.Length || !TryHexDigit(text[index], out var digit))
                    {
                        throw CreateEscapeError(text, escapeStart, index, JsoncParseErrorKind.ExpectedTwoHexDigits);
                    }
                    value = (value * 16) + digit;
                }
                sb.Append((char)value);
                return true;
            }
            case '\n':
            case '\u2028':
            case '\u2029':
                // line continuation emits nothing
                return true;
            case '\r':
                if (index + 1 < text.Length && text[index + 1] == '\n')
                {
                    index++;
                }
                return true;
            case >= '1' and <= '9':
                throw CreateEscapeError(text, escapeStart, index, JsoncParseErrorKind.InvalidEscape);
            case '\\':
            case '/':
            case 'b':
            case 'f':
            case 'u':
            case 'r':
            case 'n':
            case 't':
                return false;
            default:
                sb.Append(escaped);
                return true;
        }
    }

    private static void DecodeUnicodeEscape(string text, ref int index, int escapeStart, StringBuilder sb)
    {
        var hexValue = ReadFourHexDigits(text, ref index, escapeStart, out var hexStr);

        if (hexValue is >= 0xD800 and <= 0xDBFF)
        {
            // high surrogate must be followed by low surrogate (\uXXXX)
            index++;
            if (index >= text.Length || text[index] != '\\')
            {
                throw CreateEscapeError(
                    text,
                    escapeStart,
                    index,
                    JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
                    $"{hexStr} (unpaired high surrogate)");
            }

            index++;
            if (index >= text.Length || text[index] != 'u')
            {
                throw CreateEscapeError(
                    text,
                    escapeStart,
                    index,
                    JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
                    $"{hexStr} (unpaired high surrogate)");
            }

            var hexValue2 = ReadFourHexDigits(text, ref index, escapeStart, out _);
            if (hexValue2 is < 0xDC00 or > 0xDFFF)
            {
                throw CreateEscapeError(
                    text,
                    escapeStart,
                    index,
                    JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
                    $"{hexStr} (high surrogate not followed by low surrogate)");
            }

            sb.Append((char)hexValue);
            sb.Append((char)hexValue2);
        }
        else if (hexValue is >= 0xDC00 and <= 0xDFFF)
        {
            throw CreateEscapeError(
                text,
                escapeStart,
                index,
                JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
                $"{hexStr} (unpaired low surrogate)");
        }
        else
        {
            sb.Append((char)hexValue);
        }
    }

    private static int ReadFourHexDigits(string text, ref int index, int escapeStart, out string hexStr)
    {
        var start = index + 1;
        var value = 0;
        for (var d = 0; d < 4; d++)
        {
            index++;
            if (index >= text.Length || !TryHexDigit(text[index], out var digit))
            {
                throw CreateEscapeError(text, escapeStart, index, JsoncParseErrorKind.ExpectedFourHexDigits);
            }
            value = (value * 16) + digit;
        }

        hexStr = text.Substring(start, 4);
        return value;
    }

    private static JsoncParseException CreateEscapeError(
        string text,
        int escapeStart,
        int currentIndex,
        JsoncParseErrorKind kind,
        string? detail = null)
    {
        var end = currentIndex < text.Length
            ? currentIndex + (char.IsHighSurrogate(text[currentIndex]) && currentIndex + 1 < text.Length && char.IsLowSurrogate(text[currentIndex + 1]) ? 2 : 1)
            : text.Length;
        return JsoncParseException.Create(text, new TextSpan(escapeStart, end), kind, detail);
    }

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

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
}
