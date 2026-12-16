using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Fluent builder for sorting the properties of a <see cref="CstObject"/> while preserving comments, blank lines, and trailing comma style.
/// </summary>
public sealed class PropertySort
{
    private readonly CstObject _object;
    private Func<CstNode, IReadOnlyList<CstComment>, int>? _headerRule;
    private bool _withinGroups;

    internal PropertySort(CstObject obj)
    {
        _object = obj;
    }

    /// <summary>
    /// Leaves a comment block that has a blank line above it in place as a section heading rather than moving it with the property beneath it.
    /// </summary>
    public PropertySort PinCommentHeaders()
    {
        _headerRule = CstSortEngine.BlankLineHeaderRule;
        return this;
    }

    /// <summary>
    /// Uses a custom rule to decide how many leading comments above each property stay in place as section headings.
    /// </summary>
    public PropertySort PinCommentHeadersWith(Func<CstObjectProp, IReadOnlyList<CstComment>, int> rule)
    {
        if (rule is null)
        {
            throw new ArgumentNullException(nameof(rule));
        }

        _headerRule = (element, comments) => element is CstObjectProp prop ? rule(prop, comments) : 0;
        return this;
    }

    /// <summary>
    /// Sorts each run of properties separated by blank lines independently so no property crosses a blank line.
    /// </summary>
    public PropertySort WithinGroups()
    {
        _withinGroups = true;
        return this;
    }

    /// <summary>
    /// Stably sorts the object's properties using <paramref name="comparison"/>.
    /// </summary>
    public void By(Comparison<CstObjectProp> comparison)
    {
        if (comparison is null)
        {
            throw new ArgumentNullException(nameof(comparison));
        }

        CstSortEngine.SortContainer(
            _object,
            _headerRule,
            _withinGroups,
            groups => CstSortEngine.StableSort(
                groups,
                (left, right) => left.Element is CstObjectProp lp && right.Element is CstObjectProp rp
                    ? comparison(lp, rp)
                    : 0));
    }

    /// <summary>
    /// Stably sorts the object's properties by a key computed once per property.
    /// </summary>
    public void ByKey<TKey>(Func<CstObjectProp, TKey> keySelector, IComparer<TKey>? comparer = null)
    {
        if (keySelector is null)
        {
            throw new ArgumentNullException(nameof(keySelector));
        }

        var effectiveComparer = comparer ?? Comparer<TKey>.Default;
        CstSortEngine.SortContainer(
            _object,
            _headerRule,
            _withinGroups,
            groups =>
            {
                var keys = new (bool HasKey, TKey? Key)[groups.Count];
                for (var i = 0; i < groups.Count; i++)
                {
                    if (groups[i].Element is CstObjectProp prop)
                    {
                        keys[i] = (true, keySelector(prop));
                    }
                }
                CstSortEngine.StableSortByCachedKeys(groups, keys, effectiveComparer);
            });
    }
}

/// <summary>
/// Fluent builder for sorting the elements of a <see cref="CstArray"/> while preserving comments, blank lines, and trailing comma style.
/// </summary>
public sealed class ElementSort
{
    private readonly CstArray _array;
    private Func<CstNode, IReadOnlyList<CstComment>, int>? _headerRule;
    private bool _withinGroups;

    internal ElementSort(CstArray array)
    {
        _array = array;
    }

    /// <summary>
    /// Leaves a comment block that has a blank line above it in place as a section heading rather than moving it with the element beneath it.
    /// </summary>
    public ElementSort PinCommentHeaders()
    {
        _headerRule = CstSortEngine.BlankLineHeaderRule;
        return this;
    }

    /// <summary>
    /// Uses a custom rule to decide how many leading comments above each element stay in place as section headings.
    /// </summary>
    public ElementSort PinCommentHeadersWith(Func<CstNode, IReadOnlyList<CstComment>, int> rule)
    {
        _headerRule = rule ?? throw new ArgumentNullException(nameof(rule));
        return this;
    }

    /// <summary>
    /// Sorts each run of elements separated by blank lines independently so no element crosses a blank line.
    /// </summary>
    public ElementSort WithinGroups()
    {
        _withinGroups = true;
        return this;
    }

    /// <summary>
    /// Stably sorts the array's elements using <paramref name="comparison"/>.
    /// </summary>
    public void By(Comparison<CstNode> comparison)
    {
        if (comparison is null)
        {
            throw new ArgumentNullException(nameof(comparison));
        }

        CstSortEngine.SortContainer(
            _array,
            _headerRule,
            _withinGroups,
            groups => CstSortEngine.StableSort(groups, (left, right) => comparison(left.Element, right.Element)));
    }

    /// <summary>
    /// Stably sorts the array's elements by a key computed once per element.
    /// </summary>
    public void ByKey<TKey>(Func<CstNode, TKey> keySelector, IComparer<TKey>? comparer = null)
    {
        if (keySelector is null)
        {
            throw new ArgumentNullException(nameof(keySelector));
        }

        var effectiveComparer = comparer ?? Comparer<TKey>.Default;
        CstSortEngine.SortContainer(
            _array,
            _headerRule,
            _withinGroups,
            groups =>
            {
                var keys = new (bool HasKey, TKey? Key)[groups.Count];
                for (var i = 0; i < groups.Count; i++)
                {
                    keys[i] = (true, keySelector(groups[i].Element));
                }
                CstSortEngine.StableSortByCachedKeys(groups, keys, effectiveComparer);
            });
    }
}
