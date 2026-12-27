#if NET8_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
#endif
using System.Text;
using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Base class for every node in a JSONC Concrete Syntax Tree.
/// </summary>
public abstract class CstNode
{
    internal CstNode()
    {
    }

    /// <summary>
    /// Parent container of this node, or <c>null</c> if this is the root or has been removed from the tree.
    /// </summary>
    public CstContainerNode? Parent { get; internal set; }

    /// <summary>
    /// Zero-based index of this node within <see cref="Parent"/>, or <c>-1</c> if detached.
    /// </summary>
    public int ChildIndex { get; internal set; } = -1;

    /// <summary>
    /// Root node of the tree containing this node, or <c>null</c> if detached.
    /// </summary>
    public CstRootNode? RootNode
    {
        get
        {
            if (this is CstRootNode selfRoot)
            {
                return selfRoot;
            }

            foreach (var ancestor in Ancestors())
            {
                if (ancestor is CstRootNode root)
                {
                    return root;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Immediate sibling before this node, or <c>null</c>.
    /// </summary>
    public CstNode? PreviousSibling
    {
        get
        {
            var parent = Parent;
            if (parent is null || ChildIndex <= 0)
            {
                return null;
            }

            return parent.ChildAtIndex(ChildIndex - 1);
        }
    }

    /// <summary>
    /// Immediate sibling after this node, or <c>null</c>.
    /// </summary>
    public CstNode? NextSibling
    {
        get
        {
            var parent = Parent;
            if (parent is null || ChildIndex < 0)
            {
                return null;
            }

            return parent.ChildAtIndex(ChildIndex + 1);
        }
    }

    /// <summary>
    /// Children of this node. Leaf nodes return an empty list.
    /// </summary>
    public virtual IReadOnlyList<CstNode> Children => Array.Empty<CstNode>();

    /// <summary>
    /// Whether this node is trivia (whitespace, newline, or comment).
    /// </summary>
    public bool IsTrivia => this is CstWhitespace or CstNewline or CstComment;

    /// <summary>
    /// Whether this node is a <see cref="CstWhitespace"/> node.
    /// </summary>
    public bool IsWhitespace => this is CstWhitespace;

    /// <summary>
    /// Whether this node is a <see cref="CstNewline"/> node.
    /// </summary>
    public bool IsNewline => this is CstNewline;

    /// <summary>
    /// Whether this node is a <see cref="CstComment"/> node.
    /// </summary>
    public bool IsComment => this is CstComment;

    /// <summary>
    /// Whether this node is a <see cref="CstToken"/> node.
    /// </summary>
    public bool IsToken => this is CstToken;

    /// <summary>
    /// Whether this node is a comma token (<c>,</c>).
    /// </summary>
    public bool IsComma => this is CstToken { Value: ',' };

    /// <summary>
    /// Punctuation character if this node is a <see cref="CstToken"/>; otherwise <c>null</c>.
    /// </summary>
    public char? TokenChar => this is CstToken token ? token.Value : null;

    /// <summary>
    /// Zero-based index of this node among its parent <see cref="CstArray"/>'s elements, or <c>null</c> if the parent is not an array.
    /// </summary>
    public int? ElementIndex
    {
        get
        {
            if (Parent is not CstArray array)
            {
                return null;
            }

            var elements = array.Elements;
            for (var i = 0; i < elements.Count; i++)
            {
                if (ReferenceEquals(elements[i], this))
                {
                    return i;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Returns the child at <paramref name="index"/>, or <c>null</c> if out of range or if this is a leaf node.
    /// </summary>
    public virtual CstNode? ChildAtIndex(int index) => null;

    /// <summary>
    /// Returns children excluding trivia (comments, whitespace, newlines) and punctuation tokens.
    /// </summary>
    public virtual IReadOnlyList<CstNode> ChildrenExcludeTriviaAndTokens() => Array.Empty<CstNode>();

    /// <summary>
    /// Enumerates ancestors from <see cref="Parent"/> up to <see cref="RootNode"/>.
    /// Safe against removing nodes during iteration.
    /// </summary>
    public IEnumerable<CstContainerNode> Ancestors()
    {
        // pre-fetch next ancestor so removing the yielded node cannot break traversal
        var next = Parent;
        while (next is not null)
        {
            var current = next;
            next = current.Parent;
            yield return current;
        }
    }

    /// <summary>
    /// Enumerates preceding siblings from nearest to farthest.
    /// Safe against removing nodes during iteration.
    /// </summary>
    public IEnumerable<CstNode> PreviousSiblings()
    {
        var next = PreviousSibling;
        while (next is not null)
        {
            var current = next;
            next = current.PreviousSibling;
            yield return current;
        }
    }

    /// <summary>
    /// Enumerates following siblings from nearest to farthest.
    /// Safe against removing nodes during iteration.
    /// </summary>
    public IEnumerable<CstNode> NextSiblings()
    {
        var next = NextSibling;
        while (next is not null)
        {
            var current = next;
            next = current.NextSibling;
            yield return current;
        }
    }

    /// <summary>
    /// Comments that appear before this node on the same line.
    /// </summary>
    public IEnumerable<CstComment> LeadingCommentsSameLine()
    {
        foreach (var sibling in PreviousSiblings())
        {
            if (sibling is CstComment comment)
            {
                yield return comment;
                if (comment.IsMultiline)
                {
                    yield break;
                }
            }
            else if (!sibling.IsWhitespace)
            {
                yield break;
            }
        }
    }

    /// <summary>
    /// Comments that appear after this node on the same line, only if owned by this node and not by a following node on that line.
    /// </summary>
    public IEnumerable<CstComment> TrailingCommentsSameLine()
    {
        List<CstComment>? singleLineComments = null;

        foreach (var sibling in NextSiblings())
        {
            if (sibling.IsNewline)
            {
                if (singleLineComments is not null)
                {
                    for (var i = 0; i < singleLineComments.Count; i++)
                    {
                        yield return singleLineComments[i];
                    }
                }
                yield break;
            }

            if (sibling is CstComment comment)
            {
                if (!comment.IsMultiline)
                {
                    singleLineComments ??= new List<CstComment>();
                    singleLineComments.Add(comment);
                    continue;
                }

                // single-line comments before a multiline block comment are separated from later lines
                if (singleLineComments is not null)
                {
                    for (var i = 0; i < singleLineComments.Count; i++)
                    {
                        yield return singleLineComments[i];
                    }
                }

                if (!CstMutationHelpers.HasNonTriviaOnClosingLine(comment))
                {
                    yield return comment;
                }

                yield break;
            }

            if (!sibling.IsWhitespace)
            {
                yield break;
            }
        }

        if (singleLineComments is not null)
        {
            for (var i = 0; i < singleLineComments.Count; i++)
            {
                yield return singleLineComments[i];
            }
        }
    }

    /// <summary>
    /// Returns the leading indentation text on this node's line, if it can be determined.
    /// </summary>
    public string? IndentText() => CstMutationHelpers.GetIndentText(this);

    /// <summary>
    /// Whether a blank line separates this node (and any comments directly above it) from what preceded it.
    /// </summary>
    public bool HasBlankLineBefore() => CstMutationHelpers.HasBlankLineBefore(this);

    /// <summary>
    /// Returns the trailing comma token immediately following this node (skipping trivia), if present.
    /// </summary>
    public CstToken? TrailingComma() => CstMutationHelpers.FindTrailingComma(this);

    /// <summary>
    /// Infers whether this node or its descendants use trailing commas.
    /// </summary>
    public bool UsesTrailingCommas() => CstMutationHelpers.UsesTrailingCommas(this);

    /// <summary>
    /// Converts this CST node to a <see cref="JsoncValue"/>, stripping trivia and decoding escapes.
    /// Returns <c>null</c> for trivia, punctuation tokens, or an empty root/property without a value.
    /// </summary>
    public JsoncValue? ToValue() => CstSerializationHelpers.ToValue(this);

    /// <summary>
    /// Serializes this CST node as strict RFC 8259 JSON with comments, trailing commas, and JSON5 extensions normalized away.
    /// Returns an empty string if this node has no JSON value (e.g. trivia or an empty root).
    /// </summary>
    public string ToStrictJson() => CstSerializationHelpers.ToStrictJson(this);

#if NET8_0_OR_GREATER
    /// <summary>
    /// Parses this CST node's JSON value into a <see cref="JsonDocument"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">This node does not represent a JSON value.</exception>
    public JsonDocument ToJsonDocument(JsonDocumentOptions options = default)
    {
        var json = ToStrictJson();
        if (json.Length == 0)
        {
            throw new InvalidOperationException("This CST node does not contain a JSON value.");
        }

        return JsonDocument.Parse(json, options);
    }

    /// <summary>
    /// Parses this CST node's JSON value into a mutable <see cref="JsonNode"/>, or returns <c>null</c> if the value is <c>null</c> or absent.
    /// </summary>
    public JsonNode? ToJsonNode(JsonNodeOptions? options = null)
    {
        var json = ToStrictJson();
        return json.Length == 0 ? null : JsonNode.Parse(json, options);
    }

    /// <summary>
    /// Deserializes this CST node's value into an instance of <typeparamref name="T"/> using <see cref="JsonSerializer"/>.
    /// </summary>
    [RequiresUnreferencedCode("JSON serialization and deserialization might require types that cannot be statically analyzed. Use the overload that takes a JsonTypeInfo.")]
    [RequiresDynamicCode("JSON serialization and deserialization might require types that cannot be statically analyzed and might need runtime code generation. Use the overload that takes a JsonTypeInfo.")]
    public T? Deserialize<T>(JsonSerializerOptions? options = null)
    {
        var json = ToStrictJson();
        return json.Length == 0 ? default : JsonSerializer.Deserialize<T>(json, options);
    }

    /// <summary>
    /// Deserializes this CST node's value into an instance of <typeparamref name="T"/> using source-generated <see cref="JsonTypeInfo{T}"/> metadata (NativeAOT-compatible).
    /// </summary>
    public T? Deserialize<T>(JsonTypeInfo<T> jsonTypeInfo)
    {
        if (jsonTypeInfo is null)
        {
            throw new ArgumentNullException(nameof(jsonTypeInfo));
        }

        var json = ToStrictJson();
        return json.Length == 0 ? default : JsonSerializer.Deserialize(json, jsonTypeInfo);
    }
#endif

    /// <summary>
    /// Removes this node from the tree, cleaning up surrounding commas, whitespace, and newlines as appropriate.
    /// </summary>
    public abstract void Remove();

    /// <summary>
    /// Appends the exact text representation of this node to <paramref name="builder"/>.
    /// </summary>
    public abstract void WriteTo(StringBuilder builder);

    /// <inheritdoc />
    public override string ToString()
    {
        var sb = new StringBuilder();
        WriteTo(sb);
        return sb.ToString();
    }

    internal void RemoveRaw()
    {
        var parent = Parent;
        if (parent is null || ChildIndex < 0)
        {
            return;
        }

        parent.RemoveChildSetNoParent(ChildIndex);
    }
}

/// <summary>
/// Base class for CST nodes that contain child nodes (<see cref="CstRootNode"/>, <see cref="CstObject"/>, <see cref="CstObjectProp"/>, <see cref="CstArray"/>).
/// </summary>
public abstract class CstContainerNode : CstNode
{
    internal readonly List<CstNode> _children = new();

    internal CstContainerNode()
    {
    }

    /// <summary>
    /// Snapshot of all child nodes (including trivia and punctuation tokens).
    /// </summary>
    public override IReadOnlyList<CstNode> Children =>
        _children.Count == 0 ? Array.Empty<CstNode>() : _children.ToArray();

    /// <summary>
    /// Number of direct children in this container.
    /// </summary>
    public int ChildCount => _children.Count;

    /// <inheritdoc />
    public override CstNode? ChildAtIndex(int index) =>
        (uint)index < (uint)_children.Count ? _children[index] : null;

    /// <inheritdoc />
    public override IReadOnlyList<CstNode> ChildrenExcludeTriviaAndTokens()
    {
        List<CstNode>? result = null;
        for (var i = 0; i < _children.Count; i++)
        {
            var child = _children[i];
            if (!child.IsTrivia && !child.IsToken)
            {
                result ??= new List<CstNode>();
                result.Add(child);
            }
        }
        return result ?? (IReadOnlyList<CstNode>)Array.Empty<CstNode>();
    }

    /// <inheritdoc />
    public override void WriteTo(StringBuilder builder)
    {
        if (builder is null)
        {
            throw new ArgumentNullException(nameof(builder));
        }

        var stack = new Stack<(CstContainerNode Container, int Index)>();
        stack.Push((this, 0));

        while (stack.Count > 0)
        {
            var (container, index) = stack.Pop();
            while (index < container._children.Count)
            {
                var child = container._children[index++];
                if (child is CstContainerNode childContainer)
                {
                    if (index < container._children.Count)
                    {
                        stack.Push((container, index));
                    }
                    container = childContainer;
                    index = 0;
                }
                else
                {
                    child.WriteTo(builder);
                }
            }
        }
    }

    internal void RawAppendChild(CstNode child)
    {
        var index = _children.Count;
        child.Parent = this;
        child.ChildIndex = index;
        _children.Add(child);
    }

    internal void RawAppendChildren(IReadOnlyList<CstNode> children)
    {
        for (var i = 0; i < children.Count; i++)
        {
            RawAppendChild(children[i]);
        }
    }

    internal void RawInsertChild(ref int index, CstNode child)
    {
        _children.Insert(index, child);
        UpdateChildParentsFrom(index);
        index++;
    }

    internal void RawInsertChildren(ref int index, IReadOnlyList<CstNode> children)
    {
        if (children.Count == 0)
        {
            return;
        }

        _children.InsertRange(index, children);
        UpdateChildParentsFrom(index);
        index += children.Count;
    }

    internal void RawSetChildren(List<CstNode> children)
    {
        for (var i = 0; i < _children.Count; i++)
        {
            _children[i].Parent = null;
            _children[i].ChildIndex = -1;
        }

        _children.Clear();
        _children.AddRange(children);
        UpdateChildParentsFrom(0);
    }

    internal void RemoveChildSetNoParent(int index)
    {
        if ((uint)index >= (uint)_children.Count)
        {
            return;
        }

        var child = _children[index];
        _children.RemoveAt(index);
        child.Parent = null;
        child.ChildIndex = -1;
        UpdateChildParentsFrom(index);
    }

    private void UpdateChildParentsFrom(int startIndex)
    {
        for (var i = startIndex; i < _children.Count; i++)
        {
            var child = _children[i];
            child.Parent = this;
            child.ChildIndex = i;
        }
    }
}

/// <summary>
/// Base class for leaf and trivia CST nodes that have no children.
/// </summary>
public abstract class CstLeafNode : CstNode
{
    internal CstLeafNode()
    {
    }
}
