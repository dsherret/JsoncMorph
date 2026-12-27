namespace JsoncMorph.Internal;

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
    private int _negNumChainStart = -1;
    private int _negNumChainEnd = -1;
    private bool _negNumChainResult;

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
        SkipWhitespace();
        _tokenStart = _index;
        if (_index >= _text.Length)
        {
            return null;
        }

        var c = _text[_index];
        Token token;
        switch (c)
        {
            case '{':
                _index++;
                token = new Token(TokenKind.OpenBrace, new TextSpan(_tokenStart, _index));
                break;
            case '}':
                _index++;
                token = new Token(TokenKind.CloseBrace, new TextSpan(_tokenStart, _index));
                break;
            case '[':
                _index++;
                token = new Token(TokenKind.OpenBracket, new TextSpan(_tokenStart, _index));
                break;
            case ']':
                _index++;
                token = new Token(TokenKind.CloseBracket, new TextSpan(_tokenStart, _index));
                break;
            case ',':
                _index++;
                token = new Token(TokenKind.Comma, new TextSpan(_tokenStart, _index));
                break;
            case ':':
                _index++;
                token = new Token(TokenKind.Colon, new TextSpan(_tokenStart, _index));
                break;
            case '\'':
                if (!_allowSingleQuotedStrings)
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
                }
                token = ScanString();
                break;
            case '"':
                token = ScanString();
                break;
            case '/':
                if (_index + 1 < _text.Length && _text[_index + 1] == '/')
                {
                    token = ScanCommentLine();
                }
                else if (_index + 1 < _text.Length && _text[_index + 1] == '*')
                {
                    token = ScanCommentBlock();
                }
                else
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnexpectedToken);
                }
                break;
            case '-':
            case '+':
            case >= '0' and <= '9':
                token = ScanNumber();
                break;
            case '.' when _index + 1 < _text.Length && IsAsciiDigit(_text[_index + 1]):
                token = ScanNumber();
                break;
            case 'I' when _allowNonFiniteNumbers && TryMoveKeyword("Infinity"):
                token = new Token(TokenKind.Number, new TextSpan(_tokenStart, _index), "Infinity");
                break;
            case 'N' when _allowNonFiniteNumbers && TryMoveKeyword("NaN"):
                token = new Token(TokenKind.Number, new TextSpan(_tokenStart, _index), "NaN");
                break;
            case 't' when TryMoveKeyword("true"):
                token = new Token(TokenKind.Boolean, new TextSpan(_tokenStart, _index), boolValue: true);
                break;
            case 'f' when TryMoveKeyword("false"):
                token = new Token(TokenKind.Boolean, new TextSpan(_tokenStart, _index), boolValue: false);
                break;
            case 'n' when TryMoveKeyword("null"):
                token = new Token(TokenKind.Null, new TextSpan(_tokenStart, _index));
                break;
            default:
                token = ScanWord();
                break;
        }

        _currentToken = token;
        return token;
    }

    public JsoncParseException CreateErrorForCurrentToken(JsoncParseErrorKind kind)
    {
        int end;
        if (_index > _tokenStart)
        {
            end = _index;
        }
        else if (_index < _text.Length)
        {
            end = _index + CharLengthAt(_index);
        }
        else
        {
            end = _text.Length;
        }

        return CreateErrorForSpan(new TextSpan(_tokenStart, end), kind);
    }

    public JsoncParseException CreateErrorForCurrentChar(JsoncParseErrorKind kind)
    {
        var end = _index < _text.Length ? _index + CharLengthAt(_index) : _text.Length;
        return CreateErrorForSpan(new TextSpan(_index, end), kind);
    }

    public JsoncParseException CreateErrorForSpan(TextSpan span, JsoncParseErrorKind kind)
    {
        return JsoncParseException.Create(_text, span, kind);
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
        var isUnaryPlus = false;
        var isNegative = false;
        var hasBareDecimalPoint = false;

        if (_index < _text.Length)
        {
            if (_text[_index] == '+')
            {
                isUnaryPlus = true;
                _index++;
            }
            else if (_text[_index] == '-')
            {
                isNegative = true;
                _index++;
            }
        }

        var missingDigitError = isNegative
            ? JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign
            : JsoncParseErrorKind.ExpectedDigit;

        if (_index < _text.Length && _text[_index] == '0')
        {
            _index++;

            if (_index < _text.Length && (_text[_index] == 'x' || _text[_index] == 'X'))
            {
                _index++;

                if (_index >= _text.Length || !IsAsciiHexDigit(_text[_index]))
                {
                    throw CreateErrorForCurrentChar(JsoncParseErrorKind.ExpectedDigit);
                }

                while (_index < _text.Length && IsAsciiHexDigit(_text[_index]))
                {
                    _index++;
                }

                if (isUnaryPlus && !_allowUnaryPlusNumbers)
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnaryPlusNumbersNotAllowed);
                }

                if (!_allowHexadecimalNumbers)
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.HexadecimalNumbersNotAllowed);
                }

                return new Token(
                    TokenKind.Number,
                    new TextSpan(startIndex, _index),
                    _text.Substring(startIndex, _index - startIndex));
            }
        }
        else if (_index < _text.Length && _text[_index] is >= '1' and <= '9')
        {
            _index++;
            while (_index < _text.Length && IsAsciiDigit(_text[_index]))
            {
                _index++;
            }
        }
        else if (_index < _text.Length && _text[_index] == '.' && _index + 1 < _text.Length && IsAsciiDigit(_text[_index + 1]))
        {
            hasBareDecimalPoint = true;
        }
        else if (_index < _text.Length && (_text[_index] == 'I' || _text[_index] == 'N'))
        {
            var word = _text[_index] == 'I' ? "Infinity" : "NaN";
            if (!TryMoveKeyword(word, allowNonFiniteLookahead: true))
            {
                throw CreateErrorForCurrentChar(missingDigitError);
            }
            if (isUnaryPlus && !_allowUnaryPlusNumbers)
            {
                throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnaryPlusNumbersNotAllowed);
            }
            if (!_allowNonFiniteNumbers)
            {
                throw CreateErrorForCurrentToken(JsoncParseErrorKind.NonFiniteNumbersNotAllowed);
            }
            return new Token(
                TokenKind.Number,
                new TextSpan(startIndex, _index),
                _text.Substring(startIndex, _index - startIndex));
        }
        else
        {
            throw CreateErrorForCurrentChar(missingDigitError);
        }

        if (_index < _text.Length && _text[_index] == '.')
        {
            _index++;

            if (_index >= _text.Length || !IsAsciiDigit(_text[_index]))
            {
                hasBareDecimalPoint = true;
            }

            while (_index < _text.Length && IsAsciiDigit(_text[_index]))
            {
                _index++;
            }
        }

        if (_index < _text.Length && (_text[_index] == 'e' || _text[_index] == 'E'))
        {
            _index++;

            if (_index < _text.Length && (_text[_index] == '-' || _text[_index] == '+'))
            {
                _index++;
                if (_index >= _text.Length || !IsAsciiDigit(_text[_index]))
                {
                    throw CreateErrorForCurrentChar(JsoncParseErrorKind.ExpectedDigit);
                }
            }
            else if (_index < _text.Length && IsAsciiDigit(_text[_index]))
            {
                // digit starts exponent
            }
            else
            {
                throw CreateErrorForCurrentChar(JsoncParseErrorKind.ExpectedPlusMinusOrDigitInNumberLiteral);
            }

            while (_index < _text.Length && IsAsciiDigit(_text[_index]))
            {
                _index++;
            }
        }

        if (isUnaryPlus && !_allowUnaryPlusNumbers)
        {
            throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnaryPlusNumbersNotAllowed);
        }

        if (hasBareDecimalPoint && !_allowBareDecimalPointNumbers)
        {
            throw CreateErrorForCurrentToken(JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed);
        }

        return new Token(
            TokenKind.Number,
            new TextSpan(startIndex, _index),
            _text.Substring(startIndex, _index - startIndex));
    }

    private Token ScanCommentLine()
    {
        var contentStart = _index + 2;
        _index += 2;

        // U+2028 and U+2029 do not end a line comment, matching other JSONC parsers
        while (_index < _text.Length)
        {
            var c = _text[_index];
            if (c == '\n' || c == '\r')
            {
                break;
            }
            _index++;
        }

        return new Token(
            TokenKind.CommentLine,
            new TextSpan(_tokenStart, _index),
            _text.Substring(contentStart, _index - contentStart));
    }

    private Token ScanCommentBlock()
    {
        var contentStart = _index + 2;
        _index += 2;

        while (_index < _text.Length)
        {
            if (_text[_index] == '*' && _index + 1 < _text.Length && _text[_index + 1] == '/')
            {
                var contentEnd = _index;
                _index += 2;
                return new Token(
                    TokenKind.CommentBlock,
                    new TextSpan(_tokenStart, _index),
                    _text.Substring(contentStart, contentEnd - contentStart));
            }
            _index++;
        }

        throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnterminatedCommentBlock);
    }

    private Token ScanWord()
    {
        var startIndex = _index;

        while (_index < _text.Length)
        {
            var c = _text[_index];
            if (c < 0x80)
            {
                if (IsAsciiWhitespace(c) || c is ':' or ',' or '{' or '}' or '[' or ']')
                {
                    break;
                }

                if (c == '/' && _index + 1 < _text.Length && (_text[_index + 1] == '/' || _text[_index + 1] == '*'))
                {
                    break;
                }

                // $ is valid anywhere in a JSON5 (ECMAScript) identifier
                if (IsAsciiAlphanumeric(c) || c == '-' || c == '_' || c == '$')
                {
                    _index++;
                }
                else
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnexpectedToken);
                }
            }
            else
            {
                if (IsNonAsciiJsonWhitespace(c))
                {
                    break;
                }

                if (char.IsLetterOrDigit(_text, _index))
                {
                    _index += CharLengthAt(_index);
                }
                else
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnexpectedToken);
                }
            }
        }

        if (_index == startIndex)
        {
            throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnexpectedToken);
        }

        return new Token(
            TokenKind.Word,
            new TextSpan(startIndex, _index),
            _text.Substring(startIndex, _index - startIndex));
    }

    private void SkipWhitespace()
    {
        while (_index < _text.Length)
        {
            var c = _text[_index];
            if (c <= ' ')
            {
                if (IsAsciiWhitespace(c))
                {
                    _index++;
                    continue;
                }
                break;
            }

            if (c >= 0x80 && IsNonAsciiJsonWhitespace(c))
            {
                _index++;
                continue;
            }

            break;
        }
    }

    private bool TryMoveKeyword(string word, bool allowNonFiniteLookahead = false)
    {
        var end = _index + word.Length;
        if (end > _text.Length)
        {
            return false;
        }

        if (string.CompareOrdinal(_text, _index, word, 0, word.Length) != 0)
        {
            return false;
        }

        if (end < _text.Length)
        {
            var next = _text[end];
            if (IsWordContinuationChar(next, end))
            {
                return false;
            }

            if (next == '-' && !StartsNegativeNumberAt(end, allowNonFiniteLookahead || _allowNonFiniteNumbers))
            {
                return false;
            }
        }

        _index = end;
        return true;
    }

    private bool StartsNegativeNumberAt(int minusIndex, bool allowNonFiniteLookahead)
    {
        if (allowNonFiniteLookahead && minusIndex >= _negNumChainStart && minusIndex < _negNumChainEnd)
        {
            return _negNumChainResult;
        }

        var pos = minusIndex + 1;
        var result = false;
        while (pos < _text.Length)
        {
            var c = _text[pos];
            if (IsAsciiDigit(c))
            {
                result = true;
                break;
            }

            if (c == '.' && pos + 1 < _text.Length && IsAsciiDigit(_text[pos + 1]))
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
            if (end > _text.Length || string.CompareOrdinal(_text, pos, word, 0, word.Length) != 0)
            {
                result = false;
                break;
            }

            if (end == _text.Length)
            {
                result = true;
                pos = end;
                break;
            }

            var next = _text[end];
            if (IsWordContinuationChar(next, end))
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
            _negNumChainStart = minusIndex;
            _negNumChainEnd = pos;
            _negNumChainResult = result;
        }

        return result;
    }

    private bool IsWordContinuationChar(char c, int index)
    {
        if (c < 0x80)
        {
            return IsAsciiAlphanumeric(c) || c == '_' || c == '$';
        }

        return char.IsLetterOrDigit(_text, index);
    }

    private int CharLengthAt(int index)
    {
        return char.IsHighSurrogate(_text[index]) && index + 1 < _text.Length && char.IsLowSurrogate(_text[index + 1])
            ? 2
            : 1;
    }

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

    private static bool IsAsciiHexDigit(char c) =>
        c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');

    private static bool IsAsciiAlphanumeric(char c) =>
        c is (>= '0' and <= '9') or (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

    private static bool IsAsciiWhitespace(char c) =>
        c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f';

    // JSON5 whitespace includes UTF-8 BOM (U+FEFF) and Unicode space/line separators, excluding NEL (U+0085)
    private static bool IsNonAsciiJsonWhitespace(char c) =>
        c == '\uFEFF' || (c != '\u0085' && char.IsWhiteSpace(c));
}
