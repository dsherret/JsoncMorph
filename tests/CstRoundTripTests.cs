using Xunit;

namespace JsoncMorph.Tests;

public sealed class CstRoundTripTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   \t  \r\n  ")]
    [InlineData("// only comment")]
    [InlineData("// line 1\r\n/* block */\n")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("-0.123e+45")]
    [InlineData("/*1*/{ // 2\n    /*3*/\"a\"/*4*/: /*5*/5/*6*/, //7\n    \"b\": /*8*/[/*9*/]/*10*/,//11\n    \"c\": null\n/*13*/} // 14")]
    [InlineData("[\n  \"testing\\\" testing\",\n  \"testing\\\\ testing\"\n]")]
    [InlineData("// 3 bytes: ℝ\n\"2: ß\"")]
    [InlineData("{\r\n\t\"a\": \"\\u0041\\uD83D\\uDE00\",\r\n\t\"b\": [1, 2, 3,],\r\n}\r\n")]
    [InlineData("{\r  // lone CR\r  \"k\": 1,\r}")]
    public void ExactRoundTripStandardJsonc(string input)
    {
        var root = CstRootNode.Parse(input);
        Assert.Equal(input, root.ToString());
    }

    [Theory]
    [InlineData("{\n    myProp: \"test\",\n    other: \"asdf\",\n    asdf-test: \"test\",\n    oo43o : 5,\n    jnm44 : 3,\n    456 : 34\n}")]
    [InlineData("[.5, -.5, +5., 5.e3, NaN, Infinity, -Infinity, 0xFF]")]
    [InlineData("{\r  // a\r  'k': 'line\\\ncontinued \\x41\\v',\u2028  // b\r  \"it\\'s\": 1,\r}")]
    public void ExactRoundTripLooseJson5(string input)
    {
        var root = CstRootNode.Parse(input, ParseOptions.Loose);
        Assert.Equal(input, root.ToString());
    }

    [Fact]
    public void TreeNavigationPropertiesWork()
    {
        var text = "{\n  // c1\n  \"a\": 1,\n  \"b\": [10, 20, 30]\n}";
        var root = CstRootNode.Parse(text);
        Assert.Null(root.Parent);
        Assert.Same(root, root.RootNode);

        var obj = root.ObjectValue!;
        Assert.Same(root, obj.Parent);
        Assert.Same(root, obj.RootNode);

        var propA = obj.Get("a")!;
        var propB = obj.Get("b")!;
        Assert.Equal(0, propA.PropertyIndex);
        Assert.Equal(1, propB.PropertyIndex);
        Assert.Null(propA.PreviousProperty);
        Assert.Same(propB, propA.NextProperty);
        Assert.Same(propA, propB.PreviousProperty);
        Assert.Null(propB.NextProperty);

        var arr = propB.ArrayValue!;
        var elements = arr.Elements;
        Assert.Equal(3, elements.Count);
        for (var i = 0; i < elements.Count; i++)
        {
            Assert.Equal(i, elements[i].ElementIndex);
        }

        var elem20 = elements[1];
        Assert.Same(arr, elem20.Parent);
        Assert.Same(root, elem20.RootNode);
        var ancestors = elem20.Ancestors().ToList();
        Assert.Equal(new CstContainerNode[] { arr, propB, obj, root }, ancestors);

        Assert.NotNull(elem20.PreviousSibling);
        Assert.NotNull(elem20.NextSibling);
        Assert.Contains(arr.Children, c => ReferenceEquals(c, elem20));
    }

    [Fact]
    public void PropertyAndElementIndexHelpers()
    {
        var objCst = CstRootNode.Parse("{ \"prop\": 1, \"prop2\": 2, \"prop3\": 3 }");
        var obj = objCst.ObjectValue!;
        var props = obj.Properties;
        for (var i = 0; i < props.Count; i++)
        {
            Assert.Equal(i, props[i].PropertyIndex);
        }

        var arrCst = CstRootNode.Parse("[1, 2, true ,false]");
        var arr = arrCst.ArrayValue!;
        var elems = arr.Elements;
        for (var i = 0; i < elems.Count; i++)
        {
            Assert.Equal(i, elems[i].ElementIndex);
        }
    }

    [Fact]
    public void ObjectGetMatchesEscapedSingleQuotedWordAndInvalidRawKeys()
    {
        var root = CstRootNode.Parse(
            "{ \"\": 0, \"plain\": 1, 'single': 2, 'a\"b': 3, word_key: 4, \"\\u0061\": 5, \"q\\\"r\": 6, \"s\\\\t\": 7, \"a\\nb\": 8 }",
            ParseOptions.Loose);
        var obj = root.ObjectValue!;

        Assert.Equal("0", obj.Get("")?.Value?.ToString());
        Assert.Equal("1", obj.Get("plain")?.Value?.ToString());
        Assert.Null(obj.Get("plai"));
        Assert.Null(obj.Get("plainx"));
        Assert.Equal("2", obj.Get("single")?.Value?.ToString());
        Assert.Equal("3", obj.Get("a\"b")?.Value?.ToString());
        Assert.Equal("4", obj.Get("word_key")?.Value?.ToString());
        Assert.Equal("5", obj.Get("a")?.Value?.ToString());
        Assert.Equal("6", obj.Get("q\"r")?.Value?.ToString());
        Assert.Equal("7", obj.Get("s\\t")?.Value?.ToString());
        Assert.Equal("8", obj.Get("a\nb")?.Value?.ToString());
        Assert.Null(obj.Get("a\\nb"));

        // manually corrupt raw keys via SetRawValue to ensure fast path never accepts invalid raw strings
        var plainKey = (CstStringLit)obj.Get("plain")!.Name!;
        plainKey.SetRawValue("\"a\"b\"");
        Assert.Null(obj.Get("a\"b\""));
        Assert.Equal("3", obj.Get("a\"b")?.Value?.ToString()); // still matches valid 'a"b', not corrupted plainKey

        plainKey.SetRawValue("\"a\nb\"");
        Assert.Equal("8", obj.Get("a\nb")?.Value?.ToString()); // matches valid "a\nb", not raw unescaped newline

        plainKey.SetRawValue("\"x\"trailing");
        Assert.Null(obj.Get("x"));

        plainKey.SetRawValue("\"unterminated");
        Assert.Null(obj.Get("unterminated"));

        var singleKey = (CstStringLit)obj.Get("single")!.Name!;
        singleKey.SetRawValue("'x'y'");
        Assert.Null(obj.Get("x'y"));

        // literal backslash sequence with equal length must not match raw characters
        plainKey.SetRawValue("\"z\\n\"");
        Assert.Null(obj.Get("z\\n"));
        Assert.Same(plainKey.Parent, obj.Get("z\n"));

        // length 0/1 invalid raw keys, line-continuation escape, and surrogate-pair escape
        plainKey.SetRawValue("");
        Assert.Null(obj.Get("plain"));
        plainKey.SetRawValue("\"");
        Assert.Null(obj.Get("plain"));

        var lineContRoot = CstRootNode.Parse("{ \"k\": 1 }");
        var lineContProp = lineContRoot.ObjectValue!.Get("k")!;
        ((CstStringLit)lineContProp.Name!).SetRawValue("\"\\\n\"");
        Assert.Same(lineContProp, lineContRoot.ObjectValue!.Get(""));

        var surrogateRoot = CstRootNode.Parse("{ \"\\uD83D\\uDE00\": 42 }");
        Assert.Equal("42", surrogateRoot.ObjectValue!.Get("\U0001F600")?.Value?.ToString());
    }

    [Fact]
    public void SourceBackedLeafNodesReadAndMutateCleanly()
    {
        var longSpaces = new string(' ', 40);
        var longTabs = new string('\t', 20);
        var input = $"\uFEFF{{{longSpaces}// line\n{longTabs}word: 'hello', \"num\": 42, /* block\nline2 */ \"mix\": \t 1 }}";
        var root = CstRootNode.Parse(input, ParseOptions.Loose);
        Assert.Equal(input, root.ToString());

        var obj = root.ObjectValue!;
        var wordProp = obj.Get("word")!;
        var wordName = (CstWordLit)wordProp.Name!;
        Assert.Equal("word", wordName.RawValue);
        wordName.SetRawValue("renamed");
        Assert.Equal("renamed", wordName.RawValue);
        Assert.Same(wordProp, obj.Get("renamed"));

        var strVal = (CstStringLit)wordProp.Value!;
        Assert.Equal("'hello'", strVal.RawValue);
        Assert.Equal("hello", strVal.DecodedValue);
        strVal.SetValue("it's");
        Assert.Equal("'it\\'s'", strVal.RawValue);
        Assert.Equal("it's", strVal.DecodedValue);

        var numVal = (CstNumberLit)obj.Get("num")!.Value!;
        Assert.Equal("42", numVal.RawValue);
        numVal.SetRawValue("99");
        Assert.Equal("99", numVal.RawValue);

        var comments = obj.Children.OfType<CstComment>().ToList();
        Assert.Equal(2, comments.Count);
        Assert.True(comments[0].IsLineComment);
        Assert.False(comments[0].IsBlockComment);
        Assert.False(comments[1].IsLineComment);
        Assert.True(comments[1].IsBlockComment);
        comments[0].SetRawValue("/* now block */");
        Assert.True(comments[0].IsBlockComment);

        var wsNodes = obj.Children.OfType<CstWhitespace>().ToList();
        Assert.Contains(wsNodes, ws => ws.Value == longSpaces);
        Assert.Contains(wsNodes, ws => ws.Value == longTabs);
        wsNodes[0].SetValue("  ");
        Assert.Equal("  ", wsNodes[0].Value);

        // leading BOM followed by spaces splits into separate CstWhitespace nodes
        var bomRoot = CstRootNode.Parse("\uFEFF  {}");
        Assert.Equal(3, bomRoot.ChildCount);
        Assert.Equal("\uFEFF", Assert.IsType<CstWhitespace>(bomRoot.ChildAtIndex(0)).Value);
        Assert.Equal("  ", Assert.IsType<CstWhitespace>(bomRoot.ChildAtIndex(1)).Value);
        Assert.IsType<CstObject>(bomRoot.ChildAtIndex(2));
    }

    [Fact]
    public void ToStrictJsonHandlesPlainEscapedControlAndInvalidStrings()
    {
        var input = "{ \"plain\": \"ok\", 'sq': 'v\\x41', \"del\": \"a\u007Fb\", \"c1\": \"a\u0085b\", \"hex\": 0x10, wordKey: 1 }";
        var root = CstRootNode.Parse(input, ParseOptions.Loose);
        Assert.Equal(
            "{\"plain\":\"ok\",\"sq\":\"vA\",\"del\":\"a\\u007fb\",\"c1\":\"a\\u0085b\",\"hex\":16,\"wordKey\":1}",
            root.ToStrictJson());

        // invalid raw string property key is skipped; invalid raw string property value is skipped
        var obj = root.ObjectValue!;
        ((CstStringLit)obj.Get("plain")!.Name!).SetRawValue("\"bad");
        ((CstStringLit)obj.Get("sq")!.Value!).SetRawValue("\"bad");
        Assert.Equal(
            "{\"del\":\"a\\u007fb\",\"c1\":\"a\\u0085b\",\"hex\":16,\"wordKey\":1}",
            root.ToStrictJson());
    }
}
