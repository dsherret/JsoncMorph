using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Categorizes the kind of value stored in a <see cref="JsoncValue"/>.
/// </summary>
public enum JsoncValueKind
{
    /// <summary>JSON <c>null</c>.</summary>
    Null,
    /// <summary>JSON boolean (<c>true</c> or <c>false</c>).</summary>
    Boolean,
    /// <summary>JSON number.</summary>
    Number,
    /// <summary>JSON string.</summary>
    String,
    /// <summary>JSON array.</summary>
    Array,
    /// <summary>JSON object.</summary>
    Object,
}

/// <summary>
/// Represents a JSON value supplied when inserting, appending, or replacing CST nodes.
/// </summary>
public sealed class JsoncValue
{
    private readonly bool _boolValue;
    private readonly string? _textValue;
    private readonly IReadOnlyList<JsoncValue>? _arrayItems;
    private readonly IReadOnlyList<KeyValuePair<string, JsoncValue>>? _objectProperties;

    private JsoncValue(
        JsoncValueKind kind,
        bool boolValue = false,
        string? textValue = null,
        IReadOnlyList<JsoncValue>? arrayItems = null,
        IReadOnlyList<KeyValuePair<string, JsoncValue>>? objectProperties = null)
    {
        Kind = kind;
        _boolValue = boolValue;
        _textValue = textValue;
        _arrayItems = arrayItems;
        _objectProperties = objectProperties;
    }

    /// <summary>
    /// Singleton representing the JSON <c>null</c> value.
    /// </summary>
    public static JsoncValue Null { get; } = new(JsoncValueKind.Null);

    internal static JsoncValue True { get; } = new(JsoncValueKind.Boolean, boolValue: true);

    internal static JsoncValue False { get; } = new(JsoncValueKind.Boolean, boolValue: false);

    internal static JsoncValue EmptyArray { get; } = new(JsoncValueKind.Array, arrayItems: Array.Empty<JsoncValue>());

    internal static JsoncValue EmptyObject { get; } = new(JsoncValueKind.Object, objectProperties: Array.Empty<KeyValuePair<string, JsoncValue>>());

    internal static JsoncValue CreateString(string value) =>
        new(JsoncValueKind.String, textValue: value);

    internal static JsoncValue CreateNumberUnchecked(string rawNumber) =>
        new(JsoncValueKind.Number, textValue: rawNumber);

    internal static JsoncValue CreateArrayFromOwned(JsoncValue[] items) =>
        items.Length == 0 ? EmptyArray : new JsoncValue(JsoncValueKind.Array, arrayItems: items);

    internal static JsoncValue CreateObjectFromOwned(KeyValuePair<string, JsoncValue>[] properties) =>
        properties.Length == 0 ? EmptyObject : new JsoncValue(JsoncValueKind.Object, objectProperties: properties);

    /// <summary>
    /// The kind of JSON value represented by this instance.
    /// </summary>
    public JsoncValueKind Kind { get; }

    /// <summary>
    /// Whether this value represents JSON <c>null</c>.
    /// </summary>
    public bool IsNull => Kind == JsoncValueKind.Null;

    /// <summary>
    /// Gets the property named <paramref name="name"/> from this object value.
    /// </summary>
    /// <exception cref="InvalidOperationException">This value is not an object.</exception>
    /// <exception cref="KeyNotFoundException">The property does not exist.</exception>
    public JsoncValue this[string name]
    {
        get
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (TryGetProperty(name, out var value))
            {
                return value;
            }

            throw new KeyNotFoundException($"Property '{name}' was not found.");
        }
    }

    /// <summary>
    /// Gets the element at <paramref name="index"/> from this array value.
    /// </summary>
    /// <exception cref="InvalidOperationException">This value is not an array.</exception>
    public JsoncValue this[int index]
    {
        get
        {
            if (Kind != JsoncValueKind.Array)
            {
                throw new InvalidOperationException($"Cannot index into a {Kind} value as an array.");
            }

            return ArrayItems[index];
        }
    }

    /// <summary>
    /// Returns the string value if <see cref="Kind"/> is <see cref="JsoncValueKind.String"/>.
    /// </summary>
    public string GetString() =>
        Kind == JsoncValueKind.String
            ? TextValue
            : throw new InvalidOperationException($"Expected a String value, but found {Kind}.");

    /// <summary>
    /// Returns the boolean value if <see cref="Kind"/> is <see cref="JsoncValueKind.Boolean"/>.
    /// </summary>
    public bool GetBoolean() =>
        Kind == JsoncValueKind.Boolean
            ? _boolValue
            : throw new InvalidOperationException($"Expected a Boolean value, but found {Kind}.");

    /// <summary>
    /// Returns the raw numeric text if <see cref="Kind"/> is <see cref="JsoncValueKind.Number"/>.
    /// </summary>
    public string GetRawNumber() =>
        Kind == JsoncValueKind.Number
            ? TextValue
            : throw new InvalidOperationException($"Expected a Number value, but found {Kind}.");

    /// <summary>
    /// Parses the numeric value as a 32-bit signed integer (supporting decimal, unary plus, and hexadecimal literals).
    /// </summary>
    public int GetInt32() => NumberCodec.ParseInt32(GetRawNumber());

    /// <summary>
    /// Parses the numeric value as a 64-bit signed integer (supporting decimal, unary plus, and hexadecimal literals).
    /// </summary>
    public long GetInt64() => NumberCodec.ParseInt64(GetRawNumber());

    /// <summary>
    /// Parses the numeric value as a 64-bit unsigned integer (supporting decimal, unary plus, and hexadecimal literals).
    /// </summary>
    public ulong GetUInt64() => NumberCodec.ParseUInt64(GetRawNumber());

    /// <summary>
    /// Parses the numeric value as a double-precision floating-point number.
    /// </summary>
    public double GetDouble() => NumberCodec.ParseDouble(GetRawNumber());

    /// <summary>
    /// Parses the numeric value as a <see cref="decimal"/>.
    /// </summary>
    public decimal GetDecimal() => NumberCodec.ParseDecimal(GetRawNumber());

    /// <summary>
    /// Returns a <see cref="JsoncObject"/> view of this value if <see cref="Kind"/> is <see cref="JsoncValueKind.Object"/>.
    /// </summary>
    public JsoncObject AsObject() =>
        Kind == JsoncValueKind.Object
            ? new JsoncObject(ObjectProperties)
            : throw new InvalidOperationException($"Expected an Object value, but found {Kind}.");

    /// <summary>
    /// Returns a <see cref="JsoncArray"/> view of this value if <see cref="Kind"/> is <see cref="JsoncValueKind.Array"/>.
    /// </summary>
    public JsoncArray AsArray() =>
        Kind == JsoncValueKind.Array
            ? new JsoncArray(ArrayItems)
            : throw new InvalidOperationException($"Expected an Array value, but found {Kind}.");

    /// <summary>
    /// Attempts to look up a property by <paramref name="name"/> on this object value.
    /// </summary>
    /// <exception cref="InvalidOperationException">This value is not an object.</exception>
    public bool TryGetProperty(string name, [NotNullWhen(true)] out JsoncValue? value)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        if (Kind != JsoncValueKind.Object)
        {
            throw new InvalidOperationException($"Cannot read property '{name}' from a {Kind} value.");
        }

        var props = ObjectProperties;
        // last duplicate property wins, matching JSON/JavaScript semantics
        for (var i = props.Count - 1; i >= 0; i--)
        {
            if (string.Equals(props[i].Key, name, StringComparison.Ordinal))
            {
                value = props[i].Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    internal bool BoolValue => _boolValue;

    internal string TextValue => _textValue ?? string.Empty;

    internal IReadOnlyList<JsoncValue> ArrayItems => _arrayItems ?? Array.Empty<JsoncValue>();

    internal IReadOnlyList<KeyValuePair<string, JsoncValue>> ObjectProperties =>
        _objectProperties ?? Array.Empty<KeyValuePair<string, JsoncValue>>();

    /// <summary>
    /// Creates a number <see cref="JsoncValue"/> from a raw JSON/JSONC numeric literal (e.g. <c>"0xFF"</c> or <c>"1e10"</c>).
    /// </summary>
    /// <param name="rawNumber">Raw number text.</param>
    public static JsoncValue RawNumber(string rawNumber)
    {
        if (string.IsNullOrWhiteSpace(rawNumber))
        {
            throw new ArgumentException("Raw number text cannot be null or whitespace.", nameof(rawNumber));
        }

        return new JsoncValue(JsoncValueKind.Number, textValue: rawNumber);
    }

    /// <summary>Implicitly converts a <see cref="string"/> (or <c>null</c>) to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(string? value) =>
        value is null ? Null : new JsoncValue(JsoncValueKind.String, textValue: value);

    /// <summary>Implicitly converts a <see cref="bool"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(bool value) =>
        value ? True : False;

    /// <summary>Implicitly converts a nullable <see cref="bool"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(bool? value) =>
        value.HasValue ? (value.Value ? True : False) : Null;

    /// <summary>Implicitly converts an <see cref="int"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(int value) =>
        new(JsoncValueKind.Number, textValue: value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Implicitly converts a nullable <see cref="int"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(int? value) =>
        value.HasValue ? new JsoncValue(JsoncValueKind.Number, textValue: value.Value.ToString(CultureInfo.InvariantCulture)) : Null;

    /// <summary>Implicitly converts a <see cref="long"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(long value) =>
        new(JsoncValueKind.Number, textValue: value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Implicitly converts a nullable <see cref="long"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(long? value) =>
        value.HasValue ? new JsoncValue(JsoncValueKind.Number, textValue: value.Value.ToString(CultureInfo.InvariantCulture)) : Null;

    /// <summary>Implicitly converts a <see cref="uint"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(uint value) =>
        new(JsoncValueKind.Number, textValue: value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Implicitly converts a nullable <see cref="uint"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(uint? value) =>
        value.HasValue ? new JsoncValue(JsoncValueKind.Number, textValue: value.Value.ToString(CultureInfo.InvariantCulture)) : Null;

    /// <summary>Implicitly converts a <see cref="ulong"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(ulong value) =>
        new(JsoncValueKind.Number, textValue: value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Implicitly converts a nullable <see cref="ulong"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(ulong? value) =>
        value.HasValue ? new JsoncValue(JsoncValueKind.Number, textValue: value.Value.ToString(CultureInfo.InvariantCulture)) : Null;

    /// <summary>Implicitly converts a <see cref="float"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Non-finite numbers require JsoncValue.RawNumber.");
        }

        if (value == 0.0f && 1.0f / value < 0.0f)
        {
            return new JsoncValue(JsoncValueKind.Number, textValue: "-0");
        }

#if NET8_0_OR_GREATER
        var text = value.ToString(CultureInfo.InvariantCulture);
#else
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (float.Parse(text, CultureInfo.InvariantCulture) != value)
        {
            text = value.ToString("G9", CultureInfo.InvariantCulture);
        }
#endif
        return new JsoncValue(JsoncValueKind.Number, textValue: text);
    }

    /// <summary>Implicitly converts a nullable <see cref="float"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(float? value) =>
        value.HasValue ? (JsoncValue)value.Value : Null;

    /// <summary>Implicitly converts a <see cref="double"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Non-finite numbers require JsoncValue.RawNumber.");
        }

        if (value == 0.0 && BitConverter.DoubleToInt64Bits(value) < 0)
        {
            return new JsoncValue(JsoncValueKind.Number, textValue: "-0");
        }

#if NET8_0_OR_GREATER
        var text = value.ToString(CultureInfo.InvariantCulture);
#else
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (double.Parse(text, CultureInfo.InvariantCulture) != value)
        {
            text = value.ToString("G17", CultureInfo.InvariantCulture);
        }
#endif
        return new JsoncValue(JsoncValueKind.Number, textValue: text);
    }

    /// <summary>Implicitly converts a nullable <see cref="double"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(double? value) =>
        value.HasValue ? (JsoncValue)value.Value : Null;

    /// <summary>Implicitly converts a <see cref="decimal"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(decimal value) =>
        new(JsoncValueKind.Number, textValue: value.ToString(CultureInfo.InvariantCulture));

    /// <summary>Implicitly converts a nullable <see cref="decimal"/> to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(decimal? value) =>
        value.HasValue ? new JsoncValue(JsoncValueKind.Number, textValue: value.Value.ToString(CultureInfo.InvariantCulture)) : Null;

    /// <summary>Implicitly converts a <see cref="JsoncArray"/> (or <c>null</c>) to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(JsoncArray? value) =>
        value is null ? Null : new JsoncValue(JsoncValueKind.Array, arrayItems: value.ToArraySnapshot());

    /// <summary>Implicitly converts a <see cref="JsoncObject"/> (or <c>null</c>) to a <see cref="JsoncValue"/>.</summary>
    public static implicit operator JsoncValue(JsoncObject? value) =>
        value is null ? Null : new JsoncValue(JsoncValueKind.Object, objectProperties: value.ToPropertySnapshot());

    internal bool ForceMultiline()
    {
        return Kind switch
        {
            JsoncValueKind.Object => ObjectProperties.Count > 0,
            JsoncValueKind.Array => HasNonEmptyContainerElement(ArrayItems),
            _ => false,
        };
    }

    private static bool HasNonEmptyContainerElement(IReadOnlyList<JsoncValue> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if ((item.Kind == JsoncValueKind.Object && item.ObjectProperties.Count > 0) ||
                (item.Kind == JsoncValueKind.Array && item.ArrayItems.Count > 0))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// Builder for JSON array values that supports collection initializers and C# collection expressions.
/// </summary>
#if NET8_0_OR_GREATER
[CollectionBuilder(typeof(JsoncArray), nameof(Create))]
#endif
public sealed class JsoncArray : IEnumerable<JsoncValue>
{
    private readonly List<JsoncValue> _items = new();

    /// <summary>
    /// Creates an empty <see cref="JsoncArray"/>.
    /// </summary>
    public JsoncArray()
    {
    }

    /// <summary>
    /// Creates a <see cref="JsoncArray"/> populated with the given items.
    /// </summary>
    /// <param name="items">Initial array items.</param>
    public JsoncArray(IEnumerable<JsoncValue> items)
    {
        if (items is null)
        {
            throw new ArgumentNullException(nameof(items));
        }

        foreach (var item in items)
        {
            _items.Add(item ?? JsoncValue.Null);
        }
    }

#if NET8_0_OR_GREATER
    /// <summary>
    /// Creates a <see cref="JsoncArray"/> from a span of items (used by C# collection expressions).
    /// </summary>
    /// <param name="items">Items to include in the array.</param>
    public static JsoncArray Create(ReadOnlySpan<JsoncValue> items)
    {
        var array = new JsoncArray();
        foreach (var item in items)
        {
            array._items.Add(item ?? JsoncValue.Null);
        }
        return array;
    }
#endif

    /// <summary>
    /// Number of items in this array.
    /// </summary>
    public int Count => _items.Count;

    /// <summary>
    /// Gets or sets the item at the specified index.
    /// </summary>
    public JsoncValue this[int index]
    {
        get => _items[index];
        set => _items[index] = value ?? JsoncValue.Null;
    }

    /// <summary>
    /// Adds an item to the end of the array.
    /// </summary>
    /// <param name="value">Value to add.</param>
    public void Add(JsoncValue value) => _items.Add(value ?? JsoncValue.Null);

    /// <inheritdoc />
    public IEnumerator<JsoncValue> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal IReadOnlyList<JsoncValue> ToArraySnapshot() =>
        _items.Count == 0 ? Array.Empty<JsoncValue>() : _items.ToArray();
}

/// <summary>
/// Builder for JSON object values that supports collection initializers, indexer initializers, and C# collection expressions.
/// </summary>
#if NET8_0_OR_GREATER
[CollectionBuilder(typeof(JsoncObject), nameof(Create))]
#endif
public sealed class JsoncObject : IEnumerable<KeyValuePair<string, JsoncValue>>
{
    private readonly List<KeyValuePair<string, JsoncValue>> _properties = new();

    /// <summary>
    /// Creates an empty <see cref="JsoncObject"/>.
    /// </summary>
    public JsoncObject()
    {
    }

    /// <summary>
    /// Creates a <see cref="JsoncObject"/> populated with the given properties.
    /// </summary>
    /// <param name="properties">Initial properties.</param>
    public JsoncObject(IEnumerable<KeyValuePair<string, JsoncValue>> properties)
    {
        if (properties is null)
        {
            throw new ArgumentNullException(nameof(properties));
        }

        foreach (var kvp in properties)
        {
            Add(kvp.Key, kvp.Value);
        }
    }

#if NET8_0_OR_GREATER
    /// <summary>
    /// Creates a <see cref="JsoncObject"/> from a span of key-value pairs (used by C# collection expressions).
    /// </summary>
    /// <param name="properties">Properties to include in the object.</param>
    public static JsoncObject Create(ReadOnlySpan<KeyValuePair<string, JsoncValue>> properties)
    {
        var obj = new JsoncObject();
        foreach (var prop in properties)
        {
            obj.Add(prop.Key, prop.Value);
        }
        return obj;
    }
#endif

    /// <summary>
    /// Number of properties in this object.
    /// </summary>
    public int Count => _properties.Count;

    /// <summary>
    /// Gets or sets a property by name. Setting updates the existing entry in place or appends a new one.
    /// </summary>
    public JsoncValue this[string name]
    {
        get
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            for (var i = 0; i < _properties.Count; i++)
            {
                if (string.Equals(_properties[i].Key, name, StringComparison.Ordinal))
                {
                    return _properties[i].Value;
                }
            }

            throw new KeyNotFoundException($"Property '{name}' was not found.");
        }
        set
        {
            if (name is null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            var nonNullValue = value ?? JsoncValue.Null;
            for (var i = 0; i < _properties.Count; i++)
            {
                if (string.Equals(_properties[i].Key, name, StringComparison.Ordinal))
                {
                    _properties[i] = new KeyValuePair<string, JsoncValue>(name, nonNullValue);
                    return;
                }
            }

            _properties.Add(new KeyValuePair<string, JsoncValue>(name, nonNullValue));
        }
    }

    /// <summary>
    /// Determines whether this object contains a property with the specified <paramref name="name"/>.
    /// </summary>
    public bool ContainsKey(string name) => TryGetValue(name, out _);

    /// <summary>
    /// Attempts to get the value of the property named <paramref name="name"/>.
    /// </summary>
    public bool TryGetValue(string name, [NotNullWhen(true)] out JsoncValue? value)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        for (var i = _properties.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_properties[i].Key, name, StringComparison.Ordinal))
            {
                value = _properties[i].Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    /// <summary>
    /// Appends a property to this object.
    /// </summary>
    /// <param name="name">Property name.</param>
    /// <param name="value">Property value.</param>
    public void Add(string name, JsoncValue value)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        _properties.Add(new KeyValuePair<string, JsoncValue>(name, value ?? JsoncValue.Null));
    }

    /// <summary>
    /// Appends a property tuple to this object.
    /// </summary>
    /// <param name="property">Property name and value.</param>
    public void Add((string Name, JsoncValue Value) property) => Add(property.Name, property.Value);

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, JsoncValue>> GetEnumerator() => _properties.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal IReadOnlyList<KeyValuePair<string, JsoncValue>> ToPropertySnapshot() =>
        _properties.Count == 0
            ? Array.Empty<KeyValuePair<string, JsoncValue>>()
            : _properties.ToArray();
}
