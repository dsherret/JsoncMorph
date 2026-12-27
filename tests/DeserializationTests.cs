using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace JsoncMorph.Tests;

public sealed record DatabaseConfig(string Host, int Port, bool UseSsl = false);

public sealed record AppConfig(string Name, DatabaseConfig Database, string[] Tags);

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(DatabaseConfig))]
[JsonSerializable(typeof(AppConfig))]
internal sealed partial class TestJsonContext : JsonSerializerContext
{
}

public sealed class DeserializationTests
{
    private static readonly JsonSerializerOptions CaseInsensitiveOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    [Fact]
    public void DeserializeJsoncToRecord()
    {
        var text = """
            {
              // database settings
              "host": "localhost",
              "port": 5432,
              "useSsl": true,
            }
            """;

        var config = CstRootNode.Deserialize<DatabaseConfig>(text, serializerOptions: CaseInsensitiveOptions);
        Assert.NotNull(config);
        Assert.Equal("localhost", config!.Host);
        Assert.Equal(5432, config.Port);
        Assert.True(config.UseSsl);
    }

    [Fact]
    public void DeserializeWithSourceGeneratedJsonTypeInfo()
    {
        var text = """
            {
              "name": "JsoncMorph",
              // nested object with trailing comma
              "database": {
                "host": "db.internal",
                "port": 5432,
              },
              "tags": ["jsonc", /* comment */ "cst",],
            }
            """;

        var app = CstRootNode.Deserialize(text, TestJsonContext.Default.AppConfig);
        Assert.NotNull(app);
        Assert.Equal("JsoncMorph", app!.Name);
        Assert.Equal("db.internal", app.Database.Host);
        Assert.Equal(5432, app.Database.Port);
        Assert.Equal(new[] { "jsonc", "cst" }, app.Tags);
    }

    [Fact]
    public void DeserializeSubNodeAndPropertyFromCst()
    {
        var root = CstRootNode.Parse("""
            {
              "name": "app",
              "database": {
                "host": "127.0.0.1",
                "port": 6432
              },
              "tags": ["a", "b"]
            }
            """);

        var dbProp = root.ObjectValue!.Get("database")!;
        var dbFromProp = dbProp.Deserialize(TestJsonContext.Default.DatabaseConfig);
        Assert.Equal(new DatabaseConfig("127.0.0.1", 6432), dbFromProp);

        var dbFromObj = dbProp.ObjectValue!.Deserialize(TestJsonContext.Default.DatabaseConfig);
        Assert.Equal(new DatabaseConfig("127.0.0.1", 6432), dbFromObj);

        var tags = root.ObjectValue!.Get("tags")!.Deserialize<string[]>();
        Assert.Equal(new[] { "a", "b" }, tags);
    }

    [Fact]
    public void DeserializeLooseJson5Document()
    {
        var text = """
            {
              // unquoted keys, single quotes, hex port, trailing comma
              host: 'localhost',
              port: 0x1538,
              useSsl: true,
            }
            """;

        var config = CstRootNode.Deserialize(text, TestJsonContext.Default.DatabaseConfig, ParseOptions.Loose);
        Assert.NotNull(config);
        Assert.Equal("localhost", config!.Host);
        Assert.Equal(0x1538, config.Port);
        Assert.True(config.UseSsl);
    }

    [Fact]
    public void EmptyOrCommentOnlyDocumentReturnsDefaultAndNull()
    {
        var empty = CstRootNode.Parse("// just a comment\n");
        Assert.Null(empty.ToValue());
        Assert.Equal(string.Empty, empty.ToStrictJson());
        Assert.Null(empty.ToJsonNode());
        Assert.Null(empty.Deserialize(TestJsonContext.Default.DatabaseConfig));
        Assert.Null(CstRootNode.ParseToValue("   "));
        Assert.Throws<InvalidOperationException>(() => empty.ToJsonDocument());
    }

    [Fact]
    public void ToJsonDocumentAndToJsonNodeWork()
    {
        var root = CstRootNode.Parse("""
            {
              // comment
              "count": 42,
              "items": [1, 2, 3,],
            }
            """);

        using var doc = root.ToJsonDocument();
        Assert.Equal(42, doc.RootElement.GetProperty("count").GetInt32());
        Assert.Equal(3, doc.RootElement.GetProperty("items").GetArrayLength());

        var jsonNode = root.ToJsonNode();
        Assert.NotNull(jsonNode);
        Assert.Equal(42, jsonNode!["count"]!.GetValue<int>());
        Assert.Equal(2, jsonNode["items"]![1]!.GetValue<int>());
    }

    [Fact]
    public void ParseToValueAndTypedAccessors()
    {
        var value = CstRootNode.ParseToValue("""
            {
              // database settings
              "host": "localhost",
              "port": 5432,
              "big": 9000000000,
              "ratio": 0.75,
              "price": 19.99,
              "enabled": true,
              "empty": null,
              "items": ["x", 10, false],
              "dup": "first",
              "dup": "second",
            }
            """)!;

        Assert.Equal(JsoncValueKind.Object, value.Kind);
        Assert.Equal("localhost", value["host"].GetString());
        Assert.Equal(5432, value["port"].GetInt32());
        Assert.Equal("5432", value["port"].GetRawNumber());
        Assert.Equal(9_000_000_000L, value["big"].GetInt64());
        Assert.Equal(0.75, value["ratio"].GetDouble());
        Assert.Equal(19.99m, value["price"].GetDecimal());
        Assert.True(value["enabled"].GetBoolean());
        Assert.True(value["empty"].IsNull);
        Assert.Equal("second", value["dup"].GetString());

        Assert.True(value.TryGetProperty("host", out var hostVal));
        Assert.Equal("localhost", hostVal!.GetString());
        Assert.False(value.TryGetProperty("missing", out _));

        var items = value["items"].AsArray();
        Assert.Equal(3, items.Count);
        Assert.Equal("x", value["items"][0].GetString());
        Assert.Equal(10, items[1].GetInt32());
        Assert.False(items[2].GetBoolean());

        var obj = value.AsObject();
        Assert.True(obj.ContainsKey("port"));
        Assert.False(obj.ContainsKey("nope"));
        Assert.True(obj.TryGetValue("port", out var portVal));
        Assert.Equal(5432, portVal!.GetInt32());

        Assert.Throws<InvalidOperationException>(() => value["host"].GetInt32());
        Assert.Throws<InvalidOperationException>(() => value["port"].GetString());
        Assert.Throws<InvalidOperationException>(() => value["port"].GetBoolean());
        Assert.Throws<InvalidOperationException>(() => value["port"].AsObject());
        Assert.Throws<InvalidOperationException>(() => value["port"].AsArray());
        Assert.Throws<KeyNotFoundException>(() => _ = value["nonexistent"]);
    }

    [Fact]
    public void ParseToValueAndStrictJsonNormalizeJson5Extensions()
    {
        var root = CstRootNode.Parse(
            "{\r  // a\r  'k': 'line\\\ncontinued \\x41\\v',\u2028  unquoted: [.5, -.5, +5., 5.e3, 0xFF, -0x10, Infinity, -Infinity, NaN],\r}",
            ParseOptions.Loose);

        Assert.Equal(
            "{\"k\":\"linecontinued A\\u000b\",\"unquoted\":[0.5,-0.5,5.0,5.0e3,255,-16,\"Infinity\",\"-Infinity\",\"NaN\"]}",
            root.ToStrictJson());

        var value = root.ToValue()!;
        Assert.Equal("linecontinued A\v", value["k"].GetString());
        var nums = value["unquoted"];
        Assert.Equal(0.5, nums[0].GetDouble());
        Assert.Equal(-0.5, nums[1].GetDouble());
        Assert.Equal(5.0, nums[2].GetDouble());
        Assert.Equal(5000.0, nums[3].GetDouble());
        Assert.Equal(255, nums[4].GetInt32());
        Assert.Equal(-16, nums[5].GetInt32());
        Assert.True(double.IsPositiveInfinity(nums[6].GetDouble()));
        Assert.True(double.IsNegativeInfinity(nums[7].GetDouble()));
        Assert.True(double.IsNaN(nums[8].GetDouble()));
    }

    [Fact]
    public void HexadecimalNumbersOutsideInt64RangeAndEdgeValues()
    {
        var root = CstRootNode.Parse(
            "[0x8000000000000000, 0xFFFFFFFFFFFFFFFF, -0x8000000000000000, -0xFFFFFFFFFFFFFFFF, -0x0, 0x10000000000000000]",
            ParseOptions.Loose);

        Assert.Equal(
            "[9223372036854775808,18446744073709551615,-9223372036854775808,-18446744073709551615,-0,18446744073709551616]",
            root.ToStrictJson());

        var value = root.ToValue()!;
        Assert.Equal(0x8000_0000_0000_0000UL, value[0].GetUInt64());
        Assert.Throws<OverflowException>(() => value[0].GetInt64());
        Assert.Equal(ulong.MaxValue, value[1].GetUInt64());
        Assert.Equal((decimal)ulong.MaxValue, value[1].GetDecimal());
        Assert.Equal(long.MinValue, value[2].GetInt64());
        Assert.Equal(-(decimal)ulong.MaxValue, value[3].GetDecimal());
        Assert.Throws<OverflowException>(() => value[3].GetInt64());
        Assert.True(double.IsNegative(value[4].GetDouble()));
        Assert.Equal(0.0, value[4].GetDouble());
        Assert.Equal(18446744073709551616m, value[5].GetDecimal());

        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("+-1").GetInt32());
        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("-+1").GetInt64());
        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("--1").GetDouble());
        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("++1").GetDecimal());
        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("+ -1").GetInt32());
        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("+ 1").GetInt32());
        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("0x+1").GetInt64());
        Assert.Throws<FormatException>(() => JsoncValue.RawNumber("0x-1").GetInt64());
    }

    [Fact]
    public void ArrayToValueAndStrictJsonFailWhenElementCannotConvert()
    {
        var arrCst = CstRootNode.Parse("[1, \"ok\", 3]");
        Assert.IsType<CstStringLit>(arrCst.ArrayValue!.Elements[1]).SetRawValue("not-a-string");
        Assert.Null(arrCst.ToValue());
        Assert.Equal(string.Empty, arrCst.ToStrictJson());

        // inside an object, the unconvertible array property is skipped cleanly without trailing commas
        var objCst = CstRootNode.Parse("{ \"a\": 1, \"bad\": [1, \"ok\"], \"b\": 2 }");
        var badArr = objCst.ObjectValue!.ArrayValue("bad")!;
        Assert.IsType<CstStringLit>(badArr.Elements[1]).SetRawValue("\"unterminated");
        var objVal = objCst.ToValue()!;
        Assert.Equal(1, objVal["a"].GetInt32());
        Assert.Equal(2, objVal["b"].GetInt32());
        Assert.False(objVal.TryGetProperty("bad", out _));
        Assert.Equal("{\"a\":1,\"b\":2}", objCst.ToStrictJson());
    }

    [Fact]
    public void ParseToValueAndDeserializeMatchParseOnAllErrorsAndEdgeCases()
    {
        var errorCases = new (string Input, ParseOptions Options)[]
        {
            ("{ \"test\": 5, }", ParseOptions.Strict),
            ("[ \"test\", ]", ParseOptions.Strict),
            ("[ \"test\" ] // 1", ParseOptions.Strict),
            ("[ \"test\" /* 1 */]", ParseOptions.Strict),
            ("{ word: 5 }", ParseOptions.Strict),
            ("{ true: 5 }", ParseOptions.Strict),
            ("{ \"a\": 1 null: 2 }", ParseOptions.Strict),
            ("{ \"key\": 'value' }", ParseOptions.Strict),
            ("{ \"key\": 0xFF }", ParseOptions.Strict),
            ("{ \"key\": +42 }", ParseOptions.Strict),
            ("{ \"key\": .5 }", ParseOptions.Strict),
            ("{ \"key\": 5. }", ParseOptions.Strict),
            ("{ \"key\": -Infinity }", ParseOptions.Strict),
            ("{ \"key\": NaN }", ParseOptions.Strict),
            ("[1 2]", ParseOptions.Strict),
            ("[1 a ]", ParseOptions.Strict),
            ("[][]", ParseOptions.Loose),
            ("{", ParseOptions.Loose),
            ("[", ParseOptions.Loose),
            ("{ [] }", ParseOptions.Loose),
            ("{ a b: 5 }", ParseOptions.Loose),
            ("{ \"a\": }", ParseOptions.Default),
            ("{ \"a\":", ParseOptions.Default),
            ("[:]", ParseOptions.Loose),
            ("/* unterminated", ParseOptions.Loose),
            ("\"unterminated", ParseOptions.Loose),
            ("\"a\nb\"", ParseOptions.Loose),
            ("\u00851", ParseOptions.Loose),
            ("{ \"a\": +foo }", ParseOptions.Loose),
            ("{ \"a\": 0x+1 }", ParseOptions.Loose),
            ("{ \"a\": 1 'b': 2 }", ParseOptions.Strict),
            ("1 /", ParseOptions.Default),
            (new string('[', 513) + new string(']', 513), ParseOptions.Default),
            (string.Concat(Enumerable.Repeat("{\"q\":", 513)) + new string('}', 513), ParseOptions.Default),
            ("{}", ParseOptions.Default with { MaxNestingDepth = 0 }),
            ("[]", ParseOptions.Default with { MaxNestingDepth = 0 }),
        };

        foreach (var (input, options) in errorCases)
        {
            var parseEx = Assert.Throws<JsoncParseException>(() => CstRootNode.Parse(input, options));
            var valueEx = Assert.Throws<JsoncParseException>(() => CstRootNode.ParseToValue(input, options));
            var deserEx = Assert.Throws<JsoncParseException>(() => CstRootNode.Deserialize<JsonElement>(input, options));

            Assert.Equal(parseEx.Kind, valueEx.Kind);
            Assert.Equal(parseEx.Span, valueEx.Span);
            Assert.Equal(parseEx.Line, valueEx.Line);
            Assert.Equal(parseEx.Column, valueEx.Column);

            Assert.Equal(parseEx.Kind, deserEx.Kind);
            Assert.Equal(parseEx.Span, deserEx.Span);
            Assert.Equal(parseEx.Line, deserEx.Line);
            Assert.Equal(parseEx.Column, deserEx.Column);
        }

        // valid edge cases: BOM, empty containers, depth-512, unicode escapes, JSON5 features
        var bomValue = CstRootNode.ParseToValue("\uFEFF{ \"emptyObj\": {}, \"emptyArr\": [], \"flag\": true, \"off\": false, \"n\": null }")!;
        Assert.Equal(0, bomValue["emptyObj"].AsObject().Count);
        Assert.Equal(0, bomValue["emptyArr"].AsArray().Count);
        Assert.True(bomValue["flag"].GetBoolean());
        Assert.False(bomValue["off"].GetBoolean());
        Assert.True(bomValue["n"].IsNull);

        var deepArr = new string('[', 512) + "1" + new string(']', 512);
        Assert.Equal(JsoncValueKind.Array, CstRootNode.ParseToValue(deepArr)!.Kind);

        var deepObj = string.Concat(Enumerable.Repeat("{\"q\":", 512)) + "1" + new string('}', 512);
        Assert.Equal(JsoncValueKind.Object, CstRootNode.ParseToValue(deepObj)!.Kind);

        // JSON5 extended escapes, unicode, hex, non-finite, bare decimals, unary +, missing commas via direct Deserialize
        var looseJson5 = "\uFEFF{\r  // comment\r  'host': 'café\\u0020\\x41\\\r\nB',\r  port: 0x1538\r  useSsl: true,\r}";
        var cfg = CstRootNode.Deserialize(looseJson5, TestJsonContext.Default.DatabaseConfig, ParseOptions.Loose);
        Assert.NotNull(cfg);
        Assert.Equal("café AB", cfg!.Host);
        Assert.Equal(0x1538, cfg.Port);
        Assert.True(cfg.UseSsl);

        // direct Deserialize on empty/comment-only documents returns default
        Assert.Null(CstRootNode.Deserialize<DatabaseConfig>("// only comment\n"));
        Assert.Null(CstRootNode.Deserialize("   ", TestJsonContext.Default.DatabaseConfig));

        // direct Deserialize normalizes bare decimals, unary +, negative hex, non-finite numbers, and extended escapes
        var normalizedElem = CstRootNode.Deserialize<JsonElement>(
            "[.5, 5., 5.e3, -0., +42, -0x10, -0x0, Infinity, -Infinity, +Infinity, NaN, -NaN, \"a\\\"b\", \"it\\'s\", '\\\"\\0\\v']",
            ParseOptions.Loose);
        Assert.Equal(0.5, normalizedElem[0].GetDouble());
        Assert.Equal(5.0, normalizedElem[1].GetDouble());
        Assert.Equal(5000.0, normalizedElem[2].GetDouble());
        Assert.Equal(0.0, normalizedElem[3].GetDouble());
        Assert.Equal(42, normalizedElem[4].GetInt32());
        Assert.Equal(-16, normalizedElem[5].GetInt32());
        Assert.Equal(0, normalizedElem[6].GetInt32());
        Assert.Equal("Infinity", normalizedElem[7].GetString());
        Assert.Equal("-Infinity", normalizedElem[8].GetString());
        Assert.Equal("Infinity", normalizedElem[9].GetString());
        Assert.Equal("NaN", normalizedElem[10].GetString());
        Assert.Equal("NaN", normalizedElem[11].GetString());
        Assert.Equal("a\"b", normalizedElem[12].GetString());
        Assert.Equal("it's", normalizedElem[13].GetString());
        Assert.Equal("\"\0\v", normalizedElem[14].GetString());

        // null guards
        Assert.Throws<ArgumentNullException>(() => CstRootNode.ParseToValue(null!));
        Assert.Throws<ArgumentNullException>(() => CstRootNode.Deserialize<DatabaseConfig>(null!));
        Assert.Throws<ArgumentNullException>(() => CstRootNode.Deserialize(null!, TestJsonContext.Default.DatabaseConfig));
        Assert.Throws<ArgumentNullException>(() => CstRootNode.Deserialize("{}", (System.Text.Json.Serialization.Metadata.JsonTypeInfo<DatabaseConfig>)null!));
    }
}
