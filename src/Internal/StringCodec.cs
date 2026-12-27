using System.Runtime.CompilerServices;
using System.Text;

namespace JsoncMorph.Internal;

internal static class StringCodec
{
    private const string HexChars = "0123456789abcdef";

    // 1 = stop char during raw string scan (0x00..0x1F, quote, or backslash)
    private static readonly byte[] DoubleQuoteStopTable = CreateStopTable('"');
    private static readonly byte[] SingleQuoteStopTable = CreateStopTable('\'');

    // 1 = char requiring JSON escaping when encoding (0x00..0x1F, quote, backslash, DEL 0x7F)
    private static readonly byte[] DoubleQuoteEscapeTable = CreateEscapeTable('"');
    private static readonly byte[] SingleQuoteEscapeTable = CreateEscapeTable('\'');

    // 0..15 for ASCII hex digits, 0xFF otherwise
    private static readonly byte[] HexValueTable = CreateHexValueTable();

    public static string DecodeString(
        string text,
        int startIndex,
        bool allowExtendedEscapes,
        out int endIndex) =>
        DecodeString(text, startIndex, text.Length, allowExtendedEscapes, out endIndex);

    public static string DecodeString(
        string text,
        int startIndex,
        int endLimit,
        bool allowExtendedEscapes,
        out int endIndex)
    {
        var quote = text[startIndex];
        var isDoubleQuote = quote == '"';
        var stopTable = isDoubleQuote ? DoubleQuoteStopTable : SingleQuoteStopTable;
        var contentStart = startIndex + 1;

        for (var i = contentStart; i < endLimit; i++)
        {
            var c = text[i];
            if (c < 128 && stopTable[c] != 0)
            {
                if (c == quote)
                {
                    endIndex = i + 1;
                    return text.Substring(contentStart, i - contentStart);
                }

                if (c == '\\')
                {
                    return DecodeEscapedString(text, startIndex, i, endLimit, quote, isDoubleQuote, allowExtendedEscapes, out endIndex);
                }

                ThrowUnescapedControlChar(text, i);
            }
        }

        ThrowUnterminatedString(text, startIndex, endLimit);
        endIndex = endLimit;
        return string.Empty;
    }

    public static int ScanStringEnd(
        string text,
        int startIndex,
        bool allowExtendedEscapes,
        out bool needsReencode)
    {
        var quote = text[startIndex];
        var isDoubleQuote = quote == '"';
        needsReencode = !isDoubleQuote;
        var stopTable = isDoubleQuote ? DoubleQuoteStopTable : SingleQuoteStopTable;
        var len = text.Length;

        for (var i = startIndex + 1; i < len; i++)
        {
            var c = text[i];
            if (c < 128 && stopTable[c] != 0)
            {
                if (c == quote)
                {
                    return i + 1;
                }

                if (c == '\\')
                {
                    return ScanEscapedStringEnd(text, startIndex, i, quote, isDoubleQuote, allowExtendedEscapes, ref needsReencode);
                }

                ThrowUnescapedControlChar(text, i);
            }
        }

        ThrowUnterminatedString(text, startIndex);
        return len;
    }

    public static string DecodeRawString(string rawValue) =>
        DecodeRawSlice(rawValue, 0, rawValue.Length);

    public static string DecodeRawSlice(string source, int start, int length)
    {
        var endLimit = start + length;
        if (length < 2 || (source[start] != '"' && source[start] != '\''))
        {
            ThrowUnterminatedString(source, start, endLimit);
        }

        // the scanner already validated this text, or the caller set it raw, so decode leniently
        var decoded = DecodeString(source, start, endLimit, allowExtendedEscapes: true, out var endIndex);
        if (endIndex != endLimit)
        {
            ThrowTrailingTextInRawString(source, endIndex, endLimit);
        }

        return decoded;
    }

    public static bool TryDecodeRawString(string rawValue, out string? decoded) =>
        TryDecodeRawSlice(rawValue, 0, rawValue.Length, out decoded);

    public static bool TryDecodeRawSlice(string source, int start, int length, out string? decoded)
    {
        try
        {
            decoded = DecodeRawSlice(source, start, length);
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
        var firstEscape = FindFirstCharNeedingEscape(value, quoteChar);
        if (firstEscape < 0)
        {
#if NET8_0_OR_GREATER
            return string.Create(value.Length + 2, (value, quoteChar), static (span, state) =>
            {
                span[0] = state.quoteChar;
                state.value.AsSpan().CopyTo(span.Slice(1));
                span[span.Length - 1] = state.quoteChar;
            });
#else
            var q = quoteChar == '"' ? "\"" : quoteChar == '\'' ? "'" : quoteChar.ToString();
            return string.Concat(q, value, q);
#endif
        }

        var sb = new StringBuilder(value.Length + 8);
        sb.Append(quoteChar);
        AppendEscapedBody(sb, value, firstEscape, quoteChar);
        sb.Append(quoteChar);
        return sb.ToString();
    }

    public static void WriteEncodedString(StringBuilder sb, string value, char quoteChar = '"')
    {
        var firstEscape = FindFirstCharNeedingEscape(value, quoteChar);
        sb.Append(quoteChar);
        if (firstEscape < 0)
        {
            sb.Append(value);
        }
        else
        {
            AppendEscapedBody(sb, value, firstEscape, quoteChar);
        }
        sb.Append(quoteChar);
    }

    public static bool IsAlreadyEncodedDoubleQuotedString(string source, int start, int length)
    {
        if (length < 2 || source[start] != '"' || source[start + length - 1] != '"')
        {
            return false;
        }

        var table = DoubleQuoteEscapeTable;
        var end = start + length - 1;
        for (var i = start + 1; i < end; i++)
        {
            var ch = source[i];
            if (ch < 128)
            {
                if (table[ch] != 0)
                {
                    return false;
                }
            }
            else if (ch <= 0x9F)
            {
                return false;
            }
        }

        return true;
    }

    private static int FindFirstCharNeedingEscape(string value, char quoteChar)
    {
        var table = quoteChar == '"' ? DoubleQuoteEscapeTable : SingleQuoteEscapeTable;
        var len = value.Length;
        for (var i = 0; i < len; i++)
        {
            var ch = value[i];
            if (ch < 128)
            {
                if (table[ch] != 0)
                {
                    return i;
                }
            }
            else if (ch <= 0x9F)
            {
                // C1 control characters (U+0080..U+009F)
                return i;
            }
        }

        return -1;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AppendEscapedBody(StringBuilder sb, string value, int firstEscape, char quoteChar)
    {
        var table = quoteChar == '"' ? DoubleQuoteEscapeTable : SingleQuoteEscapeTable;
        var runStart = 0;
        var len = value.Length;

        for (var i = firstEscape; i < len; i++)
        {
            var ch = value[i];
            if (ch < 128)
            {
                if (table[ch] == 0)
                {
                    continue;
                }
            }
            else if (ch > 0x9F)
            {
                continue;
            }

            if (i > runStart)
            {
                sb.Append(value, runStart, i - runStart);
            }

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
                        sb.Append("\\u00");
                        sb.Append(HexChars[(ch >> 4) & 0xF]);
                        sb.Append(HexChars[ch & 0xF]);
                        break;
                }
            }

            runStart = i + 1;
        }

        if (runStart < len)
        {
            sb.Append(value, runStart, len - runStart);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string DecodeEscapedString(
        string text,
        int tokenStart,
        int firstBackslash,
        int endLimit,
        char quote,
        bool isDoubleQuote,
        bool allowExtendedEscapes,
        out int endIndex)
    {
        var stopTable = isDoubleQuote ? DoubleQuoteStopTable : SingleQuoteStopTable;
        var sb = new StringBuilder(Math.Max(16, firstBackslash - tokenStart));
        var segmentStart = tokenStart + 1;
        var i = firstBackslash;

        while (i < endLimit)
        {
            var c = text[i];
            if (c >= 128 || stopTable[c] == 0)
            {
                i++;
                continue;
            }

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
                if (i >= endLimit)
                {
                    break;
                }

                var escaped = text[i];
                if (allowExtendedEscapes && TryDecodeExtendedEscape(text, ref i, endLimit, escaped, escapeStart, quote, sb))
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
                            ThrowEscapeError(text, escapeStart, i, endLimit, JsoncParseErrorKind.InvalidEscapeInSingleQuoteString);
                        }
                        sb.Append('"');
                        i++;
                        break;
                    case '\'':
                        if (isDoubleQuote)
                        {
                            ThrowEscapeError(text, escapeStart, i, endLimit, JsoncParseErrorKind.InvalidEscapeInDoubleQuoteString);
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
                        DecodeUnicodeEscape(text, ref i, endLimit, escapeStart, quote, sb);
                        i++;
                        break;
                    default:
                        ThrowEscapeError(text, escapeStart, i, endLimit, JsoncParseErrorKind.InvalidEscape);
                        break;
                }

                segmentStart = i;
                continue;
            }

            ThrowUnescapedControlChar(text, i);
        }

        ThrowUnterminatedString(text, tokenStart, endLimit);
        endIndex = endLimit;
        return string.Empty;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ScanEscapedStringEnd(
        string text,
        int tokenStart,
        int firstBackslash,
        char quote,
        bool isDoubleQuote,
        bool allowExtendedEscapes,
        ref bool needsReencode)
    {
        var stopTable = isDoubleQuote ? DoubleQuoteStopTable : SingleQuoteStopTable;
        var len = text.Length;
        var i = firstBackslash;

        while (i < len)
        {
            var c = text[i];
            if (c >= 128 || stopTable[c] == 0)
            {
                i++;
                continue;
            }

            if (c == quote)
            {
                return i + 1;
            }

            if (c == '\\')
            {
                var escapeStart = i;
                i++;
                if (i >= len)
                {
                    break;
                }

                var escaped = text[i];
                if (allowExtendedEscapes && TrySkipExtendedEscape(text, ref i, escaped, escapeStart, quote))
                {
                    needsReencode = true;
                    i++;
                    continue;
                }

                switch (escaped)
                {
                    case '"':
                        if (!isDoubleQuote)
                        {
                            ThrowEscapeError(text, escapeStart, i, JsoncParseErrorKind.InvalidEscapeInSingleQuoteString);
                        }
                        i++;
                        break;
                    case '\'':
                        if (isDoubleQuote)
                        {
                            ThrowEscapeError(text, escapeStart, i, JsoncParseErrorKind.InvalidEscapeInDoubleQuoteString);
                        }
                        i++;
                        break;
                    case '\\':
                    case '/':
                    case 'b':
                    case 'f':
                    case 'n':
                    case 'r':
                    case 't':
                        i++;
                        break;
                    case 'u':
                        ValidateUnicodeEscape(text, ref i, escapeStart, quote);
                        i++;
                        break;
                    default:
                        ThrowEscapeError(text, escapeStart, i, JsoncParseErrorKind.InvalidEscape);
                        break;
                }
                continue;
            }

            ThrowUnescapedControlChar(text, i);
        }

        ThrowUnterminatedString(text, tokenStart);
        return len;
    }

    private static bool TryDecodeExtendedEscape(
        string text,
        ref int index,
        int endLimit,
        char escaped,
        int escapeStart,
        char quote,
        StringBuilder sb)
    {
        switch (escaped)
        {
            case 'v':
                sb.Append('\v');
                return true;
            case '0':
                // \0 must not be followed by an ASCII digit, which would make it an octal escape
                if (index + 1 < endLimit && IsAsciiDigit(text[index + 1]))
                {
                    ThrowEscapeError(text, escapeStart, index + 1, endLimit, JsoncParseErrorKind.InvalidEscape);
                }
                sb.Append('\0');
                return true;
            case 'x':
            {
                var value = ReadTwoHexDigits(text, ref index, endLimit, escapeStart, quote);
                sb.Append((char)value);
                return true;
            }
            case '\n':
            case '\u2028':
            case '\u2029':
                // line continuation emits nothing
                return true;
            case '\r':
                if (index + 1 < endLimit && text[index + 1] == '\n')
                {
                    index++;
                }
                return true;
            case >= '1' and <= '9':
                ThrowEscapeError(text, escapeStart, index, endLimit, JsoncParseErrorKind.InvalidEscape);
                return true;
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
                if (escaped < 0x20)
                {
                    ThrowEscapeError(text, escapeStart, index, endLimit, JsoncParseErrorKind.InvalidEscape);
                }
                sb.Append(escaped);
                return true;
        }
    }

    private static bool TrySkipExtendedEscape(
        string text,
        ref int index,
        char escaped,
        int escapeStart,
        char quote)
    {
        switch (escaped)
        {
            case 'v':
                return true;
            case '0':
                if (index + 1 < text.Length && IsAsciiDigit(text[index + 1]))
                {
                    ThrowEscapeError(text, escapeStart, index + 1, JsoncParseErrorKind.InvalidEscape);
                }
                return true;
            case 'x':
                ReadTwoHexDigits(text, ref index, text.Length, escapeStart, quote);
                return true;
            case '\n':
            case '\u2028':
            case '\u2029':
                return true;
            case '\r':
                if (index + 1 < text.Length && text[index + 1] == '\n')
                {
                    index++;
                }
                return true;
            case >= '1' and <= '9':
                ThrowEscapeError(text, escapeStart, index, JsoncParseErrorKind.InvalidEscape);
                return true;
            case '"':
                return quote != '"';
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
                if (escaped < 0x20)
                {
                    ThrowEscapeError(text, escapeStart, index, JsoncParseErrorKind.InvalidEscape);
                }
                return true;
        }
    }

    private static void DecodeUnicodeEscape(string text, ref int index, int endLimit, int escapeStart, char quote, StringBuilder sb)
    {
        var hexStart = index + 1;
        var hexValue = ReadFourHexDigits(text, ref index, endLimit, escapeStart, quote);
        var firstEscapeEnd = index + 1;

        if (hexValue is >= 0xD800 and <= 0xDBFF)
        {
            if (index + 2 >= endLimit || text[index + 1] != '\\' || text[index + 2] != 'u')
            {
                ThrowUnicodeSurrogateError(text, escapeStart, firstEscapeEnd, hexStart, "unpaired high surrogate");
            }

            var secondEscapeStart = index + 1;
            index += 2;
            var hexValue2 = ReadFourHexDigits(text, ref index, endLimit, secondEscapeStart, quote);
            if (hexValue2 is < 0xDC00 or > 0xDFFF)
            {
                ThrowUnicodeSurrogateError(text, escapeStart, index + 1, hexStart, "high surrogate not followed by low surrogate");
            }

            sb.Append((char)hexValue);
            sb.Append((char)hexValue2);
        }
        else if (hexValue is >= 0xDC00 and <= 0xDFFF)
        {
            ThrowUnicodeSurrogateError(text, escapeStart, firstEscapeEnd, hexStart, "unpaired low surrogate");
        }
        else
        {
            sb.Append((char)hexValue);
        }
    }

    private static void ValidateUnicodeEscape(string text, ref int index, int escapeStart, char quote)
    {
        var endLimit = text.Length;
        var hexStart = index + 1;
        var hexValue = ReadFourHexDigits(text, ref index, endLimit, escapeStart, quote);
        var firstEscapeEnd = index + 1;

        if (hexValue is >= 0xD800 and <= 0xDBFF)
        {
            if (index + 2 >= endLimit || text[index + 1] != '\\' || text[index + 2] != 'u')
            {
                ThrowUnicodeSurrogateError(text, escapeStart, firstEscapeEnd, hexStart, "unpaired high surrogate");
            }

            var secondEscapeStart = index + 1;
            index += 2;
            var hexValue2 = ReadFourHexDigits(text, ref index, endLimit, secondEscapeStart, quote);
            if (hexValue2 is < 0xDC00 or > 0xDFFF)
            {
                ThrowUnicodeSurrogateError(text, escapeStart, index + 1, hexStart, "high surrogate not followed by low surrogate");
            }
        }
        else if (hexValue is >= 0xDC00 and <= 0xDFFF)
        {
            ThrowUnicodeSurrogateError(text, escapeStart, firstEscapeEnd, hexStart, "unpaired low surrogate");
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadTwoHexDigits(string text, ref int index, int endLimit, int escapeStart, char quote)
    {
        var table = HexValueTable;
        var idx = index + 1;
        if (idx >= endLimit)
        {
            ThrowHexEscapeError(text, escapeStart, idx, endLimit, quote, JsoncParseErrorKind.ExpectedTwoHexDigits);
        }
        var c0 = text[idx];
        var d0 = c0 < 128 ? table[c0] : (byte)0xFF;
        if (d0 == 0xFF)
        {
            ThrowHexEscapeError(text, escapeStart, idx, endLimit, quote, JsoncParseErrorKind.ExpectedTwoHexDigits);
        }

        idx++;
        if (idx >= endLimit)
        {
            ThrowHexEscapeError(text, escapeStart, idx, endLimit, quote, JsoncParseErrorKind.ExpectedTwoHexDigits);
        }
        var c1 = text[idx];
        var d1 = c1 < 128 ? table[c1] : (byte)0xFF;
        if (d1 == 0xFF)
        {
            ThrowHexEscapeError(text, escapeStart, idx, endLimit, quote, JsoncParseErrorKind.ExpectedTwoHexDigits);
        }

        index = idx;
        return (d0 << 4) | d1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadFourHexDigits(string text, ref int index, int endLimit, int escapeStart, char quote)
    {
        var table = HexValueTable;
        if (index + 4 < endLimit)
        {
            var c0 = text[index + 1];
            var c1 = text[index + 2];
            var c2 = text[index + 3];
            var c3 = text[index + 4];
            if ((c0 | c1 | c2 | c3) < 128)
            {
                var d0 = table[c0];
                var d1 = table[c1];
                var d2 = table[c2];
                var d3 = table[c3];
                if (((d0 | d1 | d2 | d3) & 0xF0) == 0)
                {
                    index += 4;
                    return (d0 << 12) | (d1 << 8) | (d2 << 4) | d3;
                }
            }
        }

        return ReadFourHexDigitsSlow(text, ref index, endLimit, escapeStart, quote);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ReadFourHexDigitsSlow(string text, ref int index, int endLimit, int escapeStart, char quote)
    {
        var table = HexValueTable;
        var value = 0;
        for (var d = 0; d < 4; d++)
        {
            index++;
            if (index >= endLimit)
            {
                ThrowHexEscapeError(text, escapeStart, index, endLimit, quote, JsoncParseErrorKind.ExpectedFourHexDigits);
            }
            var c = text[index];
            var digit = c < 128 ? table[c] : (byte)0xFF;
            if (digit == 0xFF)
            {
                ThrowHexEscapeError(text, escapeStart, index, endLimit, quote, JsoncParseErrorKind.ExpectedFourHexDigits);
            }
            value = (value << 4) | digit;
        }
        return value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowUnescapedControlChar(string text, int index) =>
        throw JsoncParseException.Create(
            text,
            new TextSpan(index, index + 1),
            JsoncParseErrorKind.UnescapedControlCharacterInString);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowUnterminatedString(string text, int startIndex) =>
        ThrowUnterminatedString(text, startIndex, text.Length);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowUnterminatedString(string text, int startIndex, int endLimit) =>
        throw JsoncParseException.Create(
            text,
            new TextSpan(startIndex, endLimit),
            JsoncParseErrorKind.UnterminatedStringLiteral);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowTrailingTextInRawString(string rawValue, int endIndex, int endLimit) =>
        throw JsoncParseException.Create(
            rawValue,
            new TextSpan(endIndex, endLimit),
            JsoncParseErrorKind.UnexpectedToken);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowUnicodeSurrogateError(string text, int escapeStart, int end, int hexStart, string reason)
    {
        var hexStr = text.Substring(hexStart, 4);
        throw JsoncParseException.Create(
            text,
            new TextSpan(escapeStart, end),
            JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
            $"{hexStr} ({reason})");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowHexEscapeError(
        string text,
        int escapeStart,
        int currentIndex,
        int endLimit,
        char quote,
        JsoncParseErrorKind kind)
    {
        if (currentIndex >= endLimit || text[currentIndex] == quote || text[currentIndex] < 0x20)
        {
            throw JsoncParseException.Create(text, new TextSpan(escapeStart, currentIndex), kind);
        }

        ThrowEscapeError(text, escapeStart, currentIndex, endLimit, kind);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowEscapeError(
        string text,
        int escapeStart,
        int currentIndex,
        JsoncParseErrorKind kind) =>
        ThrowEscapeError(text, escapeStart, currentIndex, text.Length, kind);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowEscapeError(
        string text,
        int escapeStart,
        int currentIndex,
        int endLimit,
        JsoncParseErrorKind kind)
    {
        var end = currentIndex < endLimit
            ? currentIndex + (char.IsHighSurrogate(text[currentIndex]) && currentIndex + 1 < endLimit && char.IsLowSurrogate(text[currentIndex + 1]) ? 2 : 1)
            : endLimit;
        throw JsoncParseException.Create(text, new TextSpan(escapeStart, end), kind);
    }

    private static bool IsAsciiDigit(char c) => (uint)(c - '0') <= 9u;

    private static byte[] CreateStopTable(char quote)
    {
        var table = new byte[128];
        for (var i = 0; i < 0x20; i++)
        {
            table[i] = 1;
        }
        table[quote] = 1;
        table['\\'] = 1;
        return table;
    }

    private static byte[] CreateEscapeTable(char quote)
    {
        var table = CreateStopTable(quote);
        table[0x7F] = 1;
        return table;
    }

    private static byte[] CreateHexValueTable()
    {
        var table = new byte[128];
        for (var i = 0; i < table.Length; i++)
        {
            table[i] = 0xFF;
        }
        for (var i = '0'; i <= '9'; i++)
        {
            table[i] = (byte)(i - '0');
        }
        for (var i = 'a'; i <= 'f'; i++)
        {
            table[i] = (byte)(i - 'a' + 10);
        }
        for (var i = 'A'; i <= 'F'; i++)
        {
            table[i] = (byte)(i - 'A' + 10);
        }
        return table;
    }
}
