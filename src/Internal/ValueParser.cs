using System.Runtime.CompilerServices;

namespace JsoncMorph.Internal;

internal sealed class ValueParser
{
    private readonly string _text;
    private readonly bool _allowComments;
    private readonly bool _allowTrailingCommas;
    private readonly bool _allowMissingCommas;
    private readonly bool _allowLooseObjectPropertyNames;
    private readonly bool _allowSingleQuotedStrings;
    private readonly bool _allowHexadecimalNumbers;
    private readonly bool _allowUnaryPlusNumbers;
    private readonly bool _allowBareDecimalPointNumbers;
    private readonly bool _allowNonFiniteNumbers;
    private readonly bool _allowExtendedStringEscapes;
    private readonly int _maxNestingDepth;

    private readonly List<KeyValuePair<string, JsoncValue>> _propScratch = new();
    private readonly List<JsoncValue> _elemScratch = new();
    private int _index;
    private NegNumLookaheadCache _negNumCache = NegNumLookaheadCache.Create();

    private ValueParser(string text, ParseOptions options)
    {
        _text = text;
        _allowComments = options.AllowComments;
        _allowTrailingCommas = options.AllowTrailingCommas;
        _allowMissingCommas = options.AllowMissingCommas;
        _allowLooseObjectPropertyNames = options.AllowLooseObjectPropertyNames;
        _allowSingleQuotedStrings = options.AllowSingleQuotedStrings;
        _allowHexadecimalNumbers = options.AllowHexadecimalNumbers;
        _allowUnaryPlusNumbers = options.AllowUnaryPlusNumbers;
        _allowBareDecimalPointNumbers = options.AllowBareDecimalPointNumbers;
        _allowNonFiniteNumbers = options.AllowNonFiniteNumbers;
        _allowExtendedStringEscapes = options.AllowExtendedStringEscapes;
        _maxNestingDepth = options.MaxNestingDepth;
    }

    public static JsoncValue? Parse(string text, ParseOptions options)
    {
        var parser = new ValueParser(text, options);
        var value = parser.ParseRoot();

        var trailing = Scanner.SkipTrivia(text, parser._index, parser._allowComments);
        if (trailing < text.Length)
        {
            parser.ThrowMultipleRootValues(trailing);
        }

        return value;
    }

    private JsoncValue? ParseRoot()
    {
        var text = _text;
        var len = text.Length;
        var i = Scanner.SkipTrivia(text, 0, _allowComments);
        if (i >= len)
        {
            _index = i;
            return null;
        }

        var stack = new Stack<ContainerFrame>();
        if (TryParseScalarOrEmptyContainer(i, stack, out var rootValue, out i))
        {
            _index = i;
            return rootValue;
        }

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.IsObject)
            {
                while (true)
                {
                    i = Scanner.SkipTrivia(text, i, _allowComments);
                    if (i >= len)
                    {
                        Scanner.ThrowSpanError(text, frame.StartPos, len, JsoncParseErrorKind.UnterminatedObject);
                    }

                    var c = text[i];
                    if (c == '}')
                    {
                        i++;
                        var obj = MaterializeObject(frame.ScratchStart);
                        if (CompleteContainer(stack, obj, ref i, out var completedRoot))
                        {
                            _index = i;
                            return completedRoot;
                        }
                        break;
                    }

                    var propName = ParseObjectPropertyName(i, out i);

                    i = Scanner.SkipTrivia(text, i, _allowComments);
                    if (i >= len || text[i] != ':')
                    {
                        ThrowExpectedColonError(i);
                    }
                    i++;

                    i = Scanner.SkipTrivia(text, i, _allowComments);
                    if (i >= len)
                    {
                        Scanner.ThrowSpanError(text, len, len, JsoncParseErrorKind.ExpectedObjectValue);
                    }

                    frame.PendingPropName = propName;
                    stack.Push(frame);

                    if (!TryParseScalarOrEmptyContainer(i, stack, out var propVal, out i))
                    {
                        // pushed a child container onto stack
                        break;
                    }

                    frame = stack.Pop();
                    _propScratch.Add(new KeyValuePair<string, JsoncValue>(frame.PendingPropName!, propVal));
                    frame.PendingPropName = null;
                    i = AdvanceAfterObjectProperty(i);
                }
            }
            else
            {
                while (true)
                {
                    i = Scanner.SkipTrivia(text, i, _allowComments);
                    if (i >= len)
                    {
                        Scanner.ThrowSpanError(text, frame.StartPos, len, JsoncParseErrorKind.UnterminatedArray);
                    }

                    if (text[i] == ']')
                    {
                        i++;
                        var arr = MaterializeArray(frame.ScratchStart);
                        if (CompleteContainer(stack, arr, ref i, out var completedRoot))
                        {
                            _index = i;
                            return completedRoot;
                        }
                        break;
                    }

                    stack.Push(frame);
                    if (!TryParseScalarOrEmptyContainer(i, stack, out var elemVal, out i))
                    {
                        // pushed a child container onto stack
                        break;
                    }

                    frame = stack.Pop();
                    _elemScratch.Add(elemVal);
                    i = AdvanceAfterArrayElement(i);
                }
            }
        }

        _index = i;
        return null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryParseScalarOrEmptyContainer(
        int i,
        Stack<ContainerFrame> stack,
        out JsoncValue value,
        out int nextIndex)
    {
        var text = _text;
        var len = text.Length;
        var c = text[i];

        switch (c)
        {
            case '"':
                value = JsoncValue.CreateString(StringCodec.DecodeString(text, i, _allowExtendedStringEscapes, out nextIndex));
                return true;

            case '{':
            {
                if (stack.Count + 1 > _maxNestingDepth)
                {
                    Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.NestingDepthExceeded);
                }
                var afterOpen = Scanner.SkipTrivia(text, i + 1, _allowComments);
                if (afterOpen < len && text[afterOpen] == '}')
                {
                    value = JsoncValue.EmptyObject;
                    nextIndex = afterOpen + 1;
                    return true;
                }
                stack.Push(new ContainerFrame(isObject: true, startPos: i, scratchStart: _propScratch.Count));
                value = null!;
                nextIndex = afterOpen;
                return false;
            }

            case '[':
            {
                if (stack.Count + 1 > _maxNestingDepth)
                {
                    Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.NestingDepthExceeded);
                }
                var afterOpen = Scanner.SkipTrivia(text, i + 1, _allowComments);
                if (afterOpen < len && text[afterOpen] == ']')
                {
                    value = JsoncValue.EmptyArray;
                    nextIndex = afterOpen + 1;
                    return true;
                }
                stack.Push(new ContainerFrame(isObject: false, startPos: i, scratchStart: _elemScratch.Count));
                value = null!;
                nextIndex = afterOpen;
                return false;
            }

            case '-':
            case '+':
            case >= '0' and <= '9':
                return ParseNumberValue(i, out value, out nextIndex);

            case 't' when Scanner.TryMatchKeyword(text, i, "true", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                value = JsoncValue.True;
                return true;

            case 'f' when Scanner.TryMatchKeyword(text, i, "false", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                value = JsoncValue.False;
                return true;

            case 'n' when Scanner.TryMatchKeyword(text, i, "null", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                value = JsoncValue.Null;
                return true;

            case '\'':
                if (!_allowSingleQuotedStrings)
                {
                    Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
                }
                value = JsoncValue.CreateString(StringCodec.DecodeString(text, i, _allowExtendedStringEscapes, out nextIndex));
                return true;

            case '.' when i + 1 < len && Scanner.IsAsciiDigit(text[i + 1]):
                return ParseNumberValue(i, out value, out nextIndex);

            case 'I' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "Infinity", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                value = JsoncValue.CreateNumberUnchecked("Infinity");
                return true;

            case 'N' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "NaN", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                value = JsoncValue.CreateNumberUnchecked("NaN");
                return true;

            default:
                ThrowUnexpectedValueToken(i);
                value = null!;
                nextIndex = i;
                return true;
        }
    }

    private bool ParseNumberValue(int start, out JsoncValue value, out int nextIndex)
    {
        nextIndex = Scanner.ScanNumberEnd(
            _text,
            start,
            _allowUnaryPlusNumbers,
            _allowHexadecimalNumbers,
            _allowBareDecimalPointNumbers,
            _allowNonFiniteNumbers,
            ref _negNumCache);
        value = JsoncValue.CreateNumberUnchecked(_text.Substring(start, nextIndex - start));
        return true;
    }

    private string ParseObjectPropertyName(int i, out int nextIndex)
    {
        var text = _text;
        var c = text[i];

        if (c == '"')
        {
            return StringCodec.DecodeString(text, i, _allowExtendedStringEscapes, out nextIndex);
        }

        if (c == '\'')
        {
            if (!_allowSingleQuotedStrings)
            {
                Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
            }
            return StringCodec.DecodeString(text, i, _allowExtendedStringEscapes, out nextIndex);
        }

        return ParseLooseObjectPropertyName(i, out nextIndex);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private string ParseLooseObjectPropertyName(int i, out int nextIndex)
    {
        var text = _text;
        var len = text.Length;
        var c = text[i];

        if (c is '{' or '}' or '[' or ']' or ',' or ':')
        {
            Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.UnexpectedTokenInObject);
        }

        if (c == '/')
        {
            // comments were already skipped, so a bare '/' is an unexpected token
            Scanner.ThrowCharError(text, i, JsoncParseErrorKind.UnexpectedToken);
        }

        string name;
        if (c is '-' or '+' or (>= '0' and <= '9') || (c == '.' && i + 1 < len && Scanner.IsAsciiDigit(text[i + 1])))
        {
            nextIndex = Scanner.ScanNumberEnd(
                text,
                i,
                _allowUnaryPlusNumbers,
                _allowHexadecimalNumbers,
                _allowBareDecimalPointNumbers,
                _allowNonFiniteNumbers,
                ref _negNumCache);
            name = text.Substring(i, nextIndex - i);
        }
        else if (c == 'I' && _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "Infinity", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
            name = "Infinity";
        }
        else if (c == 'N' && _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "NaN", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
            name = "NaN";
        }
        else if (c == 't' && Scanner.TryMatchKeyword(text, i, "true", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
            name = "true";
        }
        else if (c == 'f' && Scanner.TryMatchKeyword(text, i, "false", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
            name = "false";
        }
        else if (c == 'n' && Scanner.TryMatchKeyword(text, i, "null", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
            name = "null";
        }
        else
        {
            nextIndex = Scanner.ScanWordEnd(text, i);
            name = text.Substring(i, nextIndex - i);
        }

        if (!_allowLooseObjectPropertyNames)
        {
            Scanner.ThrowSpanError(text, i, nextIndex, JsoncParseErrorKind.ExpectedStringObjectProperty);
        }

        return name;
    }

    private bool CompleteContainer(
        Stack<ContainerFrame> stack,
        JsoncValue completed,
        ref int i,
        out JsoncValue? completedRoot)
    {
        if (stack.Count == 0)
        {
            completedRoot = completed;
            return true;
        }

        var parent = stack.Pop();
        if (parent.IsObject)
        {
            _propScratch.Add(new KeyValuePair<string, JsoncValue>(parent.PendingPropName!, completed));
            parent.PendingPropName = null;
            i = AdvanceAfterObjectProperty(i);
        }
        else
        {
            _elemScratch.Add(completed);
            i = AdvanceAfterArrayElement(i);
        }

        stack.Push(parent);
        completedRoot = null;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AdvanceAfterObjectProperty(int afterValueEnd)
    {
        var text = _text;
        var len = text.Length;
        var i = Scanner.SkipTrivia(text, afterValueEnd, _allowComments);
        if (i >= len)
        {
            return i;
        }

        var c = text[i];
        if (c == ',')
        {
            var commaStart = i;
            i = Scanner.SkipTrivia(text, i + 1, _allowComments);
            if (i < len && text[i] == '}' && !_allowTrailingCommas)
            {
                Scanner.ThrowSpanError(text, commaStart, commaStart + 1, JsoncParseErrorKind.TrailingCommasNotAllowed);
            }
            return i;
        }

        if (c != '}' && !_allowMissingCommas)
        {
            ValidateMissingObjectComma(afterValueEnd, i);
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AdvanceAfterArrayElement(int afterValueEnd)
    {
        var text = _text;
        var len = text.Length;
        var i = Scanner.SkipTrivia(text, afterValueEnd, _allowComments);
        if (i >= len)
        {
            return i;
        }

        var c = text[i];
        if (c == ',')
        {
            var commaStart = i;
            i = Scanner.SkipTrivia(text, i + 1, _allowComments);
            if (i < len && text[i] == ']' && !_allowTrailingCommas)
            {
                Scanner.ThrowSpanError(text, commaStart, commaStart + 1, JsoncParseErrorKind.TrailingCommasNotAllowed);
            }
            return i;
        }

        if (c != ']' && !_allowMissingCommas)
        {
            ValidateMissingArrayComma(afterValueEnd, i);
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ValidateMissingObjectComma(int afterValueEnd, int nextTokenStart)
    {
        // scan the next token first so lexical errors surface before ExpectedComma, matching AstParser
        var kind = ScanTokenKindForValidation(nextTokenStart, out _);
        if (kind is TokenKind.String or TokenKind.Word or TokenKind.Number or TokenKind.Boolean or TokenKind.Null)
        {
            Scanner.ThrowSpanError(_text, afterValueEnd, afterValueEnd, JsoncParseErrorKind.ExpectedComma);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ValidateMissingArrayComma(int afterValueEnd, int nextTokenStart)
    {
        var kind = ScanTokenKindForValidation(nextTokenStart, out _);
        if (kind is TokenKind.OpenBrace or TokenKind.OpenBracket or TokenKind.String or TokenKind.Boolean or TokenKind.Number or TokenKind.Null)
        {
            Scanner.ThrowSpanError(_text, afterValueEnd, afterValueEnd, JsoncParseErrorKind.ExpectedComma);
        }
    }

    private TokenKind ScanTokenKindForValidation(int start, out int end)
    {
        var text = _text;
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
                end = StringCodec.ScanStringEnd(text, start, _allowExtendedStringEscapes, out _);
                return TokenKind.String;
            case '\'':
                if (!_allowSingleQuotedStrings)
                {
                    Scanner.ThrowSpanError(text, start, start + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
                }
                end = StringCodec.ScanStringEnd(text, start, _allowExtendedStringEscapes, out _);
                return TokenKind.String;
            case '-':
            case '+':
            case >= '0' and <= '9':
                end = Scanner.ScanNumberEnd(text, start, _allowUnaryPlusNumbers, _allowHexadecimalNumbers, _allowBareDecimalPointNumbers, _allowNonFiniteNumbers, ref _negNumCache);
                return TokenKind.Number;
            case '.' when start + 1 < len && Scanner.IsAsciiDigit(text[start + 1]):
                end = Scanner.ScanNumberEnd(text, start, _allowUnaryPlusNumbers, _allowHexadecimalNumbers, _allowBareDecimalPointNumbers, _allowNonFiniteNumbers, ref _negNumCache);
                return TokenKind.Number;
            case 'I' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, start, "Infinity", _allowNonFiniteNumbers, ref _negNumCache, out end):
                return TokenKind.Number;
            case 'N' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, start, "NaN", _allowNonFiniteNumbers, ref _negNumCache, out end):
                return TokenKind.Number;
            case 't' when Scanner.TryMatchKeyword(text, start, "true", _allowNonFiniteNumbers, ref _negNumCache, out end):
                return TokenKind.Boolean;
            case 'f' when Scanner.TryMatchKeyword(text, start, "false", _allowNonFiniteNumbers, ref _negNumCache, out end):
                return TokenKind.Boolean;
            case 'n' when Scanner.TryMatchKeyword(text, start, "null", _allowNonFiniteNumbers, ref _negNumCache, out end):
                return TokenKind.Null;
            default:
                end = Scanner.ScanWordEnd(text, start);
                return TokenKind.Word;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ThrowExpectedColonError(int i)
    {
        if (i >= _text.Length)
        {
            Scanner.ThrowSpanError(_text, _text.Length, _text.Length, JsoncParseErrorKind.ExpectedColonAfterObjectKey);
        }

        ScanTokenKindForValidation(i, out var end);
        Scanner.ThrowSpanError(_text, i, end, JsoncParseErrorKind.ExpectedColonAfterObjectKey);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ThrowUnexpectedValueToken(int i)
    {
        var kind = ScanTokenKindForValidation(i, out var end);
        var errorKind = kind switch
        {
            TokenKind.CloseBracket => JsoncParseErrorKind.UnexpectedCloseBracket,
            TokenKind.CloseBrace => JsoncParseErrorKind.UnexpectedCloseBrace,
            TokenKind.Comma => JsoncParseErrorKind.UnexpectedComma,
            TokenKind.Colon => JsoncParseErrorKind.UnexpectedColon,
            TokenKind.Word => JsoncParseErrorKind.UnexpectedWord,
            _ => JsoncParseErrorKind.UnexpectedToken,
        };
        Scanner.ThrowSpanError(_text, i, end, errorKind);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ThrowMultipleRootValues(int i)
    {
        ScanTokenKindForValidation(i, out var end);
        Scanner.ThrowSpanError(_text, i, end, JsoncParseErrorKind.MultipleRootJsonValues);
    }

    private JsoncValue MaterializeObject(int scratchStart)
    {
        var count = _propScratch.Count - scratchStart;
        if (count == 0)
        {
            return JsoncValue.EmptyObject;
        }

        var props = new KeyValuePair<string, JsoncValue>[count];
        _propScratch.CopyTo(scratchStart, props, 0, count);
        _propScratch.RemoveRange(scratchStart, count);
        return JsoncValue.CreateObjectFromOwned(props);
    }

    private JsoncValue MaterializeArray(int scratchStart)
    {
        var count = _elemScratch.Count - scratchStart;
        if (count == 0)
        {
            return JsoncValue.EmptyArray;
        }

        var items = new JsoncValue[count];
        _elemScratch.CopyTo(scratchStart, items, 0, count);
        _elemScratch.RemoveRange(scratchStart, count);
        return JsoncValue.CreateArrayFromOwned(items);
    }

    private struct ContainerFrame
    {
        public ContainerFrame(bool isObject, int startPos, int scratchStart)
        {
            IsObject = isObject;
            StartPos = startPos;
            ScratchStart = scratchStart;
            PendingPropName = null;
        }

        public bool IsObject;
        public int StartPos;
        public int ScratchStart;
        public string? PendingPropName;
    }
}
