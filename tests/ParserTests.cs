using Xunit;

namespace JsoncMorph.Tests;

public sealed class ParserTests
{
    [Fact]
    public void DefaultOptionsAllowCommentsAndTrailingCommasOnly()
    {
        var root = CstRootNode.Parse("""
            {
              // line comment
              "a": 1, /* block comment */
              "b": [1, 2,],
            }
            """);

        Assert.NotNull(root.ObjectValue);
        Assert.Equal(2, root.ObjectValue!.Properties.Count);

        // non-JSONC extensions are disabled by default
        AssertParseError("{ word: 5 }", null, JsoncParseErrorKind.ExpectedStringObjectProperty, "Expected string for object property on line 1 column 3");
        AssertParseError("{ \"k\": 'v' }", null, JsoncParseErrorKind.SingleQuotedStringsNotAllowed, "Single-quoted strings are not allowed on line 1 column 8");
        AssertParseError("{ \"k\": 0xFF }", null, JsoncParseErrorKind.HexadecimalNumbersNotAllowed, "Hexadecimal numbers are not allowed on line 1 column 8");
        AssertParseError("{ \"k\": +42 }", null, JsoncParseErrorKind.UnaryPlusNumbersNotAllowed, "Unary plus on numbers is not allowed on line 1 column 8");
        AssertParseError("[1 2]", null, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 3");
    }

    [Fact]
    public void TryParseReturnsResultOrErrorWithoutThrowing()
    {
        Assert.True(CstRootNode.TryParse("{ \"a\": 1, }", out var root));
        Assert.NotNull(root);
        Assert.Equal("{ \"a\": 1, }", root!.ToString());

        Assert.False(CstRootNode.TryParse("{ \"a\": 1, }", ParseOptions.Strict, out var failedRoot, out var error));
        Assert.Null(failedRoot);
        Assert.NotNull(error);
        Assert.Equal(JsoncParseErrorKind.TrailingCommasNotAllowed, error!.Kind);
        Assert.Equal(1, error.Line);
        Assert.Equal(9, error.Column);
        Assert.Equal(new TextSpan(8, 9), error.Span);
    }

    [Fact]
    public void SyntaxErrorsReportAccuratePositions()
    {
        AssertParseError("[][]", ParseOptions.Loose, JsoncParseErrorKind.MultipleRootJsonValues, "Text cannot contain more than one JSON value on line 1 column 3");
        AssertParseError("{", ParseOptions.Loose, JsoncParseErrorKind.UnterminatedObject, "Unterminated object on line 1 column 1");
        AssertParseError("{ [] }", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedTokenInObject, "Unexpected token in object on line 1 column 3");
        AssertParseError("{ asdf asdf: 5 }", ParseOptions.Loose, JsoncParseErrorKind.ExpectedColonAfterObjectKey, "Expected colon after the string or word in object property on line 1 column 8");
        AssertParseError("[", ParseOptions.Loose, JsoncParseErrorKind.UnterminatedArray, "Unterminated array on line 1 column 1");
        AssertParseError("[:]", ParseOptions.Loose, JsoncParseErrorKind.UnexpectedColon, "Unexpected colon on line 1 column 2");
        AssertParseError("/* test", ParseOptions.Loose, JsoncParseErrorKind.UnterminatedCommentBlock, "Unterminated comment block on line 1 column 1");
        AssertParseError("\" test", ParseOptions.Loose, JsoncParseErrorKind.UnterminatedStringLiteral, "Unterminated string literal on line 1 column 1");
        AssertParseError("{ \"a\": }", ParseOptions.Default, JsoncParseErrorKind.UnexpectedCloseBrace, "Unexpected close brace on line 1 column 8");
        AssertParseError("{ \"a\":", ParseOptions.Default, JsoncParseErrorKind.ExpectedObjectValue, "Expected value after colon in object property on line 1 column 7");
    }

    [Fact]
    public void StrictOptionsRejectAllExtensions()
    {
        AssertParseError("{ \"test\": 5, }", ParseOptions.Strict, JsoncParseErrorKind.TrailingCommasNotAllowed, "Trailing commas are not allowed on line 1 column 12");
        AssertParseError("[ \"test\", ]", ParseOptions.Strict, JsoncParseErrorKind.TrailingCommasNotAllowed, "Trailing commas are not allowed on line 1 column 9");
        AssertParseError("[ \"test\" ] // 1", ParseOptions.Strict, JsoncParseErrorKind.CommentsNotAllowed, "Comments are not allowed on line 1 column 12");
        AssertParseError("[ \"test\" /* 1 */]", ParseOptions.Strict, JsoncParseErrorKind.CommentsNotAllowed, "Comments are not allowed on line 1 column 10");
        AssertParseError("{ word: 5 }", ParseOptions.Strict, JsoncParseErrorKind.ExpectedStringObjectProperty, "Expected string for object property on line 1 column 3");
        AssertParseError("{ true: 5 }", ParseOptions.Strict, JsoncParseErrorKind.ExpectedStringObjectProperty, "Expected string for object property on line 1 column 3");
        AssertParseError("{ \"a\": 1 null: 2 }", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 9");
        AssertParseError("{ \"key\": 'value' }", ParseOptions.Strict, JsoncParseErrorKind.SingleQuotedStringsNotAllowed, "Single-quoted strings are not allowed on line 1 column 10");
        AssertParseError("{ \"key\": 0xFF }", ParseOptions.Strict, JsoncParseErrorKind.HexadecimalNumbersNotAllowed, "Hexadecimal numbers are not allowed on line 1 column 10");
        AssertParseError("{ \"key\": +42 }", ParseOptions.Strict, JsoncParseErrorKind.UnaryPlusNumbersNotAllowed, "Unary plus on numbers is not allowed on line 1 column 10");
        AssertParseError("{ \"key\": .5 }", ParseOptions.Strict, JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed, "Leading or trailing decimal points on numbers are not allowed on line 1 column 10");
        AssertParseError("{ \"key\": 5. }", ParseOptions.Strict, JsoncParseErrorKind.BareDecimalPointNumbersNotAllowed, "Leading or trailing decimal points on numbers are not allowed on line 1 column 10");
        AssertParseError("{ \"key\": -Infinity }", ParseOptions.Strict, JsoncParseErrorKind.NonFiniteNumbersNotAllowed, "Infinity and NaN are not allowed on line 1 column 10");
        AssertParseError("{ \"key\": NaN }", ParseOptions.Strict, JsoncParseErrorKind.UnexpectedWord, "Unexpected word on line 1 column 10");
    }

    [Fact]
    public void StrictOptionsReportAccurateColumnWithUnicodeEmoji()
    {
        AssertParseError(
            "[\"🧑‍🦰\", [",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnterminatedArray,
            "Unterminated array on line 1 column 8");

        AssertParseError(
            "[\"🤷‍♀️\", [",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnterminatedArray,
            "Unterminated array on line 1 column 8");

        AssertParseError(
            "[\"中\u200D文\", [",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnterminatedArray,
            "Unterminated array on line 1 column 10");

        AssertParseError(
            "[\"\u200D😀\", [",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnterminatedArray,
            "Unterminated array on line 1 column 8");

        AssertParseError(
            "[\"中\", [",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnterminatedArray,
            "Unterminated array on line 1 column 8");

        AssertParseError(
            "[\"e\u0301\", [",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnterminatedArray,
            "Unterminated array on line 1 column 7");

        AssertParseError(
            "\uFEFF[\"a\", [",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnterminatedArray,
            "Unterminated array on line 1 column 7");

        AssertParseError(
            "\uFEFF@",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnexpectedToken,
            "Unexpected token on line 1 column 1");

        AssertParseError(
            "\uFEFF\r\n\t@",
            ParseOptions.Strict,
            JsoncParseErrorKind.UnexpectedToken,
            "Unexpected token on line 2 column 2");
    }

    [Fact]
    public void LooseOptionsParseJson5Features()
    {
        var text = """
            {
              CP_CanFuncReqId: 0x7DF,  // 2015
            }
            """;
        var root = CstRootNode.Parse(text, ParseOptions.Loose);
        var prop = root.ObjectValue!.Get("CP_CanFuncReqId")!;
        Assert.Equal("0x7DF", Assert.IsType<CstNumberLit>(prop.Value).RawValue);

        var plusRoot = CstRootNode.Parse("{ \"test\": +42 }", ParseOptions.Loose);
        Assert.Equal("+42", Assert.IsType<CstNumberLit>(plusRoot.ObjectValue!.Get("test")!.Value).RawValue);

        var keywordsRoot = CstRootNode.Parse("{ true: 1, false: null null: true }", ParseOptions.Loose);
        Assert.Equal(
            new[] { "true", "false", "null" },
            keywordsRoot.ObjectValue!.Properties.Select(p => p.DecodedName).ToArray());

        var json5Numbers = CstRootNode.Parse("{ \"a\": .5, \"b\": 5., \"c\": -Infinity, Infinity: NaN }", ParseOptions.Loose);
        var props = json5Numbers.ObjectValue!.Properties;
        Assert.Equal(".5", Assert.IsType<CstNumberLit>(props[0].Value).RawValue);
        Assert.Equal("5.", Assert.IsType<CstNumberLit>(props[1].Value).RawValue);
        Assert.Equal("-Infinity", Assert.IsType<CstNumberLit>(props[2].Value).RawValue);
        Assert.Equal("Infinity", props[3].DecodedName);
        Assert.Equal("NaN", Assert.IsType<CstNumberLit>(props[3].Value).RawValue);
    }

    [Fact]
    public void MissingCommaDetectionWithAndWithoutComments()
    {
        var objText = "{\n  \"name\": \"alice\"\n  \"age\": 25\n}";
        var looseRoot = CstRootNode.Parse(objText, ParseOptions.Loose);
        Assert.Equal("25", Assert.IsType<CstNumberLit>(looseRoot.ObjectValue!.Get("age")!.Value).RawValue);
        AssertParseError(objText, ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 2 column 18");

        var objWithComment = "{\n  \"name\": \"alice\" // comment here\n  \"age\": 25\n}";
        AssertParseError(objWithComment, ParseOptions.Default, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 2 column 18");

        var arrWithComment = "[\n  1 // comment here\n  2\n]";
        AssertParseError(arrWithComment, ParseOptions.Default, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 2 column 4");

        AssertParseError("[1 2]", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 3");
        AssertParseError("[01]", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 3");
        AssertParseError("[\"a\" \"b\"]", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 5");
        AssertParseError("[true false]", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 6");
        AssertParseError("[null null]", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 6");
        AssertParseError("[[1] [2]]", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 5");
        AssertParseError("[{\"a\":1} {\"b\":2}]", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 9");
        AssertParseError("[1 2", ParseOptions.Strict, JsoncParseErrorKind.ExpectedComma, "Expected comma on line 1 column 3");
        AssertParseError("[1", ParseOptions.Strict, JsoncParseErrorKind.UnterminatedArray, "Unterminated array on line 1 column 1");
        AssertParseError("[1 a ]", ParseOptions.Strict, JsoncParseErrorKind.UnexpectedWord, "Unexpected word on line 1 column 4");

        foreach (var valid in new[] { "[]", "[ ]", "[1,2]", "[1 , 2]", "[[1],[2]]", "[{\"a\":1},{\"b\":2}]" })
        {
            Assert.Equal(valid, CstRootNode.Parse(valid, ParseOptions.Strict).ToString());
        }

        foreach (var validTrailing in new[] { "[]", "[1,]", "[1, 2,]", "[[1,],[2,],]" })
        {
            Assert.Equal(validTrailing, CstRootNode.Parse(validTrailing, ParseOptions.Default).ToString());
        }
    }

    [Fact]
    public void DeepNestingLimitPreventsStackOverflow()
    {
        const int depth = 1_000;
        var deepArray = new string('[', depth) + new string(']', depth);
        AssertParseError(
            deepArray,
            ParseOptions.Default,
            JsoncParseErrorKind.NestingDepthExceeded,
            "Maximum nesting depth exceeded on line 1 column 513");

        var deepObject = string.Concat(Enumerable.Repeat("{\"q\":", depth)) + new string('}', depth);
        AssertParseError(
            deepObject,
            ParseOptions.Default,
            JsoncParseErrorKind.NestingDepthExceeded,
            "Maximum nesting depth exceeded on line 1 column 2561");

        // exact depth 512 succeeds for both arrays and objects
        var exactArray = new string('[', 512) + "1" + new string(']', 512);
        Assert.Equal(exactArray, CstRootNode.Parse(exactArray).ToString());

        var exactObject = string.Concat(Enumerable.Repeat("{\"q\":", 512)) + "1" + new string('}', 512);
        Assert.Equal(exactObject, CstRootNode.Parse(exactObject).ToString());

        var shallowLarge = "{\"q\":[" + string.Concat(Enumerable.Repeat("{\"q\":[{}]}, [\"hello\"], ", 1_000)) + "]}";
        var parsed = CstRootNode.Parse(shallowLarge, ParseOptions.Default);
        Assert.Equal(shallowLarge, parsed.ToString());
    }

    [Fact]
    public void ParsesBomAndLooseWordEdgeCases()
    {
        var withBom = "\uFEFF{ \"a\": 1 }";
        Assert.Equal(withBom, CstRootNode.Parse(withBom, ParseOptions.Strict).ToString());

        var looseProps = "{ true_count: 1, true-key: 2, a/*c*/: 3, b//c\n: 4 }";
        var root = CstRootNode.Parse(looseProps, ParseOptions.Loose);
        Assert.Equal(looseProps, root.ToString());
        Assert.Equal(new[] { "true_count", "true-key", "a", "b" }, root.ObjectValue!.Properties.Select(p => p.DecodedName).ToArray());

        AssertParseError("[foo]", ParseOptions.Strict, JsoncParseErrorKind.UnexpectedWord, "Unexpected word on line 1 column 2");
        AssertParseError("{a}", ParseOptions.Loose, JsoncParseErrorKind.ExpectedColonAfterObjectKey, "Expected colon after the string or word in object property on line 1 column 3");
    }

    [Fact]
    public void TextSpanLengthSaturatesAtZeroAndMaxInt()
    {
        Assert.Equal(0, new TextSpan(10, 5).Length);
        Assert.Equal(0, new TextSpan(5, 5).Length);
        Assert.Equal(5, new TextSpan(5, 10).Length);
        Assert.Equal(int.MaxValue, new TextSpan(int.MinValue, int.MaxValue).Length);
    }

    private static void AssertParseError(
        string text,
        ParseOptions? options,
        JsoncParseErrorKind expectedKind,
        string expectedMessage)
    {
        var ex = Assert.Throws<JsoncParseException>(() => CstRootNode.Parse(text, options));
        Assert.Equal(expectedKind, ex.Kind);
        Assert.Equal(expectedMessage, ex.Message);
    }
}
