using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Represents a JSON array node (e.g. <c>[]</c>, <c>[1, 2, 3]</c>).
/// </summary>
public sealed class CstArray : CstContainerNode
{
    internal CstArray()
    {
    }

    /// <summary>
    /// All element value nodes in this array in source order.
    /// </summary>
    public IReadOnlyList<CstNode> Elements
    {
        get
        {
            List<CstNode>? result = null;
            for (var i = 0; i < _children.Count; i++)
            {
                var child = _children[i];
                if (IsElementNode(child))
                {
                    result ??= new List<CstNode>();
                    result.Add(child);
                }
            }
            return result ?? (IReadOnlyList<CstNode>)Array.Empty<CstNode>();
        }
    }

    /// <summary>
    /// Appends an element to the end of the array and returns the inserted CST node.
    /// </summary>
    public CstNode Append(JsoncValue value) =>
        CstMutationHelpers.InsertOrAppendElement(this, null, value);

    /// <summary>
    /// Inserts an element at the specified element <paramref name="index"/> and returns the inserted CST node.
    /// </summary>
    public CstNode Insert(int index, JsoncValue value)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return CstMutationHelpers.InsertOrAppendElement(this, index, value);
    }

    /// <summary>
    /// Removes the element at the specified <paramref name="index"/>.
    /// </summary>
    public void RemoveAt(int index)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        var elemIdx = 0;
        for (var i = 0; i < _children.Count; i++)
        {
            var child = _children[i];
            if (IsElementNode(child))
            {
                if (elemIdx == index)
                {
                    child.Remove();
                    return;
                }
                elemIdx++;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    /// <summary>
    /// Ensures this array spans multiple lines.
    /// </summary>
    public void EnsureMultiline() => CstMutationHelpers.EnsureMultiline(this);

    /// <summary>
    /// Updates trailing commas recursively on this array and its descendants.
    /// </summary>
    public void SetTrailingCommas(TrailingCommaMode mode) =>
        CstMutationHelpers.SetTrailingCommas(mode, this);

    /// <summary>
    /// Begins configuring a comment- and blank-line-preserving sort of this array's elements.
    /// </summary>
    public ElementSort SortElements() => new(this);

    /// <summary>
    /// Replaces this array in its parent with a new value.
    /// </summary>
    public CstNode? ReplaceWith(JsoncValue replacement) =>
        CstMutationHelpers.ReplaceWithValue(this, replacement);

    /// <inheritdoc />
    public override void Remove() => CstMutationHelpers.RemoveCommaSeparated(this);

    internal static bool IsElementNode(CstNode node) =>
        node is CstContainerNode or CstBooleanLit or CstNullKeyword or CstNumberLit or CstStringLit or CstWordLit;
}
