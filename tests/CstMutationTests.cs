using Xunit;

namespace JsoncMorph.Tests;

public sealed class CstMutationTests
{
    [Fact]
    public void ReadmeExampleWorksEndToEnd()
    {
        var jsonText = "{\n  // 1\n  \"data\" /* 2 */: 123 // 3\n} // 4";
        var root = CstRootNode.Parse(jsonText);
        var rootObj = root.ObjectValueOrSet();

        rootObj.Set("data", new JsoncObject
        {
            ["nested"] = true,
        });
        rootObj.Append("new_key", new JsoncArray { 456, 789, false });

        Assert.Equal(
            "{\n  // 1\n  \"data\" /* 2 */: {\n    \"nested\": true\n  }, // 3\n  \"new_key\": [456, 789, false]\n} // 4",
            root.ToString());
    }

    [Fact]
    public void SingleIndentTextDetectsSpacesAndTabs()
    {
        var cases = new (string Expected, string Text)[]
        {
            ("  ", "\n{\n  \"prop\": {\n    \"nested\": 4\n  }\n}\n"),
            ("  ", "\n{\n  /* test */ \"prop\": {}\n}\n"),
            ("    ", "\n{\n    /* test */  \"prop\": {}\n}\n"),
            ("\t", "\n{\n\t/* test */  \"prop\": {}\n}\n"),
        };

        foreach (var (expected, text) in cases)
        {
            var root = CstRootNode.Parse(text);
            Assert.Equal(expected, root.SingleIndentText());
        }
    }

    [Fact]
    public void ModifyValuesInPlace()
    {
        var cst = CstRootNode.Parse(
            "{\n    \"value\": 5,\n    // comment\n    \"value2\": \"hello\",\n    value3: true\n}",
            ParseOptions.Loose);

        var rootObj = cst.ObjectValue!;
        var prop1 = rootObj.Get("value")!;
        Assert.IsType<CstNumberLit>(prop1.Value).SetRawValue("10");
        Assert.NotNull(prop1.TrailingComma());
        Assert.Null(prop1.PreviousProperty);
        Assert.Equal("value2", prop1.NextProperty!.DecodedName);
        Assert.Equal("    ", prop1.IndentText());

        var prop2 = rootObj.Get("value2")!;
        Assert.IsType<CstStringLit>(prop2.Value).SetRawValue("\"5\"");
        Assert.NotNull(prop2.TrailingComma());
        Assert.Equal("value", prop2.PreviousProperty!.DecodedName);
        Assert.Equal("value3", prop2.NextProperty!.DecodedName);

        var prop3 = rootObj.Get("value3")!;
        Assert.IsType<CstBooleanLit>(prop3.Value).SetValue(false);
        Assert.IsType<CstWordLit>(prop3.Name).SetRawValue("value4");
        Assert.Null(prop3.TrailingComma());
        Assert.Equal("value2", prop3.PreviousProperty!.DecodedName);
        Assert.Null(prop3.NextProperty);

        Assert.Equal(
            "{\n    \"value\": 10,\n    // comment\n    \"value2\": \"5\",\n    value4: false\n}",
            cst.ToString());
    }

    [Fact]
    public void StringLitSetValuePreservesQuoteStyleAndEscapes()
    {
        var doubleQuoted = CstRootNode.Parse("{ \"a\": \"old\" }");
        var doubleLit = Assert.IsType<CstStringLit>(doubleQuoted.ObjectValue!.Get("a")!.Value);
        doubleLit.SetValue("line1\n\"quoted\"\\tab\t\u0001😀");
        Assert.Equal("\"line1\\n\\\"quoted\\\"\\\\tab\\t\\u0001😀\"", doubleLit.RawValue);
        Assert.Equal("line1\n\"quoted\"\\tab\t\u0001😀", doubleLit.DecodedValue);
        Assert.Equal("{ \"a\": \"line1\\n\\\"quoted\\\"\\\\tab\\t\\u0001😀\" }", doubleQuoted.ToString());

        var singleQuoted = CstRootNode.Parse("{ 'a': 'old' }", ParseOptions.Loose);
        var singleLit = Assert.IsType<CstStringLit>(singleQuoted.ObjectValue!.Get("a")!.Value);
        singleLit.SetValue("it's \"fine\"\npath\\to");
        Assert.Equal("'it\\'s \"fine\"\\npath\\\\to'", singleLit.RawValue);
        Assert.Equal("it's \"fine\"\npath\\to", singleLit.DecodedValue);
        Assert.Equal("{ 'a': 'it\\'s \"fine\"\\npath\\\\to' }", singleQuoted.ToString());
    }

    [Fact]
    public void ObjectSetAndGetOrAppendAndRemoveByName()
    {
        var cst = CstRootNode.Parse("{\n  // keep me\n  \"a\": 1,\n  \"b\": 2\n}");
        var obj = cst.ObjectValue!;

        var existing = obj.GetOrAppend("a", 99);
        Assert.Equal("1", Assert.IsType<CstNumberLit>(existing.Value).RawValue);

        var appended = obj.GetOrAppend("c", 3);
        Assert.Equal("c", appended.DecodedName);

        obj.Set("a", "updated");
        obj.Set("d", true);

        Assert.Equal(
            "{\n  // keep me\n  \"a\": \"updated\",\n  \"b\": 2,\n  \"c\": 3,\n  \"d\": true\n}",
            cst.ToString());

        Assert.True(obj.Remove("b"));
        Assert.False(obj.Remove("missing"));
        Assert.Equal(
            "{\n  // keep me\n  \"a\": \"updated\",\n  \"c\": 3,\n  \"d\": true\n}",
            cst.ToString());
    }

    [Fact]
    public void RemoveProperties()
    {
        static void RunTest(string propName, string json, string expected)
        {
            var cst = CstRootNode.Parse(json, ParseOptions.Loose);
            cst.ObjectValue!.Get(propName)!.Remove();
            Assert.Equal(expected, cst.ToString());
        }

        RunTest(
            "value2",
            "{\n    \"value\": 5,\n    // comment\n    \"value2\": \"hello\",\n    value3: true\n}",
            "{\n    \"value\": 5,\n    // comment\n    value3: true\n}");

        RunTest(
            "value2",
            "{\n    \"value\": 5,\n    // comment\n    \"value2\": \"hello\"\n    ,value3: true\n}",
            "{\n    \"value\": 5,\n    // comment\nvalue3: true\n}");

        RunTest("value", "{ \"value\": 5 }", "{}");
        RunTest("value", "{ \"value\": 5, \"value2\": 6 }", "{ \"value2\": 6 }");
        RunTest("value2", "{ \"value\": 5, \"value2\": 6 }", "{ \"value\": 5 }");
    }

    [Fact]
    public void InsertProperties()
    {
        static void RunTest(int index, string propName, JsoncValue value, string json, string expected)
        {
            var cst = CstRootNode.Parse(json);
            cst.ObjectValue!.Insert(index, propName, value);
            Assert.Equal(expected, cst.ToString());
        }

        RunTest(0, "propName", new JsoncArray { 1 }, "{}", "{\n  \"propName\": [1]\n}");

        RunTest(
            0,
            "value0",
            new JsoncArray { 1 },
            "{\n    \"value1\": 5\n}",
            "{\n    \"value0\": [1],\n    \"value1\": 5\n}");

        RunTest(
            0,
            "value0",
            new JsoncArray { 1 },
            "{\n    // some comment\n    \"value1\": 5\n}",
            "{\n    \"value0\": [1],\n    // some comment\n    \"value1\": 5\n}");

        RunTest(
            1,
            "value1",
            new JsoncObject { ["value"] = 1 },
            "{\n    \"value0\": 5 // comment\n}",
            "{\n    \"value0\": 5, // comment\n    \"value1\": {\n        \"value\": 1\n    }\n}");

        // maintain trailing comma
        RunTest(
            1,
            "propName",
            true,
            "{\n  \"value\": 4,\n}",
            "{\n  \"value\": 4,\n  \"propName\": true,\n}");

        // single line becomes multiline
        RunTest(
            1,
            "propName",
            true,
            "{ \"value\": 4 }",
            "{\n  \"value\": 4,\n  \"propName\": true\n}");

        // single line with trailing comma becomes multiline keeping trailing comma
        RunTest(
            1,
            "propName",
            true,
            "{ \"value\": 4, }",
            "{\n  \"value\": 4,\n  \"propName\": true,\n}");
    }

    [Fact]
    public void PreservesTabsAndCrlfAcrossMutations()
    {
        var cst = CstRootNode.Parse("{\r\n\t\"a\": 1,\r\n\t\"nested\": {\r\n\t\t\"x\": true,\r\n\t},\r\n}\r\n");
        var rootObj = cst.ObjectValue!;
        rootObj.Append("b", new JsoncObject { ["y"] = 2 });
        rootObj.ObjectValue("nested")!.Append("z", "hi");

        Assert.Equal(
            "{\r\n\t\"a\": 1,\r\n\t\"nested\": {\r\n\t\t\"x\": true,\r\n\t\t\"z\": \"hi\",\r\n\t},\r\n\t\"b\": {\r\n\t\t\"y\": 2,\r\n\t},\r\n}\r\n",
            cst.ToString());
    }

    [Fact]
    public void RemoveArrayElementsAndRemoveAt()
    {
        static void RunTest(int index, string json, string expected)
        {
            var cst = CstRootNode.Parse(json);
            cst.ArrayValue!.RemoveAt(index);
            Assert.Equal(expected, cst.ToString());
        }

        RunTest(0, "[\n      1,\n]", "[]");
        RunTest(0, "[\n      1,\n      2,\n]", "[\n      2,\n]");
        RunTest(
            1,
            "[\n      1, // other comment\n      2, // trailing comment\n]",
            "[\n      1, // other comment\n]");
        RunTest(
            1,
            "[\n      1, // comment\n      2\n]",
            "[\n      1 // comment\n]");

        RunTest(1, "[1, 2]", "[1]");
        RunTest(1, "[ 1, 2 /* test */ ]", "[ 1 ]");
        RunTest(1, "[1, /* test */ 2]", "[1]");
        RunTest(1, "[1 /* a */, /* b */ 2 /* c */, /* d */ true]", "[1 /* a */, /* d */ true]");

        var arrCst = CstRootNode.Parse("[1]");
        Assert.Throws<ArgumentOutOfRangeException>(() => arrCst.ArrayValue!.RemoveAt(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => arrCst.ArrayValue!.RemoveAt(-1));
    }

    [Fact]
    public void InsertArrayElements()
    {
        static void RunTest(int index, JsoncValue value, string json, string expected)
        {
            var cst = CstRootNode.Parse(json);
            cst.ArrayValue!.Insert(index, value);
            Assert.Equal(expected, cst.ToString());
        }

        RunTest(0, new JsoncArray { 1 }, "[]", "[[1]]");
        RunTest(0, new JsoncArray { 1, true, false, new JsoncObject() }, "[]", "[[1, true, false, {}]]");
        RunTest(0, 10, "[]", "[10]");
        RunTest(0, 10, "[1]", "[10, 1]");
        RunTest(1, 10, "[1]", "[1, 10]");
        RunTest(0, 10, "[\n    1\n]", "[\n    10,\n    1\n]");
        RunTest(0, 10, "[\n    /* test */ 1\n]", "[\n    10,\n    /* test */ 1\n]");
        RunTest(0, new JsoncObject { ["value"] = 1 }, "[]", "[\n  {\n    \"value\": 1\n  }\n]");
        RunTest(0, new JsoncObject { ["value"] = 1 }, "[\n    // comment\n]", "[\n    // comment\n    {\n        \"value\": 1\n    }\n]");
        RunTest(0, new JsoncObject { ["value"] = 1 }, "[\n\n]", "[\n  {\n    \"value\": 1\n  }\n]");
    }

    [Fact]
    public void AppendToMultilineArrayOfObjectsProducesCleanElements()
    {
        var cst = CstRootNode.Parse("{\n  \"servers\": [\n    {\"name\": \"linear\"},\n    {\"name\": \"supabase\"}\n  ]\n}");
        var arr = cst.ObjectValueOrCreate()!.ArrayValue("servers")!;
        arr.Append(new JsoncObject { ["name"] = "github" });

        var elements = arr.Elements;
        Assert.Equal(3, elements.Count);
        foreach (var el in elements)
        {
            Assert.IsType<CstObject>(el);
        }
    }

    [Fact]
    public void InsertArrayElementPreservesTrailingCommas()
    {
        var cst = CstRootNode.Parse("{\n    \"prop\": [\n      1,\n      2,\n    ]\n}");
        cst.ObjectValueOrCreate()!.ArrayValue("prop")!.Append(3);
        Assert.Equal("{\n    \"prop\": [\n      1,\n      2,\n      3,\n    ]\n}", cst.ToString());
    }

    [Fact]
    public void RemoveComment()
    {
        static void RunTest(string json, string expected)
        {
            var cst = CstRootNode.Parse(json, ParseOptions.Loose);
            cst.ObjectValue!.Children.OfType<CstComment>().First().Remove();
            Assert.Equal(expected, cst.ToString());
        }

        RunTest(
            "{\n    \"value\": 5,\n    // comment\n    \"value2\": \"hello\",\n    value3: true\n}",
            "{\n    \"value\": 5,\n    \"value2\": \"hello\",\n    value3: true\n}");

        RunTest(
            "{\n    \"value\": 5,  // comment\n    \"value2\": \"hello\",\n    value3: true\n}",
            "{\n    \"value\": 5,\n    \"value2\": \"hello\",\n    value3: true\n}");
    }

    [Fact]
    public void RootObjectValueOrCreateAndClearChildren()
    {
        var existing = CstRootNode.Parse("{ \"value\": 1 }");
        Assert.NotNull(existing.ObjectValueOrCreate()!.Get("value"));

        var empty = CstRootNode.Parse("");
        empty.ObjectValueOrCreate();
        Assert.Equal("{}\n", empty.ToString());

        var commentOnly = CstRootNode.Parse("// Copyright something");
        commentOnly.ObjectValueOrCreate();
        Assert.Equal("// Copyright something\n{}\n", commentOnly.ToString());

        var commentWithNewline = CstRootNode.Parse("// Copyright something\n");
        commentWithNewline.ObjectValueOrCreate();
        Assert.Equal("// Copyright something\n{}\n", commentWithNewline.ToString());

        commentWithNewline.ClearChildren();
        Assert.Equal("", commentWithNewline.ToString());
        Assert.Null(commentWithNewline.Value);
    }

    [Fact]
    public void ArrayEnsureMultiline()
    {
        static string Run(string input)
        {
            var cst = CstRootNode.Parse(input);
            cst.ArrayValue!.EnsureMultiline();
            return cst.ToString();
        }

        Assert.Equal("[\n]", Run("[]"));
        Assert.Equal("[\n]", Run("[   ]"));
        Assert.Equal("[\n  /* test */\n]", Run("[  /* test */  ]"));
        Assert.Equal("[\n  1,\n  2,\n  /* test */ 3\n]", Run("[  1,   2, /* test */ 3  ]"));
        Assert.Equal("[\r\n  1,\r\n  2,\r\n  /* test */ 3\r\n]\r\n", Run("[  1,   2, /* test */ 3  ]\r\n"));

        var deep = CstRootNode.Parse("{\n  \"prop\": {\n    \"value\": [  1,   2, /* test */ 3  ]\n  }\n}");
        deep.ObjectValue!.ObjectValue("prop")!.ArrayValue("value")!.EnsureMultiline();
        Assert.Equal(
            "{\n  \"prop\": {\n    \"value\": [\n      1,\n      2,\n      /* test */ 3\n    ]\n  }\n}",
            deep.ToString());
    }

    [Fact]
    public void ObjectEnsureMultiline()
    {
        static string Run(string input)
        {
            var cst = CstRootNode.Parse(input, ParseOptions.Loose);
            cst.ObjectValue!.EnsureMultiline();
            return cst.ToString();
        }

        Assert.Equal("{\n}", Run("{}"));
        Assert.Equal("{\n}", Run("{   }"));
        Assert.Equal("{\n  /* test */\n}", Run("{  /* test */  }"));
        Assert.Equal("{\n  prop: 1,\n  prop2: 2,\n  /* test */ prop3: 3\n}", Run("{  prop: 1,   prop2: 2, /* test */ prop3: 3  }"));

        var deep = CstRootNode.Parse("{\n  \"prop\": {\n    \"value\": {  prop: 1,   prop2: 2, /* test */ prop3: 3  }\n  }\n}", ParseOptions.Loose);
        deep.ObjectValue!.ObjectValue("prop")!.ObjectValue("value")!.EnsureMultiline();
        Assert.Equal(
            "{\n  \"prop\": {\n    \"value\": {\n      prop: 1,\n      prop2: 2,\n      /* test */ prop3: 3\n    }\n  }\n}",
            deep.ToString());
    }

    [Fact]
    public void SetTrailingCommas()
    {
        static void RunTest(string input, TrailingCommaMode mode, string expected)
        {
            var cst = CstRootNode.Parse(input);
            cst.SetTrailingCommas(mode);
            Assert.Equal(expected, cst.ToString());
        }

        RunTest("{\n}", TrailingCommaMode.Never, "{\n}");
        RunTest("{\n    // test\n}", TrailingCommaMode.IfMultiline, "{\n    // test\n}");
        RunTest("{\"a\": 1}", TrailingCommaMode.Never, "{\"a\": 1}");
        RunTest("{\"a\": 1}", TrailingCommaMode.IfMultiline, "{\"a\": 1}");
        RunTest(
            "{\n  \"a\": 1,\n  \"b\": 2,\n  \"c\": [1, 2, 3],\n  \"d\": [\n      1\n  ]\n}",
            TrailingCommaMode.IfMultiline,
            "{\n  \"a\": 1,\n  \"b\": 2,\n  \"c\": [1, 2, 3],\n  \"d\": [\n      1,\n  ],\n}");
        RunTest(
            "{\n\"a\": 1,\n\"b\": 2,\n}",
            TrailingCommaMode.Never,
            "{\n\"a\": 1,\n\"b\": 2\n}");
    }

    [Fact]
    public void OrCreateAndOrSetMethods()
    {
        var cst = CstRootNode.Parse("");
        var obj = cst.ObjectValueOrCreate()!;
        Assert.Equal("{}\n", cst.ToString());
        Assert.Null(cst.ArrayValueOrCreate());
        Assert.Equal("{}", obj.ObjectValueOrCreate("prop")!.ToString());
        Assert.Null(obj.ArrayValueOrCreate("prop"));
        Assert.Equal("[]", obj.ArrayValueOrCreate("prop2")!.ToString());
        Assert.Equal("{\n  \"prop\": {},\n  \"prop2\": []\n}\n", cst.ToString());

        var cst2 = CstRootNode.Parse("");
        var array = cst2.ArrayValueOrSet();
        Assert.Equal("[]", array.ToString());
        Assert.Equal("[]\n", cst2.ToString());
        var obj2 = cst2.ObjectValueOrSet();
        Assert.Equal("{}", obj2.ToString());
        Assert.Equal("{}\n", cst2.ToString());
        var testArr = obj2.ArrayValueOrSet("test");
        Assert.Equal("[]", testArr.ToString());
        Assert.Equal("{\n  \"test\": []\n}\n", cst2.ToString());
        obj2.ObjectValueOrSet("test");
        Assert.Equal("{\n  \"test\": {}\n}\n", cst2.ToString());
        testArr = obj2.ArrayValueOrSet("test");
        testArr.Append(1);
        Assert.Equal("{\n  \"test\": [1]\n}\n", cst2.ToString());
        obj2.ObjectValueOrSet("test");
        Assert.Equal("{\n  \"test\": {}\n}\n", cst2.ToString());

        var testProp = obj2.Get("test")!;
        Assert.NotNull(testProp.ObjectValue);
        Assert.Null(testProp.ArrayValue);
        testProp.ArrayValueOrSet();
        Assert.Equal("{\n  \"test\": []\n}\n", cst2.ToString());
        Assert.Null(testProp.ObjectValue);
        Assert.NotNull(testProp.ArrayValue);
        testProp.ObjectValueOrSet();
        Assert.Equal("{\n  \"test\": {}\n}\n", cst2.ToString());
    }

    [Fact]
    public void EscapesSpecialCharactersInValuesAndPropertyNames()
    {
        var cst = CstRootNode.Parse("{\"key\": \"old\"}");
        var rootObj = cst.ObjectValue!;
        rootObj.Get("key")!.SetValue("/.github/workflows/lint\\.yaml$/");
        Assert.Equal("{\"key\": \"/.github/workflows/lint\\\\.yaml$/\"}", cst.ToString());
        Assert.Equal("/.github/workflows/lint\\.yaml$/", Assert.IsType<CstStringLit>(rootObj.Get("key")!.Value).DecodedValue);

        var controls = CstRootNode.Parse("{}");
        var ctrlObj = controls.ObjectValueOrCreate()!;
        ctrlObj.Append("tab", "hello\tworld");
        ctrlObj.Append("newline", "hello\nworld");
        ctrlObj.Append("cr", "hello\rworld");
        ctrlObj.Append("backspace", "hello\bworld");
        ctrlObj.Append("formfeed", "hello\fworld");
        ctrlObj.Append("mixed", "say \"hello\\world\"");
        ctrlObj.Append("key\\with\\backslash", "value");

        var text = controls.ToString();
        Assert.Contains("\"hello\\tworld\"", text);
        Assert.Contains("\"hello\\nworld\"", text);
        Assert.Contains("\"hello\\rworld\"", text);
        Assert.Contains("\"hello\\bworld\"", text);
        Assert.Contains("\"hello\\fworld\"", text);
        Assert.Contains("\"say \\\"hello\\\\world\\\"\"", text);
        Assert.Contains("\"key\\\\with\\\\backslash\"", text);

        Assert.Equal("hello\tworld", Assert.IsType<CstStringLit>(ctrlObj.Get("tab")!.Value).DecodedValue);
        Assert.Equal("hello\nworld", Assert.IsType<CstStringLit>(ctrlObj.Get("newline")!.Value).DecodedValue);
        Assert.Equal("hello\rworld", Assert.IsType<CstStringLit>(ctrlObj.Get("cr")!.Value).DecodedValue);
        Assert.Equal("hello\bworld", Assert.IsType<CstStringLit>(ctrlObj.Get("backspace")!.Value).DecodedValue);
        Assert.Equal("hello\fworld", Assert.IsType<CstStringLit>(ctrlObj.Get("formfeed")!.Value).DecodedValue);
        Assert.Equal("say \"hello\\world\"", Assert.IsType<CstStringLit>(ctrlObj.Get("mixed")!.Value).DecodedValue);
        Assert.Equal("value", Assert.IsType<CstStringLit>(ctrlObj.Get("key\\with\\backslash")!.Value).DecodedValue);
    }

    [Fact]
    public void LoneCarriageReturnEndsLineComment()
    {
        static void RunTest(string json, Action<CstRootNode> edit)
        {
            var lfCst = CstRootNode.Parse(json);
            edit(lfCst);

            var crCst = CstRootNode.Parse(json.Replace("\n", "\r"));
            Assert.Equal(CstNewlineKind.CarriageReturn, crCst.NewlineKind());
            edit(crCst);

            Assert.Equal(lfCst.ToString().Replace("\n", "\r"), crCst.ToString());
        }

        RunTest("[ // note\n]", cst => cst.ArrayValue!.Append(3));
        RunTest("[\n  1 // one\n]", cst => cst.ArrayValue!.Append(3));
        RunTest("{\n  \"b\": 1, // bee\n  \"a\": 2\n}", cst =>
            cst.ObjectValue!.SortProperties().ByKey(prop => prop.DecodedName, StringComparer.Ordinal));
    }

    [Fact]
    public void ReplaceWithOnLeafAndContainerNodes()
    {
        var cst = CstRootNode.Parse("[1, \"two\", true, null]");
        var arr = cst.ArrayValue!;
        Assert.IsType<CstNumberLit>(arr.Elements[0]).ReplaceWith("one");
        Assert.IsType<CstStringLit>(arr.Elements[1]).ReplaceWith(2);
        Assert.IsType<CstBooleanLit>(arr.Elements[2]).ReplaceWith(JsoncValue.Null);
        Assert.IsType<CstNullKeyword>(arr.Elements[3]).ReplaceWith(false);
        Assert.Equal("[\"one\", 2, null, false]", cst.ToString());
    }
}
