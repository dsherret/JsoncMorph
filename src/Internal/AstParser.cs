namespace JsoncMorph.Internal;

internal sealed class AstParser
{
    private readonly Scanner _scanner;
    private readonly List<Token> _tokens = new();
    private readonly Stack<int> _rangeStartStack = new();
    private readonly bool _allowComments;
    private readonly bool _allowTrailingCommas;
    private readonly bool _allowMissingCommas;
    private readonly bool _allowLooseObjectPropertyNames;
    private readonly int _maxNestingDepth;
    private int _containerDepth;
    private int _lastTokenEnd;

    private AstParser(string text, ParseOptions options)
    {
        _scanner = new Scanner(text, options);
        _allowComments = options.AllowComments;
        _allowTrailingCommas = options.AllowTrailingCommas;
        _allowMissingCommas = options.AllowMissingCommas;
        _allowLooseObjectPropertyNames = options.AllowLooseObjectPropertyNames;
        _maxNestingDepth = options.MaxNestingDepth;
    }

    public static CstRootNode ParseToCst(string text, ParseOptions options)
    {
        var parser = new AstParser(text, options);
        parser.Scan();
        var value = parser.ParseValue();

        if (parser.Scan().HasValue)
        {
            throw parser.CreateError(JsoncParseErrorKind.MultipleRootJsonValues);
        }

        return new CstBuilder(text, parser._tokens).Build(value);
    }

    private Token? Scan()
    {
        var token = ScanHandlingComments();
        _lastTokenEnd = _scanner.TokenEnd;
        if (token.HasValue)
        {
            _tokens.Add(token.Value);
        }
        return token;
    }

    private Token? ScanHandlingComments()
    {
        while (true)
        {
            var token = _scanner.Scan();
            if (token is { Kind: TokenKind.CommentLine or TokenKind.CommentBlock })
            {
                if (!_allowComments)
                {
                    throw CreateError(JsoncParseErrorKind.CommentsNotAllowed);
                }
                _tokens.Add(token.Value);
                continue;
            }
            return token;
        }
    }

    private void StartRange() => _rangeStartStack.Push(_scanner.TokenStart);

    private TextSpan EndRange()
    {
        var start = _rangeStartStack.Pop();
        return new TextSpan(start, _scanner.TokenEnd);
    }

    private TextSpan CurrentTokenSpan() => new(_scanner.TokenStart, _scanner.TokenEnd);

    private JsoncParseException CreateError(JsoncParseErrorKind kind) =>
        _scanner.CreateErrorForCurrentToken(kind);

    private JsoncParseException CreateErrorForCurrentRange(JsoncParseErrorKind kind) =>
        _scanner.CreateErrorForSpan(EndRange(), kind);

    private JsoncParseException CreateErrorForSpan(TextSpan span, JsoncParseErrorKind kind) =>
        _scanner.CreateErrorForSpan(span, kind);

    private AstValue? ParseValue()
    {
        var token = _scanner.CurrentToken;
        if (!token.HasValue)
        {
            return null;
        }

        return token.Value.Kind switch
        {
            TokenKind.OpenBrace => ParseObject(),
            TokenKind.OpenBracket => ParseArray(),
            TokenKind.String => new AstStringLit(CurrentTokenSpan()),
            TokenKind.Boolean => new AstBooleanLit(CurrentTokenSpan(), token.Value.BoolValue),
            TokenKind.Number => new AstNumberLit(CurrentTokenSpan(), token.Value.StringValue!),
            TokenKind.Null => new AstNullKeyword(CurrentTokenSpan()),
            TokenKind.CloseBracket => throw CreateError(JsoncParseErrorKind.UnexpectedCloseBracket),
            TokenKind.CloseBrace => throw CreateError(JsoncParseErrorKind.UnexpectedCloseBrace),
            TokenKind.Comma => throw CreateError(JsoncParseErrorKind.UnexpectedComma),
            TokenKind.Colon => throw CreateError(JsoncParseErrorKind.UnexpectedColon),
            TokenKind.Word => throw CreateError(JsoncParseErrorKind.UnexpectedWord),
            _ => throw CreateError(JsoncParseErrorKind.UnexpectedToken),
        };
    }

    private AstObject ParseObject()
    {
        if (++_containerDepth > _maxNestingDepth)
        {
            throw CreateError(JsoncParseErrorKind.NestingDepthExceeded);
        }

        var properties = new List<AstObjectProp>();
        StartRange();
        Scan();

        while (true)
        {
            var token = _scanner.CurrentToken;
            if (!token.HasValue)
            {
                throw CreateErrorForCurrentRange(JsoncParseErrorKind.UnterminatedObject);
            }

            if (token.Value.Kind == TokenKind.CloseBrace)
            {
                break;
            }

            if (token.Value.Kind == TokenKind.String)
            {
                properties.Add(ParseObjectProperty(isString: true, wordText: null));
            }
            else if (token.Value.AsLoosePropertyName() is { } looseName)
            {
                properties.Add(ParseObjectProperty(isString: false, wordText: looseName));
            }
            else
            {
                throw CreateError(JsoncParseErrorKind.UnexpectedTokenInObject);
            }

            var afterValueEnd = _lastTokenEnd;
            var next = Scan();
            if (next is { Kind: TokenKind.Comma })
            {
                var commaSpan = CurrentTokenSpan();
                var afterComma = Scan();
                if (afterComma is { Kind: TokenKind.CloseBrace } && !_allowTrailingCommas)
                {
                    throw CreateErrorForSpan(commaSpan, JsoncParseErrorKind.TrailingCommasNotAllowed);
                }
            }
            else if (next.HasValue && !_allowMissingCommas &&
                     (next.Value.Kind == TokenKind.String || next.Value.AsLoosePropertyName() is not null))
            {
                throw CreateErrorForSpan(new TextSpan(afterValueEnd, afterValueEnd), JsoncParseErrorKind.ExpectedComma);
            }
        }

        _containerDepth--;
        return new AstObject(EndRange(), properties);
    }

    private AstObjectProp ParseObjectProperty(bool isString, string? wordText)
    {
        StartRange();

        AstValue name;
        if (isString)
        {
            name = new AstStringLit(CurrentTokenSpan());
        }
        else
        {
            if (!_allowLooseObjectPropertyNames)
            {
                throw CreateError(JsoncParseErrorKind.ExpectedStringObjectProperty);
            }
            name = new AstWordLit(CurrentTokenSpan(), wordText!);
        }

        if (Scan() is not { Kind: TokenKind.Colon })
        {
            throw CreateError(JsoncParseErrorKind.ExpectedColonAfterObjectKey);
        }

        Scan();
        var value = ParseValue();
        if (value is null)
        {
            throw CreateError(JsoncParseErrorKind.ExpectedObjectValue);
        }

        return new AstObjectProp(EndRange(), name, value);
    }

    private AstArray ParseArray()
    {
        if (++_containerDepth > _maxNestingDepth)
        {
            throw CreateError(JsoncParseErrorKind.NestingDepthExceeded);
        }

        var elements = new List<AstValue>();
        StartRange();
        Scan();

        while (true)
        {
            var token = _scanner.CurrentToken;
            if (!token.HasValue)
            {
                throw CreateErrorForCurrentRange(JsoncParseErrorKind.UnterminatedArray);
            }

            if (token.Value.Kind == TokenKind.CloseBracket)
            {
                break;
            }

            var value = ParseValue();
            if (value is null)
            {
                throw CreateErrorForCurrentRange(JsoncParseErrorKind.UnterminatedArray);
            }
            elements.Add(value);

            var afterValueEnd = _lastTokenEnd;
            var next = Scan();
            if (next is { Kind: TokenKind.Comma })
            {
                var commaSpan = CurrentTokenSpan();
                var afterComma = Scan();
                if (afterComma is { Kind: TokenKind.CloseBracket } && !_allowTrailingCommas)
                {
                    throw CreateErrorForSpan(commaSpan, JsoncParseErrorKind.TrailingCommasNotAllowed);
                }
            }
            else if (next.HasValue && !_allowMissingCommas && next.Value.IsValueStart())
            {
                throw CreateErrorForSpan(new TextSpan(afterValueEnd, afterValueEnd), JsoncParseErrorKind.ExpectedComma);
            }
        }

        _containerDepth--;
        return new AstArray(EndRange(), elements);
    }

    private abstract class AstValue
    {
        protected AstValue(TextSpan span) => Span = span;
        public TextSpan Span { get; }
    }

    private sealed class AstObject : AstValue
    {
        public AstObject(TextSpan span, List<AstObjectProp> properties) : base(span) => Properties = properties;
        public List<AstObjectProp> Properties { get; }
    }

    private sealed class AstObjectProp : AstValue
    {
        public AstObjectProp(TextSpan span, AstValue name, AstValue value) : base(span)
        {
            Name = name;
            Value = value;
        }
        public AstValue Name { get; }
        public AstValue Value { get; }
    }

    private sealed class AstArray : AstValue
    {
        public AstArray(TextSpan span, List<AstValue> elements) : base(span) => Elements = elements;
        public List<AstValue> Elements { get; }
    }

    private sealed class AstStringLit : AstValue
    {
        public AstStringLit(TextSpan span) : base(span) { }
    }

    private sealed class AstWordLit : AstValue
    {
        public AstWordLit(TextSpan span, string value) : base(span) => Value = value;
        public string Value { get; }
    }

    private sealed class AstNumberLit : AstValue
    {
        public AstNumberLit(TextSpan span, string value) : base(span) => Value = value;
        public string Value { get; }
    }

    private sealed class AstBooleanLit : AstValue
    {
        public AstBooleanLit(TextSpan span, bool value) : base(span) => Value = value;
        public bool Value { get; }
    }

    private sealed class AstNullKeyword : AstValue
    {
        public AstNullKeyword(TextSpan span) : base(span) { }
    }

    private sealed class CstBuilder
    {
        private readonly string _text;
        private readonly List<Token> _tokens;
        private int _tokenIndex;

        public CstBuilder(string text, List<Token> tokens)
        {
            _text = text;
            _tokens = tokens;
        }

        public CstRootNode Build(AstValue? astValue)
        {
            var root = new CstRootNode();
            if (astValue is not null)
            {
                ScanFromTo(root, 0, astValue.Span.Start);
                BuildValue(root, astValue);
                ScanFromTo(root, astValue.Span.End, _text.Length);
            }
            else
            {
                ScanFromTo(root, 0, _text.Length);
            }
            return root;
        }

        private void ScanFromTo(CstContainerNode container, int from, int to)
        {
            if (from == to)
            {
                return;
            }

            var lastFrom = from;
            while (_tokenIndex < _tokens.Count)
            {
                var token = _tokens[_tokenIndex];
                if (token.Span.End <= from)
                {
                    _tokenIndex++;
                }
                else if (token.Span.Start < to)
                {
                    if (token.Span.Start > lastFrom)
                    {
                        BuildWhitespace(container, lastFrom, token.Span.Start);
                    }

                    _tokenIndex++;
                    switch (token.Kind)
                    {
                        case TokenKind.OpenBrace:
                        case TokenKind.CloseBrace:
                        case TokenKind.OpenBracket:
                        case TokenKind.CloseBracket:
                        case TokenKind.Comma:
                        case TokenKind.Colon:
                            container.RawAppendChild(new CstToken(token.PunctuationChar()));
                            break;
                        case TokenKind.CommentLine:
                        case TokenKind.CommentBlock:
                            container.RawAppendChild(new CstComment(_text.Substring(token.Span.Start, token.Span.Length)));
                            break;
                        default:
                            throw new InvalidOperationException(
                                $"Unexpected token {token.Kind} while building CST from {from} to {to}.");
                    }

                    lastFrom = token.Span.End;
                }
                else
                {
                    break;
                }
            }

            if (lastFrom < to)
            {
                BuildWhitespace(container, lastFrom, to);
            }
        }

        private void BuildValue(CstContainerNode container, AstValue astValue)
        {
            switch (astValue)
            {
                case AstStringLit str:
                    container.RawAppendChild(new CstStringLit(_text.Substring(str.Span.Start, str.Span.Length)));
                    break;
                case AstNumberLit num:
                    container.RawAppendChild(new CstNumberLit(num.Value));
                    break;
                case AstBooleanLit b:
                    container.RawAppendChild(new CstBooleanLit(b.Value));
                    break;
                case AstNullKeyword:
                    container.RawAppendChild(new CstNullKeyword());
                    break;
                case AstObject obj:
                    container.RawAppendChild(BuildObject(obj));
                    break;
                case AstArray arr:
                    container.RawAppendChild(BuildArray(arr));
                    break;
                default:
                    throw new InvalidOperationException($"Unexpected AST node {astValue.GetType().Name}.");
            }
        }

        private CstObject BuildObject(AstObject astObject)
        {
            var container = new CstObject();
            var lastEnd = astObject.Span.Start;
            foreach (var prop in astObject.Properties)
            {
                ScanFromTo(container, lastEnd, prop.Span.Start);
                lastEnd = prop.Span.End;
                container.RawAppendChild(BuildObjectProp(prop));
            }
            ScanFromTo(container, lastEnd, astObject.Span.End);
            return container;
        }

        private CstObjectProp BuildObjectProp(AstObjectProp prop)
        {
            var container = new CstObjectProp();
            if (prop.Name is AstStringLit str)
            {
                container.RawAppendChild(new CstStringLit(_text.Substring(str.Span.Start, str.Span.Length)));
            }
            else if (prop.Name is AstWordLit word)
            {
                container.RawAppendChild(new CstWordLit(word.Value));
            }

            ScanFromTo(container, prop.Name.Span.End, prop.Value.Span.Start);
            BuildValue(container, prop.Value);
            return container;
        }

        private CstArray BuildArray(AstArray astArray)
        {
            var container = new CstArray();
            var lastEnd = astArray.Span.Start;
            foreach (var element in astArray.Elements)
            {
                ScanFromTo(container, lastEnd, element.Span.Start);
                BuildValue(container, element);
                lastEnd = element.Span.End;
            }
            ScanFromTo(container, lastEnd, astArray.Span.End);
            return container;
        }

        private void BuildWhitespace(CstContainerNode container, int from, int to)
        {
            if (from >= to)
            {
                return;
            }

            var lastStart = from;
            for (var i = from; i < to; i++)
            {
                var c = _text[i];
                if (c == '\r' && i + 1 < to && _text[i + 1] == '\n')
                {
                    if (i > lastStart)
                    {
                        container.RawAppendChild(new CstWhitespace(_text.Substring(lastStart, i - lastStart)));
                    }
                    container.RawAppendChild(new CstNewline(CstNewlineKind.CarriageReturnLineFeed));
                    i++;
                    lastStart = i + 1;
                }
                else if (c == '\r')
                {
                    if (i > lastStart)
                    {
                        container.RawAppendChild(new CstWhitespace(_text.Substring(lastStart, i - lastStart)));
                    }
                    container.RawAppendChild(new CstNewline(CstNewlineKind.CarriageReturn));
                    lastStart = i + 1;
                }
                else if (c == '\n')
                {
                    if (i > lastStart)
                    {
                        container.RawAppendChild(new CstWhitespace(_text.Substring(lastStart, i - lastStart)));
                    }
                    container.RawAppendChild(new CstNewline(CstNewlineKind.LineFeed));
                    lastStart = i + 1;
                }
            }

            if (lastStart < to)
            {
                container.RawAppendChild(new CstWhitespace(_text.Substring(lastStart, to - lastStart)));
            }
        }
    }
}
