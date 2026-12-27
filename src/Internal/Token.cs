namespace JsoncMorph.Internal;

internal enum TokenKind
{
    OpenBrace,
    CloseBrace,
    OpenBracket,
    CloseBracket,
    Comma,
    Colon,
    String,
    Word,
    Boolean,
    Number,
    Null,
    CommentLine,
    CommentBlock,
}

internal readonly struct Token
{
    public Token(TokenKind kind, TextSpan span, string? stringValue = null, bool boolValue = false)
    {
        Kind = kind;
        Span = span;
        StringValue = stringValue;
        BoolValue = boolValue;
    }

    public TokenKind Kind { get; }

    public TextSpan Span { get; }

    public string? StringValue { get; }

    public bool BoolValue { get; }
}
