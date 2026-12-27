using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Represents a property inside a <see cref="CstObject"/> (e.g. <c>"prop": 5</c>).
/// </summary>
public sealed class CstObjectProp : CstContainerNode
{
    internal CstObjectProp()
    {
    }

    /// <summary>
    /// Property name node (<see cref="CstStringLit"/> or <see cref="CstWordLit"/>), or <c>null</c> if removed.
    /// </summary>
    public CstLeafNode? Name
    {
        get
        {
            for (var i = 0; i < _children.Count; i++)
            {
                var child = _children[i];
                if (child is CstToken { Value: ':' })
                {
                    return null;
                }

                if (child is CstStringLit or CstWordLit)
                {
                    return (CstLeafNode)child;
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Decoded property name with quotes removed and escape sequences resolved, or <c>null</c> if absent or undecodable.
    /// </summary>
    public string? DecodedName
    {
        get
        {
            return Name switch
            {
                CstStringLit str => str.TryGetDecodedValue(out var decoded) ? decoded : null,
                CstWordLit word => word.RawValue,
                _ => null,
            };
        }
    }

    /// <summary>
    /// Zero-based index of this property among its parent <see cref="CstObject"/>'s properties, or <c>0</c> if detached.
    /// </summary>
    public int PropertyIndex
    {
        get
        {
            if (Parent is not CstObject obj)
            {
                return 0;
            }

            var props = obj.Properties;
            for (var i = 0; i < props.Count; i++)
            {
                if (ReferenceEquals(props[i], this))
                {
                    return i;
                }
            }

            return 0;
        }
    }

    /// <summary>
    /// Value node of this property, or <c>null</c> if absent.
    /// </summary>
    public CstNode? Value
    {
        get
        {
            var colonIdx = FindColonIndex();
            if (colonIdx < 0)
            {
                return null;
            }

            for (var i = colonIdx + 1; i < _children.Count; i++)
            {
                var child = _children[i];
                if (child is CstObject or CstArray or CstBooleanLit or CstNullKeyword or CstNumberLit or CstStringLit or CstWordLit)
                {
                    return child;
                }
                if (child is CstRootNode or CstObjectProp)
                {
                    return null;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Property value if it is a <see cref="CstObject"/>; otherwise <c>null</c>.
    /// </summary>
    public CstObject? ObjectValue => Value as CstObject;

    /// <summary>
    /// Property value if it is a <see cref="CstArray"/>; otherwise <c>null</c>.
    /// </summary>
    public CstArray? ArrayValue => Value as CstArray;

    /// <summary>
    /// Preceding sibling property in the same object, or <c>null</c>.
    /// </summary>
    public CstObjectProp? PreviousProperty
    {
        get
        {
            foreach (var sibling in PreviousSiblings())
            {
                if (sibling is CstObjectProp prop)
                {
                    return prop;
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Following sibling property in the same object, or <c>null</c>.
    /// </summary>
    public CstObjectProp? NextProperty
    {
        get
        {
            foreach (var sibling in NextSiblings())
            {
                if (sibling is CstObjectProp prop)
                {
                    return prop;
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Replaces the value of this property while preserving surrounding formatting and comments.
    /// </summary>
    public void SetValue(JsoncValue replacement)
    {
        SetValueCore(replacement ?? JsoncValue.Null);
    }

    /// <summary>
    /// Returns the value if it is a <see cref="CstObject"/>; otherwise replaces the value with an empty object and returns it.
    /// </summary>
    public CstObject ObjectValueOrSet()
    {
        if (Value is CstObject obj)
        {
            return obj;
        }

        return (CstObject)SetValueCore(new JsoncObject());
    }

    /// <summary>
    /// Returns the value if it is a <see cref="CstArray"/>; otherwise replaces the value with an empty array and returns it.
    /// </summary>
    public CstArray ArrayValueOrSet()
    {
        if (Value is CstArray arr)
        {
            return arr;
        }

        return (CstArray)SetValueCore(new JsoncArray());
    }

    /// <summary>
    /// Replaces this entire property with a new key and value.
    /// </summary>
    public CstNode? ReplaceWith(string key, JsoncValue replacement)
    {
        if (key is null)
        {
            throw new ArgumentNullException(nameof(key));
        }

        return CstMutationHelpers.ReplaceWithProperty(this, key, replacement);
    }

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    internal bool HasName(string name)
    {
        for (var i = 0; i < _children.Count; i++)
        {
            var child = _children[i];
            if (child is CstToken { Value: ':' })
            {
                return false;
            }

            if (child is CstStringLit str)
            {
                return str.MatchesDecoded(name);
            }

            if (child is CstWordLit word)
            {
                return word.MatchesName(name);
            }
        }

        return false;
    }

    private CstNode SetValueCore(JsoncValue replacement)
    {
        var colonIdx = FindColonIndex();
        if (colonIdx < 0)
        {
            var insertColonAt = Name is { } name ? name.ChildIndex + 1 : 0;
            RawInsertChild(ref insertColonAt, new CstToken(':'));
            if (insertColonAt >= _children.Count || !_children[insertColonAt].IsWhitespace)
            {
                RawInsertChild(ref insertColonAt, new CstWhitespace(" "));
            }
        }

        var existingValue = Value;
        int valueIndex;
        var indents = CstMutationHelpers.ComputeIndents(this);
        var styleInfo = new StyleInfo(
            RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            CstMutationHelpers.UsesTrailingCommas(existingValue ?? (CstNode)this));

        if (existingValue is not null)
        {
            valueIndex = existingValue.ChildIndex;
            RemoveChildSetNoParent(valueIndex);
        }
        else
        {
            valueIndex = _children.Count;
            if (valueIndex > 0 && _children[valueIndex - 1] is CstToken { Value: ':' })
            {
                RawInsertChild(ref valueIndex, new CstWhitespace(" "));
            }
        }

        CstMutationHelpers.RawInsertValue(this, ref valueIndex, replacement, styleInfo, indents);
        return ChildAtIndex(valueIndex - 1)!;
    }

    private int FindColonIndex()
    {
        for (var i = 0; i < _children.Count; i++)
        {
            if (_children[i] is CstToken { Value: ':' })
            {
                return i;
            }
        }

        return -1;
    }
}
