using System.Runtime.CompilerServices;
using System.Text;
using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Represents a string literal node (e.g. <c>"hello"</c> or <c>'hello'</c>).
/// </summary>
public sealed class CstStringLit : CstLeafNode
{
    private TextSlice _raw;

    internal CstStringLit(string rawValue)
    {
        _raw = new TextSlice(rawValue);
    }

    internal CstStringLit(string source, int start, int length)
    {
        _raw = new TextSlice(source, start, length);
    }

    /// <summary>
    /// Raw string literal text including surrounding quotes and escape sequences.
    /// </summary>
    public string RawValue => _raw.GetString();

    /// <summary>
    /// Decoded string value with quotes removed and escape sequences resolved.
    /// </summary>
    public string DecodedValue => StringCodec.DecodeRawSlice(_raw.Source, _raw.Start, _raw.Length);

    /// <summary>
    /// Attempts to decode the string literal without throwing if the raw value was manually set to invalid text.
    /// </summary>
    public bool TryGetDecodedValue(out string? decodedValue) =>
        StringCodec.TryDecodeRawSlice(_raw.Source, _raw.Start, _raw.Length, out decodedValue);

    /// <summary>
    /// Updates the string value, preserving the existing quote style (<c>"</c> or <c>'</c>) and escaping special characters.
    /// </summary>
    /// <param name="value">New unescaped string value.</param>
    public void SetValue(string value)
    {
        if (value is null)
        {
            throw new ArgumentNullException(nameof(value));
        }

        var quoteChar = _raw.Length > 0 && _raw[0] == '\'' ? '\'' : '"';
        _raw.SetOwned(StringCodec.EncodeString(value, quoteChar));
    }

    /// <summary>
    /// Sets the raw string text INCLUDING surrounding quotes.
    /// </summary>
    /// <param name="rawValue">Raw string literal including quotes.</param>
    public void SetRawValue(string rawValue)
    {
        _raw.SetOwned(rawValue ?? throw new ArgumentNullException(nameof(rawValue)));
    }

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => _raw.AppendTo(builder);

    /// <inheritdoc />
    public override string ToString() => _raw.GetString();

    internal TextSlice RawSlice => _raw;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MatchesDecoded(string name)
    {
        var rawLen = _raw.Length;
        var expectedLen = name.Length + 2;
        if (rawLen < expectedLen)
        {
            return false;
        }

        var src = _raw.Source;
        var start = _raw.Start;
        var quote = src[start];
        if ((quote != '"' && quote != '\'') || src[start + rawLen - 1] != quote)
        {
            return false;
        }

        if (rawLen == expectedLen)
        {
            // every escape sequence shrinks the string, so equal length can only match with zero escapes
            if (string.CompareOrdinal(src, start + 1, name, 0, name.Length) != 0)
            {
                return false;
            }

            // guard against invalid unescaped quotes, backslashes, or control characters from SetRawValue
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (c == quote || c == '\\' || c < 0x20)
                {
                    return false;
                }
            }

            return true;
        }

        // a raw string longer than name.Length + 2 can only match if it contains an escape sequence
        if (src.IndexOf('\\', start + 1, rawLen - 2) < 0)
        {
            return false;
        }

        return TryGetDecodedValue(out var decoded) && string.Equals(decoded, name, StringComparison.Ordinal);
    }

    internal static CstStringLit CreateEscaped(string value) =>
        new(StringCodec.EncodeString(value, '"'));
}

/// <summary>
/// Represents an unquoted word literal used as an object property key (e.g. <c>prop</c> in <c>{ prop: 4 }</c>).
/// </summary>
public sealed class CstWordLit : CstLeafNode
{
    private TextSlice _raw;

    internal CstWordLit(string rawValue)
    {
        _raw = new TextSlice(rawValue);
    }

    internal CstWordLit(string source, int start, int length)
    {
        _raw = new TextSlice(source, start, length);
    }

    /// <summary>
    /// Raw text of the word literal.
    /// </summary>
    public string RawValue => _raw.GetString();

    /// <summary>
    /// Sets the raw text of the word literal.
    /// </summary>
    public void SetRawValue(string rawValue)
    {
        _raw.SetOwned(rawValue ?? throw new ArgumentNullException(nameof(rawValue)));
    }

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => _raw.AppendTo(builder);

    /// <inheritdoc />
    public override string ToString() => _raw.GetString();

    internal TextSlice RawSlice => _raw;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool MatchesName(string name) => _raw.EqualsOrdinal(name);
}

/// <summary>
/// Represents a numeric literal node (e.g. <c>42</c>, <c>3.14e-2</c>, <c>0xFF</c>).
/// </summary>
public sealed class CstNumberLit : CstLeafNode
{
    private TextSlice _raw;

    internal CstNumberLit(string rawValue)
    {
        _raw = new TextSlice(rawValue);
    }

    internal CstNumberLit(string source, int start, int length)
    {
        _raw = new TextSlice(source, start, length);
    }

    /// <summary>
    /// Raw numeric text as written in the source.
    /// </summary>
    public string RawValue => _raw.GetString();

    /// <summary>
    /// Sets the raw numeric text.
    /// </summary>
    public void SetRawValue(string rawValue)
    {
        _raw.SetOwned(rawValue ?? throw new ArgumentNullException(nameof(rawValue)));
    }

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => _raw.AppendTo(builder);

    /// <inheritdoc />
    public override string ToString() => _raw.GetString();

    internal TextSlice RawSlice => _raw;
}

/// <summary>
/// Represents a boolean literal node (<c>true</c> or <c>false</c>).
/// </summary>
public sealed class CstBooleanLit : CstLeafNode
{
    private bool _value;

    internal CstBooleanLit(bool value)
    {
        _value = value;
    }

    /// <summary>
    /// Boolean value of this node.
    /// </summary>
    public bool Value => _value;

    /// <summary>
    /// Updates the boolean value.
    /// </summary>
    public void SetValue(bool value) => _value = value;

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append(_value ? "true" : "false");

    /// <inheritdoc />
    public override string ToString() => _value ? "true" : "false";
}

/// <summary>
/// Represents the JSON <c>null</c> keyword.
/// </summary>
public sealed class CstNullKeyword : CstLeafNode
{
    internal CstNullKeyword()
    {
    }

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append("null");

    /// <inheritdoc />
    public override string ToString() => "null";
}

/// <summary>
/// Represents a line comment (<c>// ...</c>) or block comment (<c>/* ... */</c>).
/// </summary>
public sealed class CstComment : CstLeafNode
{
    private TextSlice _raw;

    internal CstComment(string rawValue)
    {
        _raw = new TextSlice(rawValue);
    }

    internal CstComment(string source, int start, int length)
    {
        _raw = new TextSlice(source, start, length);
    }

    /// <summary>
    /// Raw comment text including <c>//</c> or <c>/* ... */</c>.
    /// </summary>
    public string RawValue => _raw.GetString();

    /// <summary>
    /// Whether this is a <c>//</c> line comment.
    /// </summary>
    public bool IsLineComment => _raw.StartsWithDoubleSlash();

    /// <summary>
    /// Whether this is a <c>/* ... */</c> block comment.
    /// </summary>
    public bool IsBlockComment => !IsLineComment;

    /// <summary>
    /// Sets the raw comment text, which should start with <c>//</c> or be enclosed in <c>/* ... */</c>.
    /// </summary>
    public void SetRawValue(string rawValue)
    {
        _raw.SetOwned(rawValue ?? throw new ArgumentNullException(nameof(rawValue)));
    }

    /// <inheritdoc />
    public override void Remove()
    {
        if (IsLineComment)
        {
            var parent = Parent;
            if (parent is null || ChildIndex < 0)
            {
                return;
            }

            var children = parent._children;
            var selfIdx = ChildIndex;
            var removeStart = selfIdx;
            var reachedStartOfParent = true;

            for (var i = selfIdx - 1; i >= 0; i--)
            {
                var node = children[i];
                if (node is CstWhitespace)
                {
                    removeStart = i;
                }
                else
                {
                    if (node is CstNewline)
                    {
                        removeStart = i;
                    }
                    reachedStartOfParent = false;
                    break;
                }
            }

            var isFirstLineAtRoot = reachedStartOfParent && parent is CstRootNode;
            if (isFirstLineAtRoot &&
                removeStart == 0 &&
                children[0] is CstWhitespace firstWs &&
                firstWs.Length > 0 &&
                firstWs.FirstChar == '\uFEFF')
            {
                if (firstWs.Length > 1)
                {
                    firstWs.SetValue("\uFEFF");
                }
                removeStart = 1;
            }

            var removeEnd = selfIdx + 1;
            if (isFirstLineAtRoot && removeEnd < children.Count && children[removeEnd] is CstNewline)
            {
                removeEnd++;
            }

            parent.RemoveChildRange(removeStart, removeEnd - removeStart);
            return;
        }

        RemoveRaw();
    }

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => _raw.AppendTo(builder);

    /// <inheritdoc />
    public override string ToString() => _raw.GetString();

    internal bool IsMultiline => _raw.ContainsNewlineChar();

    internal TextSlice RawSlice => _raw;
}

/// <summary>
/// Represents horizontal whitespace (spaces, tabs, etc., excluding line breaks).
/// </summary>
public sealed class CstWhitespace : CstLeafNode
{
    private TextSlice _value;

    internal CstWhitespace(string value)
    {
        _value = new TextSlice(TextSlice.InternWhitespace(value));
    }

    internal CstWhitespace(TextSlice slice)
    {
        _value = slice;
    }

    /// <summary>
    /// The whitespace string.
    /// </summary>
    public string Value => _value.GetString();

    /// <summary>
    /// Sets the whitespace string.
    /// </summary>
    public void SetValue(string value)
    {
        _value.SetOwned(TextSlice.InternWhitespace(value ?? throw new ArgumentNullException(nameof(value))));
    }

    /// <inheritdoc />
    public override void Remove() => RemoveRaw();

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => _value.AppendTo(builder);

    /// <inheritdoc />
    public override string ToString() => _value.GetString();

    internal int Length => _value.Length;

    internal char FirstChar => _value[0];

    internal TextSlice ValueSlice => _value;
}

/// <summary>
/// Line ending style for a <see cref="CstNewline"/> node.
/// </summary>
public enum CstNewlineKind
{
    /// <summary>Unix line feed (<c>\n</c>).</summary>
    LineFeed,
    /// <summary>Windows carriage return + line feed (<c>\r\n</c>).</summary>
    CarriageReturnLineFeed,
    /// <summary>Classic Mac lone carriage return (<c>\r</c>).</summary>
    CarriageReturn,
}

/// <summary>
/// Represents a single line break (<c>\n</c>, <c>\r\n</c>, or <c>\r</c>).
/// </summary>
public sealed class CstNewline : CstLeafNode
{
    private CstNewlineKind _kind;

    internal CstNewline(CstNewlineKind kind)
    {
        _kind = kind;
    }

    /// <summary>
    /// Line ending style of this newline node.
    /// </summary>
    public CstNewlineKind Kind => _kind;

    /// <summary>
    /// Updates the line ending style.
    /// </summary>
    public void SetKind(CstNewlineKind kind) => _kind = kind;

    /// <inheritdoc />
    public override void Remove() => RemoveRaw();

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder)
    {
        builder.Append(ToString());
    }

    /// <inheritdoc />
    public override string ToString() => _kind switch
    {
        CstNewlineKind.CarriageReturnLineFeed => "\r\n",
        CstNewlineKind.CarriageReturn => "\r",
        _ => "\n",
    };
}

/// <summary>
/// Represents a punctuation token (<c>{</c>, <c>}</c>, <c>[</c>, <c>]</c>, <c>,</c>, or <c>:</c>).
/// </summary>
public sealed class CstToken : CstLeafNode
{
    private char _value;

    internal CstToken(char value)
    {
        _value = value;
    }

    /// <summary>
    /// Character value of this punctuation token.
    /// </summary>
    public char Value => _value;

    /// <summary>
    /// Updates the character value of this token.
    /// </summary>
    public void SetValue(char value) => _value = value;

    /// <inheritdoc />
    public override void Remove() => RemoveRaw();

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append(_value);

    /// <inheritdoc />
    public override string ToString() => _value switch
    {
        '{' => "{",
        '}' => "}",
        '[' => "[",
        ']' => "]",
        ',' => ",",
        ':' => ":",
        _ => _value.ToString(),
    };
}
