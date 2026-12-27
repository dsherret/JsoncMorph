namespace JsoncMorph.Internal;

internal sealed class AstParser
{
    private readonly Scanner _scanner;
    private readonly List<Token> _tokens = new();
    private readonly bool _allowComments;
    private readonly bool _allowTrailingCommas;
    private readonly bool _allowMissingCommas;
    private readonly bool _allowLooseObjectPropertyNames;
    private readonly int _maxNestingDepth;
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
        var value = parser.ParseRootValue();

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

    private TextSpan CurrentTokenSpan() => new(_scanner.TokenStart, _scanner.TokenEnd);

    private JsoncParseException CreateError(JsoncParseErrorKind kind) =>
        _scanner.CreateErrorForCurrentToken(kind);

    private JsoncParseException CreateErrorForSpan(TextSpan span, JsoncParseErrorKind kind) =>
        _scanner.CreateErrorForSpan(span, kind);

    private AstValue? ParseRootValue()
    {
        if (!_scanner.CurrentToken.HasValue)
        {
            return null;
        }

        var stack = new Stack<ParseFrame>();
        var current = TryBeginOrParseValue(stack);
        if (current is not null)
        {
            return current;
        }

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.IsObject)
            {
                while (true)
                {
                    var token = _scanner.CurrentToken;
                    if (!token.HasValue)
                    {
                        throw CreateErrorForSpan(new TextSpan(frame.StartPos, _scanner.TokenEnd), JsoncParseErrorKind.UnterminatedObject);
                    }

                    if (token.Value.Kind == TokenKind.CloseBrace)
                    {
                        var completed = new AstObject(new TextSpan(frame.StartPos, _scanner.TokenEnd), frame.Properties!);
                        if (CompleteValue(stack, completed, out var rootValue))
                        {
                            return rootValue;
                        }
                        break;
                    }

                    var propStart = _scanner.TokenStart;
                    AstValue name;
                    if (token.Value.Kind == TokenKind.String)
                    {
                        name = new AstStringLit(CurrentTokenSpan());
                    }
                    else if (token.Value.AsLoosePropertyName() is { } looseName)
                    {
                        if (!_allowLooseObjectPropertyNames)
                        {
                            throw CreateError(JsoncParseErrorKind.ExpectedStringObjectProperty);
                        }
                        name = new AstWordLit(CurrentTokenSpan(), looseName);
                    }
                    else
                    {
                        throw CreateError(JsoncParseErrorKind.UnexpectedTokenInObject);
                    }

                    if (Scan() is not { Kind: TokenKind.Colon })
                    {
                        throw CreateError(JsoncParseErrorKind.ExpectedColonAfterObjectKey);
                    }

                    Scan();
                    if (!_scanner.CurrentToken.HasValue)
                    {
                        throw CreateError(JsoncParseErrorKind.ExpectedObjectValue);
                    }

                    frame.PendingPropStart = propStart;
                    frame.PendingPropName = name;
                    stack.Push(frame);

                    var value = TryBeginOrParseValue(stack);
                    if (value is null)
                    {
                        // pushed a child container onto stack
                        break;
                    }

                    frame = stack.Pop();
                    frame.Properties!.Add(new AstObjectProp(new TextSpan(frame.PendingPropStart, value.Span.End), frame.PendingPropName!, value));
                    frame.PendingPropName = null;
                    AdvanceAfterObjectProperty();
                }
            }
            else
            {
                while (true)
                {
                    var token = _scanner.CurrentToken;
                    if (!token.HasValue)
                    {
                        throw CreateErrorForSpan(new TextSpan(frame.StartPos, _scanner.TokenEnd), JsoncParseErrorKind.UnterminatedArray);
                    }

                    if (token.Value.Kind == TokenKind.CloseBracket)
                    {
                        var completed = new AstArray(new TextSpan(frame.StartPos, _scanner.TokenEnd), frame.Elements!);
                        if (CompleteValue(stack, completed, out var rootValue))
                        {
                            return rootValue;
                        }
                        break;
                    }

                    stack.Push(frame);
                    var value = TryBeginOrParseValue(stack);
                    if (value is null)
                    {
                        // pushed a child container onto stack
                        break;
                    }

                    frame = stack.Pop();
                    frame.Elements!.Add(value);
                    AdvanceAfterArrayElement();
                }
            }
        }

        return null;
    }

    private AstValue? TryBeginOrParseValue(Stack<ParseFrame> stack)
    {
        var token = _scanner.CurrentToken!.Value;
        switch (token.Kind)
        {
            case TokenKind.OpenBrace:
                if (stack.Count + 1 > _maxNestingDepth)
                {
                    throw CreateError(JsoncParseErrorKind.NestingDepthExceeded);
                }
                stack.Push(ParseFrame.ForObject(_scanner.TokenStart));
                Scan();
                return null;
            case TokenKind.OpenBracket:
                if (stack.Count + 1 > _maxNestingDepth)
                {
                    throw CreateError(JsoncParseErrorKind.NestingDepthExceeded);
                }
                stack.Push(ParseFrame.ForArray(_scanner.TokenStart));
                Scan();
                return null;
            case TokenKind.String:
                return new AstStringLit(CurrentTokenSpan());
            case TokenKind.Boolean:
                return new AstBooleanLit(CurrentTokenSpan(), token.BoolValue);
            case TokenKind.Number:
                return new AstNumberLit(CurrentTokenSpan(), token.StringValue!);
            case TokenKind.Null:
                return new AstNullKeyword(CurrentTokenSpan());
            case TokenKind.CloseBracket:
                throw CreateError(JsoncParseErrorKind.UnexpectedCloseBracket);
            case TokenKind.CloseBrace:
                throw CreateError(JsoncParseErrorKind.UnexpectedCloseBrace);
            case TokenKind.Comma:
                throw CreateError(JsoncParseErrorKind.UnexpectedComma);
            case TokenKind.Colon:
                throw CreateError(JsoncParseErrorKind.UnexpectedColon);
            case TokenKind.Word:
                throw CreateError(JsoncParseErrorKind.UnexpectedWord);
            default:
                throw CreateError(JsoncParseErrorKind.UnexpectedToken);
        }
    }

    private bool CompleteValue(Stack<ParseFrame> stack, AstValue completed, out AstValue? rootValue)
    {
        if (stack.Count == 0)
        {
            rootValue = completed;
            return true;
        }

        var parent = stack.Pop();
        if (parent.IsObject)
        {
            parent.Properties!.Add(new AstObjectProp(new TextSpan(parent.PendingPropStart, completed.Span.End), parent.PendingPropName!, completed));
            parent.PendingPropName = null;
            AdvanceAfterObjectProperty();
        }
        else
        {
            parent.Elements!.Add(completed);
            AdvanceAfterArrayElement();
        }

        stack.Push(parent);
        rootValue = null;
        return false;
    }

    private void AdvanceAfterObjectProperty()
    {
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

    private void AdvanceAfterArrayElement()
    {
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

    private struct ParseFrame
    {
        public bool IsObject;
        public int StartPos;
        public List<AstObjectProp>? Properties;
        public List<AstValue>? Elements;
        public int PendingPropStart;
        public AstValue? PendingPropName;

        public static ParseFrame ForObject(int startPos) => new()
        {
            IsObject = true,
            StartPos = startPos,
            Properties = new List<AstObjectProp>(),
        };

        public static ParseFrame ForArray(int startPos) => new()
        {
            IsObject = false,
            StartPos = startPos,
            Elements = new List<AstValue>(),
        };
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
                BuildValueIterative(root, astValue);
                ScanFromTo(root, astValue.Span.End, _text.Length);
            }
            else
            {
                ScanFromTo(root, 0, _text.Length);
            }
            return root;
        }

        private void BuildValueIterative(CstContainerNode rootParent, AstValue rootAstValue)
        {
            var stack = new Stack<BuildFrame>();
            EmitOrPushValue(rootParent, rootAstValue, stack);

            while (stack.Count > 0)
            {
                var frame = stack.Pop();
                if (frame.IsObject)
                {
                    var astObj = (AstObject)frame.AstNode;
                    var container = (CstObject)frame.Container;
                    var pushedChild = false;

                    while (frame.Index < astObj.Properties.Count)
                    {
                        var prop = astObj.Properties[frame.Index++];
                        ScanFromTo(container, frame.LastEnd, prop.Span.Start);
                        frame.LastEnd = prop.Span.End;

                        var propContainer = new CstObjectProp();
                        container.RawAppendChild(propContainer);

                        if (prop.Name is AstStringLit str)
                        {
                            propContainer.RawAppendChild(new CstStringLit(_text.Substring(str.Span.Start, str.Span.Length)));
                        }
                        else if (prop.Name is AstWordLit word)
                        {
                            propContainer.RawAppendChild(new CstWordLit(word.Value));
                        }

                        ScanFromTo(propContainer, prop.Name.Span.End, prop.Value.Span.Start);

                        if (prop.Value is AstObject or AstArray)
                        {
                            stack.Push(frame);
                            EmitOrPushValue(propContainer, prop.Value, stack);
                            pushedChild = true;
                            break;
                        }

                        EmitLeafValue(propContainer, prop.Value);
                    }

                    if (!pushedChild)
                    {
                        ScanFromTo(container, frame.LastEnd, astObj.Span.End);
                    }
                }
                else
                {
                    var astArr = (AstArray)frame.AstNode;
                    var container = (CstArray)frame.Container;
                    var pushedChild = false;

                    while (frame.Index < astArr.Elements.Count)
                    {
                        var element = astArr.Elements[frame.Index++];
                        ScanFromTo(container, frame.LastEnd, element.Span.Start);
                        frame.LastEnd = element.Span.End;

                        if (element is AstObject or AstArray)
                        {
                            stack.Push(frame);
                            EmitOrPushValue(container, element, stack);
                            pushedChild = true;
                            break;
                        }

                        EmitLeafValue(container, element);
                    }

                    if (!pushedChild)
                    {
                        ScanFromTo(container, frame.LastEnd, astArr.Span.End);
                    }
                }
            }
        }

        private void EmitOrPushValue(CstContainerNode parent, AstValue astValue, Stack<BuildFrame> stack)
        {
            if (astValue is AstObject obj)
            {
                var container = new CstObject();
                parent.RawAppendChild(container);
                stack.Push(new BuildFrame(container, obj, isObject: true, obj.Span.Start));
            }
            else if (astValue is AstArray arr)
            {
                var container = new CstArray();
                parent.RawAppendChild(container);
                stack.Push(new BuildFrame(container, arr, isObject: false, arr.Span.Start));
            }
            else
            {
                EmitLeafValue(parent, astValue);
            }
        }

        private void EmitLeafValue(CstContainerNode container, AstValue astValue)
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
                default:
                    throw new InvalidOperationException($"Unexpected AST node {astValue.GetType().Name}.");
            }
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

        private void BuildWhitespace(CstContainerNode container, int from, int to)
        {
            if (from >= to)
            {
                return;
            }

            // emit a leading BOM separately so horizontal whitespace/indent logic can preserve it cleanly
            if (from == 0 && container is CstRootNode && _text[0] == '\uFEFF')
            {
                container.RawAppendChild(new CstWhitespace("\uFEFF"));
                from = 1;
                if (from >= to)
                {
                    return;
                }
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

        private struct BuildFrame
        {
            public BuildFrame(CstContainerNode container, AstValue astNode, bool isObject, int lastEnd)
            {
                Container = container;
                AstNode = astNode;
                IsObject = isObject;
                LastEnd = lastEnd;
                Index = 0;
            }

            public CstContainerNode Container;
            public AstValue AstNode;
            public bool IsObject;
            public int LastEnd;
            public int Index;
        }
    }
}
