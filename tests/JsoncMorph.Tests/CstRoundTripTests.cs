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
}
