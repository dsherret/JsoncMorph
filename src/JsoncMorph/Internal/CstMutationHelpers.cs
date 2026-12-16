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
                    return lastWhitespace;
                case CstWhitespace ws:
                    lastWhitespace = lastWhitespace is null ? ws.Value : ws.Value + lastWhitespace;
                    break;
                case CstComment:
                    lastWhitespace = null;
                    break;
                default:
                    return null;
            }
        }

        return lastWhitespace;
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

        // fall back to the document root when the target container is empty or a leaf
        if (node is not CstRootNode && node.RootNode is { } root && TryDetectTrailingCommas(root, out result))
        {
            return result;
        }

        return false;
    }

    public static Indents ComputeIndents(CstNode node)
    {
        var indentLevel = 0;
        var storedLastIndent = GetIndentText(node);
        var ancestors = new List<CstContainerNode>();
        foreach (var ancestor in node.Ancestors())
        {
            ancestors.Add(ancestor);
        }

        var i = 0;
        while (i < ancestors.Count && ancestors[i] is CstObjectProp)
        {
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
                    if (storedLastIndent.StartsWith(indentText, StringComparison.Ordinal))
                    {
                        var singleIndentText = storedLastIndent.Substring(indentText.Length);
                        return new Indents(
                            storedLastIndent + Repeat(singleIndentText, indentLevel - 1),
                            singleIndentText);
                    }
                    storedLastIndent = null;
                }
                else
                {
                    storedLastIndent = indentText;
                }
            }
            else
            {
                storedLastIndent = null;
            }
        }

        if (indentLevel == 1 && GetIndentText(node) is { } nodeIndent)
        {
            return new Indents(nodeIndent, nodeIndent);
        }

        if (node.RootNode?.Value is { } rootValue)
        {
            var rootChildren = rootValue.Children;
            for (var c = 0; c < rootChildren.Count; c++)
            {
                if (GetIndentText(rootChildren[c]) is { } singleIndent)
                {
                    return new Indents(Repeat(singleIndent, indentLevel), singleIndent);
                }
            }
        }

        const string defaultIndent = "  ";
        return new Indents(Repeat(defaultIndent, indentLevel), defaultIndent);
    }

    public static void RawInsertValue(
        CstContainerNode container,
        ref int insertIndex,
        JsoncValue value,
        StyleInfo styleInfo,
        Indents indents)
    {
        var isMultiline = value.ForceMultiline();
        switch (value.Kind)
        {
            case JsoncValueKind.Null:
                container.RawInsertChild(ref insertIndex, new CstNullKeyword());
                break;
            case JsoncValueKind.Boolean:
                container.RawInsertChild(ref insertIndex, new CstBooleanLit(value.BoolValue));
                break;
            case JsoncValueKind.Number:
                container.RawInsertChild(ref insertIndex, new CstNumberLit(value.TextValue));
                break;
            case JsoncValueKind.String:
                container.RawInsertChild(ref insertIndex, CstStringLit.CreateEscaped(value.TextValue));
                break;
            case JsoncValueKind.Array:
            {
                var arrayNode = new CstArray();
                container.RawInsertChild(ref insertIndex, arrayNode);

                arrayNode.RawAppendChild(new CstToken('['));
                var items = value.ArrayItems;
                if (items.Count > 0)
                {
                    var childIndents = indents.Indent();
                    for (var i = 0; i < items.Count; i++)
                    {
                        if (isMultiline)
                        {
                            arrayNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                            arrayNode.RawAppendChild(new CstWhitespace(childIndents.CurrentIndent));
                        }

                        var appendIdx = arrayNode.ChildCount;
                        RawInsertValue(arrayNode, ref appendIdx, items[i], styleInfo, childIndents);

                        if ((styleInfo.UsesTrailingCommas && isMultiline) || i + 1 < items.Count)
                        {
                            if (isMultiline)
                            {
                                arrayNode.RawAppendChild(new CstToken(','));
                            }
                            else
                            {
                                arrayNode.RawAppendChild(new CstToken(','));
                                arrayNode.RawAppendChild(new CstWhitespace(" "));
                            }
                        }
                    }
                }

                if (isMultiline)
                {
                    arrayNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                    arrayNode.RawAppendChild(new CstWhitespace(indents.CurrentIndent));
                }

                arrayNode.RawAppendChild(new CstToken(']'));
                break;
            }
            case JsoncValueKind.Object:
            {
                var objectNode = new CstObject();
                container.RawInsertChild(ref insertIndex, objectNode);

                objectNode.RawAppendChild(new CstToken('{'));
                var props = value.ObjectProperties;
                if (props.Count > 0)
                {
                    var childIndents = indents.Indent();
                    for (var i = 0; i < props.Count; i++)
                    {
                        objectNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                        objectNode.RawAppendChild(new CstWhitespace(childIndents.CurrentIndent));

                        var appendIdx = objectNode.ChildCount;
                        RawInsertProperty(objectNode, ref appendIdx, props[i].Key, props[i].Value, styleInfo, childIndents);

                        if (styleInfo.UsesTrailingCommas || i + 1 < props.Count)
                        {
                            objectNode.RawAppendChild(new CstToken(','));
                        }
                    }

                    objectNode.RawAppendChild(new CstNewline(styleInfo.NewlineKind));
                    objectNode.RawAppendChild(new CstWhitespace(indents.CurrentIndent));
                }

                objectNode.RawAppendChild(new CstToken('}'));
                break;
            }
        }
    }

    public static void RawInsertProperty(
        CstContainerNode container,
        ref int insertIndex,
        string propName,
        JsoncValue value,
        StyleInfo styleInfo,
        Indents indents)
    {
        var prop = new CstObjectProp();
        container.RawInsertChild(ref insertIndex, prop);
        prop.RawAppendChild(CstStringLit.CreateEscaped(propName));
        prop.RawAppendChild(new CstToken(':'));
        prop.RawAppendChild(new CstWhitespace(" "));

        var appendIdx = prop.ChildCount;
        RawInsertValue(prop, ref appendIdx, value ?? JsoncValue.Null, styleInfo, indents);
    }

    public static CstNode? ReplaceWithValue(CstNode node, JsoncValue replacement)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex < 0)
        {
            return null;
        }

        var childIndex = node.ChildIndex;
        var indents = ComputeIndents(parent);
        var styleInfo = new StyleInfo(
            parent.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            UsesTrailingCommas(parent));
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
        var indents = ComputeIndents(parent);
        var styleInfo = new StyleInfo(
            parent.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            UsesTrailingCommas(parent));
        parent.RemoveChildSetNoParent(childIndex);
        RawInsertProperty(parent, ref childIndex, key, replacement ?? JsoncValue.Null, styleInfo, indents);
        return parent.ChildAtIndex(childIndex - 1);
    }

    public static CstNode InsertOrAppendProperty(
        CstObject container,
        IReadOnlyList<CstObjectProp> properties,
        int? index,
        string propName,
        JsoncValue value)
    {
        return InsertOrAppendToContainer(container, properties, index, isProperty: true, propName, value ?? JsoncValue.Null);
    }

    public static CstNode InsertOrAppendElement(
        CstArray container,
        IReadOnlyList<CstNode> elements,
        int? index,
        JsoncValue value)
    {
        return InsertOrAppendToContainer(container, elements, index, isProperty: false, propName: null, value ?? JsoncValue.Null);
    }

    public static void RemoveCommaSeparated(CstNode node)
    {
        var parent = node.Parent;
        var trailingComma = FindTrailingComma(node);
        var isInArrayOrObj = parent is CstArray or CstObject;
        var removeUpToNextLine = trailingComma is null || !HasNextNodeOnSameLine(trailingComma);

        foreach (var prev in node.PreviousSiblings())
        {
            if (prev.IsTrivia && !prev.IsNewline)
            {
                prev.RemoveRaw();
            }
            else
            {
                break;
            }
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
        else if (isInArrayOrObj)
        {
            foreach (var prev in node.PreviousSiblings())
            {
                if (prev.IsComma)
                {
                    prev.Remove();
                    break;
                }
            }
        }

        if (removeUpToNextLine && !foundNewline)
        {
            using var enumerator = node.NextSiblings().GetEnumerator();
            var hasCurrent = enumerator.MoveNext();
            while (hasCurrent)
            {
                var sibling = enumerator.Current;
                hasCurrent = enumerator.MoveNext();
                var peek = hasCurrent ? enumerator.Current : null;

                if (sibling.IsTrivia)
                {
                    if (sibling.IsNewline)
                    {
                        sibling.RemoveRaw();
                        break;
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
                else
                {
                    break;
                }
            }
        }

        node.RemoveRaw();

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
                root.ClearChildren();
            }
        }
        else if (parent is CstObject or CstArray)
        {
            var children = parent.Children;
            if (children.Count >= 2)
            {
                var innerAllWsOrNewline = true;
                for (var i = 1; i < children.Count - 1; i++)
                {
                    if (!children[i].IsWhitespace && !children[i].IsNewline)
                    {
                        innerAllWsOrNewline = false;
                        break;
                    }
                }
                if (innerAllWsOrNewline)
                {
                    for (var i = 0; i < children.Count; i++)
                    {
                        if (children[i].IsWhitespace || children[i].IsNewline)
                        {
                            children[i].Remove();
                        }
                    }
                }
            }
        }
    }

    public static void EnsureMultiline(CstContainerNode container)
    {
        for (var i = 0; i < container._children.Count; i++)
        {
            if (container._children[i].IsNewline)
            {
                return;
            }
        }

        var children = container.Children;
        if (children.Count < 2)
        {
            return;
        }

        var indents = ComputeIndents(container);
        var childIndents = indents.Indent();
        var newlineKind = container.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed;

        var insertIndex = 1;
        var iChild = 1;
        var innerEnd = children.Count - 1;
        while (iChild < innerEnd)
        {
            var child = children[iChild];
            iChild++;
            if (child.IsWhitespace)
            {
                child.Remove();
                continue;
            }

            container.RawInsertChild(ref insertIndex, new CstNewline(newlineKind));
            container.RawInsertChild(ref insertIndex, new CstWhitespace(childIndents.CurrentIndent));

            // advance past current node
            insertIndex++;

            var trailingWhitespace = new List<CstNode>();
            while (iChild < innerEnd)
            {
                var nextChild = children[iChild];
                iChild++;
                if (nextChild.IsWhitespace)
                {
                    trailingWhitespace.Add(nextChild);
                }
                else
                {
                    insertIndex += 1 + trailingWhitespace.Count;
                    trailingWhitespace.Clear();
                    if (nextChild.TokenChar == ',')
                    {
                        break;
                    }
                }
            }

            for (var w = 0; w < trailingWhitespace.Count; w++)
            {
                trailingWhitespace[w].Remove();
            }
        }

        container.RawInsertChild(ref insertIndex, new CstNewline(newlineKind));
        if (indents.CurrentIndent.Length > 0)
        {
            container.RawInsertChild(ref insertIndex, new CstWhitespace(indents.CurrentIndent));
        }
    }

    public static void SetTrailingCommas(
        TrailingCommaMode mode,
        CstContainerNode parent,
        IReadOnlyList<CstNode> elemsOrProps)
    {
        var useTrailingCommas = mode == TrailingCommaMode.IfMultiline;
        for (var i = 0; i < elemsOrProps.Count; i++)
        {
            var element = elemsOrProps[i];
            if (i == elemsOrProps.Count - 1)
            {
                if (useTrailingCommas)
                {
                    if (FindTrailingComma(element) is null && ContainsNewline(parent))
                    {
                        var insertIndex = element.ChildIndex + 1;
                        parent.RawInsertChild(ref insertIndex, new CstToken(','));
                    }
                }
                else if (FindTrailingComma(element) is { } trailingComma)
                {
                    trailingComma.Remove();
                }
            }

            var target = element is CstObjectProp prop ? prop.Value ?? element : element;
            if (target is CstArray array)
            {
                array.SetTrailingCommas(mode);
            }
            else if (target is CstObject obj)
            {
                obj.SetTrailingCommas(mode);
            }
        }
    }

    private static CstNode InsertOrAppendToContainer(
        CstContainerNode container,
        IReadOnlyList<CstNode> elements,
        int? index,
        bool isProperty,
        string? propName,
        JsoncValue value)
    {
        TrimInnerStartAndEndBlanklines(container);

        var children = container.Children;
        var clampedIndex = Math.Min(index ?? elements.Count, elements.Count);
        var nextNode = clampedIndex < elements.Count ? elements[clampedIndex] : null;
        var previousNode = clampedIndex > 0 ? elements[clampedIndex - 1] : null;
        var styleInfo = new StyleInfo(
            container.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            UsesTrailingCommas(container));
        var indents = ComputeIndents(container);
        var childIndents = elements.Count > 0 ? ComputeIndents(elements[0]) : indents.Indent();
        var hasNewline = ContainsNewline(container);
        var forceMultiline = hasNewline || isProperty || value.ForceMultiline();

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
                container.RawInsertChildren(
                    ref insertIndex,
                    new CstNode[]
                    {
                        new CstNewline(styleInfo.NewlineKind),
                        new CstWhitespace(childIndents.CurrentIndent),
                    });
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
        else
        {
            if (elements.Count == 0)
            {
                // find first whitespace/newline directly before closing token
                var candidate = children[children.Count - 1];
                for (var c = children.Count - 2; c >= 0; c--)
                {
                    if (children[c].IsWhitespace || children[c].IsNewline)
                    {
                        candidate = children[c];
                    }
                    else
                    {
                        break;
                    }
                }
                insertIndex = candidate.ChildIndex;
            }
            else
            {
                insertIndex = children[0].ChildIndex + 1;
            }

            if (forceMultiline)
            {
                container.RawInsertChildren(
                    ref insertIndex,
                    new CstNode[]
                    {
                        new CstNewline(styleInfo.NewlineKind),
                        new CstWhitespace(childIndents.CurrentIndent),
                    });
                InsertEntry(container, ref insertIndex, isProperty, propName, value, styleInfo, childIndents);
                insertedNode = container.ChildAtIndex(insertIndex - 1)!;
                if (nextNode is null && !HasSeparatingNewline(insertedNode.NextSiblings()))
                {
                    if (styleInfo.UsesTrailingCommas)
                    {
                        container.RawInsertChild(ref insertIndex, new CstToken(','));
                    }
                    container.RawInsertChildren(
                        ref insertIndex,
                        new CstNode[]
                        {
                            new CstNewline(styleInfo.NewlineKind),
                            new CstWhitespace(indents.CurrentIndent),
                        });
                    addedClosingNewline = true;
                }
            }
            else
            {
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
                    container.RawInsertChildren(
                        ref insertIndex,
                        new CstNode[]
                        {
                            new CstNewline(styleInfo.NewlineKind),
                            new CstWhitespace(indents.CurrentIndent),
                        });
                }
            }
            else
            {
                container.RawInsertChild(ref insertIndex, new CstWhitespace(" "));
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
        var children = node.Children;
        if (children.Count < 2)
        {
            return;
        }

        var innerCount = children.Count - 2;
        var inner = new List<CstNode>(innerCount);
        for (var i = 1; i < children.Count - 1; i++)
        {
            inner.Add(children[i]);
        }

        RemoveBlankLinesAfterFirst(inner, reverse: false);
        RemoveBlankLinesAfterFirst(inner, reverse: true);
    }

    private static void RemoveBlankLinesAfterFirst(List<CstNode> inner, bool reverse)
    {
        var start = reverse ? inner.Count - 1 : 0;
        var step = reverse ? -1 : 1;
        var i = start;
        var foundFirstNewline = false;

        while (i >= 0 && i < inner.Count)
        {
            var child = inner[i];
            i += step;
            if (child.Parent is null)
            {
                continue;
            }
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

        var pending = new List<CstNode>();
        while (i >= 0 && i < inner.Count)
        {
            var child = inner[i];
            i += step;
            if (child.Parent is null)
            {
                continue;
            }
            if (child.IsWhitespace)
            {
                pending.Add(child);
            }
            else if (child.IsNewline)
            {
                child.Remove();
                for (var p = 0; p < pending.Count; p++)
                {
                    pending[p].Remove();
                }
                pending.Clear();
            }
            else
            {
                break;
            }
        }
    }

    private static bool TryDetectTrailingCommas(CstNode startNode, out bool usesTrailingCommas)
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
            if (current is not CstRootNode)
            {
                if (current is CstObject obj && HasWhitespaceOrNewline(obj))
                {
                    var props = obj.Properties;
                    if (props.Count > 0)
                    {
                        usesTrailingCommas = FindTrailingComma(props[props.Count - 1]) is not null;
                        return true;
                    }
                }
                else if (current is CstArray arr && HasWhitespaceOrNewline(arr))
                {
                    var elems = arr.Elements;
                    if (elems.Count > 0)
                    {
                        usesTrailingCommas = FindTrailingComma(elems[elems.Count - 1]) is not null;
                        return true;
                    }
                }
            }

            for (var i = 0; i < current._children.Count; i++)
            {
                if (current._children[i] is CstContainerNode childContainer)
                {
                    queue.Enqueue(childContainer);
                }
            }
        }

        usesTrailingCommas = false;
        return false;
    }

    private static bool HasWhitespaceOrNewline(CstContainerNode container)
    {
        for (var i = 0; i < container._children.Count; i++)
        {
            if (container._children[i].IsWhitespace || container._children[i].IsNewline)
            {
                return true;
            }
        }
        return false;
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

    private static bool HasNextNodeOnSameLine(CstToken trailingComma)
    {
        foreach (var sibling in trailingComma.NextSiblings())
        {
            if (sibling.IsNewline)
            {
                return false;
            }
            if (!sibling.IsWhitespace && !sibling.IsComment)
            {
                return true;
            }
        }
        return true;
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
}
