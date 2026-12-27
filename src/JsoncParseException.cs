using System.Globalization;

namespace JsoncMorph;

/// <summary>
/// Categorizes syntax and lexical errors encountered while parsing JSONC text.
/// </summary>
public enum JsoncParseErrorKind
{
    /// <summary>Leading or trailing decimal point on a number when disallowed.</summary>
    BareDecimalPointNumbersNotAllowed,
    /// <summary>Comment encountered when comments are disallowed.</summary>
    CommentsNotAllowed,
    /// <summary>Missing colon after an object property name.</summary>
    ExpectedColonAfterObjectKey,
    /// <summary>Missing value after the colon of an object property.</summary>
    ExpectedObjectValue,
    /// <summary>Expected an ASCII digit or hex digit.</summary>
    ExpectedDigit,
    /// <summary>Expected a digit following a negative sign.</summary>
    ExpectedDigitFollowingNegativeSign,
    /// <summary>Expected a plus sign, minus sign, or digit in a number exponent.</summary>
    ExpectedPlusMinusOrDigitInNumberLiteral,
    /// <summary>Expected a quoted string for an object property name.</summary>
    ExpectedStringObjectProperty,
    /// <summary>Hexadecimal number encountered when disallowed.</summary>
    HexadecimalNumbersNotAllowed,
    /// <summary>Missing comma between object properties or array elements.</summary>
    ExpectedComma,
    /// <summary>Input contained more than one root JSON value.</summary>
    MultipleRootJsonValues,
    /// <summary>Infinity or NaN encountered when disallowed.</summary>
    NonFiniteNumbersNotAllowed,
    /// <summary>Single-quoted string encountered when disallowed.</summary>
    SingleQuotedStringsNotAllowed,
    /// <summary>Escaped double quote inside a single-quoted string.</summary>
    InvalidEscapeInSingleQuoteString,
    /// <summary>Escaped single quote inside a double-quoted string.</summary>
    InvalidEscapeInDoubleQuoteString,
    /// <summary>Expected four hexadecimal digits in a <c>\uXXXX</c> escape.</summary>
    ExpectedFourHexDigits,
    /// <summary>Expected two hexadecimal digits in a <c>\xXX</c> escape.</summary>
    ExpectedTwoHexDigits,
    /// <summary>Invalid Unicode escape sequence or unpaired surrogate.</summary>
    InvalidUnicodeEscapeSequence,
    /// <summary>Invalid escape sequence in a string literal.</summary>
    InvalidEscape,
    /// <summary>String literal reached end of input without a closing quote.</summary>
    UnterminatedStringLiteral,
    /// <summary>Trailing comma encountered when disallowed.</summary>
    TrailingCommasNotAllowed,
    /// <summary>Unary plus sign on a number when disallowed.</summary>
    UnaryPlusNumbersNotAllowed,
    /// <summary>Unexpected <c>}</c> token.</summary>
    UnexpectedCloseBrace,
    /// <summary>Unexpected <c>]</c> token.</summary>
    UnexpectedCloseBracket,
    /// <summary>Unexpected <c>:</c> token.</summary>
    UnexpectedColon,
    /// <summary>Unexpected <c>,</c> token.</summary>
    UnexpectedComma,
    /// <summary>Unexpected token.</summary>
    UnexpectedToken,
    /// <summary>Unexpected token inside an object.</summary>
    UnexpectedTokenInObject,
    /// <summary>Unexpected unquoted word token.</summary>
    UnexpectedWord,
    /// <summary>Array reached end of input without a closing <c>]</c>.</summary>
    UnterminatedArray,
    /// <summary>Block comment reached end of input without a closing <c>*/</c>.</summary>
    UnterminatedCommentBlock,
    /// <summary>Object reached end of input without a closing <c>}</c>.</summary>
    UnterminatedObject,
    /// <summary>Container nesting depth exceeded <see cref="ParseOptions.MaxNestingDepth"/>.</summary>
    NestingDepthExceeded,
    /// <summary>Unescaped ASCII control character encountered inside a string literal.</summary>
    UnescapedControlCharacterInString,
}

/// <summary>
/// Exception thrown when JSONC input cannot be parsed.
/// </summary>
public sealed class JsoncParseException : Exception
{
    internal JsoncParseException(
        JsoncParseErrorKind kind,
        TextSpan span,
        int line,
        int column,
        string? detail = null)
        : base(FormatMessage(kind, line, column, detail))
    {
        Kind = kind;
        Span = span;
        Line = line;
        Column = column;
    }

    /// <summary>
    /// The specific kind of parse error.
    /// </summary>
    public JsoncParseErrorKind Kind { get; }

    /// <summary>
    /// Zero-based UTF-16 character span of the error in the source text.
    /// </summary>
    public TextSpan Span { get; }

    /// <summary>
    /// One-indexed line number where the error occurred.
    /// </summary>
    public int Line { get; }

    /// <summary>
    /// One-indexed column number where the error occurred.
    /// </summary>
    public int Column { get; }

    internal static JsoncParseException Create(
        string text,
        TextSpan span,
        JsoncParseErrorKind kind,
        string? detail = null)
    {
        var (line, column) = ComputeLineAndColumn(text, span.Start);
        return new JsoncParseException(kind, span, line, column, detail);
    }

    private static (int Line, int Column) ComputeLineAndColumn(string text, int index)
    {
        var lineIndex = 0;
        var columnIndex = 0;
        var limit = Math.Max(0, Math.Min(index, text.Length));
        var i = limit > 0 && text[0] == '\uFEFF' ? 1 : 0;
        var afterZwj = false;
        var prevWasEmoji = false;

        for (; i < limit; i++)
        {
            var c = text[i];
            // a lone \r ends a line comment, so it also counts as a line break here
            if (c == '\n' || (c == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
            {
                lineIndex++;
                columnIndex = 0;
                afterZwj = false;
                prevWasEmoji = false;
            }
            else if (c == '\r')
            {
                // skip \r in \r\n; the following \n increments the line
            }
            else if (c < 0x80)
            {
                afterZwj = false;
                prevWasEmoji = false;
                if (c >= 0x20 && c < 0x7F || c is '\t' or '\v' or '\f')
                {
                    columnIndex++;
                }
            }
            else
            {
                var startIdx = i;
                int codePoint;
                if (char.IsHighSurrogate(c) && i + 1 < limit && char.IsLowSurrogate(text[i + 1]))
                {
                    codePoint = char.ConvertToUtf32(c, text[i + 1]);
                    i++;
                }
                else
                {
                    codePoint = c;
                }

                if (codePoint == 0x200D)
                {
                    afterZwj = prevWasEmoji;
                    continue;
                }

                // emoji skin tone modifiers join with the preceding emoji
                if (prevWasEmoji && codePoint is >= 0x1F3FB and <= 0x1F3FF)
                {
                    afterZwj = false;
                    continue;
                }

                if (afterZwj && IsEmojiCodePoint(codePoint))
                {
                    afterZwj = false;
                    prevWasEmoji = true;
                    continue;
                }

                afterZwj = false;

                var category = CharUnicodeInfo.GetUnicodeCategory(text, startIdx);
                if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
                {
                    // variation selectors and combining marks add zero width and keep emoji context
                    continue;
                }

                if ((category == UnicodeCategory.Format && codePoint != 0x00AD) ||
                    category == UnicodeCategory.Control ||
                    codePoint is >= 0x1160 and <= 0x11FF)
                {
                    prevWasEmoji = false;
                    continue;
                }

                if (IsWideCodePoint(codePoint))
                {
                    columnIndex += 2;
                    prevWasEmoji = IsEmojiCodePoint(codePoint);
                }
                else
                {
                    columnIndex++;
                    prevWasEmoji = IsEmojiCodePoint(codePoint);
                }
            }
        }

        return (lineIndex + 1, columnIndex + 1);
    }

    private static bool IsEmojiCodePoint(int cp) =>
        cp is (>= 0x1F000 and <= 0x1FAFF) or (>= 0x2600 and <= 0x27BF);

    private static bool IsWideCodePoint(int cp) =>
        cp >= 0x1100 && (
            cp <= 0x115F ||
            cp is 0x2329 or 0x232A ||
            cp is >= 0x231A and <= 0x231B ||
            cp is >= 0x23E9 and <= 0x23EC ||
            cp is 0x23F0 or 0x23F3 ||
            cp is >= 0x25FD and <= 0x25FE ||
            cp is >= 0x2614 and <= 0x2615 ||
            cp is >= 0x2648 and <= 0x2653 ||
            cp is 0x267F or 0x2693 or 0x26A1 or 0x26AA or 0x26AB or 0x26BD or 0x26BE or 0x26C4 or 0x26C5 or 0x26CE or 0x26D4 or 0x26EA or 0x26F2 or 0x26F3 or 0x26F5 or 0x26FA or 0x26FD ||
            cp is 0x2705 or 0x270A or 0x270B or 0x2728 or 0x274C or 0x274E or 0x2753 or 0x2754 or 0x2755 or 0x2757 or 0x2795 or 0x2796 or 0x2797 or 0x27B0 or 0x27BF ||
            cp is >= 0x2E80 and <= 0x303E ||
            cp is >= 0x3040 and <= 0xA4CF ||
            cp is >= 0xA960 and <= 0xA97C ||
            cp is >= 0xAC00 and <= 0xD7A3 ||
            cp is >= 0xF900 and <= 0xFAFF ||
            cp is >= 0xFE10 and <= 0xFE19 ||
            cp is >= 0xFE30 and <= 0xFE6F ||
            cp is >= 0xFF00 and <= 0xFF60 ||
            cp is >= 0xFFE0 and <= 0xFFE6 ||
            cp is >= 0x16FE0 and <= 0x16FE4 ||
            cp is >= 0x17000 and <= 0x187F7 ||
            cp is >= 0x18800 and <= 0x18CD5 ||
            cp is >= 0x18D00 and <= 0x18D08 ||
            cp is >= 0x1AFF0 and <= 0x1B2FB ||
            cp is >= 0x1F004 and <= 0x1F0CF ||
            cp == 0x1F18E ||
            cp is >= 0x1F191 and <= 0x1F19A ||
            cp is >= 0x1F200 and <= 0x1F251 ||
            cp is >= 0x1F300 and <= 0x1F64F ||
            cp is >= 0x1F680 and <= 0x1F6FF ||
            cp is >= 0x1F900 and <= 0x1FAFF ||
            cp is >= 0x20000 and <= 0x3FFFD);

    private static string FormatMessage(JsoncParseErrorKind kind, int line, int column, string? detail)
    {
        var description = kind switch
        {
            JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed =>
                "Leading or trailing decimal points on numbers are not allowed",
            JsoncParseErrorKind.CommentsNotAllowed =>
                "Comments are not allowed",
            JsoncParseErrorKind.ExpectedColonAfterObjectKey =>
                "Expected colon after the string or word in object property",
            JsoncParseErrorKind.ExpectedDigit =>
                "Expected digit",
            JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign =>
                "Expected digit following negative sign",
            JsoncParseErrorKind.ExpectedPlusMinusOrDigitInNumberLiteral =>
                "Expected plus, minus, or digit in number literal",
            JsoncParseErrorKind.ExpectedObjectValue =>
                "Expected value after colon in object property",
            JsoncParseErrorKind.ExpectedStringObjectProperty =>
                "Expected string for object property",
            JsoncParseErrorKind.HexadecimalNumbersNotAllowed =>
                "Hexadecimal numbers are not allowed",
            JsoncParseErrorKind.ExpectedComma =>
                "Expected comma",
            JsoncParseErrorKind.MultipleRootJsonValues =>
                "Text cannot contain more than one JSON value",
            JsoncParseErrorKind.NonFiniteNumbersNotAllowed =>
                "Infinity and NaN are not allowed",
            JsoncParseErrorKind.SingleQuotedStringsNotAllowed =>
                "Single-quoted strings are not allowed",
            JsoncParseErrorKind.InvalidEscapeInSingleQuoteString =>
                "Invalid escape in single quote string",
            JsoncParseErrorKind.InvalidEscapeInDoubleQuoteString =>
                "Invalid escape in double quote string",
            JsoncParseErrorKind.ExpectedFourHexDigits =>
                "Expected four hex digits",
            JsoncParseErrorKind.ExpectedTwoHexDigits =>
                "Expected two hex digits",
            JsoncParseErrorKind.InvalidUnicodeEscapeSequence =>
                $"Invalid unicode escape sequence. '{detail}' is not a valid UTF-8 character",
            JsoncParseErrorKind.InvalidEscape =>
                "Invalid escape",
            JsoncParseErrorKind.UnterminatedStringLiteral =>
                "Unterminated string literal",
            JsoncParseErrorKind.TrailingCommasNotAllowed =>
                "Trailing commas are not allowed",
            JsoncParseErrorKind.UnaryPlusNumbersNotAllowed =>
                "Unary plus on numbers is not allowed",
            JsoncParseErrorKind.UnexpectedCloseBrace =>
                "Unexpected close brace",
            JsoncParseErrorKind.UnexpectedCloseBracket =>
                "Unexpected close bracket",
            JsoncParseErrorKind.UnexpectedColon =>
                "Unexpected colon",
            JsoncParseErrorKind.UnexpectedComma =>
                "Unexpected comma",
            JsoncParseErrorKind.UnexpectedWord =>
                "Unexpected word",
            JsoncParseErrorKind.UnexpectedToken =>
                "Unexpected token",
            JsoncParseErrorKind.UnexpectedTokenInObject =>
                "Unexpected token in object",
            JsoncParseErrorKind.UnterminatedArray =>
                "Unterminated array",
            JsoncParseErrorKind.UnterminatedCommentBlock =>
                "Unterminated comment block",
            JsoncParseErrorKind.UnterminatedObject =>
                "Unterminated object",
            JsoncParseErrorKind.NestingDepthExceeded =>
                "Maximum nesting depth exceeded",
            JsoncParseErrorKind.UnescapedControlCharacterInString =>
                "Unescaped control character in string literal",
            _ => "Parse error",
        };

        return $"{description} on line {line} column {column}";
    }
}
