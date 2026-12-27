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
        RunTest("{\n  \"b\": 2\n  , \"a\": 1\n}", "{\n  \"a\": 1, \"b\": 2\n}");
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

    [Fact]
    public void SortPreservesCommentsAndIndentationInMixedLineAndInlineContainers()
    {
        // full-line leading comment moves into an inline slot -> breaks onto new line with copied indentation
        var mixed1 = CstRootNode.Parse("{ \"b\": 2,\n  // about a\n  \"a\": 1\n}");
        mixed1.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  // about a\n  \"a\": 1,\n  \"b\": 2\n}", mixed1.ToString());
        CstRootNode.Parse(mixed1.ToString());

        var mixed2 = CstRootNode.Parse("{\n  \"c\": 3, \"a\": 1,\n  // about b\n  \"b\": 2\n}");
        mixed2.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  \"a\": 1,\n  // about b\n  \"b\": 2,\n  \"c\": 3\n}", mixed2.ToString());
        CstRootNode.Parse(mixed2.ToString());

        // inline leading block comment on multiline item keeps line indentation on both swapped items
        var inlineWithFullLine = CstRootNode.Parse("{\n  \"b\": 2,\n  // line comment\n  /* inline */ \"a\": 1\n}");
        inlineWithFullLine.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  // line comment\n  /* inline */ \"a\": 1,\n  \"b\": 2\n}", inlineWithFullLine.ToString());
        CstRootNode.Parse(inlineWithFullLine.ToString());

        // inline leading block comment moving from inline slot into multiline slot keeps slot indent before comment
        var inlineToMultiline = CstRootNode.Parse("{\n  \"b\": 2,\n  \"c\": 3, /* about a */ \"a\": 1\n}");
        inlineToMultiline.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  /* about a */ \"a\": 1,\n  \"b\": 2, \"c\": 3\n}", inlineToMultiline.ToString());
        CstRootNode.Parse(inlineToMultiline.ToString());
    }

    [Fact]
    public void SortHandlesLineLeadingCommasMultilineBlockCommentsAndCombinedModes()
    {
        // line-leading comma dropped cleanly without stray blank line
        var lineLeading1 = CstRootNode.Parse("{\n  \"b\": 2\n  ,\n  \"a\": 1\n}");
        lineLeading1.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": 2\n}", lineLeading1.ToString());

        var lineLeadingWithCommentBefore = CstRootNode.Parse("{\n  \"b\": 2 // about b\n  ,\n  \"a\": 1\n}");
        lineLeadingWithCommentBefore.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": 2 // about b\n}", lineLeadingWithCommentBefore.ToString());

        var lineLeadingWithCommentAfter = CstRootNode.Parse("{\n  \"b\": 2\n  , // about comma\n  \"a\": 1\n}");
        lineLeadingWithCommentAfter.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": 2\n  // about comma\n}", lineLeadingWithCommentAfter.ToString());

        // multiline block comment with unshared vs shared closing line
        var unsharedBlock = CstRootNode.Parse("{\n  \"b\": 2, /* line 1\n     line 2 */\n  \"a\": 1\n}");
        unsharedBlock.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": 2 /* line 1\n     line 2 */\n}", unsharedBlock.ToString());

        var sharedBlock = CstRootNode.Parse("{\n  \"b\": 2, /* c1 */ /* line 1\n     line 2 */ \"a\": 1\n}");
        sharedBlock.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  /* line 1\n     line 2 */ \"a\": 1, \"b\": 2 /* c1 */\n}", sharedBlock.ToString());

        // chained multiline block comments: first stays with "b", second stays with "a"
        var chainedBlocks = CstRootNode.Parse("{\n  \"b\": 2, /* m1\n  */ /* m2\n  */ \"a\": 1\n}");
        chainedBlocks.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  /* m2\n  */ \"a\": 1, \"b\": 2 /* m1\n  */\n}", chainedBlocks.ToString());

        // many consecutive multiline block comments are handled iteratively without stack overflow
        var manyMultilineBlocks = "[2, " + string.Concat(Enumerable.Repeat("/*\n*/", 10_000)) + " 1]";
        var manyBlocksCst = CstRootNode.Parse(manyMultilineBlocks);
        manyBlocksCst.ArrayValue!.SortElements().ByKey(e => e.ToString(), StringComparer.Ordinal);
        Assert.Equal(2, CstRootNode.Parse(manyBlocksCst.ToString()).ArrayValue!.Elements.Count);

        // PinCommentHeadersWith splitting two comments on the same line does not strand an orphan blank line
        var sameLineSplit = CstRootNode.Parse("{\n  \"c\": 3,\n\n  /* c1 */ /* c2 */\n  \"a\": 1,\n  \"b\": 2\n}");
        sameLineSplit.ObjectValue!
            .SortProperties()
            .PinCommentHeadersWith((_, _) => 1)
            .ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  /* c1 */ /* c2 */\n  \"a\": 1,\n  \"b\": 2,\n  \"c\": 3\n}", sameLineSplit.ToString());

        // WithinGroups combined with PinCommentHeadersWith respects the custom rule
        var combined = CstRootNode.Parse("{\n  \"z\": 1,\n\n  // section\n  // about b\n  \"b\": 2,\n  \"a\": 3\n}");
        combined.ObjectValue!
            .SortProperties()
            .WithinGroups()
            .PinCommentHeadersWith((_, _) => 1)
            .ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  \"z\": 1,\n\n  // section\n  \"a\": 3,\n  // about b\n  \"b\": 2\n}", combined.ToString());

        // PinCommentHeadersWith returning 0 does not pin a blank line when not WithinGroups
        var pinZero = CstRootNode.Parse("{\n  \"c\": 3,\n\n  // about a\n  \"a\": 1,\n  \"b\": 2\n}");
        pinZero.ObjectValue!
            .SortProperties()
            .PinCommentHeadersWith((_, _) => 0)
            .ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  // about a\n  \"a\": 1,\n  \"b\": 2,\n  \"c\": 3\n}", pinZero.ToString());

        // PinCommentHeaders with inline comment on item's line keeps inline comment with item
        var pinWithInline = CstRootNode.Parse("{\n  \"c\": 3,\n\n  // section\n  /* inline */ \"b\": 2,\n  \"a\": 1\n}");
        pinWithInline.ObjectValue!
            .SortProperties()
            .PinCommentHeaders()
            .ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal("{\n  \"a\": 1,\n\n  // section\n  /* inline */ \"b\": 2,\n  \"c\": 3\n}", pinWithInline.ToString());

        // lone \r ending line comments with many elements (tests linear RestoreLineCommentLineEnds)
        var manyInlineComments = "{" + string.Join(", ", Enumerable.Range(0, 50).Reverse().Select(i => $"\"k{i:D2}\": {i} // c{i}\r")) + "}";
        var manyCst = CstRootNode.Parse(manyInlineComments);
        manyCst.ObjectValue!.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        var reparsed = CstRootNode.Parse(manyCst.ToString());
        Assert.Equal(50, reparsed.ObjectValue!.Properties.Count);
        Assert.Equal(50, reparsed.ObjectValue!.Children.OfType<CstComment>().Count());
    }

    [Fact]
    public void RandomizedSortFuzzPreservesElementsCommentsSyntaxAndIdempotency()
    {
        var rng = new Random(0x5A17_F022);
        var newlines = new[] { "\n", "\r\n", "\r" };
        var indents = new[] { "  ", "    ", "\t" };

        for (var trial = 0; trial < 500; trial++)
        {
            var isObject = (trial & 1) == 0;
            var nl = newlines[rng.Next(newlines.Length)];
            var indent = indents[rng.Next(indents.Length)];
            var itemCount = rng.Next(2, 8);
            var sb = new System.Text.StringBuilder();
            sb.Append(isObject ? '{' : '[');

            // optional opening-line comment
            switch (rng.Next(4))
            {
                case 0: sb.Append(" // open" + trial + nl); break;
                case 1: sb.Append(" /* open" + trial + " */" + nl); break;
                case 2: sb.Append(nl); break;
                case 3: sb.Append(rng.Next(2) == 0 ? " " : ""); break;
            }

            var keyOrder = Enumerable.Range(0, itemCount).OrderBy(_ => rng.Next()).ToArray();
            var prevEndedWithLineComment = false;
            for (var i = 0; i < itemCount; i++)
            {
                if (i > 0)
                {
                    if (!prevEndedWithLineComment && rng.Next(5) == 0)
                    {
                        // stay inline on same line
                        sb.Append(rng.Next(2) == 0 ? " " : "");
                    }
                    else
                    {
                        sb.Append(nl);
                        if (rng.Next(4) == 0)
                        {
                            // blank line (possibly with spaces)
                            sb.Append(rng.Next(2) == 0 ? indent + nl : nl);
                        }
                    }
                }
                prevEndedWithLineComment = false;

                // optional full-line leading comments
                if (sb.Length > 0 && (sb[sb.Length - 1] == '\n' || sb[sb.Length - 1] == '\r'))
                {
                    var leadingComments = rng.Next(3);
                    for (var lc = 0; lc < leadingComments; lc++)
                    {
                        sb.Append(indent);
                        if (rng.Next(2) == 0)
                        {
                            sb.Append($"// lc_{trial}_{i}_{lc}").Append(nl);
                        }
                        else
                        {
                            sb.Append($"/* blc_{trial}_{i}_{lc}{(rng.Next(2) == 0 ? nl + indent + "line2" : "")} */").Append(nl);
                        }
                        if (rng.Next(4) == 0)
                        {
                            sb.Append(nl);
                        }
                    }

                    sb.Append(indent);
                }

                // optional inline leading block comment
                if (rng.Next(4) == 0)
                {
                    var multi = rng.Next(3) == 0 ? nl + indent + "m" : "";
                    sb.Append($"/* ilc_{trial}_{i}{multi} */ ");
                }

                var k = keyOrder[i];
                if (isObject)
                {
                    sb.Append($"\"k{k}\": {k}");
                }
                else
                {
                    sb.Append(k);
                }

                var isLast = i == itemCount - 1;
                var emitComma = !isLast ? rng.Next(6) != 0 : rng.Next(2) == 0;
                if (emitComma)
                {
                    if (rng.Next(6) == 0)
                    {
                        // line-leading comma
                        sb.Append(nl).Append(indent).Append(',');
                    }
                    else
                    {
                        sb.Append(rng.Next(4) == 0 ? " ," : ",");
                    }
                }
                else if (!isLast)
                {
                    // ensure missing-comma values don't fuse into one token
                    sb.Append(' ');
                }

                // optional trailing comment
                switch (rng.Next(5))
                {
                    case 0:
                        sb.Append($" // tc_{trial}_{i}");
                        prevEndedWithLineComment = true;
                        break;
                    case 1:
                        sb.Append($" /* btc_{trial}_{i} */");
                        break;
                    case 2:
                        sb.Append($" /* mbtc_{trial}_{i}{nl}{indent}cont */");
                        break;
                }
            }

            // optional dangling comment & closing
            if (rng.Next(3) == 0)
            {
                sb.Append(nl).Append(indent).Append($"// tail_{trial}").Append(nl);
            }
            else if (prevEndedWithLineComment || rng.Next(2) == 0)
            {
                sb.Append(nl);
            }

            sb.Append(isObject ? '}' : ']');
            var input = sb.ToString();

            var mode = trial % 5;
            var cst = CstRootNode.Parse(input, ParseOptions.Loose);
            var originalComments = CollectComments(cst).OrderBy(c => c, StringComparer.Ordinal).ToArray();
            var originalItems = isObject
                ? cst.ObjectValue!.Properties.Select(p => $"{p.DecodedName}={p.Value}").OrderBy(s => s, StringComparer.Ordinal).ToArray()
                : cst.ArrayValue!.Elements.Select(e => e.ToString()).OrderBy(s => s, StringComparer.Ordinal).ToArray();

            void ApplySort(CstRootNode target)
            {
                if (isObject)
                {
                    var sort = target.ObjectValue!.SortProperties();
                    switch (mode)
                    {
                        case 1: sort.PinCommentHeaders(); break;
                        case 2: sort.WithinGroups(); break;
                        case 3: sort.PinCommentHeadersWith((_, c) => c.Count > 1 ? 1 : 0); break;
                        case 4: sort.WithinGroups().PinCommentHeadersWith((_, c) => c.Count > 0 ? 1 : 0); break;
                    }
                    sort.ByKey(p => p.DecodedName, StringComparer.Ordinal);
                }
                else
                {
                    var sort = target.ArrayValue!.SortElements();
                    switch (mode)
                    {
                        case 1: sort.PinCommentHeaders(); break;
                        case 2: sort.WithinGroups(); break;
                        case 3: sort.PinCommentHeadersWith((_, c) => c.Count > 1 ? 1 : 0); break;
                        case 4: sort.WithinGroups().PinCommentHeadersWith((_, c) => c.Count > 0 ? 1 : 0); break;
                    }
                    sort.ByKey(e => e.ToString(), StringComparer.Ordinal);
                }
            }

            ApplySort(cst);
            var sorted1 = cst.ToString();

            // verify tree invariants & no empty whitespace
            AssertTreeInvariants(cst);

            // verify valid syntax, preserved elements, preserved comments
            var reparsed = CstRootNode.Parse(sorted1, ParseOptions.Loose);
            var sortedComments = CollectComments(reparsed).OrderBy(c => c, StringComparer.Ordinal).ToArray();
            var sortedItems = isObject
                ? reparsed.ObjectValue!.Properties.Select(p => $"{p.DecodedName}={p.Value}").OrderBy(s => s, StringComparer.Ordinal).ToArray()
                : reparsed.ArrayValue!.Elements.Select(e => e.ToString()).OrderBy(s => s, StringComparer.Ordinal).ToArray();

            Assert.Equal(originalComments, sortedComments);
            Assert.Equal(originalItems, sortedItems);

            // verify idempotency on both in-memory tree and reparsed tree
            ApplySort(cst);
            Assert.Equal(sorted1, cst.ToString());
            ApplySort(reparsed);
            Assert.Equal(sorted1, reparsed.ToString());
        }
    }

    private static List<string> CollectComments(CstNode root)
    {
        var result = new List<string>();
        var stack = new Stack<CstNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is CstComment comment)
            {
                result.Add(comment.RawValue);
            }
            else if (node is CstContainerNode container)
            {
                foreach (var child in container.Children)
                {
                    stack.Push(child);
                }
            }
        }
        return result;
    }

    private static void AssertTreeInvariants(CstContainerNode container)
    {
        var children = container.Children;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            Assert.Same(container, child.Parent);
            Assert.Equal(i, child.ChildIndex);
            if (child is CstWhitespace ws)
            {
                Assert.True(ws.Value.Length > 0);
            }
            else if (child is CstContainerNode childContainer)
            {
                AssertTreeInvariants(childContainer);
            }
        }
    }
}
