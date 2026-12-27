using System.Runtime.CompilerServices;

namespace JsoncMorph.Internal;

internal struct NegNumLookaheadCache
{
    public int Start;
    public int End;
    public bool Result;

    public static NegNumLookaheadCache Create() => new() { Start = -1, End = -1 };
}

internal sealed class Scanner
{
    private readonly string _text;
    private readonly bool _allowSingleQuotedStrings;
    private readonly bool _allowHexadecimalNumbers;
    private readonly bool _allowUnaryPlusNumbers;
    private readonly bool _allowBareDecimalPointNumbers;
    private readonly bool _allowNonFiniteNumbers;
    private readonly bool _allowExtendedStringEscapes;
    private int _index;
    private int _tokenStart;
    private Token? _currentToken;
    private NegNumLookaheadCache _negNumCache = NegNumLookaheadCache.Create();

    public Scanner(string text, ParseOptions options)
    {
        _text = text;
        _allowSingleQuotedStrings = options.AllowSingleQuotedStrings;
        _allowHexadecimalNumbers = options.AllowHexadecimalNumbers;
        _allowUnaryPlusNumbers = options.AllowUnaryPlusNumbers;
        _allowBareDecimalPointNumbers = options.AllowBareDecimalPointNumbers;
        _allowNonFiniteNumbers = options.AllowNonFiniteNumbers;
        _allowExtendedStringEscapes = options.AllowExtendedStringEscapes;
    }

    public string Text => _text;

    public int TokenStart => _tokenStart;

    public int TokenEnd => _index;

    public Token? CurrentToken => _currentToken;

    public Token? Scan()
    {
        _currentToken = null;
        var token = ScanNext();
        _currentToken = token;
        return token;
    }

    public JsoncParseException CreateErrorForCurrentToken(JsoncParseErrorKind kind)
    {
        var end = _index > _tokenStart
            ? _index
            : _index < _text.Length
                ? _index + CharLengthAt(_text, _index)
                : _text.Length;

        return CreateErrorForSpan(new TextSpan(_tokenStart, end), kind);
    }

    public JsoncParseException CreateErrorForCurrentChar(JsoncParseErrorKind kind)
    {
        var end = _index < _text.Length ? _index + CharLengthAt(_text, _index) : _text.Length;
        return CreateErrorForSpan(new TextSpan(_index, end), kind);
    }

    public JsoncParseException CreateErrorForSpan(TextSpan span, JsoncParseErrorKind kind)
    {
        return JsoncParseException.Create(_text, span, kind);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SkipTrivia(string text, int i, bool allowComments)
    {
        var len = text.Length;
        while (i < len)
        {
            var c = text[i];
            if (c > ' ')
            {
                if (c < 0x80 && c != '/')
                {
                    return i;
                }
                return SkipTriviaSlow(text, i, allowComments);
            }

            if (c == ' ' || c == '\n' || c == '\r' || c == '\t')
            {
                i++;
                continue;
            }

            return SkipTriviaSlow(text, i, allowComments);
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static int SkipTriviaSlow(string text, int i, bool allowComments)
    {
        var len = text.Length;
        while (i < len)
        {
            var c = text[i];
            if (c <= ' ')
            {
                if (IsAsciiWhitespace(c))
                {
                    i++;
                    continue;
                }
                return i;
            }

            if (c == '/')
            {
                if (i + 1 < len)
                {
                    var next = text[i + 1];
                    if (next == '/')
                    {
                        var commentStart = i;
                        i = ScanCommentLineEnd(text, i);
                        if (!allowComments)
                        {
                            ThrowSpanError(text, commentStart, i, JsoncParseErrorKind.CommentsNotAllowed);
                        }
                        continue;
                    }

                    if (next == '*')
                    {
                        var commentStart = i;
                        i = ScanCommentBlockEnd(text, i);
                        if (!allowComments)
                        {
                            ThrowSpanError(text, commentStart, i, JsoncParseErrorKind.CommentsNotAllowed);
                        }
                        continue;
                    }
                }

                return i;
            }

            if (c >= 0x80 && IsNonAsciiJsonWhitespace(c))
            {
                i++;
                continue;
            }

            return i;
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int SkipWhitespace(string text, int i)
    {
        var len = text.Length;
        while (i < len)
        {
            var c = text[i];
            if (c <= ' ')
            {
                if (IsAsciiWhitespace(c))
                {
                    i++;
                    continue;
                }
                break;
            }

            if (c >= 0x80 && IsNonAsciiJsonWhitespace(c))
            {
                i++;
                continue;
            }

            break;
        }
        return i;
    }

    internal static int ScanCommentLineEnd(string text, int startIndex)
    {
        var len = text.Length;
        var i = startIndex + 2;
        // U+2028 and U+2029 do not end a line comment, matching other JSONC parsers
        while (i < len)
        {
            var c = text[i];
            if (c == '\n' || c == '\r')
            {
                break;
            }
            i++;
        }
        return i;
    }

    internal static int ScanCommentBlockEnd(string text, int startIndex)
    {
        var len = text.Length;
        var i = startIndex + 2;
        while (i < len)
        {
            if (text[i] == '*' && i + 1 < len && text[i + 1] == '/')
            {
                return i + 2;
            }
            i++;
        }

        ThrowSpanError(text, startIndex, len, JsoncParseErrorKind.UnterminatedCommentBlock);
        return len;
    }

    internal static int ScanNumberEnd(
        string text,
        int startIndex,
        bool allowUnaryPlusNumbers,
        bool allowHexadecimalNumbers,
        bool allowBareDecimalPointNumbers,
        bool allowNonFiniteNumbers,
        ref NegNumLookaheadCache negNumCache)
    {
        var len = text.Length;
        var i = startIndex;
        var isUnaryPlus = false;
        var isNegative = false;
        var hasBareDecimalPoint = false;

        if (i < len)
        {
            var c = text[i];
            if (c == '+')
            {
                isUnaryPlus = true;
                i++;
            }
            else if (c == '-')
            {
                isNegative = true;
                i++;
            }
        }

        var missingDigitError = isNegative
            ? JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign
            : JsoncParseErrorKind.ExpectedDigit;

        if (i < len && text[i] == '0')
        {
            i++;

            if (i < len && (text[i] == 'x' || text[i] == 'X'))
            {
                i++;

                if (i >= len || !IsAsciiHexDigit(text[i]))
                {
                    ThrowCharError(text, i, JsoncParseErrorKind.ExpectedDigit);
                }

                while (i < len && IsAsciiHexDigit(text[i]))
                {
                    i++;
                }

                if (isUnaryPlus && !allowUnaryPlusNumbers)
                {
                    ThrowSpanError(text, startIndex, i, JsoncParseErrorKind.UnaryPlusNumbersNotAllowed);
                }

                if (!allowHexadecimalNumbers)
                {
                    ThrowSpanError(text, startIndex, i, JsoncParseErrorKind.HexadecimalNumbersNotAllowed);
                }

                return i;
            }
        }
        else if (i < len && (uint)(text[i] - '1') <= 8u)
        {
            i++;
            while (i < len && IsAsciiDigit(text[i]))
            {
                i++;
            }
        }
        else if (i < len && text[i] == '.' && i + 1 < len && IsAsciiDigit(text[i + 1]))
        {
            hasBareDecimalPoint = true;
        }
        else if (i < len && (text[i] == 'I' || text[i] == 'N'))
        {
            var word = text[i] == 'I' ? "Infinity" : "NaN";
            if (!TryMatchKeyword(text, i, word, allowNonFiniteLookahead: true, ref negNumCache, out i))
            {
                ThrowCharError(text, i, missingDigitError);
            }
            if (isUnaryPlus && !allowUnaryPlusNumbers)
            {
                ThrowSpanError(text, startIndex, i, JsoncParseErrorKind.UnaryPlusNumbersNotAllowed);
            }
            if (!allowNonFiniteNumbers)
            {
                ThrowSpanError(text, startIndex, i, JsoncParseErrorKind.NonFiniteNumbersNotAllowed);
            }
            return i;
        }
        else
        {
            ThrowCharError(text, i, missingDigitError);
        }

        if (i < len && text[i] == '.')
        {
            i++;

            if (i >= len || !IsAsciiDigit(text[i]))
            {
                hasBareDecimalPoint = true;
            }

            while (i < len && IsAsciiDigit(text[i]))
            {
                i++;
            }
        }

        if (i < len && (text[i] == 'e' || text[i] == 'E'))
        {
            i++;

            if (i < len && (text[i] == '-' || text[i] == '+'))
            {
                i++;
                if (i >= len || !IsAsciiDigit(text[i]))
                {
                    ThrowCharError(text, i, JsoncParseErrorKind.ExpectedDigit);
                }
            }
            else if (i < len && IsAsciiDigit(text[i]))
            {
                // digit starts exponent
            }
            else
            {
                ThrowCharError(text, i, JsoncParseErrorKind.ExpectedPlusMinusOrDigitInNumberLiteral);
            }

            while (i < len && IsAsciiDigit(text[i]))
            {
                i++;
            }
        }

        if (isUnaryPlus && !allowUnaryPlusNumbers)
        {
            ThrowSpanError(text, startIndex, i, JsoncParseErrorKind.UnaryPlusNumbersNotAllowed);
        }

        if (hasBareDecimalPoint && !allowBareDecimalPointNumbers)
        {
            ThrowSpanError(text, startIndex, i, JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed);
        }

        return i;
    }

    internal static int ScanWordEnd(string text, int startIndex)
    {
        var len = text.Length;
        var i = startIndex;

        while (i < len)
        {
            var c = text[i];
            if (c < 0x80)
            {
                if (IsAsciiWhitespace(c) || c is ':' or ',' or '{' or '}' or '[' or ']')
                {
                    break;
                }

                if (c == '/' && i + 1 < len && (text[i + 1] == '/' || text[i + 1] == '*'))
                {
                    break;
                }

                // $ is valid anywhere in a JSON5 (ECMAScript) identifier
                if (IsAsciiAlphanumeric(c) || c == '-' || c == '_' || c == '$')
                {
                    i++;
                }
                else
                {
                    ThrowTokenError(text, startIndex, i, JsoncParseErrorKind.UnexpectedToken);
                }
            }
            else
            {
                if (IsNonAsciiJsonWhitespace(c))
                {
                    break;
                }

                if (char.IsLetterOrDigit(text, i))
                {
                    i += CharLengthAt(text, i);
                }
                else
                {
                    ThrowTokenError(text, startIndex, i, JsoncParseErrorKind.UnexpectedToken);
                }
            }
        }

        if (i == startIndex)
        {
            ThrowTokenError(text, startIndex, i, JsoncParseErrorKind.UnexpectedToken);
        }

        return i;
    }

    internal static bool TryMatchKeyword(
        string text,
        int index,
        string word,
        bool allowNonFiniteLookahead,
        ref NegNumLookaheadCache negNumCache,
        out int endIndex)
    {
        var end = index + word.Length;
        if (end > text.Length)
        {
            endIndex = index;
            return false;
        }

        if (string.CompareOrdinal(text, index, word, 0, word.Length) != 0)
        {
            endIndex = index;
            return false;
        }

        if (end < text.Length)
        {
            var next = text[end];
            if (IsWordContinuationChar(text, next, end))
            {
                endIndex = index;
                return false;
            }

            if (next == '-' && !StartsNegativeNumberAt(text, end, allowNonFiniteLookahead, ref negNumCache))
            {
                endIndex = index;
                return false;
            }
        }

        endIndex = end;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAsciiDigit(char c) => (uint)(c - '0') <= 9u;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAsciiHexDigit(char c) =>
        (uint)(c - '0') <= 9u || (uint)((c | 0x20) - 'a') <= 5u;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAsciiAlphanumeric(char c) =>
        (uint)(c - '0') <= 9u || (uint)((c | 0x20) - 'a') <= 25u;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsAsciiWhitespace(char c) =>
        c == ' ' || (uint)(c - '\t') <= 4u;

    // JSON5 whitespace includes UTF-8 BOM (U+FEFF) and Unicode space/line separators, excluding NEL (U+0085)
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsNonAsciiJsonWhitespace(char c) =>
        c == '\uFEFF' || (c != '\u0085' && char.IsWhiteSpace(c));

    internal static int CharLengthAt(string text, int index) =>
        char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1])
            ? 2
            : 1;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowSpanError(string text, int start, int end, JsoncParseErrorKind kind) =>
        throw JsoncParseException.Create(text, new TextSpan(start, end), kind);

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowCharError(string text, int index, JsoncParseErrorKind kind)
    {
        var end = index < text.Length ? index + CharLengthAt(text, index) : text.Length;
        throw JsoncParseException.Create(text, new TextSpan(index, end), kind);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowTokenError(string text, int tokenStart, int index, JsoncParseErrorKind kind)
    {
        var end = index > tokenStart
            ? index
            : index < text.Length
                ? index + CharLengthAt(text, index)
                : text.Length;
        throw JsoncParseException.Create(text, new TextSpan(tokenStart, end), kind);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ValidateMissingObjectComma(
        string text,
        int afterValueEnd,
        int nextTokenStart,
        ParseOptions options,
        ref NegNumLookaheadCache negNumCache)
    {
        // scan the next token first so lexical errors surface before ExpectedComma
        var kind = ScanTokenKindForValidation(text, nextTokenStart, options, ref negNumCache, out _);
        if (kind is TokenKind.String or TokenKind.Word or TokenKind.Number or TokenKind.Boolean or TokenKind.Null)
        {
            ThrowSpanError(text, afterValueEnd, afterValueEnd, JsoncParseErrorKind.ExpectedComma);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ValidateMissingArrayComma(
        string text,
        int afterValueEnd,
        int nextTokenStart,
        ParseOptions options,
        ref NegNumLookaheadCache negNumCache)
    {
        var kind = ScanTokenKindForValidation(text, nextTokenStart, options, ref negNumCache, out _);
        if (kind is TokenKind.OpenBrace or TokenKind.OpenBracket or TokenKind.String or TokenKind.Boolean or TokenKind.Number or TokenKind.Null)
        {
            ThrowSpanError(text, afterValueEnd, afterValueEnd, JsoncParseErrorKind.ExpectedComma);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowExpectedColonError(
        string text,
        int i,
        ParseOptions options,
        ref NegNumLookaheadCache negNumCache)
    {
        if (i >= text.Length)
        {
            ThrowSpanError(text, text.Length, text.Length, JsoncParseErrorKind.ExpectedColonAfterObjectKey);
        }

        ScanTokenKindForValidation(text, i, options, ref negNumCache, out var end);
        ThrowSpanError(text, i, end, JsoncParseErrorKind.ExpectedColonAfterObjectKey);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowUnexpectedValueToken(
        string text,
        int i,
        ParseOptions options,
        ref NegNumLookaheadCache negNumCache)
    {
        var kind = ScanTokenKindForValidation(text, i, options, ref negNumCache, out var end);
        var errorKind = kind switch
        {
            TokenKind.CloseBracket => JsoncParseErrorKind.UnexpectedCloseBracket,
            TokenKind.CloseBrace => JsoncParseErrorKind.UnexpectedCloseBrace,
            TokenKind.Comma => JsoncParseErrorKind.UnexpectedComma,
            TokenKind.Colon => JsoncParseErrorKind.UnexpectedColon,
            TokenKind.Word => JsoncParseErrorKind.UnexpectedWord,
            _ => JsoncParseErrorKind.UnexpectedToken,
        };
        ThrowSpanError(text, i, end, errorKind);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void ThrowMultipleRootValues(
        string text,
        int i,
        ParseOptions options,
        ref NegNumLookaheadCache negNumCache)
    {
        ScanTokenKindForValidation(text, i, options, ref negNumCache, out var end);
        ThrowSpanError(text, i, end, JsoncParseErrorKind.MultipleRootJsonValues);
    }

    private static TokenKind ScanTokenKindForValidation(
        string text,
        int start,
        ParseOptions options,
        ref NegNumLookaheadCache negNumCache,
        out int end)
    {
        var len = text.Length;
        var c = text[start];
        switch (c)
        {
            case '{': end = start + 1; return TokenKind.OpenBrace;
            case '}': end = start + 1; return TokenKind.CloseBrace;
            case '[': end = start + 1; return TokenKind.OpenBracket;
            case ']': end = start + 1; return TokenKind.CloseBracket;
            case ',': end = start + 1; return TokenKind.Comma;
            case ':': end = start + 1; return TokenKind.Colon;
            case '"':
                end = StringCodec.ScanStringEnd(text, start, options.AllowExtendedStringEscapes, out _);
                return TokenKind.String;
            case '\'':
                if (!options.AllowSingleQuotedStrings)
                {
                    ThrowSpanError(text, start, start + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
                }
                end = StringCodec.ScanStringEnd(text, start, options.AllowExtendedStringEscapes, out _);
                return TokenKind.String;
            case '-':
            case '+':
            case >= '0' and <= '9':
                end = ScanNumberEnd(text, start, options.AllowUnaryPlusNumbers, options.AllowHexadecimalNumbers, options.AllowBareDecimalPointNumbers, options.AllowNonFiniteNumbers, ref negNumCache);
                return TokenKind.Number;
            case '.' when start + 1 < len && IsAsciiDigit(text[start + 1]):
                end = ScanNumberEnd(text, start, options.AllowUnaryPlusNumbers, options.AllowHexadecimalNumbers, options.AllowBareDecimalPointNumbers, options.AllowNonFiniteNumbers, ref negNumCache);
                return TokenKind.Number;
            case 'I' when options.AllowNonFiniteNumbers && TryMatchKeyword(text, start, "Infinity", options.AllowNonFiniteNumbers, ref negNumCache, out end):
                return TokenKind.Number;
            case 'N' when options.AllowNonFiniteNumbers && TryMatchKeyword(text, start, "NaN", options.AllowNonFiniteNumbers, ref negNumCache, out end):
                return TokenKind.Number;
            case 't' when TryMatchKeyword(text, start, "true", options.AllowNonFiniteNumbers, ref negNumCache, out end):
                return TokenKind.Boolean;
            case 'f' when TryMatchKeyword(text, start, "false", options.AllowNonFiniteNumbers, ref negNumCache, out end):
                return TokenKind.Boolean;
            case 'n' when TryMatchKeyword(text, start, "null", options.AllowNonFiniteNumbers, ref negNumCache, out end):
                return TokenKind.Null;
            default:
                end = ScanWordEnd(text, start);
                return TokenKind.Word;
        }
    }

    private Token? ScanNext()
    {
        var text = _text;
        var len = text.Length;
        var i = SkipWhitespace(text, _index);
        _index = i;
        _tokenStart = i;
        if (i >= len)
        {
            return null;
        }

        var c = text[i];
        switch (c)
        {
            case '{':
                _index = i + 1;
                return new Token(TokenKind.OpenBrace, new TextSpan(i, i + 1));
            case '}':
                _index = i + 1;
                return new Token(TokenKind.CloseBrace, new TextSpan(i, i + 1));
            case '[':
                _index = i + 1;
                return new Token(TokenKind.OpenBracket, new TextSpan(i, i + 1));
            case ']':
                _index = i + 1;
                return new Token(TokenKind.CloseBracket, new TextSpan(i, i + 1));
            case ',':
                _index = i + 1;
                return new Token(TokenKind.Comma, new TextSpan(i, i + 1));
            case ':':
                _index = i + 1;
                return new Token(TokenKind.Colon, new TextSpan(i, i + 1));
            case '\'':
                if (!_allowSingleQuotedStrings)
                {
                    ThrowErrorForCurrentToken(JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
                }
                return ScanString();
            case '"':
                return ScanString();
            case '/':
                if (i + 1 < len && text[i + 1] == '/')
                {
                    return ScanCommentLine();
                }
                if (i + 1 < len && text[i + 1] == '*')
                {
                    return ScanCommentBlock();
                }
                ThrowErrorForCurrentToken(JsoncParseErrorKind.UnexpectedToken);
                return null;
            case '-':
            case '+':
            case >= '0' and <= '9':
                return ScanNumber();
            case '.' when i + 1 < len && IsAsciiDigit(text[i + 1]):
                return ScanNumber();
            case 'I' when _allowNonFiniteNumbers && TryMatchKeyword(text, i, "Infinity", _allowNonFiniteNumbers, ref _negNumCache, out var infEnd):
                _index = infEnd;
                return new Token(TokenKind.Number, new TextSpan(i, infEnd), "Infinity");
            case 'N' when _allowNonFiniteNumbers && TryMatchKeyword(text, i, "NaN", _allowNonFiniteNumbers, ref _negNumCache, out var nanEnd):
                _index = nanEnd;
                return new Token(TokenKind.Number, new TextSpan(i, nanEnd), "NaN");
            case 't' when TryMatchKeyword(text, i, "true", _allowNonFiniteNumbers, ref _negNumCache, out var trueEnd):
                _index = trueEnd;
                return new Token(TokenKind.Boolean, new TextSpan(i, trueEnd), boolValue: true);
            case 'f' when TryMatchKeyword(text, i, "false", _allowNonFiniteNumbers, ref _negNumCache, out var falseEnd):
                _index = falseEnd;
                return new Token(TokenKind.Boolean, new TextSpan(i, falseEnd), boolValue: false);
            case 'n' when TryMatchKeyword(text, i, "null", _allowNonFiniteNumbers, ref _negNumCache, out var nullEnd):
                _index = nullEnd;
                return new Token(TokenKind.Null, new TextSpan(i, nullEnd));
            default:
                return ScanWord();
        }
    }

    private Token ScanString()
    {
        var decoded = StringCodec.DecodeString(_text, _index, _allowExtendedStringEscapes, out var endIndex);
        _index = endIndex;
        return new Token(TokenKind.String, new TextSpan(_tokenStart, _index), decoded);
    }

    private Token ScanNumber()
    {
        var startIndex = _index;
        _index = ScanNumberEnd(
            _text,
            startIndex,
            _allowUnaryPlusNumbers,
            _allowHexadecimalNumbers,
            _allowBareDecimalPointNumbers,
            _allowNonFiniteNumbers,
            ref _negNumCache);
        return new Token(
            TokenKind.Number,
            new TextSpan(startIndex, _index),
            _text.Substring(startIndex, _index - startIndex));
    }

    private Token ScanCommentLine()
    {
        var contentStart = _index + 2;
        _index = ScanCommentLineEnd(_text, _index);
        return new Token(
            TokenKind.CommentLine,
            new TextSpan(_tokenStart, _index),
            _text.Substring(contentStart, _index - contentStart));
    }

    private Token ScanCommentBlock()
    {
        var contentStart = _index + 2;
        _index = ScanCommentBlockEnd(_text, _index);
        return new Token(
            TokenKind.CommentBlock,
            new TextSpan(_tokenStart, _index),
            _text.Substring(contentStart, _index - 2 - contentStart));
    }

    private Token ScanWord()
    {
        var startIndex = _index;
        _index = ScanWordEnd(_text, startIndex);
        return new Token(
            TokenKind.Word,
            new TextSpan(startIndex, _index),
            _text.Substring(startIndex, _index - startIndex));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ThrowErrorForCurrentToken(JsoncParseErrorKind kind) =>
        throw CreateErrorForCurrentToken(kind);

    private static bool StartsNegativeNumberAt(
        string text,
        int minusIndex,
        bool allowNonFiniteLookahead,
        ref NegNumLookaheadCache cache)
    {
        if (allowNonFiniteLookahead && minusIndex >= cache.Start && minusIndex < cache.End)
        {
            return cache.Result;
        }

        var len = text.Length;
        var pos = minusIndex + 1;
        var result = false;
        while (pos < len)
        {
            var c = text[pos];
            if (IsAsciiDigit(c))
            {
                result = true;
                break;
            }

            if (c == '.' && pos + 1 < len && IsAsciiDigit(text[pos + 1]))
            {
                result = true;
                break;
            }

            if (!allowNonFiniteLookahead)
            {
                result = false;
                break;
            }

            string? word = c == 'I' ? "Infinity" : c == 'N' ? "NaN" : null;
            if (word is null)
            {
                result = false;
                break;
            }

            var end = pos + word.Length;
            if (end > len || string.CompareOrdinal(text, pos, word, 0, word.Length) != 0)
            {
                result = false;
                break;
            }

            if (end == len)
            {
                result = true;
                pos = end;
                break;
            }

            var next = text[end];
            if (IsWordContinuationChar(text, next, end))
            {
                result = false;
                pos = end;
                break;
            }

            if (next == '-')
            {
                pos = end + 1;
                continue;
            }

            result = true;
            pos = end;
            break;
        }

        if (allowNonFiniteLookahead && pos > minusIndex + 1)
        {
            cache.Start = minusIndex;
            cache.End = pos;
            cache.Result = result;
        }

        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWordContinuationChar(string text, char c, int index)
    {
        if (c < 0x80)
        {
            return IsAsciiAlphanumeric(c) || c == '_' || c == '$';
        }

        return char.IsLetterOrDigit(text, index);
    }
}
