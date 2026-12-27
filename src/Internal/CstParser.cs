using System.Runtime.CompilerServices;
#if NET8_0_OR_GREATER
using System.Runtime.InteropServices;
#endif

namespace JsoncMorph.Internal;

internal sealed class CstParser
{
    private readonly string _text;
    private readonly ParseOptions _options;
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

    private readonly List<CstNode> _childrenScratch = new(32);
    private NegNumLookaheadCache _negNumCache = NegNumLookaheadCache.Create();

    private CstParser(string text, ParseOptions options)
    {
        _text = text;
        _options = options;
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

    public static CstRootNode Parse(string text, ParseOptions options) =>
        new CstParser(text, options).ParseRoot();

    private CstRootNode ParseRoot()
    {
        var text = _text;
        var len = text.Length;
        var root = new CstRootNode();
        var rootScratchStart = _childrenScratch.Count;

        var i = EmitTrivia(0, isRoot: true);
        if (i >= len)
        {
            FinalizeContainerChildren(root, rootScratchStart);
            return root;
        }

        var stack = new Stack<ContainerFrame>();
        if (!TryEmitScalarOrPushContainer(i, stack, out i))
        {
            while (stack.Count > 0)
            {
                var frame = stack.Pop();
                if (frame.IsObject)
                {
                    while (true)
                    {
                        i = EmitTrivia(i, isRoot: false);
                        if (i >= len)
                        {
                            Scanner.ThrowSpanError(text, frame.StartPos, len, JsoncParseErrorKind.UnterminatedObject);
                        }

                        if (text[i] == '}')
                        {
                            _childrenScratch.Add(new CstToken('}'));
                            i++;
                            FinalizeContainerChildren(frame.Container, frame.ScratchStart);
                            CompleteContainer(stack, ref i);
                            break;
                        }

                        var prop = new CstObjectProp();
                        _childrenScratch.Add(prop);
                        var propScratchStart = _childrenScratch.Count;

                        EmitObjectPropertyName(i, out i);
                        i = EmitTrivia(i, isRoot: false);

                        if (i >= len || text[i] != ':')
                        {
                            Scanner.ThrowExpectedColonError(text, i, _options, ref _negNumCache);
                        }
                        _childrenScratch.Add(new CstToken(':'));
                        i++;

                        i = EmitTrivia(i, isRoot: false);
                        if (i >= len)
                        {
                            Scanner.ThrowSpanError(text, len, len, JsoncParseErrorKind.ExpectedObjectValue);
                        }

                        frame.PendingProp = prop;
                        frame.PendingPropScratchStart = propScratchStart;
                        stack.Push(frame);

                        if (!TryEmitScalarOrPushContainer(i, stack, out i))
                        {
                            break;
                        }

                        frame = stack.Pop();
                        FinalizeContainerChildren(frame.PendingProp!, frame.PendingPropScratchStart);
                        frame.PendingProp = null;
                        i = AdvanceAfterObjectProperty(i);
                    }
                }
                else
                {
                    while (true)
                    {
                        i = EmitTrivia(i, isRoot: false);
                        if (i >= len)
                        {
                            Scanner.ThrowSpanError(text, frame.StartPos, len, JsoncParseErrorKind.UnterminatedArray);
                        }

                        if (text[i] == ']')
                        {
                            _childrenScratch.Add(new CstToken(']'));
                            i++;
                            FinalizeContainerChildren(frame.Container, frame.ScratchStart);
                            CompleteContainer(stack, ref i);
                            break;
                        }

                        stack.Push(frame);
                        if (!TryEmitScalarOrPushContainer(i, stack, out i))
                        {
                            break;
                        }

                        frame = stack.Pop();
                        i = AdvanceAfterArrayElement(i);
                    }
                }
            }
        }

        i = EmitTrivia(i, isRoot: true);
        if (i < len)
        {
            Scanner.ThrowMultipleRootValues(text, i, _options, ref _negNumCache);
        }

        FinalizeContainerChildren(root, rootScratchStart);
        return root;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryEmitScalarOrPushContainer(int i, Stack<ContainerFrame> stack, out int nextIndex)
    {
        var text = _text;
        var len = text.Length;
        var c = text[i];

        switch (c)
        {
            case '"':
                nextIndex = StringCodec.ScanStringEnd(text, i, _allowExtendedStringEscapes, out _);
                _childrenScratch.Add(new CstStringLit(text, i, nextIndex - i));
                return true;

            case '{':
            {
                if (stack.Count + 1 > _maxNestingDepth)
                {
                    Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.NestingDepthExceeded);
                }

                var obj = new CstObject();
                _childrenScratch.Add(obj);
                var scratchStart = _childrenScratch.Count;
                _childrenScratch.Add(new CstToken('{'));
                stack.Push(new ContainerFrame(obj, isObject: true, startPos: i, scratchStart: scratchStart));
                nextIndex = i + 1;
                return false;
            }

            case '[':
            {
                if (stack.Count + 1 > _maxNestingDepth)
                {
                    Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.NestingDepthExceeded);
                }

                var arr = new CstArray();
                _childrenScratch.Add(arr);
                var scratchStart = _childrenScratch.Count;
                _childrenScratch.Add(new CstToken('['));
                stack.Push(new ContainerFrame(arr, isObject: false, startPos: i, scratchStart: scratchStart));
                nextIndex = i + 1;
                return false;
            }

            case '-':
            case '+':
            case >= '0' and <= '9':
                nextIndex = Scanner.ScanNumberEnd(
                    text,
                    i,
                    _allowUnaryPlusNumbers,
                    _allowHexadecimalNumbers,
                    _allowBareDecimalPointNumbers,
                    _allowNonFiniteNumbers,
                    ref _negNumCache);
                _childrenScratch.Add(new CstNumberLit(text, i, nextIndex - i));
                return true;

            case 't' when Scanner.TryMatchKeyword(text, i, "true", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                _childrenScratch.Add(new CstBooleanLit(true));
                return true;

            case 'f' when Scanner.TryMatchKeyword(text, i, "false", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                _childrenScratch.Add(new CstBooleanLit(false));
                return true;

            case 'n' when Scanner.TryMatchKeyword(text, i, "null", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                _childrenScratch.Add(new CstNullKeyword());
                return true;

            case '\'':
                if (!_allowSingleQuotedStrings)
                {
                    Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
                }
                nextIndex = StringCodec.ScanStringEnd(text, i, _allowExtendedStringEscapes, out _);
                _childrenScratch.Add(new CstStringLit(text, i, nextIndex - i));
                return true;

            case '.' when i + 1 < len && Scanner.IsAsciiDigit(text[i + 1]):
                nextIndex = Scanner.ScanNumberEnd(
                    text,
                    i,
                    _allowUnaryPlusNumbers,
                    _allowHexadecimalNumbers,
                    _allowBareDecimalPointNumbers,
                    _allowNonFiniteNumbers,
                    ref _negNumCache);
                _childrenScratch.Add(new CstNumberLit(text, i, nextIndex - i));
                return true;

            case 'I' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "Infinity", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                _childrenScratch.Add(new CstNumberLit(text, i, nextIndex - i));
                return true;

            case 'N' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "NaN", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                _childrenScratch.Add(new CstNumberLit(text, i, nextIndex - i));
                return true;

            default:
                Scanner.ThrowUnexpectedValueToken(text, i, _options, ref _negNumCache);
                nextIndex = i;
                return true;
        }
    }

    private void EmitObjectPropertyName(int i, out int nextIndex)
    {
        var text = _text;
        var c = text[i];

        if (c == '"')
        {
            nextIndex = StringCodec.ScanStringEnd(text, i, _allowExtendedStringEscapes, out _);
            _childrenScratch.Add(new CstStringLit(text, i, nextIndex - i));
            return;
        }

        if (c == '\'')
        {
            if (!_allowSingleQuotedStrings)
            {
                Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
            }
            nextIndex = StringCodec.ScanStringEnd(text, i, _allowExtendedStringEscapes, out _);
            _childrenScratch.Add(new CstStringLit(text, i, nextIndex - i));
            return;
        }

        EmitLooseObjectPropertyName(i, out nextIndex);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EmitLooseObjectPropertyName(int i, out int nextIndex)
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
            Scanner.ThrowCharError(text, i, JsoncParseErrorKind.UnexpectedToken);
        }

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
        }
        else if (c == 'I' && _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "Infinity", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
        }
        else if (c == 'N' && _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "NaN", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
        }
        else if (c == 't' && Scanner.TryMatchKeyword(text, i, "true", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
        }
        else if (c == 'f' && Scanner.TryMatchKeyword(text, i, "false", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
        }
        else if (c == 'n' && Scanner.TryMatchKeyword(text, i, "null", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex))
        {
        }
        else
        {
            nextIndex = Scanner.ScanWordEnd(text, i);
        }

        if (!_allowLooseObjectPropertyNames)
        {
            Scanner.ThrowSpanError(text, i, nextIndex, JsoncParseErrorKind.ExpectedStringObjectProperty);
        }

        _childrenScratch.Add(new CstWordLit(text, i, nextIndex - i));
    }

    private void CompleteContainer(Stack<ContainerFrame> stack, ref int i)
    {
        if (stack.Count == 0)
        {
            return;
        }

        var parent = stack.Pop();
        if (parent.IsObject)
        {
            FinalizeContainerChildren(parent.PendingProp!, parent.PendingPropScratchStart);
            parent.PendingProp = null;
            stack.Push(parent);
            i = AdvanceAfterObjectProperty(i);
        }
        else
        {
            stack.Push(parent);
            i = AdvanceAfterArrayElement(i);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AdvanceAfterObjectProperty(int afterValueEnd)
    {
        var text = _text;
        var len = text.Length;
        var i = EmitTrivia(afterValueEnd, isRoot: false);
        if (i >= len)
        {
            return i;
        }

        var c = text[i];
        if (c == ',')
        {
            var commaStart = i;
            _childrenScratch.Add(new CstToken(','));
            i = EmitTrivia(i + 1, isRoot: false);
            if (i < len && text[i] == '}' && !_allowTrailingCommas)
            {
                Scanner.ThrowSpanError(text, commaStart, commaStart + 1, JsoncParseErrorKind.TrailingCommasNotAllowed);
            }
            return i;
        }

        if (c != '}' && !_allowMissingCommas)
        {
            Scanner.ValidateMissingObjectComma(text, afterValueEnd, i, _options, ref _negNumCache);
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int AdvanceAfterArrayElement(int afterValueEnd)
    {
        var text = _text;
        var len = text.Length;
        var i = EmitTrivia(afterValueEnd, isRoot: false);
        if (i >= len)
        {
            return i;
        }

        var c = text[i];
        if (c == ',')
        {
            var commaStart = i;
            _childrenScratch.Add(new CstToken(','));
            i = EmitTrivia(i + 1, isRoot: false);
            if (i < len && text[i] == ']' && !_allowTrailingCommas)
            {
                Scanner.ThrowSpanError(text, commaStart, commaStart + 1, JsoncParseErrorKind.TrailingCommasNotAllowed);
            }
            return i;
        }

        if (c != ']' && !_allowMissingCommas)
        {
            Scanner.ValidateMissingArrayComma(text, afterValueEnd, i, _options, ref _negNumCache);
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int EmitTrivia(int i, bool isRoot)
    {
        var text = _text;
        var len = text.Length;
        if (i < len)
        {
            var c = text[i];
            if (c > ' ' && c < 0x80 && c != '/')
            {
                return i;
            }

            if (c == ' ' && i + 1 < len)
            {
                var next = text[i + 1];
                if (next > ' ' && next < 0x80 && next != '/')
                {
                    _childrenScratch.Add(new CstWhitespace(TextSlice.SingleSpace));
                    return i + 1;
                }
            }
        }

        return EmitTriviaLoop(i, isRoot);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int EmitTriviaLoop(int i, bool isRoot)
    {
        var text = _text;
        var len = text.Length;
        var scratch = _childrenScratch;

        // emit a leading UTF-8 BOM separately so horizontal whitespace/indent logic can preserve it cleanly
        if (isRoot && i == 0 && len > 0 && text[0] == '\uFEFF')
        {
            scratch.Add(new CstWhitespace(TextSlice.FromWhitespaceSlice(text, 0, 1)));
            i = 1;
        }

        var wsStart = -1;
        while (i < len)
        {
            var c = text[i];
            if (c == ' ' || c == '\t')
            {
                if (wsStart < 0)
                {
                    wsStart = i;
                }
                i++;
                continue;
            }

            if (c == '\n')
            {
                if (wsStart >= 0)
                {
                    scratch.Add(new CstWhitespace(TextSlice.FromWhitespaceSlice(text, wsStart, i - wsStart)));
                    wsStart = -1;
                }
                scratch.Add(new CstNewline(CstNewlineKind.LineFeed));
                i++;
                continue;
            }

            if (c == '\r')
            {
                if (wsStart >= 0)
                {
                    scratch.Add(new CstWhitespace(TextSlice.FromWhitespaceSlice(text, wsStart, i - wsStart)));
                    wsStart = -1;
                }
                if (i + 1 < len && text[i + 1] == '\n')
                {
                    scratch.Add(new CstNewline(CstNewlineKind.CarriageReturnLineFeed));
                    i += 2;
                }
                else
                {
                    scratch.Add(new CstNewline(CstNewlineKind.CarriageReturn));
                    i++;
                }
                continue;
            }

            if (c == '/')
            {
                if (i + 1 < len)
                {
                    var next = text[i + 1];
                    if (next == '/')
                    {
                        if (wsStart >= 0)
                        {
                            scratch.Add(new CstWhitespace(TextSlice.FromWhitespaceSlice(text, wsStart, i - wsStart)));
                            wsStart = -1;
                        }
                        var commentStart = i;
                        i = Scanner.ScanCommentLineEnd(text, commentStart);
                        if (!_allowComments)
                        {
                            Scanner.ThrowSpanError(text, commentStart, i, JsoncParseErrorKind.CommentsNotAllowed);
                        }
                        scratch.Add(new CstComment(text, commentStart, i - commentStart));
                        continue;
                    }

                    if (next == '*')
                    {
                        if (wsStart >= 0)
                        {
                            scratch.Add(new CstWhitespace(TextSlice.FromWhitespaceSlice(text, wsStart, i - wsStart)));
                            wsStart = -1;
                        }
                        var commentStart = i;
                        i = Scanner.ScanCommentBlockEnd(text, commentStart);
                        if (!_allowComments)
                        {
                            Scanner.ThrowSpanError(text, commentStart, i, JsoncParseErrorKind.CommentsNotAllowed);
                        }
                        scratch.Add(new CstComment(text, commentStart, i - commentStart));
                        continue;
                    }
                }

                break;
            }

            if (c == '\v' || c == '\f' || (c >= 0x80 && Scanner.IsNonAsciiJsonWhitespace(c)))
            {
                if (wsStart < 0)
                {
                    wsStart = i;
                }
                i++;
                continue;
            }

            break;
        }

        if (wsStart >= 0)
        {
            scratch.Add(new CstWhitespace(TextSlice.FromWhitespaceSlice(text, wsStart, i - wsStart)));
        }

        return i;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void FinalizeContainerChildren(CstContainerNode container, int scratchStart)
    {
        var scratch = _childrenScratch;
        var count = scratch.Count - scratchStart;
        if (count == 0)
        {
            return;
        }

        var children = container._children;
        children.Capacity = count;
#if NET8_0_OR_GREATER
        CollectionsMarshal.SetCount(children, count);
        var srcSpan = CollectionsMarshal.AsSpan(scratch).Slice(scratchStart, count);
        var dstSpan = CollectionsMarshal.AsSpan(children);
        for (var k = 0; k < count; k++)
        {
            var child = srcSpan[k];
            child.Parent = container;
            child.ChildIndex = k;
            dstSpan[k] = child;
        }
#else
        for (var k = 0; k < count; k++)
        {
            var child = scratch[scratchStart + k];
            child.Parent = container;
            child.ChildIndex = k;
            children.Add(child);
        }
#endif
        scratch.RemoveRange(scratchStart, count);
    }

    private struct ContainerFrame
    {
        public ContainerFrame(CstContainerNode container, bool isObject, int startPos, int scratchStart)
        {
            Container = container;
            IsObject = isObject;
            StartPos = startPos;
            ScratchStart = scratchStart;
            PendingProp = null;
            PendingPropScratchStart = 0;
        }

        public CstContainerNode Container;
        public bool IsObject;
        public int StartPos;
        public int ScratchStart;
        public CstObjectProp? PendingProp;
        public int PendingPropScratchStart;
    }
}
