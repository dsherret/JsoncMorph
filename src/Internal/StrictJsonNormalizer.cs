#if NET8_0_OR_GREATER
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace JsoncMorph.Internal;

internal sealed class StrictJsonNormalizer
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

    private byte[] _buffer;
    private int _written;
    private NegNumLookaheadCache _negNumCache = NegNumLookaheadCache.Create();

    private StrictJsonNormalizer(string text, ParseOptions options, byte[] initialBuffer)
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
        _buffer = initialBuffer;
    }

    [RequiresUnreferencedCode("JSON serialization and deserialization might require types that cannot be statically analyzed. Use the overload that takes a JsonTypeInfo.")]
    [RequiresDynamicCode("JSON serialization and deserialization might require types that cannot be statically analyzed and might need runtime code generation. Use the overload that takes a JsonTypeInfo.")]
    public static T? Deserialize<T>(
        string text,
        ParseOptions options,
        JsonSerializerOptions? serializerOptions)
    {
        var initialBuffer = ArrayPool<byte>.Shared.Rent(Math.Max(256, text.Length + 64));
        var normalizer = new StrictJsonNormalizer(text, options, initialBuffer);
        try
        {
            if (!normalizer.Normalize())
            {
                return default;
            }

            return JsonSerializer.Deserialize<T>(normalizer._buffer.AsSpan(0, normalizer._written), serializerOptions);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(normalizer._buffer);
        }
    }

    public static T? Deserialize<T>(
        string text,
        JsonTypeInfo<T> jsonTypeInfo,
        ParseOptions options)
    {
        var initialBuffer = ArrayPool<byte>.Shared.Rent(Math.Max(256, text.Length + 64));
        var normalizer = new StrictJsonNormalizer(text, options, initialBuffer);
        try
        {
            if (!normalizer.Normalize())
            {
                return default;
            }

            return JsonSerializer.Deserialize(normalizer._buffer.AsSpan(0, normalizer._written), jsonTypeInfo);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(normalizer._buffer);
        }
    }

    private bool Normalize()
    {
        var text = _text;
        var len = text.Length;
        var i = Scanner.SkipTrivia(text, 0, _allowComments);
        if (i >= len)
        {
            return false;
        }

        var stack = new Stack<EmitFrame>();
        if (!TryEmitScalarOrEmptyContainer(i, stack, out i))
        {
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

                        if (text[i] == '}')
                        {
                            i++;
                            WriteByte((byte)'}');
                            CompleteContainer(stack, ref i);
                            break;
                        }

                        if (frame.WroteAny)
                        {
                            WriteByte((byte)',');
                        }
                        frame.WroteAny = true;

                        EmitObjectPropertyName(i, out i);
                        WriteByte((byte)':');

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

                        stack.Push(frame);
                        if (!TryEmitScalarOrEmptyContainer(i, stack, out i))
                        {
                            break;
                        }

                        frame = stack.Pop();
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
                            WriteByte((byte)']');
                            CompleteContainer(stack, ref i);
                            break;
                        }

                        if (frame.WroteAny)
                        {
                            WriteByte((byte)',');
                        }
                        frame.WroteAny = true;

                        stack.Push(frame);
                        if (!TryEmitScalarOrEmptyContainer(i, stack, out i))
                        {
                            break;
                        }

                        frame = stack.Pop();
                        i = AdvanceAfterArrayElement(i);
                    }
                }
            }
        }

        var trailing = Scanner.SkipTrivia(text, i, _allowComments);
        if (trailing < len)
        {
            ThrowMultipleRootValues(trailing);
        }

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryEmitScalarOrEmptyContainer(int i, Stack<EmitFrame> stack, out int nextIndex)
    {
        var text = _text;
        var len = text.Length;
        var c = text[i];

        switch (c)
        {
            case '"':
                EmitQuotedString(i, out nextIndex);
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
                    WriteTwoBytes((byte)'{', (byte)'}');
                    nextIndex = afterOpen + 1;
                    return true;
                }
                WriteByte((byte)'{');
                stack.Push(new EmitFrame(isObject: true, startPos: i));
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
                    WriteTwoBytes((byte)'[', (byte)']');
                    nextIndex = afterOpen + 1;
                    return true;
                }
                WriteByte((byte)'[');
                stack.Push(new EmitFrame(isObject: false, startPos: i));
                nextIndex = afterOpen;
                return false;
            }

            case '-':
            case '+':
            case >= '0' and <= '9':
                EmitNumber(i, out nextIndex);
                return true;

            case 't' when Scanner.TryMatchKeyword(text, i, "true", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                WriteAsciiLiteral("true"u8);
                return true;

            case 'f' when Scanner.TryMatchKeyword(text, i, "false", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                WriteAsciiLiteral("false"u8);
                return true;

            case 'n' when Scanner.TryMatchKeyword(text, i, "null", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                WriteAsciiLiteral("null"u8);
                return true;

            case '\'':
                if (!_allowSingleQuotedStrings)
                {
                    Scanner.ThrowSpanError(text, i, i + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
                }
                EmitQuotedString(i, out nextIndex);
                return true;

            case '.' when i + 1 < len && Scanner.IsAsciiDigit(text[i + 1]):
                EmitNumber(i, out nextIndex);
                return true;

            case 'I' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "Infinity", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                WriteAsciiLiteral("\"Infinity\""u8);
                return true;

            case 'N' when _allowNonFiniteNumbers && Scanner.TryMatchKeyword(text, i, "NaN", _allowNonFiniteNumbers, ref _negNumCache, out nextIndex):
                WriteAsciiLiteral("\"NaN\""u8);
                return true;

            default:
                ThrowUnexpectedValueToken(i);
                nextIndex = i;
                return true;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EmitQuotedString(int start, out int end)
    {
        end = StringCodec.ScanStringEnd(_text, start, _allowExtendedStringEscapes, out var needsReencode);
        if (!needsReencode)
        {
            // valid double-quoted RFC 8259 string: transcode raw slice directly without decoding or re-encoding
            WriteTextSlice(_text, start, end - start);
            return;
        }

        EmitReencodedString(start);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EmitReencodedString(int start)
    {
        var decoded = StringCodec.DecodeString(_text, start, _allowExtendedStringEscapes, out _);
        var encoded = StringCodec.EncodeString(decoded, '"');
        WriteTextSlice(encoded, 0, encoded.Length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EmitNumber(int start, out int end)
    {
        end = Scanner.ScanNumberEnd(
            _text,
            start,
            _allowUnaryPlusNumbers,
            _allowHexadecimalNumbers,
            _allowBareDecimalPointNumbers,
            _allowNonFiniteNumbers,
            ref _negNumCache);
        var len = end - start;
        if (NumberCodec.IsAlreadyStrictJsonNumber(_text, start, len))
        {
            WriteAsciiTextSlice(_text, start, len);
            return;
        }

        EmitNormalizedNumber(start, len);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void EmitNormalizedNumber(int start, int len)
    {
        var strict = NumberCodec.ToStrictJsonNumber(_text.Substring(start, len));
        WriteAsciiTextSlice(strict, 0, strict.Length);
    }

    private void EmitObjectPropertyName(int i, out int nextIndex)
    {
        var c = _text[i];
        if (c == '"')
        {
            EmitQuotedString(i, out nextIndex);
            return;
        }

        if (c == '\'')
        {
            if (!_allowSingleQuotedStrings)
            {
                Scanner.ThrowSpanError(_text, i, i + 1, JsoncParseErrorKind.SingleQuotedStringsNotAllowed);
            }
            EmitQuotedString(i, out nextIndex);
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

        var encoded = StringCodec.EncodeString(name, '"');
        WriteTextSlice(encoded, 0, encoded.Length);
    }

    private void CompleteContainer(Stack<EmitFrame> stack, ref int i)
    {
        if (stack.Count == 0)
        {
            return;
        }

        var parent = stack.Peek();
        i = parent.IsObject
            ? AdvanceAfterObjectProperty(i)
            : AdvanceAfterArrayElement(i);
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void EnsureCapacity(int additionalBytes)
    {
        if ((long)_written + additionalBytes > _buffer.Length)
        {
            Grow(additionalBytes);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Grow(int additionalBytes)
    {
        var required = (long)_written + additionalBytes;
        if (required > Array.MaxLength)
        {
            throw new OutOfMemoryException("Normalized JSON exceeds maximum buffer length.");
        }

        var doubled = (long)_buffer.Length * 2;
        var nextSize = (int)Math.Min(Array.MaxLength, Math.Max(required, doubled));
        var next = ArrayPool<byte>.Shared.Rent(nextSize);
        Buffer.BlockCopy(_buffer, 0, next, 0, _written);
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = next;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteByte(byte value)
    {
        EnsureCapacity(1);
        _buffer[_written++] = value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteTwoBytes(byte b0, byte b1)
    {
        EnsureCapacity(2);
        var pos = _written;
        _buffer[pos] = b0;
        _buffer[pos + 1] = b1;
        _written = pos + 2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteAsciiLiteral(ReadOnlySpan<byte> literal)
    {
        EnsureCapacity(literal.Length);
        literal.CopyTo(_buffer.AsSpan(_written));
        _written += literal.Length;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteAsciiTextSlice(string text, int start, int length)
    {
        EnsureCapacity(length);
        var buf = _buffer;
        var pos = _written;
        for (var i = 0; i < length; i++)
        {
            buf[pos + i] = (byte)text[start + i];
        }
        _written = pos + length;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteTextSlice(string text, int start, int length)
    {
        var span = text.AsSpan(start, length);
        if ((long)_written + ((long)length * 3) > _buffer.Length)
        {
            EnsureCapacity(Encoding.UTF8.GetByteCount(span));
        }

        _written += Encoding.UTF8.GetBytes(span, _buffer.AsSpan(_written));
    }

    private struct EmitFrame
    {
        public EmitFrame(bool isObject, int startPos)
        {
            IsObject = isObject;
            StartPos = startPos;
            WroteAny = false;
        }

        public bool IsObject;
        public int StartPos;
        public bool WroteAny;
    }
}
#endif
