using System.Runtime.CompilerServices;
using System.Text;

namespace JsoncMorph.Internal;

// represents either an owned string (_length < 0) or a slice into the parsed source text (_length >= 0)
internal struct TextSlice
{
    private static readonly string[] SpaceStrings = CreateRepeatedStrings(' ', 32);
    private static readonly string[] TabStrings = CreateRepeatedStrings('\t', 16);

    public static TextSlice SingleSpace => new(SpaceStrings[1]);

    private string _text;
    private int _start;
    private int _length;

    public TextSlice(string owned)
    {
        _text = owned;
        _start = 0;
        _length = -1;
    }

    public TextSlice(string source, int start, int length)
    {
        _text = source;
        _start = start;
        _length = length;
    }

    public readonly string Source => _text;

    public readonly int Start => _length < 0 ? 0 : _start;

    public readonly int Length => _length < 0 ? _text.Length : _length;

    public readonly char this[int index] => _text[(_length < 0 ? 0 : _start) + index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly string GetString() =>
        _length < 0 ? _text : _text.Substring(_start, _length);

    public void SetOwned(string value)
    {
        _text = value;
        _start = 0;
        _length = -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly void AppendTo(StringBuilder builder)
    {
        if (_length < 0)
        {
            builder.Append(_text);
        }
        else
        {
            builder.Append(_text, _start, _length);
        }
    }

#if NET8_0_OR_GREATER
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int CopyTo(Span<char> destination)
    {
        if (_length < 0)
        {
            _text.AsSpan().CopyTo(destination);
            return _text.Length;
        }

        _text.AsSpan(_start, _length).CopyTo(destination);
        return _length;
    }
#else
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly int CopyTo(char[] destination, int destIndex)
    {
        if (_length < 0)
        {
            var len = _text.Length;
            _text.CopyTo(0, destination, destIndex, len);
            return len;
        }

        _text.CopyTo(_start, destination, destIndex, _length);
        return _length;
    }
#endif

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool EqualsOrdinal(string other)
    {
        var len = Length;
        if (len != other.Length)
        {
            return false;
        }

        return string.CompareOrdinal(_text, Start, other, 0, len) == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool StartsWithDoubleSlash()
    {
        var len = Length;
        if (len < 2)
        {
            return false;
        }

        var start = Start;
        return _text[start] == '/' && _text[start + 1] == '/';
    }

    public readonly bool ContainsNewlineChar()
    {
        var src = _text;
        var start = Start;
        var end = start + Length;
        for (var i = start; i < end; i++)
        {
            var c = src[i];
            if (c == '\n' || c == '\r')
            {
                return true;
            }
        }

        return false;
    }

    public static TextSlice FromWhitespaceSlice(string source, int start, int length)
    {
        if (length <= 0)
        {
            return new TextSlice(string.Empty);
        }

        if (length == 1)
        {
            var c = source[start];
            if (c == ' ')
            {
                return new TextSlice(SpaceStrings[1]);
            }
            if (c == '\t')
            {
                return new TextSlice(TabStrings[1]);
            }
            if (c == '\uFEFF')
            {
                return new TextSlice("\uFEFF");
            }
            return new TextSlice(source, start, 1);
        }

        var first = source[start];
        if (first == ' ' && length <= 32)
        {
            for (var i = 1; i < length; i++)
            {
                if (source[start + i] != ' ')
                {
                    return new TextSlice(source, start, length);
                }
            }
            return new TextSlice(SpaceStrings[length]);
        }

        if (first == '\t' && length <= 16)
        {
            for (var i = 1; i < length; i++)
            {
                if (source[start + i] != '\t')
                {
                    return new TextSlice(source, start, length);
                }
            }
            return new TextSlice(TabStrings[length]);
        }

        return new TextSlice(source, start, length);
    }

    public static string InternWhitespace(string text)
    {
        var len = text.Length;
        if (len == 0)
        {
            return string.Empty;
        }

        var first = text[0];
        if (first == ' ' && len <= 32)
        {
            for (var i = 1; i < len; i++)
            {
                if (text[i] != ' ')
                {
                    return text;
                }
            }
            return SpaceStrings[len];
        }

        if (first == '\t' && len <= 16)
        {
            for (var i = 1; i < len; i++)
            {
                if (text[i] != '\t')
                {
                    return text;
                }
            }
            return TabStrings[len];
        }

        return text;
    }

    private static string[] CreateRepeatedStrings(char c, int maxLength)
    {
        var arr = new string[maxLength + 1];
        arr[0] = string.Empty;
        for (var i = 1; i <= maxLength; i++)
        {
            arr[i] = new string(c, i);
        }
        return arr;
    }
}
