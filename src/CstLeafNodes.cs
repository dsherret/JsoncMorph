using System.Text;
using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Represents a string literal node (e.g. <c>"hello"</c> or <c>'hello'</c>).
/// </summary>
public sealed class CstStringLit : CstLeafNode
{
    private string _rawValue;

    internal CstStringLit(string rawValue)
    {
        _rawValue = rawValue;
    }

    /// <summary>
    /// Raw string literal text including surrounding quotes and escape sequences.
    /// </summary>
    public string RawValue => _rawValue;

    /// <summary>
    /// Decoded string value with quotes removed and escape sequences resolved.
    /// </summary>
    public string DecodedValue => StringCodec.DecodeRawString(_rawValue);

    /// <summary>
    /// Attempts to decode the string literal without throwing if the raw value was manually set to invalid text.
    /// </summary>
    public bool TryGetDecodedValue(out string? decodedValue) =>
        StringCodec.TryDecodeRawString(_rawValue, out decodedValue);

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

        var quoteChar = _rawValue.Length > 0 && _rawValue[0] == '\'' ? '\'' : '"';
        _rawValue = StringCodec.EncodeString(value, quoteChar);
    }

    /// <summary>
    /// Sets the raw string text INCLUDING surrounding quotes.
    /// </summary>
    /// <param name="rawValue">Raw string literal including quotes.</param>
    public void SetRawValue(string rawValue)
    {
        _rawValue = rawValue ?? throw new ArgumentNullException(nameof(rawValue));
    }

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append(_rawValue);

    internal static CstStringLit CreateEscaped(string value) =>
        new(StringCodec.EncodeString(value, '"'));
}

/// <summary>
/// Represents an unquoted word literal used as an object property key (e.g. <c>prop</c> in <c>{ prop: 4 }</c>).
/// </summary>
public sealed class CstWordLit : CstLeafNode
{
    private string _rawValue;

    internal CstWordLit(string rawValue)
    {
        _rawValue = rawValue;
    }

    /// <summary>
    /// Raw text of the word literal.
    /// </summary>
    public string RawValue => _rawValue;

    /// <summary>
    /// Sets the raw text of the word literal.
    /// </summary>
    public void SetRawValue(string rawValue)
    {
        _rawValue = rawValue ?? throw new ArgumentNullException(nameof(rawValue));
    }

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append(_rawValue);
}

/// <summary>
/// Represents a numeric literal node (e.g. <c>42</c>, <c>3.14e-2</c>, <c>0xFF</c>).
/// </summary>
public sealed class CstNumberLit : CstLeafNode
{
    private string _rawValue;

    internal CstNumberLit(string rawValue)
    {
        _rawValue = rawValue;
    }

    /// <summary>
    /// Raw numeric text as written in the source.
    /// </summary>
    public string RawValue => _rawValue;

    /// <summary>
    /// Sets the raw numeric text.
    /// </summary>
    public void SetRawValue(string rawValue)
    {
        _rawValue = rawValue ?? throw new ArgumentNullException(nameof(rawValue));
    }

    /// <summary>
    /// Replaces this node in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append(_rawValue);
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
}

/// <summary>
/// Represents a line comment (<c>// ...</c>) or block comment (<c>/* ... */</c>).
/// </summary>
public sealed class CstComment : CstLeafNode
{
    private string _rawValue;

    internal CstComment(string rawValue)
    {
        _rawValue = rawValue;
    }

    /// <summary>
    /// Raw comment text including <c>//</c> or <c>/* ... */</c>.
    /// </summary>
    public string RawValue => _rawValue;

    /// <summary>
    /// Whether this is a <c>//</c> line comment.
    /// </summary>
    public bool IsLineComment => _rawValue.StartsWith("//", StringComparison.Ordinal);

    /// <summary>
    /// Whether this is a <c>/* ... */</c> block comment.
    /// </summary>
    public bool IsBlockComment => !IsLineComment;

    internal bool IsMultiline => _rawValue.IndexOf('\n') >= 0 || _rawValue.IndexOf('\r') >= 0;

    /// <summary>
    /// Sets the raw comment text, which should start with <c>//</c> or be enclosed in <c>/* ... */</c>.
    /// </summary>
    public void SetRawValue(string rawValue)
    {
        _rawValue = rawValue ?? throw new ArgumentNullException(nameof(rawValue));
    }

    /// <inheritdoc />
    public override void Remove()
    {
        if (IsLineComment)
        {
            var parent = Parent;
            var nextSibling = NextSibling;
            List<CstWhitespace>? leadingWhitespace = null;
            CstNewline? precedingNewline = null;
            var reachedStartOfParent = true;

            foreach (var node in PreviousSiblings())
            {
                if (node is CstWhitespace ws)
                {
                    leadingWhitespace ??= new List<CstWhitespace>();
                    leadingWhitespace.Add(ws);
                }
                else
                {
                    if (node is CstNewline newline)
                    {
                        precedingNewline = newline;
                    }
                    reachedStartOfParent = false;
                    break;
                }
            }

            var isFirstLineAtRoot = reachedStartOfParent && parent is CstRootNode;

            if (leadingWhitespace is not null)
            {
                for (var i = 0; i < leadingWhitespace.Count; i++)
                {
                    var ws = leadingWhitespace[i];
                    if (isFirstLineAtRoot && ws.ChildIndex == 0 && ws.Value.Length > 0 && ws.Value[0] == '\uFEFF')
                    {
                        if (ws.Value.Length > 1)
                        {
                            ws.SetValue("\uFEFF");
                        }
                    }
                    else
                    {
                        ws.RemoveRaw();
                    }
                }
            }

            if (precedingNewline is not null)
            {
                precedingNewline.RemoveRaw();
            }

            RemoveRaw();

            if (isFirstLineAtRoot && nextSibling is CstNewline)
            {
                nextSibling.RemoveRaw();
            }

            return;
        }

        RemoveRaw();
    }

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append(_rawValue);
}

/// <summary>
/// Represents horizontal whitespace (spaces, tabs, etc., excluding line breaks).
/// </summary>
public sealed class CstWhitespace : CstLeafNode
{
    private string _value;

    internal CstWhitespace(string value)
    {
        _value = value;
    }

    /// <summary>
    /// The whitespace string.
    /// </summary>
    public string Value => _value;

    /// <summary>
    /// Sets the whitespace string.
    /// </summary>
    public void SetValue(string value)
    {
        _value = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <inheritdoc />
    public override void Remove() => RemoveRaw();

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder) => builder.Append(_value);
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
        builder.Append(_kind switch
        {
            CstNewlineKind.CarriageReturnLineFeed => "\r\n",
            CstNewlineKind.CarriageReturn => "\r",
            _ => "\n",
        });
    }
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
}
