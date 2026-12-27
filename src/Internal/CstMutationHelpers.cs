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

    public Indents Indent() => new(
        CurrentIndent.Length == 0
            ? SingleIndent
            : SingleIndent.Length == 0
                ? CurrentIndent
                : TextSlice.InternWhitespace(CurrentIndent + SingleIndent),
        SingleIndent);
}

// stack-allocated batch for multi-node container insertions without heap list overhead
internal struct NodeBatch
{
    private CstNode? _n0;
    private CstNode? _n1;
    private CstNode? _n2;
    private CstNode? _n3;
    private CstNode? _n4;
    private CstNode? _n5;
    private CstNode? _n6;
    private CstNode? _n7;
    private List<CstNode>? _overflow;
    private int _count;

    public readonly int Count => _count;

    public void Add(CstNode node)
    {
        switch (_count)
        {
            case 0: _n0 = node; break;
            case 1: _n1 = node; break;
            case 2: _n2 = node; break;
            case 3: _n3 = node; break;
            case 4: _n4 = node; break;
            case 5: _n5 = node; break;
            case 6: _n6 = node; break;
            case 7: _n7 = node; break;
            default:
                _overflow ??= new List<CstNode>();
                _overflow.Add(node);
                break;
        }
        _count++;
    }

    public readonly CstNode Get(int index) => index switch
    {
        0 => _n0!,
        1 => _n1!,
        2 => _n2!,
        3 => _n3!,
        4 => _n4!,
        5 => _n5!,
        6 => _n6!,
        7 => _n7!,
        _ => _overflow![index - 8],
    };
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
        var parent = comment.Parent;
        if (parent is null || comment.ChildIndex < 0)
        {
            return false;
        }

        var children = parent._children;
        for (var i = comment.ChildIndex + 1; i < children.Count; i++)
        {
            var sibling = children[i];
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
        var parent = node.Parent;
        if (parent is null || node.ChildIndex <= 0)
        {
            return null;
        }

        var children = parent._children;
        string? lastWhitespace = null;
        for (var i = node.ChildIndex - 1; i >= 0; i--)
        {
            var prev = children[i];
            if (prev is CstContainerNode)
            {
                return null;
            }

            switch (prev)
            {
                case CstNewline:
                    return string.IsNullOrEmpty(lastWhitespace) ? null : lastWhitespace;
                case CstWhitespace ws:
                    var wsVal = ws.Value;
                    lastWhitespace = lastWhitespace is null ? wsVal : wsVal + lastWhitespace;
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

        if (parent is CstRootNode && lastWhitespace is not null)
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

    public static bool HasBlankLineBefore(CstNode node)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex <= 0)
        {
            return false;
        }

        var children = parent._children;
        var endedALine = false;
        for (var i = node.ChildIndex - 1; i >= 0; i--)
        {
            var prev = children[i];
            if (!prev.IsTrivia)
            {
                break;
            }

            if (prev.IsNewline)
            {
                if (endedALine)
                {
                    return true;
                }
                endedALine = true;
            }
            else if (!prev.IsWhitespace)
            {
                endedALine = false;
            }
        }

        return false;
    }

    public static CstToken? FindTrailingComma(CstNode node)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex < 0)
        {
            return null;
        }

        var children = parent._children;
        for (var i = node.ChildIndex + 1; i < children.Count; i++)
        {
            var next = children[i];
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
        var cur = node.Parent;
        CstRootNode? root = node as CstRootNode;
        while (cur is not null)
        {
            if (cur is CstRootNode rootNode)
            {
                root = rootNode;
            }

            if (TryDetectTrailingCommas(cur, out result, skipChild))
            {
                return result;
            }

            skipChild = cur;
            cur = cur.Parent;
        }

        return root?.FallbackUsesTrailingCommas ?? false;
    }

    public static bool TryDetectTrailingCommas(CstNode startNode, out bool usesTrailingCommas, CstContainerNode? skipChild = null)
    {
        if (startNode is not CstContainerNode container)
        {
            usesTrailingCommas = false;
            return false;
        }

        if (TryCheckContainerTrailingCommas(container, out usesTrailingCommas))
        {
            return true;
        }

        CstContainerNode? firstChild = null;
        var multipleChildren = false;
        var children = container._children;
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is CstContainerNode childContainer && !ReferenceEquals(childContainer, skipChild))
            {
                if (firstChild is null)
                {
                    firstChild = childContainer;
                }
                else
                {
                    multipleChildren = true;
                    break;
                }
            }
        }

        if (firstChild is null)
        {
            usesTrailingCommas = false;
            return false;
        }

        if (!multipleChildren)
        {
            if (TryCheckContainerTrailingCommas(firstChild, out usesTrailingCommas))
            {
                return true;
            }

            var hasGrandChildren = false;
            var grandChildren = firstChild._children;
            for (var i = 0; i < grandChildren.Count; i++)
            {
                if (grandChildren[i] is CstContainerNode gc && !ReferenceEquals(gc, skipChild))
                {
                    hasGrandChildren = true;
                    break;
                }
            }

            if (!hasGrandChildren)
            {
                usesTrailingCommas = false;
                return false;
            }

            var queue = new Queue<CstContainerNode>();
            for (var i = 0; i < grandChildren.Count; i++)
            {
                if (grandChildren[i] is CstContainerNode gc && !ReferenceEquals(gc, skipChild))
                {
                    queue.Enqueue(gc);
                }
            }
            return TryDetectTrailingCommasBfs(queue, skipChild, out usesTrailingCommas);
        }

        var rootQueue = new Queue<CstContainerNode>();
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is CstContainerNode childContainer && !ReferenceEquals(childContainer, skipChild))
            {
                rootQueue.Enqueue(childContainer);
            }
        }

        return TryDetectTrailingCommasBfs(rootQueue, skipChild, out usesTrailingCommas);
    }

    public static Indents ComputeIndents(CstNode node)
    {
        var indentLevel = 0;
        var storedLastIndent = GetIndentText(node);
        var storedDepth = 0;

        var cur = node.Parent;
        while (cur is CstObjectProp prop)
        {
            if (storedLastIndent is null)
            {
                storedLastIndent = GetIndentText(prop);
            }
            cur = cur.Parent;
        }

        CstRootNode? root = node as CstRootNode;
        while (cur is not null)
        {
            if (cur is CstRootNode rootNode)
            {
                root = rootNode;
                break;
            }

            var next = cur.Parent;
            if (next is CstObjectProp)
            {
                cur = next;
                continue;
            }

            indentLevel++;

            if (GetIndentText(cur) is { } indentText)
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

            cur = next;
        }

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
        var repeated = Repeat(singleIndent, indentLevel);
        var currentIndent = rootIndent.Length == 0
            ? repeated
            : repeated.Length == 0
                ? rootIndent
                : TextSlice.InternWhitespace(rootIndent + repeated);
        return new Indents(currentIndent, singleIndent);
    }

    public static bool TryBuildSimpleValue(JsoncValue value, out CstNode node)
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
            case JsoncValueKind.Object when value.ObjectProperties.Count == 0:
            {
                var emptyObj = new CstObject();
                emptyObj.RawAppendChild(new CstToken('{'));
                emptyObj.RawAppendChild(new CstToken('}'));
                node = emptyObj;
                return true;
            }
            case JsoncValueKind.Array when value.ArrayItems.Count == 0:
            {
                var emptyArr = new CstArray();
                emptyArr.RawAppendChild(new CstToken('['));
                emptyArr.RawAppendChild(new CstToken(']'));
                node = emptyArr;
                return true;
            }
            default:
                node = null!;
                return false;
        }
    }

    public static CstNode BuildValueNode(JsoncValue rootValue, StyleInfo styleInfo, Indents rootIndents)
    {
        if (TryBuildSimpleValue(rootValue, out var simple))
        {
            return simple;
        }

        List<string>? indentLevels = null;
        var stack = new Stack<BuildValueFrame>();
        var rootNode = CreateContainerFrame(rootValue, depth: 0, out var rootFrame);
        stack.Push(rootFrame);

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.IsObject)
            {
                var objNode = (CstObject)frame.Container;
                var props = frame.Value.ObjectProperties;
                var childDepth = frame.Depth + 1;
                var childIndent = GetIndentForDepth(childDepth, rootIndents, ref indentLevels);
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
                    AppendWhitespaceIfNonEmpty(objNode, childIndent);

                    var propNode = new CstObjectProp();
                    objNode.RawAppendChild(propNode);
                    propNode.RawAppendChild(CstStringLit.CreateEscaped(propKvp.Key));
                    propNode.RawAppendChild(new CstToken(':'));
                    propNode.RawAppendChild(new CstWhitespace(TextSlice.SingleSpace));

                    var propVal = propKvp.Value ?? JsoncValue.Null;
                    if (TryBuildSimpleValue(propVal, out var simpleVal))
                    {
                        propNode.RawAppendChild(simpleVal);
                        if (styleInfo.UsesTrailingCommas || frame.Index < props.Count)
                        {
                            objNode.RawAppendChild(new CstToken(','));
                        }
                    }
                    else
                    {
                        var childNode = CreateContainerFrame(propVal, childDepth, out var childFrame);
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
                        AppendWhitespaceIfNonEmpty(objNode, GetIndentForDepth(frame.Depth, rootIndents, ref indentLevels));
                    }
                    objNode.RawAppendChild(new CstToken('}'));
                }
            }
            else
            {
                var arrNode = (CstArray)frame.Container;
                var items = frame.Value.ArrayItems;
                var isMultiline = frame.IsMultiline;
                var childDepth = frame.Depth + 1;
                var childIndent = isMultiline ? GetIndentForDepth(childDepth, rootIndents, ref indentLevels) : string.Empty;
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
                        AppendWhitespaceIfNonEmpty(arrNode, childIndent);
                    }

                    if (TryBuildSimpleValue(itemVal, out var simpleVal))
                    {
                        arrNode.RawAppendChild(simpleVal);
                        AppendArrayElementComma(arrNode, styleInfo, isMultiline, frame.Index < items.Count);
                    }
                    else
                    {
                        var childNode = CreateContainerFrame(itemVal, childDepth, out var childFrame);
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
                        AppendWhitespaceIfNonEmpty(arrNode, GetIndentForDepth(frame.Depth, rootIndents, ref indentLevels));
                    }
                    arrNode.RawAppendChild(new CstToken(']'));
                }
            }
        }

        return rootNode;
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
        var effectiveReplacement = replacement ?? JsoncValue.Null;
        CstNode built;
        if (TryBuildSimpleValue(effectiveReplacement, out var simple))
        {
            built = simple;
        }
        else
        {
            var indentTarget = parent is CstObjectProp ? parent : node;
            var indents = ComputeIndents(indentTarget);
            var styleInfo = new StyleInfo(
                parent.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
                UsesTrailingCommas(node));
            built = BuildValueNode(effectiveReplacement, styleInfo, indents);
        }

        parent.RawReplaceChild(childIndex, built);
        return built;
    }

    public static CstNode? ReplaceWithProperty(CstNode node, string key, JsoncValue replacement)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex < 0)
        {
            return null;
        }

        var childIndex = node.ChildIndex;
        var effectiveReplacement = replacement ?? JsoncValue.Null;
        CstObjectProp built;
        if (TryBuildSimpleValue(effectiveReplacement, out var simple))
        {
            built = BuildPropertyNodeFromValue(key, simple);
        }
        else
        {
            var indents = ComputeIndents(node);
            var styleInfo = new StyleInfo(
                parent.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
                UsesTrailingCommas(node));
            built = BuildPropertyNode(key, effectiveReplacement, styleInfo, indents);
        }

        parent.RawReplaceChild(childIndex, built);
        return built;
    }

    public static CstNode InsertOrAppendProperty(
        CstObject container,
        int? index,
        string propName,
        JsoncValue value,
        bool? usesTrailingCommasOverride = null)
    {
        return InsertOrAppendToContainer(
            container,
            index,
            isProperty: true,
            propName,
            value ?? JsoncValue.Null,
            usesTrailingCommasOverride);
    }

    public static CstNode InsertOrAppendElement(
        CstArray container,
        int? index,
        JsoncValue value)
    {
        return InsertOrAppendToContainer(
            container,
            index,
            isProperty: false,
            propName: null,
            value ?? JsoncValue.Null,
            usesTrailingCommasOverride: null);
    }

    public static void RemoveCommaSeparated(CstNode node)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex < 0)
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

        var children = parent._children;
        var count = children.Count;
        var nodeIdx = node.ChildIndex;
        var trailingComma = FindTrailingComma(node);
        var isInArrayOrObj = parent is CstArray or CstObject;
        var hasNextItemAfter = isInArrayOrObj && HasNextItem(node);
        var hasPrevOnSameLine = HasPrecedingContentOnSameLine(node);
        var sharesLineAfter = trailingComma is not null
            ? SharesLineWithNextContent(trailingComma)
            : SharesLineWithNextContent(node);
        var removeUpToNextLine = !sharesLineAfter && !hasPrevOnSameLine;

        var leftStart = nodeIdx;
        if (!hasPrevOnSameLine && sharesLineAfter)
        {
            // preserve leading indentation or padding after an opening delimiter when content remains on this line;
            // only remove inline comments attached to this node and whitespace between them and this node
            for (var i = nodeIdx - 1; i >= 0; i--)
            {
                var prev = children[i];
                if (prev.IsWhitespace)
                {
                    continue;
                }
                if (prev is CstComment comment && !comment.IsMultiline)
                {
                    leftStart = i;
                    continue;
                }
                break;
            }
        }
        else
        {
            var preserveRootBom = parent is CstRootNode;
            for (var i = nodeIdx - 1; i >= 0; i--)
            {
                var prev = children[i];
                if (prev.IsNewline || !prev.IsTrivia)
                {
                    break;
                }
                if (prev is CstComment comment && comment.IsMultiline)
                {
                    break;
                }
                if (preserveRootBom && i == 0 && prev is CstWhitespace ws && ws.Length > 0 && ws.FirstChar == '\uFEFF')
                {
                    if (ws.Length > 1)
                    {
                        ws.SetValue("\uFEFF");
                    }
                    break;
                }
                leftStart = i;
            }
        }

        var foundNewline = false;
        var afterCommaIdx = nodeIdx + 1;
        var precedingCommaIdx = -1;
        if (trailingComma is not null)
        {
            var commaIdx = trailingComma.ChildIndex;
            for (var i = nodeIdx + 1; i < commaIdx; i++)
            {
                if (children[i].IsNewline)
                {
                    foundNewline = true;
                    break;
                }
            }
            afterCommaIdx = commaIdx + 1;
        }
        else if (isInArrayOrObj && !hasNextItemAfter)
        {
            // only remove a preceding comma when removing the last element/property, and never walk past a prior element
            for (var i = leftStart - 1; i >= 0; i--)
            {
                var prev = children[i];
                if (prev.IsComma)
                {
                    precedingCommaIdx = i;
                    break;
                }
                if (!prev.IsTrivia)
                {
                    break;
                }
            }
        }

        var rightEnd = afterCommaIdx;
        if (!hasPrevOnSameLine && sharesLineAfter)
        {
            // when keeping leading indentation/padding before the next item on this line, trim whitespace after the removed comma/item
            while (rightEnd < count && children[rightEnd].IsWhitespace)
            {
                rightEnd++;
            }
        }
        else if (removeUpToNextLine)
        {
            rightEnd = FindTrailingTriviaRemovalEnd(children, afterCommaIdx, includeNewline: true);
        }
        else if (hasPrevOnSameLine && !sharesLineAfter && !foundNewline)
        {
            // another item remains earlier on this line, so remove trailing comments/ws for this item while keeping the line break
            rightEnd = FindTrailingTriviaRemovalEnd(children, afterCommaIdx, includeNewline: false);
        }

        if (precedingCommaIdx >= 0 && precedingCommaIdx == leftStart - 1)
        {
            leftStart = precedingCommaIdx;
            precedingCommaIdx = -1;
        }

        // when missing commas are allowed, ensure removal never fuses two adjacent tokens
        var needsSeparatingSpace = false;
        if (isInArrayOrObj && leftStart > 0 && rightEnd < count)
        {
            var leftNeighbor = children[leftStart - 1];
            var rightNeighbor = children[rightEnd];
            if (!leftNeighbor.IsTrivia && !leftNeighbor.IsToken &&
                !rightNeighbor.IsTrivia && !rightNeighbor.IsToken)
            {
                needsSeparatingSpace = true;
            }
        }

        if (needsSeparatingSpace)
        {
            parent.RawReplaceChild(leftStart, new CstWhitespace(TextSlice.SingleSpace));
            if (rightEnd > leftStart + 1)
            {
                parent.RemoveChildRange(leftStart + 1, rightEnd - (leftStart + 1));
            }
        }
        else if (precedingCommaIdx >= 0)
        {
            parent.RemoveSingleAndRange(precedingCommaIdx, leftStart, rightEnd - leftStart);
        }
        else
        {
            parent.RemoveChildRange(leftStart, rightEnd - leftStart);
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
                    firstWs.Length > 0 &&
                    firstWs.FirstChar == '\uFEFF';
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
                parent.RemoveChildRange(1, parent._children.Count - 2);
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
            var hasNewline = false;
            var children = current._children;
            for (var i = 0; i < children.Count; i++)
            {
                var child = children[i];
                if (child.IsNewline)
                {
                    hasNewline = true;
                    continue;
                }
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
                    if (hasNewline && FindTrailingComma(lastElement) is null)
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

    private static bool TryCheckContainerTrailingCommas(CstContainerNode current, out bool usesTrailingCommas)
    {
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

        usesTrailingCommas = false;
        return false;
    }

    private static bool TryDetectTrailingCommasBfs(
        Queue<CstContainerNode> queue,
        CstContainerNode? skipChild,
        out bool usesTrailingCommas)
    {
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (TryCheckContainerTrailingCommas(current, out usesTrailingCommas))
            {
                return true;
            }

            var children = current._children;
            for (var i = 0; i < children.Count; i++)
            {
                if (children[i] is CstContainerNode childContainer && !ReferenceEquals(childContainer, skipChild))
                {
                    queue.Enqueue(childContainer);
                }
            }
        }

        usesTrailingCommas = false;
        return false;
    }

    private static string GetIndentForDepth(int depth, Indents rootIndents, ref List<string>? indentLevels)
    {
        if (depth == 0)
        {
            return rootIndents.CurrentIndent;
        }

        if (depth == 1 && rootIndents.CurrentIndent.Length == 0)
        {
            return rootIndents.SingleIndent;
        }

        if (indentLevels is null)
        {
            indentLevels = new List<string>(4) { rootIndents.CurrentIndent };
        }

        while (indentLevels.Count <= depth)
        {
            var prev = indentLevels[indentLevels.Count - 1];
            var next = prev.Length == 0
                ? rootIndents.SingleIndent
                : rootIndents.SingleIndent.Length == 0
                    ? prev
                    : TextSlice.InternWhitespace(prev + rootIndents.SingleIndent);
            indentLevels.Add(next);
        }

        return indentLevels[depth];
    }

    private static CstObjectProp BuildPropertyNode(string propName, JsoncValue value, StyleInfo styleInfo, Indents indents) =>
        BuildPropertyNodeFromValue(propName, BuildValueNode(value, styleInfo, indents));

    private static CstObjectProp BuildPropertyNodeFromValue(string propName, CstNode valueNode)
    {
        var prop = new CstObjectProp();
        prop.RawAppendChild(CstStringLit.CreateEscaped(propName));
        prop.RawAppendChild(new CstToken(':'));
        prop.RawAppendChild(new CstWhitespace(TextSlice.SingleSpace));
        prop.RawAppendChild(valueNode);
        return prop;
    }

    private static CstContainerNode CreateContainerFrame(JsoncValue value, int depth, out BuildValueFrame frame)
    {
        if (value.Kind == JsoncValueKind.Object)
        {
            var objNode = new CstObject();
            objNode.RawAppendChild(new CstToken('{'));
            frame = new BuildValueFrame(objNode, value, isObject: true, isMultiline: value.ObjectProperties.Count > 0, depth);
            return objNode;
        }

        var arrNode = new CstArray();
        arrNode.RawAppendChild(new CstToken('['));
        frame = new BuildValueFrame(arrNode, value, isObject: false, isMultiline: value.ForceMultiline(), depth);
        return arrNode;
    }

    private static void AppendArrayElementComma(CstArray arrNode, StyleInfo styleInfo, bool isMultiline, bool hasMore)
    {
        if ((styleInfo.UsesTrailingCommas && isMultiline) || hasMore)
        {
            arrNode.RawAppendChild(new CstToken(','));
            if (!isMultiline)
            {
                arrNode.RawAppendChild(new CstWhitespace(TextSlice.SingleSpace));
            }
        }
    }

    private static CstNode InsertOrAppendToContainer(
        CstContainerNode container,
        int? index,
        bool isProperty,
        string? propName,
        JsoncValue value,
        bool? usesTrailingCommasOverride)
    {
        TrimInnerStartAndEndBlanklines(container);

        LocateInsertionNeighbors(container, index, isProperty, out var firstItem, out var previousNode, out var nextNode);
        var styleInfo = new StyleInfo(
            container.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed,
            usesTrailingCommasOverride ?? UsesTrailingCommas(container));
        var indents = ComputeIndents(container);
        var childIndents = firstItem is not null ? ComputeIndents(firstItem) : indents.Indent();
        var hasNewline = ContainsNewline(container);
        var forceMultiline = hasNewline || isProperty || value.ForceMultiline();

        var openEndIndex = HasOpenDelimiter(container) ? 1 : 0;
        var closeStartIndex = HasCloseDelimiter(container) ? container._children.Count - 1 : container._children.Count;

        var insertedNode = isProperty
            ? BuildPropertyNode(propName!, value, styleInfo, childIndents)
            : BuildValueNode(value, styleInfo, childIndents);

        if (previousNode is not null)
        {
            var trailingComma = FindTrailingComma(previousNode);
            var prependComma = false;
            int insertIndex;
            if (trailingComma is null)
            {
                var prevIdx = previousNode.ChildIndex;
                var lastCommentIdx = FindLastTrailingCommentIndexSameLine(container, prevIdx);
                if (lastCommentIdx == prevIdx)
                {
                    prependComma = true;
                    insertIndex = prevIdx + 1;
                }
                else
                {
                    var commaIdx = prevIdx + 1;
                    container.RawInsertChild(ref commaIdx, new CstToken(','));
                    insertIndex = lastCommentIdx + 2;
                }
            }
            else
            {
                insertIndex = FindLastTrailingCommentIndexSameLine(container, trailingComma.ChildIndex) + 1;
            }

            var batch = new NodeBatch();
            if (prependComma)
            {
                batch.Add(new CstToken(','));
            }

            if (forceMultiline)
            {
                batch.Add(new CstNewline(styleInfo.NewlineKind));
                AddWhitespaceIfNonEmpty(ref batch, childIndents.CurrentIndent);
                batch.Add(insertedNode);
            }
            else
            {
                batch.Add(new CstWhitespace(TextSlice.SingleSpace));
                batch.Add(insertedNode);
            }

            AppendFollowingSeparatorToBatch(container, insertIndex, nextNode, forceMultiline, styleInfo, childIndents, ref batch);
            container.RawInsertBatch(ref insertIndex, ref batch);
            return insertedNode;
        }

        if (firstItem is null)
        {
            var hasInnerComments = false;
            var children = container._children;
            for (var c = openEndIndex; c < closeStartIndex; c++)
            {
                if (!children[c].IsWhitespace && !children[c].IsNewline)
                {
                    hasInnerComments = true;
                    break;
                }
            }

            if (!hasInnerComments)
            {
                // clear pure whitespace/newlines inside an otherwise empty container so no stray spaces or blank lines remain
                container.RemoveChildRange(openEndIndex, closeStartIndex - openEndIndex);
                var insertIndex = openEndIndex;
                var batch = new NodeBatch();

                if (forceMultiline)
                {
                    batch.Add(new CstNewline(styleInfo.NewlineKind));
                    AddWhitespaceIfNonEmpty(ref batch, childIndents.CurrentIndent);
                    batch.Add(insertedNode);
                    if (styleInfo.UsesTrailingCommas)
                    {
                        batch.Add(new CstToken(','));
                    }
                    batch.Add(new CstNewline(styleInfo.NewlineKind));
                    AddWhitespaceIfNonEmpty(ref batch, indents.CurrentIndent);
                }
                else
                {
                    batch.Add(insertedNode);
                }

                container.RawInsertBatch(ref insertIndex, ref batch);
                return insertedNode;
            }

            var gapStart = closeStartIndex;
            while (gapStart > openEndIndex && (children[gapStart - 1].IsWhitespace || children[gapStart - 1].IsNewline))
            {
                gapStart--;
            }

            if (forceMultiline)
            {
                var firstNewlineInGap = -1;
                for (var c = gapStart; c < closeStartIndex; c++)
                {
                    if (children[c].IsNewline)
                    {
                        firstNewlineInGap = c;
                        break;
                    }
                }

                var insertIndex = gapStart;
                var batch = new NodeBatch();
                if (firstNewlineInGap < 0)
                {
                    // no closing newline yet (e.g. [ /* c */ ]); drop trailing spaces before closing delimiter
                    container.RemoveChildRange(gapStart, closeStartIndex - gapStart);
                    batch.Add(new CstNewline(styleInfo.NewlineKind));
                    AddWhitespaceIfNonEmpty(ref batch, childIndents.CurrentIndent);
                    batch.Add(insertedNode);
                    if (styleInfo.UsesTrailingCommas)
                    {
                        batch.Add(new CstToken(','));
                    }
                    batch.Add(new CstNewline(styleInfo.NewlineKind));
                    AddWhitespaceIfNonEmpty(ref batch, indents.CurrentIndent);
                }
                else
                {
                    // trim any stray horizontal spaces between the last comment and the closing newline
                    container.RemoveChildRange(gapStart, firstNewlineInGap - gapStart);
                    batch.Add(new CstNewline(styleInfo.NewlineKind));
                    AddWhitespaceIfNonEmpty(ref batch, childIndents.CurrentIndent);
                    batch.Add(insertedNode);
                    if (styleInfo.UsesTrailingCommas)
                    {
                        batch.Add(new CstToken(','));
                    }
                }

                container.RawInsertBatch(ref insertIndex, ref batch);
                return insertedNode;
            }
            else
            {
                var insertIndex = gapStart;
                var batch = new NodeBatch();
                if (gapStart < closeStartIndex && children[gapStart].IsWhitespace)
                {
                    insertIndex = gapStart + 1;
                }
                else if (gapStart > openEndIndex && children[gapStart - 1].IsComment)
                {
                    batch.Add(new CstWhitespace(TextSlice.SingleSpace));
                }

                batch.Add(insertedNode);
                if (openEndIndex < children.Count &&
                    children[openEndIndex].IsWhitespace &&
                    insertIndex < children.Count &&
                    !children[insertIndex].IsWhitespace &&
                    HasCloseDelimiter(container))
                {
                    batch.Add(new CstWhitespace(TextSlice.SingleSpace));
                }

                container.RawInsertBatch(ref insertIndex, ref batch);
                return insertedNode;
            }
        }
        else
        {
            var insertIndex = openEndIndex;
            var batch = new NodeBatch();

            if (forceMultiline)
            {
                // preserve any trailing comments on the opening delimiter line
                if (HasOpenDelimiter(container))
                {
                    insertIndex = FindLastTrailingCommentIndexSameLine(container, 0) + 1;
                }

                batch.Add(new CstNewline(styleInfo.NewlineKind));
                AddWhitespaceIfNonEmpty(ref batch, childIndents.CurrentIndent);
                batch.Add(insertedNode);
            }
            else
            {
                // preserve leading horizontal padding after '[' when inserting at index 0 of a single-line array
                while (insertIndex < container._children.Count && container._children[insertIndex].IsWhitespace)
                {
                    insertIndex++;
                }

                batch.Add(insertedNode);
            }

            AppendFollowingSeparatorToBatch(container, insertIndex, nextNode, forceMultiline, styleInfo, childIndents, ref batch);
            container.RawInsertBatch(ref insertIndex, ref batch);
            return insertedNode;
        }
    }

    private static void LocateInsertionNeighbors(
        CstContainerNode container,
        int? index,
        bool isProperty,
        out CstNode? firstItem,
        out CstNode? previousNode,
        out CstNode? nextNode)
    {
        var children = container._children;
        firstItem = null;
        previousNode = null;
        nextNode = null;

        if (index is null)
        {
            for (var i = children.Count - 1; i >= 0; i--)
            {
                var child = children[i];
                if (IsContainerItem(child, isProperty))
                {
                    previousNode = child;
                    break;
                }
            }

            if (previousNode is not null)
            {
                for (var i = 0; i < children.Count; i++)
                {
                    var child = children[i];
                    if (IsContainerItem(child, isProperty))
                    {
                        firstItem = child;
                        break;
                    }
                }
            }

            return;
        }

        var targetIndex = index.Value;
        var itemCount = 0;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!IsContainerItem(child, isProperty))
            {
                continue;
            }

            if (itemCount == 0)
            {
                firstItem = child;
            }

            if (itemCount == targetIndex)
            {
                nextNode = child;
                return;
            }

            previousNode = child;
            itemCount++;
        }
    }

    private static void AppendFollowingSeparatorToBatch(
        CstContainerNode container,
        int insertIndex,
        CstNode? nextNode,
        bool forceMultiline,
        StyleInfo styleInfo,
        Indents childIndents,
        ref NodeBatch batch)
    {
        if (nextNode is not null)
        {
            batch.Add(new CstToken(','));
            if (forceMultiline)
            {
                if (!HasSeparatingNewlineAfter(container, insertIndex))
                {
                    // drop inline horizontal whitespace before the displaced item before indenting it on a new line
                    var wsEnd = insertIndex;
                    while (wsEnd < container._children.Count && container._children[wsEnd].IsWhitespace)
                    {
                        wsEnd++;
                    }
                    if (wsEnd > insertIndex)
                    {
                        container.RemoveChildRange(insertIndex, wsEnd - insertIndex);
                    }
                    batch.Add(new CstNewline(styleInfo.NewlineKind));
                    AddWhitespaceIfNonEmpty(ref batch, childIndents.CurrentIndent);
                }
            }
            else if (insertIndex >= container._children.Count || !container._children[insertIndex].IsWhitespace)
            {
                batch.Add(new CstWhitespace(TextSlice.SingleSpace));
            }
        }
        else if (styleInfo.UsesTrailingCommas && forceMultiline)
        {
            batch.Add(new CstToken(','));
        }
    }

    private static bool IsContainerItem(CstNode node, bool isProperty) =>
        isProperty ? node is CstObjectProp : CstArray.IsElementNode(node);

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

        FindExtraBlankLines(children, innerStart, innerEnd, reverse: false, out var removeForwardStart, out var removeForwardEnd);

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

    private static int FindLastTrailingCommentIndexSameLine(CstContainerNode container, int startIndex)
    {
        var children = container._children;
        var lastSingleLineIdx = startIndex;

        for (var i = startIndex + 1; i < children.Count; i++)
        {
            var sibling = children[i];
            if (sibling.IsNewline)
            {
                return lastSingleLineIdx;
            }

            if (sibling is CstComment comment)
            {
                if (!comment.IsMultiline)
                {
                    lastSingleLineIdx = i;
                    continue;
                }

                return !HasNonTriviaOnClosingLine(comment) ? i : lastSingleLineIdx;
            }

            if (!sibling.IsWhitespace)
            {
                return startIndex;
            }
        }

        return lastSingleLineIdx;
    }

    private static bool HasPrecedingContentOnSameLine(CstNode node)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex <= 0)
        {
            return false;
        }

        var children = parent._children;
        for (var i = node.ChildIndex - 1; i >= 0; i--)
        {
            var prev = children[i];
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
        var parent = startNode.Parent;
        if (parent is null || startNode.ChildIndex < 0)
        {
            return false;
        }

        var children = parent._children;
        for (var i = startNode.ChildIndex + 1; i < children.Count; i++)
        {
            var sibling = children[i];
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

    private static int FindTrailingTriviaRemovalEnd(List<CstNode> children, int startIndex, bool includeNewline)
    {
        var count = children.Count;
        var i = startIndex;
        while (i < count)
        {
            var sibling = children[i];
            if (!sibling.IsTrivia)
            {
                break;
            }

            if (sibling.IsNewline)
            {
                if (includeNewline)
                {
                    i++;
                }
                break;
            }

            if (sibling is CstComment comment && comment.IsMultiline)
            {
                if (HasNonTriviaOnClosingLine(comment))
                {
                    break;
                }
                i++;
                continue;
            }

            if (sibling.IsWhitespace && i + 1 < count)
            {
                var peek = children[i + 1];
                if (!peek.IsWhitespace && !peek.IsNewline && !peek.IsComment)
                {
                    break;
                }
            }

            i++;
        }

        return i;
    }

    private static bool HasNextItem(CstNode node)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex < 0)
        {
            return false;
        }

        var children = parent._children;
        for (var i = node.ChildIndex + 1; i < children.Count; i++)
        {
            var next = children[i];
            if (!next.IsTrivia && !next.IsToken)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasPrevItem(CstNode node)
    {
        var parent = node.Parent;
        if (parent is null || node.ChildIndex <= 0)
        {
            return false;
        }

        var children = parent._children;
        for (var i = node.ChildIndex - 1; i >= 0; i--)
        {
            var prev = children[i];
            if (!prev.IsTrivia && !prev.IsToken)
            {
                return true;
            }
        }

        return false;
    }

    private static CstNode? FindLastItem(CstContainerNode container)
    {
        var children = container._children;
        for (var i = children.Count - 1; i >= 0; i--)
        {
            var child = children[i];
            if (!child.IsTrivia && !child.IsToken)
            {
                return child;
            }
        }

        return null;
    }

    private static void AppendWhitespaceIfNonEmpty(CstContainerNode container, string text)
    {
        if (text.Length > 0)
        {
            container.RawAppendChild(new CstWhitespace(text));
        }
    }

    private static void AddWhitespaceIfNonEmpty(ref NodeBatch batch, string text)
    {
        if (text.Length > 0)
        {
            batch.Add(new CstWhitespace(text));
        }
    }

    private static bool ContainsNewline(CstContainerNode container)
    {
        var children = container._children;
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i].IsNewline)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasSeparatingNewlineAfter(CstContainerNode container, int startIndex)
    {
        var children = container._children;
        for (var i = startIndex; i < children.Count; i++)
        {
            var sibling = children[i];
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
        return TextSlice.InternWhitespace(new string(chars));
    }

    private struct BuildValueFrame
    {
        public BuildValueFrame(CstContainerNode container, JsoncValue value, bool isObject, bool isMultiline, int depth)
        {
            Container = container;
            Value = value;
            IsObject = isObject;
            IsMultiline = isMultiline;
            Depth = depth;
            Index = 0;
            HasPendingComma = false;
        }

        public CstContainerNode Container;
        public JsoncValue Value;
        public bool IsObject;
        public bool IsMultiline;
        public int Depth;
        public int Index;
        public bool HasPendingComma;
    }
}
