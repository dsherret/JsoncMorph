using JsoncMorph.Internal;
using Xunit;

namespace JsoncMorph.Tests;

public sealed class ScannerTests
{
    [Fact]
    public void TokenizesStringsAndEscapes()
    {
        AssertTokens(
            "\"t\\\"est\", \"\\t\\r\\n\\n\\u0020 test\\n other\",",
            ParseOptions.Loose,
            (TokenKind.String, "t\"est"),
            (TokenKind.Comma, null),
            (TokenKind.String, "\t\r\n\n  test\n other"),
            (TokenKind.Comma, null));
    }

    [Fact]
    public void TokenizesTextAroundEscapesAndMultibyteChars()
    {
        AssertTokens(
            "\"ab\\ncdé\\t€fg\\\\'h'ü\", 'a\\'\"b\"é\\n', \"\\nx\", \"é\\n€\", \"xéyz\",",
            ParseOptions.Loose,
            (TokenKind.String, "ab\ncdé\t€fg\\'h'ü"),
            (TokenKind.Comma, null),
            (TokenKind.String, "a'\"b\"é\n"),
            (TokenKind.Comma, null),
            (TokenKind.String, "\nx"),
            (TokenKind.Comma, null),
            (TokenKind.String, "é\n€"),
            (TokenKind.Comma, null),
            (TokenKind.String, "xéyz"),
            (TokenKind.Comma, null));
    }

    [Fact]
    public void TokenizesSurrogatePairEscapes()
    {
        AssertTokens(
            "\"\\uD83D\\uDE00\", \"\\uD83E\\uDDD1\\u200D\\uD83E\\uDDB0\"",
            ParseOptions.Default,
            (TokenKind.String, "😀"),
            (TokenKind.Comma, null),
            (TokenKind.String, "🧑‍🦰"));
    }

    [Fact]
    public void ErrorsOnInvalidUnicodeSurrogateEscapes()
    {
        AssertScanError(
            "\"\\uDF06\"",
            ParseOptions.Loose,
            JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
            "Invalid unicode escape sequence. 'DF06 (unpaired low surrogate)' is not a valid UTF-8 character on line 1 column 2");

        AssertScanError(
            "\"\\uD83D\"",
            ParseOptions.Loose,
            JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
            "Invalid unicode escape sequence. 'D83D (unpaired high surrogate)' is not a valid UTF-8 character on line 1 column 2");

        AssertScanError(
            "\"\\uD83D\\u0041\"",
            ParseOptions.Loose,
            JsoncParseErrorKind.InvalidUnicodeEscapeSequence,
            "Invalid unicode escape sequence. 'D83D (high surrogate not followed by low surrogate)' is not a valid UTF-8 character on line 1 column 2");

        AssertScanError(
            "\"\\u12\"",
            ParseOptions.Loose,
            JsoncParseErrorKind.ExpectedFourHexDigits,
            "Expected four hex digits on line 1 column 2");
    }

    [Fact]
    public void ErrorsOnUnterminatedStringsWithEscapes()
    {
        AssertScanError("\"a\\nbcé", ParseOptions.Loose, JsoncParseErrorKind.UnterminatedStringLiteral, "Unterminated string literal on line 1 column 1");
        AssertScanError("\"a\\nbc\\", ParseOptions.Loose, JsoncParseErrorKind.UnterminatedStringLiteral, "Unterminated string literal on line 1 column 1");
    }

    [Fact]
    public void ErrorsEscapingQuotesInOppositeQuoteStyle()
    {
        var noExtended = ParseOptions.Loose with { AllowExtendedStringEscapes = false };
        AssertScanError(
            "\"t\\'est\"",
            noExtended,
            JsoncParseErrorKind.InvalidEscapeInDoubleQuoteString,
            "Invalid escape in double quote string on line 1 column 3");

        AssertScanError(
            "'t\\\"est'",
            noExtended,
            JsoncParseErrorKind.InvalidEscapeInSingleQuoteString,
            "Invalid escape in single quote string on line 1 column 3");
    }

    [Fact]
    public void TokenizesSingleQuotedStrings()
    {
        AssertTokens(
            "'t\\'est','a',",
            ParseOptions.Loose,
            (TokenKind.String, "t'est"),
            (TokenKind.Comma, null),
            (TokenKind.String, "a"),
            (TokenKind.Comma, null));
    }

    [Fact]
    public void TokenizesExtendedStringEscapes()
    {
        AssertTokens(
            "\"it\\'s\", 'say \\\"hi\\\"', '\\v\\0\\x41\\a', 'a\\\nb', 'a\\\rb', 'a\\\r\nb', 'a\\\u2028b', 'a\\\u2029b'",
            ParseOptions.Loose,
            (TokenKind.String, "it's"),
            (TokenKind.Comma, null),
            (TokenKind.String, "say \"hi\""),
            (TokenKind.Comma, null),
            (TokenKind.String, "\v\0Aa"),
            (TokenKind.Comma, null),
            (TokenKind.String, "ab"),
            (TokenKind.Comma, null),
            (TokenKind.String, "ab"),
            (TokenKind.Comma, null),
            (TokenKind.String, "ab"),
            (TokenKind.Comma, null),
            (TokenKind.String, "ab"),
            (TokenKind.Comma, null),
            (TokenKind.String, "ab"));
    }

    [Fact]
    public void ErrorsOnInvalidExtendedStringEscapes()
    {
        AssertScanError("\"\\1\"", ParseOptions.Loose, JsoncParseErrorKind.InvalidEscape, "Invalid escape on line 1 column 2");
        AssertScanError("\"\\01\"", ParseOptions.Loose, JsoncParseErrorKind.InvalidEscape, "Invalid escape on line 1 column 2");
        AssertScanError("\"\\x4\"", ParseOptions.Loose, JsoncParseErrorKind.ExpectedTwoHexDigits, "Expected two hex digits on line 1 column 2");

        var noExtended = ParseOptions.Loose with { AllowExtendedStringEscapes = false };
        AssertScanError("\"\\v\"", noExtended, JsoncParseErrorKind.InvalidEscape, "Invalid escape on line 1 column 2");
        AssertScanError("\"a\\\nb\"", noExtended, JsoncParseErrorKind.InvalidEscape, "Invalid escape on line 1 column 3");
    }

    [Fact]
    public void EndsLineCommentAtLoneCarriageReturn()
    {
        AssertTokens(
            "//a\r1,//b\u20282\n3",
            ParseOptions.Loose,
            (TokenKind.CommentLine, "a"),
            (TokenKind.Number, "1"),
            (TokenKind.Comma, null),
            (TokenKind.CommentLine, "b\u20282"),
            (TokenKind.Number, "3"));

        AssertScanError("//x\r@", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedToken, "Unexpected token on line 2 column 1");
        AssertScanError("//x\r\n@", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedToken, "Unexpected token on line 2 column 1");
    }

    [Fact]
    public void TokenizesNumbersAndExtensions()
    {
        AssertTokens(
            "0, 0.123, -198, 0e-345, 0.3e+025, 1e1,",
            ParseOptions.Default,
            (TokenKind.Number, "0"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "0.123"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "-198"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "0e-345"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "0.3e+025"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "1e1"),
            (TokenKind.Comma, null));

        AssertTokens(
            "0x7DF, 0xFF, 0x123ABC, 0xabc, 0X1F",
            ParseOptions.Loose,
            (TokenKind.Number, "0x7DF"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "0xFF"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "0x123ABC"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "0xabc"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "0X1F"));

        AssertTokens(
            "+42, +0.5, +1e10, +0xFF",
            ParseOptions.Loose,
            (TokenKind.Number, "+42"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "+0.5"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "+1e10"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "+0xFF"));

        AssertTokens(
            ".5, -.5, +.5, 5., -5., 5.e3",
            ParseOptions.Loose,
            (TokenKind.Number, ".5"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "-.5"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "+.5"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "5."),
            (TokenKind.Comma, null),
            (TokenKind.Number, "-5."),
            (TokenKind.Comma, null),
            (TokenKind.Number, "5.e3"));

        AssertTokens(
            "Infinity, -Infinity, +Infinity, NaN, -NaN, Infinityx",
            ParseOptions.Loose,
            (TokenKind.Number, "Infinity"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "-Infinity"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "+Infinity"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "NaN"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "-NaN"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "Infinityx"));

        AssertTokens(
            "-Infinity-1, Infinity-1, NaN-1",
            ParseOptions.Loose,
            (TokenKind.Number, "-Infinity"),
            (TokenKind.Number, "-1"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "Infinity"),
            (TokenKind.Number, "-1"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "NaN"),
            (TokenKind.Number, "-1"));

        AssertScanError("-NaN_", ParseOptions.Loose, JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign, "Expected digit following negative sign on line 1 column 2");
        AssertScanError("-Infinity-key", ParseOptions.Loose, JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign, "Expected digit following negative sign on line 1 column 2");
        AssertScanError("+NaN_", ParseOptions.Loose, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 2");
        AssertScanError("-Infinity-Infinity", ParseOptions.Strict, JsoncParseErrorKind.NonFiniteNumbersNotAllowed, "Infinity and NaN are not allowed on line 1 column 1");

        // linear time on long consecutive -NaN chains without commas
        var chain = string.Concat(Enumerable.Repeat("-NaN", 2_000));
        var chainScanner = new Scanner(chain, ParseOptions.Loose);
        var count = 0;
        while (chainScanner.Scan() is { } tok)
        {
            Assert.Equal(TokenKind.Number, tok.Kind);
            Assert.Equal("-NaN", tok.StringValue);
            count++;
        }
        Assert.Equal(2_000, count);
    }

    [Fact]
    public void ErrorsOnInvalidNumbersAndWords()
    {
        AssertScanError("{ &test }", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedToken, "Unexpected token on line 1 column 3");
        AssertScanError(".", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedToken, "Unexpected token on line 1 column 1");
        AssertScanError("-.", ParseOptions.Loose, JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign, "Expected digit following negative sign on line 1 column 2");
        AssertScanError("-Infinit", ParseOptions.Loose, JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign, "Expected digit following negative sign on line 1 column 2");
        AssertScanError("1ea", ParseOptions.Loose, JsoncParseErrorKind.ExpectedPlusMinusOrDigitInNumberLiteral, "Expected plus, minus, or digit in number literal on line 1 column 3");
        AssertScanError("1e-a", ParseOptions.Loose, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 4");
        AssertScanError("0x", ParseOptions.Loose, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 3");
    }

    [Fact]
    public void TokenizesSimpleTokensAndComments()
    {
        AssertTokens(
            "{}[],:true,false,null,",
            ParseOptions.Default,
            (TokenKind.OpenBrace, null),
            (TokenKind.CloseBrace, null),
            (TokenKind.OpenBracket, null),
            (TokenKind.CloseBracket, null),
            (TokenKind.Comma, null),
            (TokenKind.Colon, null),
            (TokenKind.Boolean, "true"),
            (TokenKind.Comma, null),
            (TokenKind.Boolean, "false"),
            (TokenKind.Comma, null),
            (TokenKind.Null, null),
            (TokenKind.Comma, null));

        AssertTokens(
            "//test\n//t\r\n// test\n,",
            ParseOptions.Default,
            (TokenKind.CommentLine, "test"),
            (TokenKind.CommentLine, "t"),
            (TokenKind.CommentLine, " test"),
            (TokenKind.Comma, null));

        AssertTokens(
            "/*test\n *//* test*/,",
            ParseOptions.Default,
            (TokenKind.CommentBlock, "test\n "),
            (TokenKind.CommentBlock, " test"),
            (TokenKind.Comma, null));
    }

    [Fact]
    public void HandlesBomAndRejectsNelWhitespace()
    {
        AssertTokens(
            "\uFEFF{ a\uFEFF:\v1,\f2 }",
            ParseOptions.Loose,
            (TokenKind.OpenBrace, null),
            (TokenKind.Word, "a"),
            (TokenKind.Colon, null),
            (TokenKind.Number, "1"),
            (TokenKind.Comma, null),
            (TokenKind.Number, "2"),
            (TokenKind.CloseBrace, null));

        AssertScanError("\u00851", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedToken, "Unexpected token on line 1 column 1");
        AssertScanError("a\u0085:1", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedToken, "Unexpected token on line 1 column 1");
    }

    [Fact]
    public void ScansKeywordsHyphensAndWordBoundariesAccurately()
    {
        AssertTokens(
            "true_count, false_flag, null_val, Infinity_count, NaN_val",
            ParseOptions.Loose,
            (TokenKind.Word, "true_count"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "false_flag"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "null_val"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "Infinity_count"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "NaN_val"));

        AssertTokens(
            "true-key, false-key, null-key, Infinity-key, NaN-key, true-Infinity-key",
            ParseOptions.Loose,
            (TokenKind.Word, "true-key"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "false-key"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "null-key"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "Infinity-key"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "NaN-key"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "true-Infinity-key"));

        AssertTokens(
            "true-1, false-.5, null-Infinity, true-NaN",
            ParseOptions.Loose,
            (TokenKind.Boolean, "true"),
            (TokenKind.Number, "-1"),
            (TokenKind.Comma, null),
            (TokenKind.Boolean, "false"),
            (TokenKind.Number, "-.5"),
            (TokenKind.Comma, null),
            (TokenKind.Null, null),
            (TokenKind.Number, "-Infinity"),
            (TokenKind.Comma, null),
            (TokenKind.Boolean, "true"),
            (TokenKind.Number, "-NaN"));

        // when non-finite numbers are disabled, true-Infinity scans as a single word
        var looseNoNonFinite = ParseOptions.Loose with { AllowNonFiniteNumbers = false };
        AssertTokens("true-Infinity", looseNoNonFinite, (TokenKind.Word, "true-Infinity"));

        // words end at comments and structural punctuation
        AssertTokens(
            "{a/*c*/:1,b//line\n:2}[foo]",
            ParseOptions.Loose,
            (TokenKind.OpenBrace, null),
            (TokenKind.Word, "a"),
            (TokenKind.CommentBlock, "c"),
            (TokenKind.Colon, null),
            (TokenKind.Number, "1"),
            (TokenKind.Comma, null),
            (TokenKind.Word, "b"),
            (TokenKind.CommentLine, "line"),
            (TokenKind.Colon, null),
            (TokenKind.Number, "2"),
            (TokenKind.CloseBrace, null),
            (TokenKind.OpenBracket, null),
            (TokenKind.Word, "foo"),
            (TokenKind.CloseBracket, null));
    }

    [Fact]
    public void ValidatesControlCharsAndEscapeRangesInStrings()
    {
        for (var ch = 0; ch < 0x20; ch++)
        {
            var raw = $"\"a{(char)ch}b\"";
            var ex = AssertScanError(raw, ParseOptions.Loose, JsoncParseErrorKind.UnescapedControlCharacterInString, "Unescaped control character in string literal on line 1 column 3");
            Assert.Equal(new TextSpan(2, 3), ex.Span);

            // after an escape sequence too
            var rawAfterEscape = $"\"\\n{(char)ch}b\"";
            var ex2 = AssertScanError(rawAfterEscape, ParseOptions.Loose, JsoncParseErrorKind.UnescapedControlCharacterInString, "Unescaped control character in string literal on line 1 column 4");
            Assert.Equal(new TextSpan(3, 4), ex2.Span);

            // backslash-escaped control chars are rejected except \r and \n line continuations
            if (ch != '\r' && ch != '\n')
            {
                var escapedRaw = $"\"\\{(char)ch}\"";
                var exEsc = AssertScanError(escapedRaw, ParseOptions.Loose, JsoncParseErrorKind.InvalidEscape, "Invalid escape on line 1 column 2");
                Assert.Equal(new TextSpan(1, 3), exEsc.Span);
            }
        }

        // exact character ranges for string escape errors
        Assert.Equal(new TextSpan(1, 7), AssertScanError("\"\\uD83D\"", ParseOptions.Default, JsoncParseErrorKind.InvalidUnicodeEscapeSequence, "Invalid unicode escape sequence. 'D83D (unpaired high surrogate)' is not a valid UTF-8 character on line 1 column 2").Span);
        Assert.Equal(new TextSpan(1, 7), AssertScanError("\"\\uD83D\\n\"", ParseOptions.Default, JsoncParseErrorKind.InvalidUnicodeEscapeSequence, "Invalid unicode escape sequence. 'D83D (unpaired high surrogate)' is not a valid UTF-8 character on line 1 column 2").Span);
        Assert.Equal(new TextSpan(1, 13), AssertScanError("\"\\uD83D\\u0041\"", ParseOptions.Default, JsoncParseErrorKind.InvalidUnicodeEscapeSequence, "Invalid unicode escape sequence. 'D83D (high surrogate not followed by low surrogate)' is not a valid UTF-8 character on line 1 column 2").Span);
        Assert.Equal(new TextSpan(7, 11), AssertScanError("\"\\uD83D\\u12\"", ParseOptions.Default, JsoncParseErrorKind.ExpectedFourHexDigits, "Expected four hex digits on line 1 column 8").Span);
        Assert.Equal(new TextSpan(1, 5), AssertScanError("\"\\u12\"", ParseOptions.Default, JsoncParseErrorKind.ExpectedFourHexDigits, "Expected four hex digits on line 1 column 2").Span);
        Assert.Equal(new TextSpan(1, 6), AssertScanError("\"\\u12g4\"", ParseOptions.Default, JsoncParseErrorKind.ExpectedFourHexDigits, "Expected four hex digits on line 1 column 2").Span);
        Assert.Equal(new TextSpan(1, 4), AssertScanError("\"\\x4\"", ParseOptions.Loose, JsoncParseErrorKind.ExpectedTwoHexDigits, "Expected two hex digits on line 1 column 2").Span);
        Assert.Equal(new TextSpan(1, 4), AssertScanError("\"\\01\"", ParseOptions.Loose, JsoncParseErrorKind.InvalidEscape, "Invalid escape on line 1 column 2").Span);

        // standalone DecodeRawString rejects missing delimiters and trailing text
        Assert.False(StringCodec.TryDecodeRawString("", out _));
        Assert.False(StringCodec.TryDecodeRawString("abc", out _));
        Assert.False(StringCodec.TryDecodeRawString("\"a\"trailing", out _));
        Assert.False(StringCodec.TryDecodeRawString("\"a\" ", out _));
        Assert.False(StringCodec.TryDecodeRawString("'a\"", out _));
        Assert.True(StringCodec.TryDecodeRawString("\"ok\"", out var decoded));
        Assert.Equal("ok", decoded);
    }

    [Fact]
    public void ReportsFullTokenSpansAndClearsCurrentTokenOnScanError()
    {
        // invalid unary + reports ExpectedDigit regardless of AllowUnaryPlusNumbers
        foreach (var opts in new[] { ParseOptions.Strict, ParseOptions.Loose })
        {
            AssertScanError("+foo", opts, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 2");
            AssertScanError("+", opts, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 2");
            AssertScanError("+.", opts, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 2");
            AssertScanError("+-1", opts, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 2");
            AssertScanError("++1", opts, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 2");
            AssertScanError("-+1", opts, JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign, "Expected digit following negative sign on line 1 column 2");
            AssertScanError("--1", opts, JsoncParseErrorKind.ExpectedDigitFollowingNegativeSign, "Expected digit following negative sign on line 1 column 2");
            AssertScanError("0x+1", opts, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 3");
            AssertScanError("0x-1", opts, JsoncParseErrorKind.ExpectedDigit, "Expected digit on line 1 column 3");
        }

        // full token spans for disallowed numeric extensions
        Assert.Equal(new TextSpan(0, 3), AssertScanError("+42", ParseOptions.Strict, JsoncParseErrorKind.UnaryPlusNumbersNotAllowed, "Unary plus on numbers is not allowed on line 1 column 1").Span);
        Assert.Equal(new TextSpan(0, 4), AssertScanError("0xFF", ParseOptions.Strict, JsoncParseErrorKind.HexadecimalNumbersNotAllowed, "Hexadecimal numbers are not allowed on line 1 column 1").Span);
        Assert.Equal(new TextSpan(0, 5), AssertScanError("-0xFF", ParseOptions.Strict, JsoncParseErrorKind.HexadecimalNumbersNotAllowed, "Hexadecimal numbers are not allowed on line 1 column 1").Span);
        Assert.Equal(new TextSpan(0, 2), AssertScanError(".5", ParseOptions.Strict, JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed, "Leading or trailing decimal points on numbers are not allowed on line 1 column 1").Span);
        Assert.Equal(new TextSpan(0, 3), AssertScanError("-.5", ParseOptions.Strict, JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed, "Leading or trailing decimal points on numbers are not allowed on line 1 column 1").Span);
        Assert.Equal(new TextSpan(0, 2), AssertScanError("5.", ParseOptions.Strict, JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed, "Leading or trailing decimal points on numbers are not allowed on line 1 column 1").Span);
        Assert.Equal(new TextSpan(0, 4), AssertScanError("5.e3", ParseOptions.Strict, JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed, "Leading or trailing decimal points on numbers are not allowed on line 1 column 1").Span);

        // CurrentToken is cleared when Scan throws
        var scanner = new Scanner("1 @", ParseOptions.Default);
        Assert.NotNull(scanner.Scan());
        Assert.NotNull(scanner.CurrentToken);
        Assert.Throws<JsoncParseException>(() => scanner.Scan());
        Assert.Null(scanner.CurrentToken);
    }

    private static void AssertTokens(string text, ParseOptions options, params (TokenKind Kind, string? Value)[] expected)
    {
        var scanner = new Scanner(text, options);
        var actual = new List<(TokenKind Kind, string? Value)>();
        while (scanner.Scan() is { } token)
        {
            var value = token.Kind == TokenKind.Boolean
                ? (token.BoolValue ? "true" : "false")
                : token.StringValue;
            actual.Add((token.Kind, value));
        }

        Assert.Equal(expected, actual);
    }

    private static JsoncParseException AssertScanError(
        string text,
        ParseOptions options,
        JsoncParseErrorKind expectedKind,
        string expectedMessage)
    {
        var scanner = new Scanner(text, options);
        var ex = Assert.Throws<JsoncParseException>(() =>
        {
            while (scanner.Scan().HasValue)
            {
            }
        });

        Assert.Equal(expectedKind, ex.Kind);
        Assert.Equal(expectedMessage, ex.Message);
        return ex;
    }
}
