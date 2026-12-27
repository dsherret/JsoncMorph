using Xunit;

namespace JsoncMorph.Tests;

public sealed class JsoncValueTests
{
    [Fact]
    public void ImplicitConversionsCoverAllSupportedPrimitives()
    {
        var root = CstRootNode.Parse("{}");
        var obj = root.ObjectValue!;

        string? nullStr = null;
        int? nullInt = null;
        int? someInt = 7;

        obj.Append("str", "hello");
        obj.Append("nullStr", nullStr);
        obj.Append("int", 42);
        obj.Append("long", 9_000_000_000L);
        obj.Append("double", 3.5);
        obj.Append("decimal", 12.34m);
        obj.Append("boolTrue", true);
        obj.Append("boolFalse", false);
        obj.Append("null", JsoncValue.Null);
        obj.Append("nullInt", nullInt);
        obj.Append("someInt", someInt);
        obj.Append("hex", JsoncValue.RawNumber("0xFF"));

        var expected = """
            {
              "str": "hello",
              "nullStr": null,
              "int": 42,
              "long": 9000000000,
              "double": 3.5,
              "decimal": 12.34,
              "boolTrue": true,
              "boolFalse": false,
              "null": null,
              "nullInt": null,
              "someInt": 7,
              "hex": 0xFF
            }
            """.Replace("\r\n", "\n");

        Assert.Equal(expected, root.ToString());
    }

    [Fact]
    public void CollectionExpressionsAndInitializersWork()
    {
        JsoncArray arr = [1, "two", true, JsoncValue.Null, 4.5m];
        JsoncObject obj =
        [
            new("items", arr),
            new("meta", new JsoncObject
            {
                ["version"] = 2,
                ["enabled"] = false,
            }),
        ];

        var tupleObj = new JsoncObject
        {
            { "first", 1 },
            ("second", "two"),
        };

        var root = CstRootNode.Parse("");
        root.SetValue(obj);

        Assert.Equal(
            "{\n  \"items\": [1, \"two\", true, null, 4.5],\n  \"meta\": {\n    \"version\": 2,\n    \"enabled\": false\n  }\n}\n",
            root.ToString());

        root.SetValue(tupleObj);
        Assert.Equal("{\n  \"first\": 1,\n  \"second\": \"two\"\n}\n", root.ToString());
    }

    [Fact]
    public void NonFiniteFloatAndDoubleThrow()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => { JsoncValue _ = double.NaN; });
        Assert.Throws<ArgumentOutOfRangeException>(() => { JsoncValue _ = double.PositiveInfinity; });
        Assert.Throws<ArgumentOutOfRangeException>(() => { JsoncValue _ = float.NegativeInfinity; });
    }

    [Fact]
    public void NegativeZeroAndNullableNumericConversionsWork()
    {
        JsoncValue negZeroDouble = -0.0;
        JsoncValue negZeroFloat = -0.0f;
        Assert.Equal("-0", negZeroDouble.GetRawNumber());
        Assert.Equal("-0", negZeroFloat.GetRawNumber());

        float? fVal = 1.5f;
        float? fNull = null;
        uint? uVal = 42u;
        uint? uNull = null;
        ulong? ulVal = ulong.MaxValue;
        ulong? ulNull = null;

        Assert.Equal("1.5", ((JsoncValue)fVal).GetRawNumber());
        Assert.True(((JsoncValue)fNull).IsNull);
        Assert.Equal("42", ((JsoncValue)uVal).GetRawNumber());
        Assert.True(((JsoncValue)uNull).IsNull);
        Assert.Equal(ulong.MaxValue.ToString(), ((JsoncValue)ulVal).GetRawNumber());
        Assert.True(((JsoncValue)ulNull).IsNull);
    }
}
