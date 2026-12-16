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
        SkipWhitespace();
        _tokenStart = _index;
        if (_index >= _text.Length)
        {
            _currentToken = null;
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
            case 'I' when _allowNonFiniteNumbers && TryMoveWholeWord("Infinity"):
                token = new Token(TokenKind.Number, new TextSpan(_tokenStart, _index), "Infinity");
                break;
            case 'N' when _allowNonFiniteNumbers && TryMoveWholeWord("NaN"):
                token = new Token(TokenKind.Number, new TextSpan(_tokenStart, _index), "NaN");
                break;
            case 't' when TryMoveWord("true"):
                token = new Token(TokenKind.Boolean, new TextSpan(_tokenStart, _index), boolValue: true);
                break;
            case 'f' when TryMoveWord("false"):
                token = new Token(TokenKind.Boolean, new TextSpan(_tokenStart, _index), boolValue: false);
                break;
            case 'n' when TryMoveWord("null"):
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

        if (_index < _text.Length)
        {
            if (_text[_index] == '+')
            {
                if (!_allowUnaryPlusNumbers)
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.UnaryPlusNumbersNotAllowed);
                }
                _index++;
            }
            else if (_text[_index] == '-')
            {
                _index++;
            }
        }

        if (_index < _text.Length && _text[_index] == '0')
        {
            _index++;

            if (_index < _text.Length && (_text[_index] == 'x' || _text[_index] == 'X'))
            {
                if (!_allowHexadecimalNumbers)
                {
                    throw CreateErrorForCurrentToken(JsoncParseErrorKind.HexadecimalNumbersNotAllowed);
                }

                _index++;

                if (_index >= _text.Length || !IsAsciiHexDigit(_text[_index]))
                {
                    throw CreateErrorForCurrentChar(JsoncParseErrorKind.ExpectedDigit);
                }

                while (_index < _text.Length && IsAsciiHexDigit(_text[_index]))
                {
                    _index++;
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
            if (!_allowBareDecimalPointNumbers)
            {
                throw CreateErrorForCurrentToken(JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed);
            }
        }
        else if (_index < _text.Length && (_text[_index] == 'I' || _text[_index] == 'N'))
        {
            // only reached after a sign, so unlike in Scan there is no word to keep whole
            var word = _text[_index] == 'I' ? "Infinity" : "NaN";
            if (!TryMoveWord(word))
            {
                throw CreateErrorForCurrentChar(JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign);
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
            throw CreateErrorForCurrentChar(JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign);
        }

        if (_index < _text.Length && _text[_index] == '.')
        {
            _index++;

            if (!_allowBareDecimalPointNumbers && (_index >= _text.Length || !IsAsciiDigit(_text[_index])))
            {
                throw CreateErrorForCurrentToken(JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed);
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
                if (IsAsciiWhitespace(c) || c == ':')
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
                if (char.IsWhiteSpace(_text, _index))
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
                if (c is ' ' or '\t' or '\n' or '\r' or '\v' or '\f')
                {
                    _index++;
                    continue;
                }
                break;
            }

            if (c >= 0x80 && char.IsWhiteSpace(_text, _index))
            {
                _index += CharLengthAt(_index);
                continue;
            }

            break;
        }
    }

    private bool TryMoveWord(string word)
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
            if (IsAsciiAlphanumeric(next) || next == '$')
            {
                return false;
            }
            if (next >= 0x80 && char.IsLetterOrDigit(_text, end))
            {
                return false;
            }
        }

        _index = end;
        return true;
    }

    // like TryMoveWord, but also refuses - and _ so keys like Infinity_count or NaN-key scan as one word
    private bool TryMoveWholeWord(string word)
    {
        var end = _index + word.Length;
        if (end < _text.Length && (_text[end] == '-' || _text[end] == '_'))
        {
            return false;
        }
        return TryMoveWord(word);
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
}
