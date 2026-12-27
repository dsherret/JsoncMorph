#if NET8_0_OR_GREATER
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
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

            var current = Parent;
            while (current is not null)
            {
                if (current is CstRootNode root)
                {
                    return root;
                }
                current = current.Parent;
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
            if (Parent is not CstArray array || !CstArray.IsElementNode(this))
            {
                return null;
            }

            var elemIdx = 0;
            var children = array._children;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (ReferenceEquals(child, this))
                {
                    return elemIdx;
                }
                if (CstArray.IsElementNode(child))
                {
                    elemIdx++;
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
    internal List<CstNode> _children = new();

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

        if (_children.Count == 0)
        {
            return;
        }

        Stack<(CstContainerNode Container, int Index)>? stack = null;
        var container = this;
        var index = 0;

        while (true)
        {
            var children = container._children;
            while (index < children.Count)
            {
                var child = children[index++];
                switch (child)
                {
                    case CstToken tok:
                        builder.Append(tok.Value);
                        break;
                    case CstWhitespace ws:
                        ws.ValueSlice.AppendTo(builder);
                        break;
                    case CstStringLit str:
                        str.RawSlice.AppendTo(builder);
                        break;
                    case CstNewline nl:
                        builder.Append(nl.Kind switch
                        {
                            CstNewlineKind.CarriageReturnLineFeed => "\r\n",
                            CstNewlineKind.CarriageReturn => "\r",
                            _ => "\n",
                        });
                        break;
                    case CstNumberLit num:
                        num.RawSlice.AppendTo(builder);
                        break;
                    case CstContainerNode childContainer:
                        if (index < children.Count)
                        {
                            stack ??= new Stack<(CstContainerNode, int)>(16);
                            stack.Push((container, index));
                        }
                        container = childContainer;
                        children = container._children;
                        index = 0;
                        break;
                    case CstBooleanLit b:
                        builder.Append(b.Value ? "true" : "false");
                        break;
                    case CstComment comment:
                        comment.RawSlice.AppendTo(builder);
                        break;
                    case CstNullKeyword:
                        builder.Append("null");
                        break;
                    case CstWordLit word:
                        word.RawSlice.AppendTo(builder);
                        break;
                }
            }

            if (stack is null || stack.Count == 0)
            {
                return;
            }

            (container, index) = stack.Pop();
        }
    }

    /// <inheritdoc />
    public override string ToString()
    {
        if (_children.Count == 0)
        {
            return string.Empty;
        }

        Stack<(CstContainerNode Container, int Index)>? stack = null;
        var totalLength = ComputeTotalLength(this, ref stack);
        if (totalLength == 0)
        {
            return string.Empty;
        }

#if NET8_0_OR_GREATER
        return string.Create(totalLength, (Root: this, Stack: stack), static (span, state) =>
        {
            var stack = state.Stack;
            var container = state.Root;
            var index = 0;
            var pos = 0;

            while (true)
            {
                var children = container._children;
                while (index < children.Count)
                {
                    var child = children[index++];
                    switch (child)
                    {
                        case CstToken tok:
                            span[pos++] = tok.Value;
                            break;
                        case CstWhitespace ws:
                            pos += ws.ValueSlice.CopyTo(span.Slice(pos));
                            break;
                        case CstStringLit str:
                            pos += str.RawSlice.CopyTo(span.Slice(pos));
                            break;
                        case CstNewline nl:
                            if (nl.Kind == CstNewlineKind.CarriageReturnLineFeed)
                            {
                                span[pos++] = '\r';
                                span[pos++] = '\n';
                            }
                            else
                            {
                                span[pos++] = nl.Kind == CstNewlineKind.CarriageReturn ? '\r' : '\n';
                            }
                            break;
                        case CstNumberLit num:
                            pos += num.RawSlice.CopyTo(span.Slice(pos));
                            break;
                        case CstContainerNode childContainer:
                            if (index < children.Count)
                            {
                                stack ??= new Stack<(CstContainerNode, int)>(16);
                                stack.Push((container, index));
                            }
                            container = childContainer;
                            children = container._children;
                            index = 0;
                            break;
                        case CstBooleanLit b:
                            if (b.Value)
                            {
                                span[pos++] = 't';
                                span[pos++] = 'r';
                                span[pos++] = 'u';
                                span[pos++] = 'e';
                            }
                            else
                            {
                                span[pos++] = 'f';
                                span[pos++] = 'a';
                                span[pos++] = 'l';
                                span[pos++] = 's';
                                span[pos++] = 'e';
                            }
                            break;
                        case CstComment comment:
                            pos += comment.RawSlice.CopyTo(span.Slice(pos));
                            break;
                        case CstNullKeyword:
                            span[pos++] = 'n';
                            span[pos++] = 'u';
                            span[pos++] = 'l';
                            span[pos++] = 'l';
                            break;
                        case CstWordLit word:
                            pos += word.RawSlice.CopyTo(span.Slice(pos));
                            break;
                    }
                }

                if (stack is null || stack.Count == 0)
                {
                    return;
                }

                (container, index) = stack.Pop();
            }
        });
#else
        var chars = new char[totalLength];
        var container = this;
        var index = 0;
        var pos = 0;

        while (true)
        {
            var children = container._children;
            while (index < children.Count)
            {
                var child = children[index++];
                switch (child)
                {
                    case CstToken tok:
                        chars[pos++] = tok.Value;
                        break;
                    case CstWhitespace ws:
                        pos += ws.ValueSlice.CopyTo(chars, pos);
                        break;
                    case CstStringLit str:
                        pos += str.RawSlice.CopyTo(chars, pos);
                        break;
                    case CstNewline nl:
                        if (nl.Kind == CstNewlineKind.CarriageReturnLineFeed)
                        {
                            chars[pos++] = '\r';
                            chars[pos++] = '\n';
                        }
                        else
                        {
                            chars[pos++] = nl.Kind == CstNewlineKind.CarriageReturn ? '\r' : '\n';
                        }
                        break;
                    case CstNumberLit num:
                        pos += num.RawSlice.CopyTo(chars, pos);
                        break;
                    case CstContainerNode childContainer:
                        if (index < children.Count)
                        {
                            stack ??= new Stack<(CstContainerNode, int)>(16);
                            stack.Push((container, index));
                        }
                        container = childContainer;
                        children = container._children;
                        index = 0;
                        break;
                    case CstBooleanLit b:
                        if (b.Value)
                        {
                            chars[pos++] = 't';
                            chars[pos++] = 'r';
                            chars[pos++] = 'u';
                            chars[pos++] = 'e';
                        }
                        else
                        {
                            chars[pos++] = 'f';
                            chars[pos++] = 'a';
                            chars[pos++] = 'l';
                            chars[pos++] = 's';
                            chars[pos++] = 'e';
                        }
                        break;
                    case CstComment comment:
                        pos += comment.RawSlice.CopyTo(chars, pos);
                        break;
                    case CstNullKeyword:
                        chars[pos++] = 'n';
                        chars[pos++] = 'u';
                        chars[pos++] = 'l';
                        chars[pos++] = 'l';
                        break;
                    case CstWordLit word:
                        pos += word.RawSlice.CopyTo(chars, pos);
                        break;
                }
            }

            if (stack is null || stack.Count == 0)
            {
                return new string(chars);
            }

            (container, index) = stack.Pop();
        }
#endif
    }

    internal void RawAppendChild(CstNode child)
    {
        var index = _children.Count;
        child.Parent = this;
        child.ChildIndex = index;
        _children.Add(child);
    }

    internal void RawReplaceChild(int index, CstNode replacement)
    {
        var old = _children[index];
        old.Parent = null;
        old.ChildIndex = -1;
        replacement.Parent = this;
        replacement.ChildIndex = index;
        _children[index] = replacement;
    }

    internal void RawInsertChild(ref int index, CstNode child)
    {
        _children.Insert(index, child);
        UpdateChildParentsFrom(index);
        index++;
    }

    internal void RawInsertBatch(ref int index, ref NodeBatch batch)
    {
        var count = batch.Count;
        if (count == 0)
        {
            return;
        }

        if (count == 1)
        {
            RawInsertChild(ref index, batch.Get(0));
            return;
        }

        var oldCount = _children.Count;
        var newCount = oldCount + count;
#if NET8_0_OR_GREATER
        if (_children.Capacity < newCount)
        {
            _children.EnsureCapacity(newCount);
        }
        CollectionsMarshal.SetCount(_children, newCount);
        var span = CollectionsMarshal.AsSpan(_children);
        if (index < oldCount)
        {
            span.Slice(index, oldCount - index).CopyTo(span.Slice(index + count));
        }
        for (var k = 0; k < count; k++)
        {
            span[index + k] = batch.Get(k);
        }
#else
        if (_children.Capacity < newCount)
        {
            _children.Capacity = Math.Max(newCount, _children.Capacity == 0 ? 4 : _children.Capacity * 2);
        }
        for (var k = 0; k < count; k++)
        {
            _children.Add(null!);
        }
        for (var i = oldCount - 1; i >= index; i--)
        {
            _children[i + count] = _children[i];
        }
        for (var k = 0; k < count; k++)
        {
            _children[index + k] = batch.Get(k);
        }
#endif
        UpdateChildParentsFrom(index);
        index += count;
    }

    internal void RawSetChildren(List<CstNode> children)
    {
        for (var i = 0; i < _children.Count; i++)
        {
            _children[i].Parent = null;
            _children[i].ChildIndex = -1;
        }

        _children = children;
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

    internal void RemoveChildRange(int start, int count)
    {
        if (count <= 0)
        {
            return;
        }

        var end = start + count;
        for (var i = start; i < end; i++)
        {
            var child = _children[i];
            child.Parent = null;
            child.ChildIndex = -1;
        }

        _children.RemoveRange(start, count);
        UpdateChildParentsFrom(start);
    }

    // requires 0 <= singleIndex < rangeStart and rangeStart + rangeCount <= _children.Count
    internal void RemoveSingleAndRange(int singleIndex, int rangeStart, int rangeCount)
    {
        System.Diagnostics.Debug.Assert(
            singleIndex >= 0 &&
            singleIndex < rangeStart &&
            rangeCount >= 0 &&
            rangeStart + rangeCount <= _children.Count);

        var children = _children;
        var single = children[singleIndex];
        single.Parent = null;
        single.ChildIndex = -1;

        var rangeEnd = rangeStart + rangeCount;
        for (var i = rangeStart; i < rangeEnd; i++)
        {
            var child = children[i];
            child.Parent = null;
            child.ChildIndex = -1;
        }

        var dst = singleIndex;
        for (var i = singleIndex + 1; i < rangeStart; i++)
        {
            children[dst++] = children[i];
        }

        var totalCount = children.Count;
        for (var i = rangeEnd; i < totalCount; i++)
        {
            children[dst++] = children[i];
        }

        children.RemoveRange(dst, totalCount - dst);
        UpdateChildParentsFrom(singleIndex);
    }

    private static int ComputeTotalLength(CstContainerNode root, ref Stack<(CstContainerNode Container, int Index)>? stack)
    {
        var total = 0;
        var container = root;
        var index = 0;

        while (true)
        {
            var children = container._children;
            while (index < children.Count)
            {
                var child = children[index++];
                switch (child)
                {
                    case CstToken:
                        total += 1;
                        break;
                    case CstWhitespace ws:
                        total += ws.Length;
                        break;
                    case CstStringLit str:
                        total += str.RawSlice.Length;
                        break;
                    case CstNewline nl:
                        total += nl.Kind == CstNewlineKind.CarriageReturnLineFeed ? 2 : 1;
                        break;
                    case CstNumberLit num:
                        total += num.RawSlice.Length;
                        break;
                    case CstContainerNode childContainer:
                        if (index < children.Count)
                        {
                            stack ??= new Stack<(CstContainerNode, int)>(16);
                            stack.Push((container, index));
                        }
                        container = childContainer;
                        children = container._children;
                        index = 0;
                        break;
                    case CstBooleanLit b:
                        total += b.Value ? 4 : 5;
                        break;
                    case CstComment comment:
                        total += comment.RawSlice.Length;
                        break;
                    case CstNullKeyword:
                        total += 4;
                        break;
                    case CstWordLit word:
                        total += word.RawSlice.Length;
                        break;
                }
            }

            if (stack is null || stack.Count == 0)
            {
                return total;
            }

            (container, index) = stack.Pop();
        }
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
