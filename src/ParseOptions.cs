namespace JsoncMorph;

/// <summary>
/// Options controlling which JSONC and JSON5 extensions are accepted while parsing.
/// Defaults to standard JSONC (comments and trailing commas enabled).
/// </summary>
public sealed record ParseOptions
{
    /// <summary>
    /// Standard JSONC options: comments and trailing commas enabled, all other extensions disabled.
    /// </summary>
    public static ParseOptions Default { get; } = new();

    /// <summary>
    /// Strict RFC 8259 JSON options with all extensions disabled.
    /// </summary>
    public static ParseOptions Strict { get; } = new()
    {
        AllowComments = false,
        AllowTrailingCommas = false,
        AllowLooseObjectPropertyNames = false,
        AllowSingleQuotedStrings = false,
        AllowHexadecimalNumbers = false,
        AllowUnaryPlusNumbers = false,
        AllowMissingCommas = false,
        AllowBareDecimalPointNumbers = false,
        AllowNonFiniteNumbers = false,
        AllowExtendedStringEscapes = false,
    };

    /// <summary>
    /// Loose/JSON5 options with all syntax extensions enabled.
    /// </summary>
    public static ParseOptions Loose { get; } = new()
    {
        AllowComments = true,
        AllowTrailingCommas = true,
        AllowLooseObjectPropertyNames = true,
        AllowSingleQuotedStrings = true,
        AllowHexadecimalNumbers = true,
        AllowUnaryPlusNumbers = true,
        AllowMissingCommas = true,
        AllowBareDecimalPointNumbers = true,
        AllowNonFiniteNumbers = true,
        AllowExtendedStringEscapes = true,
    };

    /// <summary>
    /// Allow <c>//</c> line comments and <c>/* */</c> block comments. Defaults to <c>true</c>.
    /// </summary>
    public bool AllowComments { get; init; } = true;

    /// <summary>
    /// Allow trailing commas in objects and arrays. Defaults to <c>true</c>.
    /// </summary>
    public bool AllowTrailingCommas { get; init; } = true;

    /// <summary>
    /// Allow unquoted words, numbers, and keywords as object property names. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowLooseObjectPropertyNames { get; init; }

    /// <summary>
    /// Allow single-quoted string literals. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowSingleQuotedStrings { get; init; }

    /// <summary>
    /// Allow hexadecimal number literals such as <c>0xFF</c>. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowHexadecimalNumbers { get; init; }

    /// <summary>
    /// Allow unary plus signs on numbers such as <c>+42</c>. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowUnaryPlusNumbers { get; init; }

    /// <summary>
    /// Allow missing commas between object properties or array elements. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowMissingCommas { get; init; }

    /// <summary>
    /// Allow leading or trailing decimal points on numbers such as <c>.5</c> or <c>5.</c>. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowBareDecimalPointNumbers { get; init; }

    /// <summary>
    /// Allow <c>Infinity</c>, <c>-Infinity</c>, <c>+Infinity</c>, and <c>NaN</c> numbers. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowNonFiniteNumbers { get; init; }

    /// <summary>
    /// Allow JSON5 string escapes such as <c>\x41</c>, <c>\v</c>, and line continuations. Defaults to <c>false</c>.
    /// </summary>
    public bool AllowExtendedStringEscapes { get; init; }

    /// <summary>
    /// Maximum allowed nesting depth for containers. Defaults to <c>512</c>.
    /// </summary>
    public int MaxNestingDepth { get; init; } = 512;
}
