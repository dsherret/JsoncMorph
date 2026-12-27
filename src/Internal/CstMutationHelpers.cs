namespace JsoncMorph.Internal;

internal readonly struct StyleInfo
{
    public StyleInfo(CstNewlineKind newlineKind, bool usesTrailingCommas)
    {
        NewlineKind = newlineKind;
        UsesTrailingCommas = usesTrailingCommas;
    }

    public CstNewlineKind NewlineKind { get; }

    public bool UsesTrailingCommas { get; }
}

internal readonly struct Indents
{
    public Indents(string currentIndent, string singleIndent)
    {
        CurrentIndent = currentIndent;
        SingleIndent = singleIndent;
    }

    public string CurrentIndent { get; }

    public string SingleIndent { get; }

    public Indents Indent() => new(CurrentIndent + SingleIndent, SingleIndent);
}

internal static class CstMutationHelpers
{
    public static bool HasDelimiters(CstContainerNode container) =>
        HasOpenDelimiter(container) && HasCloseDelimiter(container) && container._children.Count >= 2;

    public static bool HasOpenDelimiter(CstContainerNode container)
    {
        if (container._children.Count == 0)
        {
            return false;
        }

        return container switch
        {
            CstObject => container._children[0].TokenChar == '{',
            CstArray => container._children[0].TokenChar == '[',
            _ => false,
        };
    }

    public static bool HasCloseDelimiter(CstContainerNode container)
    {
        var count = container._children.Count;
        if (count == 0)
        {
            return false;
        }

        return container switch
        {
            CstObject => container._children[count - 1].TokenChar == '}',
            CstArray => container._children[count - 1].TokenChar == ']',
            _ => false,
        };
    }

    public static bool HasNonTriviaOnClosingLine(CstComment comment)
    {
        foreach (var sibling in comment.NextSiblings())
        {
            if (sibling.IsNewline)
            {
                return false;
            }

            if (sibling is CstComment nextComment)
            {
                if (nextComment.IsMultiline)
                {
                    return false;
                }
                continue;
            }

            if (!sibling.IsWhitespace)
            {
                return true;
            }
        }

        return false;
    }

    public static string? GetIndentText(CstNode node)
    {
        string? lastWhitespace = null;
        foreach (var prev in node.PreviousSiblings())
        {
            if (prev is CstContainerNode)
            {
                return null;
            }

            switch (prev)
            {
                case CstNewline:
                    return string.IsNullOrEmpty(lastWhitespace) ? null : lastWhitespace;
                case CstWhitespace ws:
                    lastWhitespace = lastWhitespace is null ? ws.Value : ws.Value + lastWhitespace;
                    break;
                case CstComment comment:
                    if (comment.IsMultiline)
                    {
                        return null;
                    }
                    lastWhitespace = null;
                    break;
                default:
                    return null;
            }
        }

        if (node.Parent is CstRootNode && lastWhitespace is not null)
        {
            // ignore a leading UTF-8 BOM at the start of the document
            if (lastWhitespace.Length > 0 && lastWhitespace[0] == '\uFEFF')
            {
                lastWhitespace = lastWhitespace.Substring(1);
            }
            return lastWhitespace.Length > 0 ? lastWhitespace : null;
        }

        return null;
    }

    public static bool HasBlankLineBefore(CstNode node) =>
        HasBlankLine(TakeWhileTrivia(node.PreviousSiblings()));

    public static bool HasBlankLine(IEnumerable<CstNode> run)
    {
        var endedALine = false;
        foreach (var node in run)
        {
            if (node.IsNewline)
            {
                if (endedALine)
                {
                    return true;
                }
                endedALine = true;
            }
            else if (!node.IsWhitespace)
            {
                endedALine = false;
            }
        }

        return false;
    }

    public static CstToken? FindTrailingComma(CstNode node)
    {
        foreach (var next in node.NextSiblings())
        {
            if (next is CstToken token)
            {
                return token.Value == ',' ? token : null;
            }

            if (!next.IsTrivia)
            {
                return null;
            }
        }

        return null;
    }

    public static bool UsesTrailingCommas(CstNode node)
    {
        if (TryDetectTrailingCommas(node, out var result))
        {
            return result;
        }

        var skipChild = node as CstContainerNode;
        foreach (var ancestor in node.Ancestors())
        {
            if (TryDetectTrailingCommas(ancestor, out result, skipChild))
            {
                return result;
            }
            skipChild = ancestor;
        }

        return node.RootNode?.FallbackUsesTrailingCommas ?? false;
    }

    public static bool TryDetectTrailingCommas(CstNode startNode, out bool usesTrailingCommas, CstContainerNode? skipChild = null)
    {
        if (startNode is not CstContainerNode container)
        {
            usesTrailingCommas = false;
            return false;
        }

        var queue = new Queue<CstContainerNode>();
        queue.Enqueue(container);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current is CstObject or CstArray)
            {
                var lastItem = FindLastItem(current);
                if (lastItem is not null)
                {
                    if (FindTrailingComma(lastItem) is not null)
                    {
                        usesTrailingCommas = true;
                        return true;
                    }

                    // only a multiline container without a trailing comma is evidence against trailing commas
                    if (ContainsNewline(current))
                    {
                        usesTrailingCommas = false;
                        return true;
                    }
                }
            }

            for (var i = 0; i < current._children.Count; i++)
            {
                if (current._children[i] is CstContainerNode childContainer && !ReferenceEquals(childContainer, skipChild))
                {
                    queue.Enqueue(childContainer);
                }
            }
        }

        usesTrailingCommas = false;
        return false;
    }

    public static Indents ComputeIndents(CstNode node)
    {
        var indentLevel = 0;
        var storedLastIndent = GetIndentText(node);
        var storedDepth = 0;
        var ancestors = new List<CstContainerNode>();
        foreach (var ancestor in node.Ancestors())
        {
            ancestors.Add(ancestor);
        }

        var i = 0;
        while (i < ancestors.Count && ancestors[i] is CstObjectProp prop)
        {
            if (storedLastIndent is null)
            {
                storedLastIndent = GetIndentText(prop);
            }
            i++;
        }

        while (i < ancestors.Count)
        {
            var ancestor = ancestors[i];
            i++;
            if (ancestor is CstRootNode)
            {
                break;
            }

            if (i < ancestors.Count && ancestors[i] is CstObjectProp)
            {
                continue;
            }

            indentLevel++;

            if (GetIndentText(ancestor) is { } indentText)
            {
                if (storedLastIndent is not null)
                {
                    if (storedLastIndent.StartsWith(indentText, StringComparison.Ordinal) &&
                        storedLastIndent.Length > indentText.Length)
                    {
                        var singleIndentText = storedLastIndent.Substring(indentText.Length);
                        return new Indents(
                            storedLastIndent + Repeat(singleIndentText, storedDepth),
                            singleIndentText);
                    }
                    storedLastIndent = null;
                }
                else
                {
                    storedLastIndent = indentText;
                    storedDepth = indentLevel;
                }
            }
            else
            {
                storedLastIndent = null;
            }
        }

        var root = node.RootNode;
        var rootIndent = root?.Value is { } rootValue
            ? GetIndentText(rootValue) ?? string.Empty
            : string.Empty;

        if (indentLevel == 1)
        {
            var directIndent = GetIndentText(node) ?? (node.Parent is CstObjectProp parentProp ? GetIndentText(parentProp) : null);
            if (directIndent is not null)
            {
                if (rootIndent.Length == 0)
                {
                    return new Indents(directIndent, directIndent);
                }

                if (directIndent.StartsWith(rootIndent, StringComparison.Ordinal) && directIndent.Length > rootIndent.Length)
                {
                    return new Indents(directIndent, directIndent.Substring(rootIndent.Length));
                }
            }
        }

        var singleIndent = root?.SingleIndentText() ?? "  ";
        return new Indents(rootIndent + Repeat(singleIndent, indentLevel), singleIndent);
    }

    public static void RawInsertValue(
        CstContainerNode container,
        ref int insertIndex,
        JsoncValue value,
        StyleInfo styleInfo,
        Indents indents)
    {
        var built = BuildValueNode(value ?? JsoncValue.Null, styleInfo, indents);
        container.RawInsertChild(ref insertIndex, built);
    }

    public static void RawInsertProperty(
        CstContainerNode container,
        ref int insertIndex,
        string propName,
        JsoncValue value,
        StyleInfo styleInfo,
        Indents indents)
    {
        var prop = BuildPropertyNode(propName, value ?? JsoncValue.Null, styleInfo, indents);
        container.RawInsertChild(ref insertIndex, prop);
    }

    public static CstNode? ReplaceWithValue(CstNode node, JsoncValue replacement)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex < 0)
        {
            return null;
        }

        if (parent is CstRootNode rootParent)
        {
            rootParent.CaptureStyleSnapshot();
        }

        var childIndex = node.ChildIndex;
        var indentTarget = parent is CstObjectProp ? parent : node;
        var indents = ComputeIndents(indentTarget);
        var styleInfo = new StyleInfo(
            parent.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            UsesTrailingCommas(node));
        parent.RemoveChildSetNoParent(childIndex);
        RawInsertValue(parent, ref childIndex, replacement ?? JsoncValue.Null, styleInfo, indents);
        return parent.ChildAtIndex(childIndex - 1);
    }

    public static CstNode? ReplaceWithProperty(CstNode node, string key, JsoncValue replacement)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex < 0)
        {
            return null;
        }

        var childIndex = node.ChildIndex;
        var indents = ComputeIndents(node);
        var styleInfo = new StyleInfo(
            parent.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            UsesTrailingCommas(node));
        parent.RemoveChildSetNoParent(childIndex);
        RawInsertProperty(parent, ref childIndex, key, replacement ?? JsoncValue.Null, styleInfo, indents);
        return parent.ChildAtIndex(childIndex - 1);
    }

    public static CstNode InsertOrAppendProperty(
        CstObject container,
        IReadOnlyList<CstObjectProp> properties,
        int? index,
        string propName,
        JsoncValue value,
        bool? usesTrailingCommasOverride = null)
    {
        return InsertOrAppendToContainer(
            container,
            properties,
            index,
            isProperty: true,
            propName,
            value ?? JsoncValue.Null,
            usesTrailingCommasOverride);
    }

    public static CstNode InsertOrAppendElement(
        CstArray container,
        IReadOnlyList<CstNode> elements,
        int? index,
        JsoncValue value)
    {
        return InsertOrAppendToContainer(
            container,
            elements,
            index,
            isProperty: false,
            propName: null,
            value ?? JsoncValue.Null,
            usesTrailingCommasOverride: null);
    }

    public static void RemoveCommaSeparated(CstNode node)
    {
        var parent = node.Parent;
        if (parent is null)
        {
            return;
        }

        if (parent is CstRootNode rootParent)
        {
            rootParent.CaptureStyleSnapshot();
        }
        else if (parent.Parent is CstRootNode parentRoot && !HasNextItem(node) && !HasPrevItem(node))
        {
            parentRoot.CaptureStyleSnapshot();
        }

        var trailingComma = FindTrailingComma(node);
        var isInArrayOrObj = parent is CstArray or CstObject;
        var hasNextItemAfter = isInArrayOrObj && HasNextItem(node);
        var hasPrevOnSameLine = HasPrecedingContentOnSameLine(node);
        var sharesLineAfter = trailingComma is not null
            ? SharesLineWithNextContent(trailingComma)
            : SharesLineWithNextContent(node);
        var removeUpToNextLine = !sharesLineAfter && !hasPrevOnSameLine;

        if (!hasPrevOnSameLine && sharesLineAfter)
        {
            // preserve leading indentation or padding after an opening delimiter when content remains on this line;
            // only remove inline comments attached to this node and whitespace between them and this node
            RemoveAttachedLeadingCommentsOnly(node);
        }
        else
        {
            RemovePrecedingLineTrivia(node, preserveRootBom: parent is CstRootNode);
        }

        var foundNewline = false;
        if (trailingComma is not null)
        {
            foreach (var next in node.NextSiblings())
            {
                var isComma = next.IsComma;
                if (next.IsNewline)
                {
                    foundNewline = true;
                }
                next.RemoveRaw();
                if (isComma)
                {
                    break;
                }
            }
        }
        else if (isInArrayOrObj && !hasNextItemAfter)
        {
            // only remove a preceding comma when removing the last element/property, and never walk past a prior element
            foreach (var prev in node.PreviousSiblings())
            {
                if (prev.IsComma)
                {
                    prev.Remove();
                    break;
                }

                if (!prev.IsTrivia)
                {
                    break;
                }
            }
        }

        if (!hasPrevOnSameLine && sharesLineAfter)
        {
            // when keeping leading indentation/padding before the next item on this line, trim whitespace after the removed comma/item
            foreach (var next in node.NextSiblings())
            {
                if (next.IsWhitespace)
                {
                    next.RemoveRaw();
                }
                else
                {
                    break;
                }
            }
        }
        else if (removeUpToNextLine)
        {
            RemoveTrailingTriviaThroughNewline(node);
        }
        else if (hasPrevOnSameLine && !sharesLineAfter && !foundNewline)
        {
            // another item remains earlier on this line, so remove trailing comments/ws for this item while keeping the line break
            RemoveTrailingTriviaBeforeNewline(node);
        }

        var leftNeighbor = node.PreviousSibling;
        var rightNeighbor = node.NextSibling;
        node.RemoveRaw();

        // when missing commas are allowed, ensure removal never fuses two adjacent tokens
        if (isInArrayOrObj &&
            leftNeighbor is not null &&
            rightNeighbor is not null &&
            ReferenceEquals(leftNeighbor.Parent, parent) &&
            ReferenceEquals(rightNeighbor.Parent, parent) &&
            !leftNeighbor.IsTrivia && !leftNeighbor.IsToken &&
            !rightNeighbor.IsTrivia && !rightNeighbor.IsToken)
        {
            var spaceIdx = rightNeighbor.ChildIndex;
            parent.RawInsertChild(ref spaceIdx, new CstWhitespace(" "));
        }

        if (parent is CstRootNode root)
        {
            var allWsOrNewline = true;
            for (var i = 0; i < root._children.Count; i++)
            {
                if (!root._children[i].IsWhitespace && !root._children[i].IsNewline)
                {
                    allWsOrNewline = false;
                    break;
                }
            }

            if (allWsOrNewline)
            {
                var hasBom = root._children.Count > 0 &&
                    root._children[0] is CstWhitespace firstWs &&
                    firstWs.Value.Length > 0 &&
                    firstWs.Value[0] == '\uFEFF';
                root.ClearChildren();
                if (hasBom)
                {
                    root.RawAppendChild(new CstWhitespace("\uFEFF"));
                }
            }
        }
        else if (parent is CstObject or CstArray && HasDelimiters(parent))
        {
            var innerAllWsOrNewline = true;
            for (var i = 1; i < parent._children.Count - 1; i++)
            {
                if (!parent._children[i].IsWhitespace && !parent._children[i].IsNewline)
                {
                    innerAllWsOrNewline = false;
                    break;
                }
            }

            if (innerAllWsOrNewline && parent._children.Count > 2)
            {
                var trimmed = new List<CstNode>(2)
                {
                    parent._children[0],
                    parent._children[parent._children.Count - 1],
                };
                parent.RawSetChildren(trimmed);
            }
        }
    }

    public static void EnsureMultiline(CstContainerNode container)
    {
        if (!HasDelimiters(container) || ContainsNewline(container))
        {
            return;
        }

        var children = container._children;
        var indents = ComputeIndents(container);
        var childIndents = indents.Indent();
        var newlineKind = container.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed;

        var newChildren = new List<CstNode>(children.Count + 4);
        newChildren.Add(children[0]);

        var iChild = 1;
        var innerEnd = children.Count - 1;
        while (iChild < innerEnd)
        {
            var child = children[iChild++];
            if (child.IsWhitespace)
            {
                continue;
            }

            newChildren.Add(new CstNewline(newlineKind));
            if (childIndents.CurrentIndent.Length > 0)
            {
                newChildren.Add(new CstWhitespace(childIndents.CurrentIndent));
            }
            newChildren.Add(child);

            var trailingWsStart = -1;
            var trailingWsEnd = -1;
            while (iChild < innerEnd)
            {
                var nextChild = children[iChild++];
                if (nextChild.IsWhitespace)
                {
                    if (trailingWsStart < 0)
                    {
                        trailingWsStart = iChild - 1;
                    }
                    trailingWsEnd = iChild;
                }
                else
                {
                    if (trailingWsStart >= 0)
                    {
                        for (var w = trailingWsStart; w < trailingWsEnd; w++)
                        {
                            newChildren.Add(children[w]);
                        }
                        trailingWsStart = -1;
                    }

                    newChildren.Add(nextChild);
                    if (nextChild.TokenChar == ',')
                    {
                        break;
                    }
                }
            }
        }

        newChildren.Add(new CstNewline(newlineKind));
        if (indents.CurrentIndent.Length > 0)
        {
            newChildren.Add(new CstWhitespace(indents.CurrentIndent));
        }
        newChildren.Add(children[innerEnd]);

        container.RawSetChildren(newChildren);
    }

    public static void SetTrailingCommas(
        TrailingCommaMode mode,
        CstContainerNode parent)
    {
        var useTrailingCommas = mode == TrailingCommaMode.IfMultiline;
        var stack = new Stack<CstContainerNode>();
        stack.Push(parent);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (current is not (CstObject or CstArray))
            {
                continue;
            }

            CstNode? lastElement = null;
            for (var i = 0; i < current._children.Count; i++)
            {
                var child = current._children[i];
                if (child.IsTrivia || child.IsToken)
                {
                    continue;
                }

                lastElement = child;
                var target = child is CstObjectProp prop ? prop.Value : child;
                if (target is CstObject or CstArray)
                {
                    stack.Push((CstContainerNode)target);
                }
            }

            if (lastElement is not null)
            {
                if (useTrailingCommas)
                {
                    if (FindTrailingComma(lastElement) is null && ContainsNewline(current))
                    {
                        var insertIndex = lastElement.ChildIndex + 1;
                        current.RawInsertChild(ref insertIndex, new CstToken(','));
                    }
                }
                else if (FindTrailingComma(lastElement) is { } trailingComma)
                {
                    trailingComma.Remove();
                }
            }
        }
    }

    private static CstNode BuildValueNode(JsoncValue rootValue, StyleInfo styleInfo, Indents rootIndents)
    {
        if (TryBuildLeafValue(rootValue, out var leaf))
        {
            return leaf;
        }

        var stack = new Stack<BuildValueFrame>();
        var rootNode = CreateContainerFrame(rootValue, rootIndents, out var rootFrame);
        stack.Push(rootFrame);

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.IsObject)
            {
                var objNode = (CstObject)frame.Container;
                var props = frame.Value.ObjectProperties;
                var childIndents = frame.Indents.Indent();
                var pushedChild = false;

                if (frame.HasPendingComma)
                {
                    frame.HasPendingComma = false;
                    if (styleInfo.UsesTrailingCommas || frame.Index < props.Count)
                    {
                        objNode.RawAppendChild(new CstToken(','));
                    }
                }

                while (frame.Index < props.Count)
                {
                    var propKvp = props[frame.Index++];
                    objNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                    AppendWhitespaceIfNonEmpty(objNode, childIndents.CurrentIndent);

                    var propNode = new CstObjectProp();
                    objNode.RawAppendChild(propNode);
                    propNode.RawAppendChild(CstStringLit.CreateEscaped(propKvp.Key));
                    propNode.RawAppendChild(new CstToken(':'));
                    propNode.RawAppendChild(new CstWhitespace(" "));

                    var propVal = propKvp.Value ?? JsoncValue.Null;
                    if (TryBuildLeafValue(propVal, out var leafVal))
                    {
                        propNode.RawAppendChild(leafVal);
                        if (styleInfo.UsesTrailingCommas || frame.Index < props.Count)
                        {
                            objNode.RawAppendChild(new CstToken(','));
                        }
                    }
                    else
                    {
                        var childNode = CreateContainerFrame(propVal, childIndents, out var childFrame);
                        propNode.RawAppendChild(childNode);
                        frame.HasPendingComma = true;
                        stack.Push(frame);
                        stack.Push(childFrame);
                        pushedChild = true;
                        break;
                    }
                }

                if (!pushedChild)
                {
                    if (props.Count > 0)
                    {
                        objNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                        AppendWhitespaceIfNonEmpty(objNode, frame.Indents.CurrentIndent);
                    }
                    objNode.RawAppendChild(new CstToken('}'));
                }
            }
            else
            {
                var arrNode = (CstArray)frame.Container;
                var items = frame.Value.ArrayItems;
                var isMultiline = frame.IsMultiline;
                var childIndents = frame.Indents.Indent();
                var pushedChild = false;

                if (frame.HasPendingComma)
                {
                    frame.HasPendingComma = false;
                    AppendArrayElementComma(arrNode, styleInfo, isMultiline, frame.Index < items.Count);
                }

                while (frame.Index < items.Count)
                {
                    var itemVal = items[frame.Index++] ?? JsoncValue.Null;
                    if (isMultiline)
                    {
                        arrNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                        AppendWhitespaceIfNonEmpty(arrNode, childIndents.CurrentIndent);
                    }

                    if (TryBuildLeafValue(itemVal, out var leafVal))
                    {
                        arrNode.RawAppendChild(leafVal);
                        AppendArrayElementComma(arrNode, styleInfo, isMultiline, frame.Index < items.Count);
                    }
                    else
                    {
                        var childNode = CreateContainerFrame(itemVal, childIndents, out var childFrame);
                        arrNode.RawAppendChild(childNode);
                        frame.HasPendingComma = true;
                        stack.Push(frame);
                        stack.Push(childFrame);
                        pushedChild = true;
                        break;
                    }
                }

                if (!pushedChild)
                {
                    if (isMultiline)
                    {
                        arrNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                        AppendWhitespaceIfNonEmpty(arrNode, frame.Indents.CurrentIndent);
                    }
                    arrNode.RawAppendChild(new CstToken(']'));
                }
            }
        }

        return rootNode;
    }

    private static CstObjectProp BuildPropertyNode(string propName, JsoncValue value, StyleInfo styleInfo, Indents indents)
    {
        var prop = new CstObjectProp();
        prop.RawAppendChild(CstStringLit.CreateEscaped(propName));
        prop.RawAppendChild(new CstToken(':'));
        prop.RawAppendChild(new CstWhitespace(" "));
        prop.RawAppendChild(BuildValueNode(value, styleInfo, indents));
        return prop;
    }

    private static bool TryBuildLeafValue(JsoncValue value, out CstNode node)
    {
        switch (value.Kind)
        {
            case JsoncValueKind.Null:
                node = new CstNullKeyword();
                return true;
            case JsoncValueKind.Boolean:
                node = new CstBooleanLit(value.BoolValue);
                return true;
            case JsoncValueKind.Number:
                node = new CstNumberLit(value.TextValue);
                return true;
            case JsoncValueKind.String:
                node = CstStringLit.CreateEscaped(value.TextValue);
                return true;
            default:
                node = null!;
                return false;
        }
    }

    private static CstContainerNode CreateContainerFrame(JsoncValue value, Indents indents, out BuildValueFrame frame)
    {
        if (value.Kind == JsoncValueKind.Object)
        {
            var objNode = new CstObject();
            objNode.RawAppendChild(new CstToken('{'));
            frame = new BuildValueFrame(objNode, value, isObject: true, isMultiline: value.ObjectProperties.Count > 0, indents);
            return objNode;
        }

        var arrNode = new CstArray();
        arrNode.RawAppendChild(new CstToken('['));
        frame = new BuildValueFrame(arrNode, value, isObject: false, isMultiline: value.ForceMultiline(), indents);
        return arrNode;
    }

    private static void AppendArrayElementComma(CstArray arrNode, StyleInfo styleInfo, bool isMultiline, bool hasMore)
    {
        if ((styleInfo.UsesTrailingCommas && isMultiline) || hasMore)
        {
            arrNode.RawAppendChild(new CstToken(','));
            if (!isMultiline)
            {
                arrNode.RawAppendChild(new CstWhitespace(" "));
            }
        }
    }

    private static CstNode InsertOrAppendToContainer(
        CstContainerNode container,
        IReadOnlyList<CstNode> elements,
        int? index,
        bool isProperty,
        string? propName,
        JsoncValue value,
        bool? usesTrailingCommasOverride)
    {
        TrimInnerStartAndEndBlanklines(container);

        var clampedIndex = Math.Min(index ?? elements.Count, elements.Count);
        var nextNode = clampedIndex < elements.Count ? elements[clampedIndex] : null;
        var previousNode = clampedIndex > 0 ? elements[clampedIndex - 1] : null;
        var styleInfo = new StyleInfo(
            container.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            usesTrailingCommasOverride ?? UsesTrailingCommas(container));
        var indents = ComputeIndents(container);
        var childIndents = elements.Count > 0 ? ComputeIndents(elements[0]) : indents.Indent();
        var hasNewline = ContainsNewline(container);
        var forceMultiline = hasNewline || isProperty || value.ForceMultiline();

        var openEndIndex = HasOpenDelimiter(container) ? 1 : 0;
        var closeStartIndex = HasCloseDelimiter(container) ? container._children.Count - 1 : container._children.Count;

        int insertIndex;
        CstNode insertedNode;
        var addedClosingNewline = false;

        if (previousNode is not null)
        {
            if (FindTrailingComma(previousNode) is null)
            {
                var commaIdx = previousNode.ChildIndex + 1;
                container.RawInsertChild(ref commaIdx, new CstToken(','));
            }

            var trailingComma = FindTrailingComma(previousNode)!;
            var lastCommentIdx = trailingComma.ChildIndex;
            foreach (var comment in trailingComma.TrailingCommentsSameLine())
            {
                lastCommentIdx = comment.ChildIndex;
            }
            insertIndex = lastCommentIdx + 1;

            if (forceMultiline)
            {
                container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                InsertWhitespaceIfNonEmpty(container, ref insertIndex, childIndents.CurrentIndent);
                InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                insertedNode = container.ChildAtIndex(insertIndex - 1)!;
            }
            else
            {
                container.RawInsertChild(ref insertIndex, new CstWhitespace(" "));
                InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                insertedNode = container.ChildAtIndex(insertIndex - 1)!;
            }
        }
        else if (elements.Count == 0)
        {
            var hasInnerComments = false;
            for (var c = openEndIndex; c < closeStartIndex; c++)
            {
                if (!container._children[c].IsWhitespace && !container._children[c].IsNewline)
                {
                    hasInnerComments = true;
                    break;
                }
            }

            if (!hasInnerComments)
            {
                // clear pure whitespace/newlines inside an otherwise empty container so no stray spaces or blank lines remain
                RemoveChildRange(container, openEndIndex, closeStartIndex);
                insertIndex = openEndIndex;

                if (forceMultiline)
                {
                    container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                    InsertWhitespaceIfNonEmpty(container, ref insertIndex, childIndents.CurrentIndent);
                    InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                    insertedNode = container.ChildAtIndex(insertIndex - 1)!;
                    if (styleInfo.UsesTrailingCommas)
                    {
                        container.RawInsertChild(ref insertIndex, new CstToken(','));
                    }
                    container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                    InsertWhitespaceIfNonEmpty(container, ref insertIndex, indents.CurrentIndent);
                    addedClosingNewline = true;
                }
                else
                {
                    InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                    insertedNode = container.ChildAtIndex(insertIndex - 1)!;
                }
            }
            else
            {
                var gapStart = closeStartIndex;
                while (gapStart > openEndIndex && (container._children[gapStart - 1].IsWhitespace || container._children[gapStart - 1].IsNewline))
                {
                    gapStart--;
                }

                if (forceMultiline)
                {
                    var firstNewlineInGap = -1;
                    for (var c = gapStart; c < closeStartIndex; c++)
                    {
                        if (container._children[c].IsNewline)
                        {
                            firstNewlineInGap = c;
                            break;
                        }
                    }

                    if (firstNewlineInGap < 0)
                    {
                        // no closing newline yet (e.g. [ /* c */ ]); drop trailing spaces before closing delimiter
                        RemoveChildRange(container, gapStart, closeStartIndex);
                        insertIndex = gapStart;
                        container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                        InsertWhitespaceIfNonEmpty(container, ref insertIndex, childIndents.CurrentIndent);
                        InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                        insertedNode = container.ChildAtIndex(insertIndex - 1)!;
                        if (styleInfo.UsesTrailingCommas)
                        {
                            container.RawInsertChild(ref insertIndex, new CstToken(','));
                        }
                        container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                        InsertWhitespaceIfNonEmpty(container, ref insertIndex, indents.CurrentIndent);
                        addedClosingNewline = true;
                    }
                    else
                    {
                        // trim any stray horizontal spaces between the last comment and the closing newline
                        RemoveChildRange(container, gapStart, firstNewlineInGap);
                        insertIndex = gapStart;
                        container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                        InsertWhitespaceIfNonEmpty(container, ref insertIndex, childIndents.CurrentIndent);
                        InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                        insertedNode = container.ChildAtIndex(insertIndex - 1)!;
                    }
                }
                else
                {
                    insertIndex = gapStart;
                    if (gapStart < closeStartIndex && container._children[gapStart].IsWhitespace)
                    {
                        insertIndex = gapStart + 1;
                    }
                    else if (gapStart > openEndIndex && container._children[gapStart - 1].IsComment)
                    {
                        container.RawInsertChild(ref insertIndex, new CstWhitespace(" "));
                    }

                    InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                    insertedNode = container.ChildAtIndex(insertIndex - 1)!;
                    if (openEndIndex < container._children.Count &&
                        container._children[openEndIndex].IsWhitespace &&
                        insertIndex < container._children.Count &&
                        !container._children[insertIndex].IsWhitespace &&
                        HasCloseDelimiter(container))
                    {
                        container.RawInsertChild(ref insertIndex, new CstWhitespace(" "));
                    }
                }
            }
        }
        else
        {
            insertIndex = openEndIndex;

            if (forceMultiline)
            {
                // preserve any trailing comments on the opening delimiter line
                if (HasOpenDelimiter(container))
                {
                    var openToken = container._children[0];
                    var lastCommentIdx = 0;
                    foreach (var comment in openToken.TrailingCommentsSameLine())
                    {
                        lastCommentIdx = comment.ChildIndex;
                    }
                    insertIndex = lastCommentIdx + 1;
                }

                container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                InsertWhitespaceIfNonEmpty(container, ref insertIndex, childIndents.CurrentIndent);
                InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                insertedNode = container.ChildAtIndex(insertIndex - 1)!;
            }
            else
            {
                // preserve leading horizontal padding after '[' when inserting at index 0 of a single-line array
                while (insertIndex < container._children.Count && container._children[insertIndex].IsWhitespace)
                {
                    insertIndex++;
                }

                InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                insertedNode = container.ChildAtIndex(insertIndex - 1)!;
            }
        }

        if (nextNode is not null)
        {
            container.RawInsertChild(ref insertIndex, new CstToken(','));

            if (forceMultiline)
            {
                var commaToken = container.ChildAtIndex(insertIndex - 1)!;
                if (!HasSeparatingNewline(commaToken.NextSiblings()))
                {
                    // drop inline horizontal whitespace before the displaced first item before indenting it on a new line
                    while (insertIndex < container._children.Count && container._children[insertIndex].IsWhitespace)
                    {
                        container.RemoveChildSetNoParent(insertIndex);
                    }
                    container.RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                    InsertWhitespaceIfNonEmpty(container, ref insertIndex, childIndents.CurrentIndent);
                }
            }
            else
            {
                if (insertIndex >= container._children.Count || !container._children[insertIndex].IsWhitespace)
                {
                    container.RawInsertChild(ref insertIndex, new CstWhitespace(" "));
                }
            }
        }
        else if (styleInfo.UsesTrailingCommas && forceMultiline && !addedClosingNewline)
        {
            container.RawInsertChild(ref insertIndex, new CstToken(','));
        }

        return insertedNode;
    }

    private static void InsertEntry(
        CstContainerNode container,
        ref int insertIndex,
        bool isProperty,
        string? propName,
        JsoncValue value,
        StyleInfo styleInfo,
        Indents indents)
    {
        if (isProperty)
        {
            RawInsertProperty(container, ref insertIndex, propName!, value, styleInfo, indents);
        }
        else
        {
            RawInsertValue(container, ref insertIndex, value, styleInfo, indents);
        }
    }

    private static void TrimInnerStartAndEndBlanklines(CstContainerNode node)
    {
        if (!HasDelimiters(node))
        {
            return;
        }

        var children = node._children;
        var innerStart = 1;
        var innerEnd = children.Count - 1;
        if (innerStart >= innerEnd)
        {
            return;
        }

        var removeForwardStart = -1;
        var removeForwardEnd = -1;
        FindExtraBlankLines(children, innerStart, innerEnd, reverse: false, out removeForwardStart, out removeForwardEnd);

        var backwardInnerStart = removeForwardStart >= 0 ? removeForwardEnd : innerStart;
        var removeBackwardStart = -1;
        var removeBackwardEnd = -1;
        if (backwardInnerStart < innerEnd)
        {
            FindExtraBlankLines(children, backwardInnerStart, innerEnd, reverse: true, out removeBackwardStart, out removeBackwardEnd);
        }

        if (removeForwardStart < 0 && removeBackwardStart < 0)
        {
            return;
        }

        var newChildren = new List<CstNode>(children.Count);
        for (var i = 0; i < children.Count; i++)
        {
            var inForward = removeForwardStart >= 0 && i >= removeForwardStart && i < removeForwardEnd;
            var inBackward = removeBackwardStart >= 0 && i >= removeBackwardStart && i < removeBackwardEnd;
            if (!inForward && !inBackward)
            {
                newChildren.Add(children[i]);
            }
        }

        node.RawSetChildren(newChildren);
    }

    private static void FindExtraBlankLines(
        List<CstNode> children,
        int innerStart,
        int innerEnd,
        bool reverse,
        out int removeStart,
        out int removeEnd)
    {
        removeStart = -1;
        removeEnd = -1;

        var step = reverse ? -1 : 1;
        var i = reverse ? innerEnd - 1 : innerStart;
        var foundFirstNewline = false;

        while (i >= innerStart && i < innerEnd)
        {
            var child = children[i];
            i += step;
            if (child.IsWhitespace)
            {
                continue;
            }
            if (child.IsNewline)
            {
                foundFirstNewline = true;
                break;
            }
            return;
        }

        if (!foundFirstNewline)
        {
            return;
        }

        var scanStart = i;
        var lastBlankNewline = -1;
        while (i >= innerStart && i < innerEnd)
        {
            var child = children[i];
            if (child.IsWhitespace)
            {
                i += step;
            }
            else if (child.IsNewline)
            {
                lastBlankNewline = i;
                i += step;
            }
            else
            {
                break;
            }
        }

        if (lastBlankNewline >= 0)
        {
            if (reverse)
            {
                removeStart = lastBlankNewline;
                removeEnd = scanStart + 1;
            }
            else
            {
                removeStart = scanStart;
                removeEnd = lastBlankNewline + 1;
            }
        }
    }

    private static bool HasPrecedingContentOnSameLine(CstNode node)
    {
        foreach (var prev in node.PreviousSiblings())
        {
            if (prev.IsNewline)
            {
                return false;
            }

            if (prev is CstComment comment)
            {
                if (comment.IsMultiline)
                {
                    return true;
                }
                continue;
            }

            if (prev.IsWhitespace)
            {
                continue;
            }

            if (prev.TokenChar is '{' or '[')
            {
                // an opening delimiter on the same line does not count as a preceding sibling item
                return false;
            }

            return true;
        }

        return false;
    }

    private static bool SharesLineWithNextContent(CstNode startNode)
    {
        foreach (var sibling in startNode.NextSiblings())
        {
            if (sibling.IsNewline)
            {
                return false;
            }

            if (sibling is CstComment comment)
            {
                if (comment.IsMultiline)
                {
                    return HasNonTriviaOnClosingLine(comment);
                }
                continue;
            }

            if (sibling.IsWhitespace)
            {
                continue;
            }

            if (sibling.TokenChar is '}' or ']')
            {
                // a closing delimiter on the same line does not prevent removing trailing trivia for the last element
                return false;
            }

            return true;
        }

        return false;
    }

    private static void RemoveAttachedLeadingCommentsOnly(CstNode node)
    {
        var toRemove = new List<CstNode>();
        var pendingWs = new List<CstNode>();
        var foundComment = false;

        foreach (var prev in node.PreviousSiblings())
        {
            if (prev.IsWhitespace)
            {
                pendingWs.Add(prev);
            }
            else if (prev is CstComment comment && !comment.IsMultiline)
            {
                foundComment = true;
                toRemove.AddRange(pendingWs);
                pendingWs.Clear();
                toRemove.Add(comment);
            }
            else
            {
                break;
            }
        }

        if (foundComment)
        {
            for (var i = 0; i < toRemove.Count; i++)
            {
                toRemove[i].RemoveRaw();
            }
        }
    }

    private static void RemovePrecedingLineTrivia(CstNode node, bool preserveRootBom)
    {
        foreach (var prev in node.PreviousSiblings())
        {
            if (prev.IsNewline)
            {
                break;
            }

            if (prev is CstComment comment && comment.IsMultiline)
            {
                break;
            }

            if (!prev.IsTrivia)
            {
                break;
            }

            if (preserveRootBom && prev is CstWhitespace ws && ws.ChildIndex == 0 && ws.Value.Length > 0 && ws.Value[0] == '\uFEFF')
            {
                if (ws.Value.Length > 1)
                {
                    ws.SetValue("\uFEFF");
                }
                break;
            }

            prev.RemoveRaw();
        }
    }

    private static void RemoveTrailingTriviaThroughNewline(CstNode node)
    {
        using var enumerator = node.NextSiblings().GetEnumerator();
        var hasCurrent = enumerator.MoveNext();
        while (hasCurrent)
        {
            var sibling = enumerator.Current;
            hasCurrent = enumerator.MoveNext();
            var peek = hasCurrent ? enumerator.Current : null;

            if (!sibling.IsTrivia)
            {
                break;
            }

            if (sibling.IsNewline)
            {
                sibling.RemoveRaw();
                break;
            }

            if (sibling is CstComment comment && comment.IsMultiline)
            {
                if (HasNonTriviaOnClosingLine(comment))
                {
                    break;
                }
                comment.RemoveRaw();
                continue;
            }

            if (sibling.IsWhitespace &&
                peek is not null &&
                !peek.IsWhitespace &&
                !peek.IsNewline &&
                !peek.IsComment)
            {
                break;
            }

            sibling.RemoveRaw();
        }
    }

    private static void RemoveTrailingTriviaBeforeNewline(CstNode node)
    {
        using var enumerator = node.NextSiblings().GetEnumerator();
        var hasCurrent = enumerator.MoveNext();
        while (hasCurrent)
        {
            var sibling = enumerator.Current;
            hasCurrent = enumerator.MoveNext();
            var peek = hasCurrent ? enumerator.Current : null;

            if (!sibling.IsTrivia || sibling.IsNewline)
            {
                break;
            }

            if (sibling is CstComment comment && comment.IsMultiline)
            {
                if (HasNonTriviaOnClosingLine(comment))
                {
                    break;
                }
                comment.RemoveRaw();
                continue;
            }

            if (sibling.IsWhitespace &&
                peek is not null &&
                !peek.IsWhitespace &&
                !peek.IsNewline &&
                !peek.IsComment)
            {
                break;
            }

            sibling.RemoveRaw();
        }
    }

    private static bool HasNextItem(CstNode node)
    {
        foreach (var next in node.NextSiblings())
        {
            if (!next.IsTrivia && !next.IsToken)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasPrevItem(CstNode node)
    {
        foreach (var prev in node.PreviousSiblings())
        {
            if (!prev.IsTrivia && !prev.IsToken)
            {
                return true;
            }
        }

        return false;
    }

    private static CstNode? FindLastItem(CstContainerNode container)
    {
        for (var i = container._children.Count - 1; i >= 0; i--)
        {
            var child = container._children[i];
            if (!child.IsTrivia && !child.IsToken)
            {
                return child;
            }
        }

        return null;
    }

    private static void RemoveChildRange(CstContainerNode container, int start, int end)
    {
        for (var i = end - 1; i >= start; i--)
        {
            container.RemoveChildSetNoParent(i);
        }
    }

    private static void AppendWhitespaceIfNonEmpty(CstContainerNode container, string text)
    {
        if (text.Length > 0)
        {
            container.RawAppendChild(new CstWhitespace(text));
        }
    }

    private static void InsertWhitespaceIfNonEmpty(CstContainerNode container, ref int index, string text)
    {
        if (text.Length > 0)
        {
            container.RawInsertChild(ref index, new CstWhitespace(text));
        }
    }

    private static bool ContainsNewline(CstContainerNode container)
    {
        for (var i = 0; i < container._children.Count; i++)
        {
            if (container._children[i].IsNewline)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasSeparatingNewline(IEnumerable<CstNode> siblings)
    {
        foreach (var sibling in siblings)
        {
            if (sibling.IsNewline)
            {
                return true;
            }
            if (!sibling.IsTrivia)
            {
                break;
            }
        }
        return false;
    }

    private static IEnumerable<CstNode> TakeWhileTrivia(IEnumerable<CstNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (!node.IsTrivia)
            {
                yield break;
            }
            yield return node;
        }
    }

    private static string Repeat(string value, int count)
    {
        if (count <= 0 || value.Length == 0)
        {
            return string.Empty;
        }
        if (count == 1)
        {
            return value;
        }
        var chars = new char[value.Length * count];
        for (var i = 0; i < count; i++)
        {
            value.CopyTo(0, chars, i * value.Length, value.Length);
        }
        return new string(chars);
    }

    private struct BuildValueFrame
    {
        public BuildValueFrame(CstContainerNode container, JsoncValue value, bool isObject, bool isMultiline, Indents indents)
        {
            Container = container;
            Value = value;
            IsObject = isObject;
            IsMultiline = isMultiline;
            Indents = indents;
            Index = 0;
            HasPendingComma = false;
        }

        public CstContainerNode Container;
        public JsoncValue Value;
        public bool IsObject;
        public bool IsMultiline;
        public Indents Indents;
        public int Index;
        public bool HasPendingComma;
    }
}
