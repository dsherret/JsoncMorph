using System.Text;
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
            "{\n    \"value\": 5,\n    // comment\n    value3: true\n}");

        RunTest(
            "value2",
            "{\n    \"value\": 5,\n    // comment\n    \"value2\": \"hello\"\n    , value3: true\n}",
            "{\n    \"value\": 5,\n    // comment\n    value3: true\n}");

        RunTest(
            "value2",
            "{\n    \"value\": 5,\n    \"value2\": \"hello\"\n    ,\n    value3: true\n}",
            "{\n    \"value\": 5,\n    value3: true\n}");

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

    [Fact]
    public void ContainerOperationsGuardAgainstRemovedDelimiters()
    {
        var objCst = CstRootNode.Parse("{ \"a\": 1 }");
        var obj = objCst.ObjectValue!;
        obj.Children[0].Remove(); // remove '{'
        obj.EnsureMultiline();
        obj.SortProperties().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        obj.Append("b", 2);
        Assert.Equal(2, obj.Properties.Count);

        var emptyObj = CstRootNode.Parse("{}").ObjectValue!;
        emptyObj.Children[0].Remove();
        emptyObj.Children[0].Remove();
        emptyObj.EnsureMultiline();
        emptyObj.Append("x", 1);
        Assert.Single(emptyObj.Properties);

        var arrCst = CstRootNode.Parse("[1, 2]");
        var arr = arrCst.ArrayValue!;
        arr.Children[^1].Remove(); // remove ']'
        arr.EnsureMultiline();
        arr.SortElements().ByKey(e => e.ToString(), StringComparer.Ordinal);
        arr.Insert(0, 0);
        Assert.Equal(3, arr.Elements.Count);
        arr.Elements[0].Remove();
        Assert.Equal(2, arr.Elements.Count);
    }

    [Fact]
    public void ObjectPropNameAndValueOrSetHandleMissingNameOrColon()
    {
        var cst1 = CstRootNode.Parse("{ \"a\": \"val\" }");
        var prop1 = cst1.ObjectValue!.Get("a")!;
        prop1.Name!.Remove();
        Assert.Null(prop1.Name);
        Assert.Null(prop1.DecodedName);
        Assert.Equal("\"val\"", prop1.Value!.ToString());
        var obj1 = prop1.ObjectValueOrSet();
        Assert.Equal("{}", obj1.ToString());
        Assert.Equal("{ : {} }", cst1.ToString());

        var cst2 = CstRootNode.Parse("{ \"a\": 1 }");
        var prop2 = cst2.ObjectValue!.Get("a")!;
        prop2.Children.First(c => c.TokenChar == ':').Remove();
        Assert.Null(prop2.Value);
        var arr2 = prop2.ArrayValueOrSet();
        Assert.Equal("[]", arr2.ToString());
        Assert.Equal("{ \"a\": [] }", cst2.ToString());

        var cst3 = CstRootNode.Parse("{ \"a\": 1 }");
        var prop3 = cst3.ObjectValue!.Get("a")!;
        prop3.Value!.Remove();
        prop3.Children.First(c => c.TokenChar == ':').Remove();
        var obj3 = prop3.ObjectValueOrSet();
        Assert.Equal("{}", obj3.ToString());
        Assert.Equal("{ \"a\": {} }", cst3.ToString());
    }

    [Fact]
    public void PreservesRootStyleAcrossRootReplacement()
    {
        var arrCst = CstRootNode.Parse("[\r\n    1,\r\n]");
        var obj = arrCst.ObjectValueOrSet();
        obj.Append("a", 1);
        Assert.Equal("{\r\n    \"a\": 1,\r\n}", arrCst.ToString());

        var objCst = CstRootNode.Parse("{\r\n\t\"a\": 1,\r\n}");
        var arr = objCst.ArrayValueOrSet();
        arr.Append(new JsoncObject { ["x"] = true });
        Assert.Equal("[\r\n\t{\r\n\t\t\"x\": true,\r\n\t},\r\n]", objCst.ToString());

        // ReplaceWith on root value and emptying root container both preserve style
        var replaceRootCst = CstRootNode.Parse("[\r\n    1,\r\n]");
        var replacedObj = Assert.IsType<CstObject>(replaceRootCst.ArrayValue!.ReplaceWith(new JsoncObject()));
        replacedObj.Append("k", 2);
        Assert.Equal("{\r\n    \"k\": 2,\r\n}", replaceRootCst.ToString());

        var emptiedRootCst = CstRootNode.Parse("{\r\n    \"a\": 1,\r\n}");
        emptiedRootCst.ObjectValue!.Remove("a");
        Assert.Equal("{}", emptiedRootCst.ToString());
        emptiedRootCst.ObjectValue!.Append("b", 2);
        Assert.Equal("{\r\n    \"b\": 2,\r\n}", emptiedRootCst.ToString());
    }

    [Fact]
    public void ReplaceWithPreservesIndentAndTargetTrailingCommas()
    {
        var arrCst = CstRootNode.Parse("{\n  \"arr\": [\n    1,\n    2\n  ]\n}");
        Assert.IsType<CstNumberLit>(arrCst.ObjectValue!.ArrayValue("arr")!.Elements[0]).ReplaceWith(new JsoncObject { ["x"] = 1 });
        Assert.Equal(
            "{\n  \"arr\": [\n    {\n      \"x\": 1\n    },\n    2\n  ]\n}",
            arrCst.ToString());

        var propCst = CstRootNode.Parse("{\n  \"a\": 1\n}");
        propCst.ObjectValue!.Get("a")!.ReplaceWith("b", new JsoncObject { ["x"] = 1 });
        Assert.Equal(
            "{\n  \"b\": {\n    \"x\": 1\n  }\n}",
            propCst.ToString());

        // target's own trailing comma style is preserved even when parent does not use trailing commas
        var targetTrailing = CstRootNode.Parse("{\n  \"a\": {\n    \"x\": 1,\n  }\n}");
        targetTrailing.ObjectValue!.ObjectValue("a")!.ReplaceWith(new JsoncObject { ["y"] = 2 });
        Assert.Equal(
            "{\n  \"a\": {\n    \"y\": 2,\n  }\n}",
            targetTrailing.ToString());
    }

    [Fact]
    public void InsertAndAppendEdgeCasesForTrailingCommasWhitespaceAndOpeningComments()
    {
        // infer trailing comma style before EnsureMultiline converts single-line object
        var nestedSingleLine = CstRootNode.Parse("{\n  \"a\": { \"x\": 1 },\n  \"b\": 2,\n}");
        nestedSingleLine.ObjectValue!.ObjectValue("a")!.Append("y", 2);
        Assert.Equal(
            "{\n  \"a\": {\n    \"x\": 1,\n    \"y\": 2,\n  },\n  \"b\": 2,\n}",
            nestedSingleLine.ToString());

        // empty container whitespace handling
        var wsArr = CstRootNode.Parse("[   ]");
        wsArr.ArrayValue!.Append(1);
        Assert.Equal("[1]", wsArr.ToString());

        var wsArrObj = CstRootNode.Parse("[   ]");
        wsArrObj.ArrayValue!.Append(new JsoncObject { ["a"] = 1 });
        Assert.Equal("[\n  {\n    \"a\": 1\n  }\n]", wsArrObj.ToString());

        var wsNewlineArr = CstRootNode.Parse("[ \n ]");
        wsNewlineArr.ArrayValue!.Append(1);
        Assert.Equal("[\n  1\n]", wsNewlineArr.ToString());

        var multiBlankArr = CstRootNode.Parse("[\n\n]");
        multiBlankArr.ArrayValue!.Append(1);
        Assert.Equal("[\n  1\n]", multiBlankArr.ToString());

        var tripleBlankArr = CstRootNode.Parse("[\n  \n  \n]");
        tripleBlankArr.ArrayValue!.Append(1);
        Assert.Equal("[\n  1\n]", tripleBlankArr.ToString());

        var commentSingleLineArr = CstRootNode.Parse("[ /* c */ ]");
        commentSingleLineArr.ArrayValue!.Append(1);
        Assert.Equal("[ /* c */ 1 ]", commentSingleLineArr.ToString());

        var commentSingleLineToMulti = CstRootNode.Parse("[ /* c */ ]");
        commentSingleLineToMulti.ArrayValue!.Append(new JsoncObject { ["a"] = 1 });
        Assert.Equal("[ /* c */\n  {\n    \"a\": 1\n  }\n]", commentSingleLineToMulti.ToString());

        // single-line array spacing
        var paddedSingle = CstRootNode.Parse("[ 1 ]");
        paddedSingle.ArrayValue!.Insert(0, 0);
        Assert.Equal("[ 0, 1 ]", paddedSingle.ToString());

        var middleInsert = CstRootNode.Parse("[1, 2]");
        middleInsert.ArrayValue!.Insert(1, 99);
        Assert.Equal("[1, 99, 2]", middleInsert.ToString());

        // preserve opening-line comments on Insert(0, ...)
        var openingComment = CstRootNode.Parse("{ // opening\n  \"b\": 2\n}");
        openingComment.ObjectValue!.Insert(0, "a", 1);
        Assert.Equal("{ // opening\n  \"a\": 1,\n  \"b\": 2\n}", openingComment.ToString());

        // first item sharing opening brace line gets child indent when displaced
        var openingLineItem = CstRootNode.Parse("{ \"b\": 2,\n  \"c\": 3\n}");
        openingLineItem.ObjectValue!.Insert(0, "a", 1);
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": 2,\n  \"c\": 3\n}", openingLineItem.ToString());
    }

    [Fact]
    public void RemovePreservesCommasNewlinesIndentationBomAndMultilineComments()
    {
        // single-line first element removal does not leave leading space
        var single = CstRootNode.Parse("[1, 2]");
        single.ArrayValue!.RemoveAt(0);
        Assert.Equal("[2]", single.ToString());

        // multiline inline pair: removing first preserves indent, removing second preserves newline
        var pair1 = CstRootNode.Parse("[\n  1, 2\n]");
        pair1.ArrayValue!.RemoveAt(0);
        Assert.Equal("[\n  2\n]", pair1.ToString());

        var pair2 = CstRootNode.Parse("[\n  1, 2\n]");
        pair2.ArrayValue!.RemoveAt(1);
        Assert.Equal("[\n  1\n]", pair2.ToString());

        var pair3 = CstRootNode.Parse("[\n  1, 2,\n  3\n]");
        pair3.ArrayValue!.RemoveAt(1);
        Assert.Equal("[\n  1,\n  3\n]", pair3.ToString());

        // missing commas: never delete unrelated comma or fuse tokens
        var missingComma1 = CstRootNode.Parse("[1, 2 3]", ParseOptions.Loose);
        missingComma1.ArrayValue!.RemoveAt(1);
        Assert.Equal("[1, 3]", missingComma1.ToString());

        var missingComma2 = CstRootNode.Parse("[1, 2 3]", ParseOptions.Loose);
        missingComma2.ArrayValue!.RemoveAt(2);
        Assert.Equal("[1, 2]", missingComma2.ToString());

        var fuseGuard = CstRootNode.Parse("[1\"a\"2]", ParseOptions.Loose);
        fuseGuard.ArrayValue!.RemoveAt(1);
        Assert.Equal("[1 2]", fuseGuard.ToString());

        // multiline block comments: preserve when closing line is shared, remove when unshared
        var sharedBlock = CstRootNode.Parse("[\n  1, /* line 1\n     line 2 */ 2\n]");
        sharedBlock.ArrayValue!.RemoveAt(0);
        Assert.Equal("[\n  /* line 1\n     line 2 */ 2\n]", sharedBlock.ToString());

        var unsharedBlock = CstRootNode.Parse("[\n  1, /* line 1\n     line 2 */\n  2\n]");
        unsharedBlock.ArrayValue!.RemoveAt(0);
        Assert.Equal("[\n  2\n]", unsharedBlock.ToString());

        // node on the closing line of a preceding multiline block comment keeps the newline
        var afterMultilineBlock1 = CstRootNode.Parse("[\n  /* line 1\n     line 2 */ 1,\n  2\n]");
        afterMultilineBlock1.ArrayValue!.RemoveAt(0);
        Assert.Equal("[\n  /* line 1\n     line 2 */\n  2\n]", afterMultilineBlock1.ToString());

        var afterMultilineBlock2 = CstRootNode.Parse("[\n  /* line 1\n     line 2 */ 1\n]");
        afterMultilineBlock2.ArrayValue!.RemoveAt(0);
        Assert.Equal("[\n  /* line 1\n     line 2 */\n]", afterMultilineBlock2.ToString());

        var afterMultilineBlock3 = CstRootNode.Parse("[\n  /* line 1\n     line 2 */ 1, 2\n]");
        afterMultilineBlock3.ArrayValue!.RemoveAt(0);
        Assert.Equal("[\n  /* line 1\n     line 2 */ 2\n]", afterMultilineBlock3.ToString());

        var trailingMultilineAndComment = CstRootNode.Parse("[\n  1, 2 /* line 1\n     line 2 */ /* c2 */\n]");
        trailingMultilineAndComment.ArrayValue!.RemoveAt(1);
        Assert.Equal("[\n  1\n]", trailingMultilineAndComment.ToString());

        // first-line line comment removal & BOM preservation
        var firstLine = CstRootNode.Parse("// header\n{}");
        firstLine.Children.OfType<CstComment>().First().Remove();
        Assert.Equal("{}", firstLine.ToString());

        var bomFirstLine = CstRootNode.Parse("\uFEFF// header\n{}");
        bomFirstLine.Children.OfType<CstComment>().First().Remove();
        Assert.Equal("\uFEFF{}", bomFirstLine.ToString());

        var bomSpacesFirstLine = CstRootNode.Parse("\uFEFF  // header\n{}");
        bomSpacesFirstLine.Children.OfType<CstComment>().First().Remove();
        Assert.Equal("\uFEFF{}", bomSpacesFirstLine.ToString());

        var bomRootVal = CstRootNode.Parse("\uFEFF{}");
        bomRootVal.Value!.Remove();
        Assert.Equal("\uFEFF", bomRootVal.ToString());
    }

    [Fact]
    public void SameLineCommentsHandleMultilineBlockComments()
    {
        var shared = CstRootNode.Parse("[\n  1, /* c1 */ /* line 1\n     line 2 */ 2\n]");
        var arr = shared.ArrayValue!;
        var comma = arr.Elements[0].TrailingComma()!;
        Assert.Equal(new[] { "/* c1 */" }, comma.TrailingCommentsSameLine().Select(c => c.RawValue).ToArray());
        Assert.Equal(new[] { "/* line 1\n     line 2 */" }, arr.Elements[1].LeadingCommentsSameLine().Select(c => c.RawValue).ToArray());

        var unshared = CstRootNode.Parse("[\n  1, /* c1 */ /* line 1\n     line 2 */\n  2\n]");
        var commaUnshared = unshared.ArrayValue!.Elements[0].TrailingComma()!;
        Assert.Equal(
            new[] { "/* c1 */", "/* line 1\n     line 2 */" },
            commaUnshared.TrailingCommentsSameLine().Select(c => c.RawValue).ToArray());
        Assert.Empty(unshared.ArrayValue!.Elements[1].LeadingCommentsSameLine());
    }

    [Fact]
    public void IndentationDetectionAndNoEmptyWhitespaceNodes()
    {
        // BOM at start of file is not counted as indent
        var bomCst = CstRootNode.Parse("\uFEFF{\n  \"a\": 1\n}");
        Assert.Null(bomCst.ObjectValue!.IndentText());
        Assert.Equal("  ", bomCst.SingleIndentText());
        bomCst.ObjectValue!.Append("b", 2);
        Assert.Equal("\uFEFF{\n  \"a\": 1,\n  \"b\": 2\n}", bomCst.ToString());
        AssertNoEmptyWhitespace(bomCst);

        // BOM + indented root
        var bomIndented = CstRootNode.Parse("\uFEFF  {\n    \"a\": 1\n  }");
        Assert.Equal("  ", bomIndented.ObjectValue!.IndentText());
        Assert.Equal("  ", bomIndented.SingleIndentText());
        bomIndented.ObjectValue!.Append("b", new JsoncObject { ["c"] = 2 });
        Assert.Equal("\uFEFF  {\n    \"a\": 1,\n    \"b\": {\n      \"c\": 2\n    }\n  }", bomIndented.ToString());
        AssertNoEmptyWhitespace(bomIndented);

        // indented root without BOM
        var indentedRoot = CstRootNode.Parse("  {\n    \"a\": 1\n  }");
        Assert.Equal("  ", indentedRoot.SingleIndentText());
        indentedRoot.ObjectValue!.Append("b", new JsoncObject { ["x"] = 1 });
        Assert.Equal("  {\n    \"a\": 1,\n    \"b\": {\n      \"x\": 1\n    }\n  }", indentedRoot.ToString());
        AssertNoEmptyWhitespace(indentedRoot);

        // blank line with extra spaces does not pollute indent detection
        var blankLineSpaces = CstRootNode.Parse("{\n      \n  \"a\": 1\n}");
        Assert.Equal("  ", blankLineSpaces.SingleIndentText());
        blankLineSpaces.ObjectValue!.Append("b", 2);
        Assert.Equal("{\n  \"a\": 1,\n  \"b\": 2\n}", blankLineSpaces.ToString());
        AssertNoEmptyWhitespace(blankLineSpaces);

        // comment in empty root container provides single indent
        var commentEmpty = CstRootNode.Parse("{\n    // comment\n}");
        Assert.Equal("    ", commentEmpty.SingleIndentText());
        commentEmpty.ObjectValue!.Append("a", 1);
        Assert.Equal("{\n    // comment\n    \"a\": 1\n}", commentEmpty.ToString());
        AssertNoEmptyWhitespace(commentEmpty);

        // root-level insertions never create empty CstWhitespace("")
        var emptyRoot = CstRootNode.Parse("{}");
        emptyRoot.ObjectValue!.Append("a", new JsoncObject { ["b"] = new JsoncArray { new JsoncObject { ["c"] = 1 } } });
        AssertNoEmptyWhitespace(emptyRoot);
    }

    [Fact]
    public void DeepNestingOperationsAreIterativeAndStackSafe()
    {
        const int depth = 512;
        var deepArrText = new string('[', depth) + "1" + new string(']', depth);
        var arrCst = CstRootNode.Parse(deepArrText);
        Assert.Equal(deepArrText, arrCst.ToString());
        Assert.Equal(deepArrText, arrCst.ToStrictJson());
        var arrVal = arrCst.ToValue()!;
        arrCst.SetTrailingCommas(TrailingCommaMode.IfMultiline);
        arrCst.SetTrailingCommas(TrailingCommaMode.Never);

        var deepObjText = string.Concat(Enumerable.Repeat("{\"q\":", depth)) + "1" + new string('}', depth);
        var objCst = CstRootNode.Parse(deepObjText);
        Assert.Equal(deepObjText, objCst.ToString());
        Assert.Equal(deepObjText, objCst.ToStrictJson());
        var objVal = objCst.ToValue()!;
        Assert.Equal(JsoncValueKind.Object, objVal.Kind);

        // building a depth-512 JsoncValue via SetValue is stack-safe
        var builtRoot = CstRootNode.Parse("");
        builtRoot.SetValue(arrVal);
        Assert.Equal(deepArrText, builtRoot.ToStrictJson());
        Assert.Equal(deepArrText, CstRootNode.Parse(builtRoot.ToString()).ToStrictJson());
    }

    [Fact]
    public void ChildHandleRemainsValidWhenRootReferenceDroppedAndFormatsOnlySelf()
    {
        static CstObjectProp ParseAndReturnProp()
        {
            var root = CstRootNode.Parse("{\n  \"a\": 1,\n  \"b\": 2\n}");
            return root.ObjectValue!.Get("a")!;
        }

        var prop = ParseAndReturnProp();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Assert.Equal("\"a\": 1", prop.ToString());
        prop.SetValue(42);
        Assert.Equal("\"a\": 42", prop.ToString());
        Assert.Equal("{\n  \"a\": 42,\n  \"b\": 2\n}", prop.RootNode!.ToString());
    }

    [Fact]
    public void InPlaceReplacementAndBatchedMutationsMaintainChildIndices()
    {
        var root = CstRootNode.Parse("{\n  \"a\": 1,\n  \"b\": 2\n}");
        var obj = root.ObjectValue!;
        var propA = obj.Get("a")!;
        var oldVal = propA.Value!;

        // scalar in-place replacement detaches old child and keeps exact child indices
        propA.SetValue("hello");
        Assert.Null(oldVal.Parent);
        Assert.Equal(-1, oldVal.ChildIndex);
        Assert.Same(propA, propA.Value!.Parent);
        AssertTreeInvariants(root);

        // empty container and nested container replacement
        propA.SetValue(new JsoncObject());
        Assert.Equal("{}", propA.Value!.ToString());
        AssertTreeInvariants(root);

        propA.SetValue(new JsoncObject
        {
            ["nested1"] = new JsoncObject { ["x"] = 1, ["y"] = new JsoncArray { new JsoncObject { ["z"] = true } } },
            ["nested2"] = new JsoncObject { ["w"] = 2 },
        });
        AssertTreeInvariants(root);
        Assert.Equal(
            "{\n  \"a\": {\n    \"nested1\": {\n      \"x\": 1,\n      \"y\": [\n        {\n          \"z\": true\n        }\n      ]\n    },\n    \"nested2\": {\n      \"w\": 2\n    }\n  },\n  \"b\": 2\n}",
            root.ToString());

        // ReplaceWith on property (scalar + nested)
        var propB = obj.Get("b")!;
        var replacedB = (CstObjectProp)propB.ReplaceWith("b2", 99)!;
        Assert.Null(propB.Parent);
        Assert.Equal(-1, propB.ChildIndex);
        Assert.Equal(1, replacedB.PropertyIndex);
        Assert.Same(propA, replacedB.PreviousProperty);
        Assert.Same(replacedB, propA.NextProperty);
        AssertTreeInvariants(root);

        // sequential append and mid-insert
        for (var i = 0; i < 12; i++)
        {
            obj.Append($"k{i}", i);
        }
        obj.Insert(0, "first", true);
        obj.Insert(3, "mid", false);
        AssertTreeInvariants(root);

        // batched removal with preceding comma separated by comment/newline
        var arrRoot = CstRootNode.Parse("[\n  1,\n  /* keep */\n  2\n]");
        var arr = arrRoot.ArrayValue!;
        foreach (var child in arr.Children)
        {
            if (child.IsTrivia || child.IsToken)
            {
                Assert.Null(child.ElementIndex);
            }
        }
        var elem2 = arr.Elements[1];
        Assert.Equal(1, elem2.ElementIndex);
        elem2.Remove();
        Assert.Null(elem2.Parent);
        Assert.Equal(-1, elem2.ChildIndex);
        Assert.Equal("[\n  1\n  /* keep */\n]", arrRoot.ToString());
        AssertTreeInvariants(arrRoot);

        // batched removal with immediately adjacent preceding comma
        var compactArr = CstRootNode.Parse("[1,2]");
        compactArr.ArrayValue!.RemoveAt(1);
        Assert.Equal("[1]", compactArr.ToString());
        AssertTreeInvariants(compactArr);
        Assert.Throws<ArgumentOutOfRangeException>(() => compactArr.ArrayValue!.RemoveAt(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => compactArr.ArrayValue!.RemoveAt(1));

        // batched removal in missing-comma mode inserts separating space
        var missingCommaArr = CstRootNode.Parse("[\"a\"\"b\"\"c\"]", ParseOptions.Loose);
        missingCommaArr.ArrayValue!.RemoveAt(1);
        Assert.Equal("[\"a\" \"c\"]", missingCommaArr.ToString());
        AssertTreeInvariants(missingCommaArr);
    }

    [Fact]
    public void LeafAndContainerToStringMatchesWriteToAcrossAllNodeTypes()
    {
        var input = "\uFEFF{\r\n  // line\r  wordKey: 'str',\n  /* block */\n  \"arr\": [true, false, null, 123, {}]\r\n}";
        var root = CstRootNode.Parse(input, ParseOptions.Loose);
        Assert.Equal(input, root.ToString());

        var sb = new StringBuilder();
        root.WriteTo(sb);
        Assert.Equal(input, sb.ToString());

        // verify every descendant leaf and container produces identical ToString() and WriteTo() output
        var stack = new Stack<CstNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            var nodeSb = new StringBuilder();
            node.WriteTo(nodeSb);
            Assert.Equal(nodeSb.ToString(), node.ToString());
            if (node is CstContainerNode container)
            {
                foreach (var child in container.Children)
                {
                    stack.Push(child);
                }
            }
        }

        // empty root and detached custom token char
        Assert.Equal("", CstRootNode.Parse("").ToString());
        var customTokRoot = CstRootNode.Parse("{}");
        var openTok = (CstToken)customTokRoot.ObjectValue!.ChildAtIndex(0)!;
        openTok.SetValue('(');
        Assert.Equal("(", openTok.ToString());
    }

    [Fact]
    public void NewlineKindDetectsAcrossDepthsAndPinCommentHeadersFastPathMatchesCustomRule()
    {
        Assert.Equal(CstNewlineKind.LineFeed, CstRootNode.Parse("{}").NewlineKind());
        Assert.Equal(CstNewlineKind.CarriageReturnLineFeed, CstRootNode.Parse("\r\n{}").NewlineKind());
        Assert.Equal(CstNewlineKind.CarriageReturnLineFeed, CstRootNode.Parse("{\r\n  \"a\": 1\r\n}").NewlineKind());
        Assert.Equal(CstNewlineKind.CarriageReturnLineFeed, CstRootNode.Parse("{\"a\": {\r\n  \"b\": 1\r\n}}").NewlineKind());
        Assert.Equal(CstNewlineKind.CarriageReturn, CstRootNode.Parse("[[[\r1\r]]]").NewlineKind());

        var sortInput = "{\n  // c1\n  \"c\": 3,\n\n  // section header\n  \"b\": 2,\n  // attached\n  \"a\": 1,\n}";
        var fastRoot = CstRootNode.Parse(sortInput);
        var customRoot = CstRootNode.Parse(sortInput);
        fastRoot.ObjectValue!.SortProperties().PinCommentHeaders().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        customRoot.ObjectValue!.SortProperties()
            .PinCommentHeadersWith((e, comments) => e.HasBlankLineBefore() ? comments.Count : 0)
            .ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal(customRoot.ToString(), fastRoot.ToString());

        var fastGrouped = CstRootNode.Parse(sortInput);
        var customGrouped = CstRootNode.Parse(sortInput);
        fastGrouped.ObjectValue!.SortProperties().WithinGroups().PinCommentHeaders().ByKey(p => p.DecodedName, StringComparer.Ordinal);
        customGrouped.ObjectValue!.SortProperties()
            .WithinGroups()
            .PinCommentHeadersWith((e, comments) => e.HasBlankLineBefore() ? comments.Count : 0)
            .ByKey(p => p.DecodedName, StringComparer.Ordinal);
        Assert.Equal(customGrouped.ToString(), fastGrouped.ToString());
    }

    private static void AssertTreeInvariants(CstContainerNode root)
    {
        AssertNoEmptyWhitespace(root);
        var stack = new Stack<CstContainerNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var container = stack.Pop();
            var children = container.Children;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                Assert.Same(container, child.Parent);
                Assert.Equal(i, child.ChildIndex);
                if (child is CstContainerNode childContainer)
                {
                    stack.Push(childContainer);
                }
            }
        }
    }

    private static void AssertNoEmptyWhitespace(CstNode root)
    {
        var stack = new Stack<CstNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            if (node is CstWhitespace ws)
            {
                Assert.True(ws.Value.Length > 0, "Encountered empty CstWhitespace node.");
            }
            else if (node is CstContainerNode container)
            {
                foreach (var child in container.Children)
                {
                    stack.Push(child);
                }
            }
        }
    }
}
