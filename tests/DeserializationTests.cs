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
}
