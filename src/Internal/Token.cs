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

    public string? AsLoosePropertyName() => Kind switch
    {
        TokenKind.Word or TokenKind.Number => StringValue,
        TokenKind.Boolean => BoolValue ? "true" : "false",
        TokenKind.Null => "null",
        _ => null,
    };

    public bool IsValueStart() => Kind is
        TokenKind.OpenBrace or
        TokenKind.OpenBracket or
        TokenKind.String or
        TokenKind.Boolean or
        TokenKind.Number or
        TokenKind.Null;

    public char PunctuationChar() => Kind switch
    {
        TokenKind.OpenBrace => '{',
        TokenKind.CloseBrace => '}',
        TokenKind.OpenBracket => '[',
        TokenKind.CloseBracket => ']',
        TokenKind.Comma => ',',
        TokenKind.Colon => ':',
        _ => throw new InvalidOperationException($"Token kind {Kind} is not punctuation."),
    };
}
