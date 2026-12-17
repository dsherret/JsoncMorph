using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Represents a JSON object node (e.g. <c>{}</c>, <c>{ "prop": 4 }</c>).
/// </summary>
public sealed class CstObject : CstContainerNode
{
    internal CstObject()
    {
    }

    /// <summary>
    /// All properties in this object in source order.
    /// </summary>
    public IReadOnlyList<CstObjectProp> Properties
    {
        get
        {
            List<CstObjectProp>? result = null;
            for (var i = 0; i < _children.Count; i++)
            {
                if (_children[i] is CstObjectProp prop)
                {
                    result ??= new List<CstObjectProp>();
                    result.Add(prop);
                }
            }
            return result ?? (IReadOnlyList<CstObjectProp>)Array.Empty<CstObjectProp>();
        }
    }

    /// <summary>
    /// Returns the first property matching <paramref name="name"/>, or <c>null</c> if not present.
    /// </summary>
    public CstObjectProp? Get(string name)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        for (var i = 0; i < _children.Count; i++)
        {
            if (_children[i] is CstObjectProp prop &&
                string.Equals(prop.DecodedName, name, StringComparison.Ordinal))
            {
                return prop;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the existing property named <paramref name="name"/>, or appends a new property with <paramref name="value"/>.
    /// </summary>
    public CstObjectProp GetOrAppend(string name, JsoncValue value) =>
        Get(name) ?? Append(name, value);

    /// <summary>
    /// Appends a new property to the end of the object.
    /// </summary>
    public CstObjectProp Append(string name, JsoncValue value)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        return InsertOrAppend(null, name, value);
    }

    /// <summary>
    /// Inserts a new property at the specified property <paramref name="index"/>.
    /// </summary>
    public CstObjectProp Insert(int index, string name, JsoncValue value)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return InsertOrAppend(index, name, value);
    }

    /// <summary>
    /// Updates an existing property's value in place if present, or appends a new property if missing.
    /// </summary>
    public CstObjectProp Set(string name, JsoncValue value)
    {
        if (name is null)
        {
            throw new ArgumentNullException(nameof(name));
        }

        if (Get(name) is { } existing)
        {
            existing.SetValue(value);
            return existing;
        }

        return Append(name, value);
    }

    /// <summary>
    /// Removes the property with the specified <paramref name="name"/>, if present.
    /// </summary>
    /// <returns><c>true</c> if the property existed and was removed; otherwise <c>false</c>.</returns>
    public bool Remove(string name)
    {
        var prop = Get(name);
        if (prop is null)
        {
            return false;
        }

        prop.Remove();
        return true;
    }

    /// <summary>
    /// Returns the <see cref="CstObject"/> value of the property named <paramref name="name"/>, or <c>null</c> if missing or not an object.
    /// </summary>
    public CstObject? ObjectValue(string name) => Get(name)?.ObjectValue;

    /// <summary>
    /// Returns the object value of <paramref name="name"/>, appending an empty object if missing, or <c>null</c> if the property exists with a non-object value.
    /// </summary>
    public CstObject? ObjectValueOrCreate(string name)
    {
        if (Get(name) is { } prop)
        {
            return prop.ObjectValue;
        }

        Append(name, new JsoncObject());
        return ObjectValue(name);
    }

    /// <summary>
    /// Returns the object value of <paramref name="name"/>, overwriting non-object values or appending a new empty object if missing.
    /// </summary>
    public CstObject ObjectValueOrSet(string name)
    {
        if (Get(name) is { } prop)
        {
            if (prop.Value is CstObject existingObj)
            {
                return existingObj;
            }

            if (prop.Value is { } existingVal)
            {
                var idx = existingVal.ChildIndex;
                existingVal.RemoveRaw();
                var obj = CreateWithTokens();
                prop.RawInsertChild(ref idx, obj);
                return obj;
            }

            var endIdx = prop.ChildCount;
            var newObj = CreateWithTokens();
            prop.RawInsertChild(ref endIdx, newObj);
            return newObj;
        }

        Append(name, new JsoncObject());
        return ObjectValue(name)!;
    }

    /// <summary>
    /// Returns the <see cref="CstArray"/> value of the property named <paramref name="name"/>, or <c>null</c> if missing or not an array.
    /// </summary>
    public CstArray? ArrayValue(string name) => Get(name)?.ArrayValue;

    /// <summary>
    /// Returns the array value of <paramref name="name"/>, appending an empty array if missing, or <c>null</c> if the property exists with a non-array value.
    /// </summary>
    public CstArray? ArrayValueOrCreate(string name)
    {
        if (Get(name) is { } prop)
        {
            return prop.ArrayValue;
        }

        Append(name, new JsoncArray());
        return ArrayValue(name);
    }

    /// <summary>
    /// Returns the array value of <paramref name="name"/>, overwriting non-array values or appending a new empty array if missing.
    /// </summary>
    public CstArray ArrayValueOrSet(string name)
    {
        if (Get(name) is { } prop)
        {
            if (prop.Value is CstArray existingArr)
            {
                return existingArr;
            }

            if (prop.Value is { } existingVal)
            {
                var idx = existingVal.ChildIndex;
                existingVal.RemoveRaw();
                var arr = CstArray.CreateWithTokens();
                prop.RawInsertChild(ref idx, arr);
                return arr;
            }

            var endIdx = prop.ChildCount;
            var newArr = CstArray.CreateWithTokens();
            prop.RawInsertChild(ref endIdx, newArr);
            return newArr;
        }

        Append(name, new JsoncArray());
        return ArrayValue(name)!;
    }

    /// <summary>
    /// Ensures this object spans multiple lines.
    /// </summary>
    public void EnsureMultiline() => CstMutationHelpers.EnsureMultiline(this);

    /// <summary>
    /// Updates trailing commas recursively on this object and its descendants.
    /// </summary>
    public void SetTrailingCommas(TrailingCommaMode mode) =>
        CstMutationHelpers.SetTrailingCommas(mode, this, Properties);

    /// <summary>
    /// Begins configuring a comment- and blank-line-preserving sort of this object's properties.
    /// </summary>
    public PropertySort SortProperties() => new(this);

    /// <summary>
    /// Replaces this object in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    internal static CstObject CreateWithTokens()
    {
        var obj = new CstObject();
        obj.RawAppendChild(new CstToken('{'));
        obj.RawAppendChild(new CstToken('}'));
        return obj;
    }

    private CstObjectProp InsertOrAppend(int? index, string propName, JsoncValue value)
    {
        EnsureMultiline();
        return (CstObjectProp)CstMutationHelpers.InsertOrAppendProperty(this, Properties, index, propName, value);
    }
}
