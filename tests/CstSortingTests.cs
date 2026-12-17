using Xunit;

namespace JsoncMorph.Tests;

public sealed class CstSortingTests
{
    [Fact]
    public void SortPropertiesPreservesFormatting()
    {
        static void RunTest(string json, string expected)
        {
            var cst = CstRootNode.Parse(json, ParseOptions.Loose);
            var rootObj = cst.ObjectValue!;
            rootObj.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
            Assert.Equal(expected, cst.ToString());

            // result parses cleanly and sorting again is a no-op
            CstRootNode.Parse(cst.ToString(), ParseOptions.Loose);
            var sorted = cst.ToString();
            rootObj.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
            Assert.Equal(sorted, cst.ToString());
        }

        RunTest("{\n  \"b\": 2,\n  \"a\": 1\n}", "{\n  \"a\": 1,\n  \"b\": 2\n}");
        RunTest("{ \"b\": 2, \"a\": 1 }", "{ \"a\": 1, \"b\": 2 }");
        RunTest("{\"b\":2,\"a\":1}", "{\"a\":1,\"b\":2}");
        RunTest("{\n  \"b\": 2,\n  \"a\": 1,\n}", "{\n  \"a\": 1,\n  \"b\": 2,\n}");
        RunTest("{}", "{}");
        RunTest("{ \"a\": 1 }", "{ \"a\": 1 }");
        RunTest("{\n  \"a\": 1,\n  \"b\": 2\n}", "{\n  \"a\": 1,\n  \"b\": 2\n}");
        RunTest("{\n  \"b\": { \"z\": 1 },\n  \"a\": [3,   1]\n}", "{\n  \"a\": [3,   1],\n  \"b\": { \"z\": 1 }\n}");
        RunTest("{\n  b: 2,\n  a: 1\n}", "{\n  a: 1,\n  b: 2\n}");
        RunTest("{\n  \"b\": 2,\n  \"\\u0061\": 1\n}", "{\n  \"\\u0061\": 1,\n  \"b\": 2\n}");
        RunTest(
            "{\n  \"b\": 2,\n  \"a\": \"first\",\n  \"a\": \"second\"\n}",
            "{\n  \"a\": \"first\",\n  \"a\": \"second\",\n  \"b\": 2\n}");
        RunTest("{\n  \"b\": 2\n  \"a\": 1\n}", "{\n  \"a\": 1,\n  \"b\": 2\n}");
        RunTest("{\n  \"b\": 2\n  , \"a\": 1\n}", "{\n  \"a\": 1, \"b\": 2\n\n}");
        RunTest("{ \"b\": 2 , \"a\": 1 }", "{ \"a\": 1, \"b\": 2 }");
        RunTest("{\n  \"b\": 2, \"a\": 1\n}", "{\n  \"a\": 1, \"b\": 2\n}");
        RunTest("{\r\n  \"b\": 2,\r\n  \"a\": 1\r\n}", "{\r\n  \"a\": 1,\r\n  \"b\": 2\r\n}");
    }

    [Fact]
    public void SortPropertiesMovesCommentsAndBlankLines()
    {
        static void RunTest(string json, string expected)
        {
            var cst = CstRootNode.Parse(json);
            var rootObj = cst.ObjectValue!;
            rootObj.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
            Assert.Equal(expected, cst.ToString());
            CstRootNode.Parse(cst.ToString());
        }

        RunTest("{\n  // about b\n  \"b\": 2,\n  \"a\": 1\n}", "{\n  \"a\": 1,\n  // about b\n  \"b\": 2\n}");
        RunTest("{\n  \"b\": 2, // about b\n  \"a\": 1\n}", "{\n  \"a\": 1,\n  \"b\": 2 // about b\n}");
        RunTest("{\n  \"b\": 2,\n  \"a\": 1 // about a\n}", "{\n  \"a\": 1, // about a\n  \"b\": 2\n}");
        RunTest("{ // about the object\n  \"b\": 2,\n  \"a\": 1\n}", "{ // about the object\n  \"a\": 1,\n  \"b\": 2\n}");
        RunTest("{\n  \"b\": 2,\n  \"a\": 1\n  // dangling\n}", "{\n  \"a\": 1,\n  \"b\": 2\n  // dangling\n}");
        RunTest("{ \"b\": 2, /* between */ \"a\": 1 }", "{ /* between */ \"a\": 1, \"b\": 2 }");
        RunTest("{\n  /* about b */\n  \"b\": 2,\n  \"a\": 1\n}", "{\n  \"a\": 1,\n  /* about b */\n  \"b\": 2\n}");
        RunTest("{\n  \"c\": 3,\n  \"a\": 1,\n\n  \"b\": 2\n}", "{\n  \"a\": 1,\n\n  \"b\": 2,\n  \"c\": 3\n}");
        RunTest("{\n  \"b\": 2,\n\n  \"a\": 1\n}", "{\n  \"a\": 1,\n  \"b\": 2\n}");
    }

    [Fact]
    public void SortPropertiesPinningCommentHeaders()
    {
        static void RunTest(string json, string expected)
        {
            var cst = CstRootNode.Parse(json);
            cst.ObjectValue!.SortProperties().PinCommentHeaders().ByKey(p => p.DecodedName, StringComparer.Ordinal);
            Assert.Equal(expected, cst.ToString());
            CstRootNode.Parse(cst.ToString());
        }

        RunTest(
            "{\n  \"prop\": 1,\n\n  // section\n  \"prop2\": 2,\n  \"prop1\": 1\n}",
            "{\n  \"prop\": 1,\n\n  // section\n  \"prop1\": 1,\n  \"prop2\": 2\n}");
        RunTest(
            "{\n  // about b\n  \"b\": 2,\n  \"a\": 1\n}",
            "{\n  \"a\": 1,\n  // about b\n  \"b\": 2\n}");
        RunTest(
            "{\n  \"c\": 3,\n\n  // section\n  // about b\n  \"b\": 2,\n  \"a\": 1\n}",
            "{\n  \"a\": 1,\n\n  // section\n  // about b\n  \"b\": 2,\n  \"c\": 3\n}");
        RunTest(
            "{\n\n  // first\n  \"d\": 4,\n  \"c\": 3,\n\n  // second\n  \"b\": 2,\n  \"a\": 1\n}",
            "{\n\n  // first\n  \"a\": 1,\n  \"b\": 2,\n\n  // second\n  \"c\": 3,\n  \"d\": 4\n}");
        RunTest(
            "{\n  \"c\": 3,\n\n  /* section */\n  \"b\": 2,\n  \"a\": 1\n}",
            "{\n  \"a\": 1,\n\n  /* section */\n  \"b\": 2,\n  \"c\": 3\n}");
    }

    [Fact]
    public void SortPropertiesWithinGroups()
    {
        static void RunTest(string json, string expected)
        {
            var cst = CstRootNode.Parse(json);
            cst.ObjectValue!.SortProperties().WithinGroups().ByKey(p => p.DecodedName, StringComparer.Ordinal);
            Assert.Equal(expected, cst.ToString());
            CstRootNode.Parse(cst.ToString());
        }

        RunTest(
            "{\n  \"m\": 1,\n\n  // section\n  \"z\": 2,\n  \"a\": 3\n}",
            "{\n  \"m\": 1,\n\n  // section\n  \"a\": 3,\n  \"z\": 2\n}");
        RunTest(
            "{\n  \"d\": 4,\n  \"c\": 3,\n\n  \"b\": 2,\n  \"a\": 1\n}",
            "{\n  \"c\": 3,\n  \"d\": 4,\n\n  \"a\": 1,\n  \"b\": 2\n}");
        RunTest(
            "{\n  \"b\": 2,\n\n  \"d\": 4,\n  \"c\": 3,\n}",
            "{\n  \"b\": 2,\n\n  \"c\": 3,\n  \"d\": 4,\n}");
        RunTest(
            "{\n  \"z\": 1,\n\n  \"c\": 3,\n  // about b\n  \"b\": 2,\n  \"a\": 0\n}",
            "{\n  \"z\": 1,\n\n  \"a\": 0,\n  // about b\n  \"b\": 2,\n  \"c\": 3\n}");
    }

    [Fact]
    public void SortPropertiesPinningSomeComments()
    {
        var cst = CstRootNode.Parse("{\n  \"c\": 3,\n\n  // section\n\n  // about b\n  \"b\": 2,\n  \"a\": 1\n}");
        cst.ObjectValue!
            .SortProperties()
            .PinCommentHeadersWith((prop, _) => prop.HasBlankLineBefore() ? 1 : 0)
            .ByKey(p => p.DecodedName, StringComparer.Ordinal);

        Assert.Equal(
            "{\n  \"a\": 1,\n\n  // section\n\n  // about b\n  \"b\": 2,\n  \"c\": 3\n}",
            cst.ToString());
    }

    [Fact]
    public void SortAbortsWhenCallbackMutatesObject()
    {
        var cstRemove = CstRootNode.Parse("{\n  \"b\": 2,\n  \"a\": 1\n}");
        cstRemove.ObjectValue!.SortProperties().ByKey(prop =>
        {
            if (prop.DecodedName == "b")
            {
                prop.Remove();
            }
            return prop.DecodedName;
        }, StringComparer.Ordinal);
        Assert.Equal("{\n  \"a\": 1\n}", cstRemove.ToString());

        var cstReplace = CstRootNode.Parse("{\n  \"b\": 2,\n  \"a\": 1\n}");
        cstReplace.ObjectValue!.SortProperties().ByKey(prop =>
        {
            var name = prop.DecodedName;
            if (name == "b")
            {
                prop.ReplaceWith("zzz", 9);
            }
            return name;
        }, StringComparer.Ordinal);
        Assert.Equal("{\n  \"zzz\": 9,\n  \"a\": 1\n}", cstReplace.ToString());
    }

    [Fact]
    public void SortKeepsLineCommentsEndingTheirLineAndTreeUsable()
    {
        var cst1 = CstRootNode.Parse("{\"b\": 2, \"a\": 1 // about a\n}");
        cst1.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\"a\": 1, // about a\n \"b\": 2\n}", cst1.ToString());
        CstRootNode.Parse(cst1.ToString());

        var cst2 = CstRootNode.Parse("{ \"b\": 2, // about b\n  \"a\": 1 }");
        cst2.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{ \"a\": 1,\n  \"b\": 2 // about b\n }", cst2.ToString());
        CstRootNode.Parse(cst2.ToString());

        var cst3 = CstRootNode.Parse("{\n  \"b\": 2,\n  \"a\": 1\n}");
        var rootObj = cst3.ObjectValue!;
        var b = rootObj.Get("b")!;
        rootObj.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("b", b.DecodedName);
        Assert.Equal(1, b.PropertyIndex);
        b.SetValue(3);
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": 3\n}", cst3.ToString());
    }

    [Fact]
    public void SortElements()
    {
        static void RunTest(string json, string expected)
        {
            var cst = CstRootNode.Parse(json);
            cst.ArrayValue!.SortElements().ByKey(e => e.ToString(), StringComparer.Ordinal);
            Assert.Equal(expected, cst.ToString());
            CstRootNode.Parse(cst.ToString());
        }

        RunTest("[3, 1, 2]", "[1, 2, 3]");
        RunTest("[\n  3,\n  1\n]", "[\n  1,\n  3\n]");
        RunTest("[\n  3,\n  1,\n]", "[\n  1,\n  3,\n]");
        RunTest("[\n  // about 3\n  3,\n  1\n]", "[\n  1,\n  // about 3\n  3\n]");
        RunTest("[\n  3, // about 3\n  1\n]", "[\n  1,\n  3 // about 3\n]");
        RunTest("[2, // about 2\n1]", "[1,\n2 // about 2\n]");
        RunTest("[\n  3,\n\n  1\n]", "[\n  1,\n  3\n]");
        RunTest("[]", "[]");
        RunTest("[1]", "[1]");
    }
}
