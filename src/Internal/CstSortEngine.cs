namespace JsoncMorph.Internal;

internal readonly struct SliceRange
{
    public SliceRange(int start, int end)
    {
        Start = start;
        End = end;
    }

    public int Start { get; }
    public int End { get; }
    public bool IsEmpty => Start >= End;
}

internal struct SortableGroup
{
    public int Index;
    public bool StartsGroup;
    public SliceRange LeadingFullLine;
    public SliceRange LeadingInline;
    public CstNode Element;
    public SliceRange Trailing;
    public int? Comma;
}

internal readonly struct Separator
{
    public Separator(SliceRange before, SliceRange indent, bool isMultiline)
    {
        Before = before;
        Indent = indent;
        IsMultiline = isMultiline;
    }

    public SliceRange Before { get; }
    public SliceRange Indent { get; }
    public bool IsMultiline { get; }
}

internal static class CstSortEngine
{
    public static readonly Func<CstNode, IReadOnlyList<CstComment>, int> BlankLineHeaderRule =
        static (element, comments) => element.HasBlankLineBefore() ? comments.Count : 0;

    public static void SortContainer(
        CstContainerNode container,
        Func<CstNode, IReadOnlyList<CstComment>, int>? headerRule,
        bool withinGroups,
        Action<List<SortableGroup>> sortChunk)
    {
        if (!CstMutationHelpers.HasDelimiters(container))
        {
            return;
        }

        var snapshot = container._children.ToArray();
        var regionStart = 1;
        var regionEnd = snapshot.Length - 1;
        var initialCap = Math.Max(4, (regionEnd - regionStart) / 4);

        var separators = new List<Separator>(initialCap);
        var groups = new List<SortableGroup>(initialCap);
        var index = regionStart;
        SliceRange tail;
        while (true)
        {
            var runStart = index;
            while (index < regionEnd && !IsSortableElement(snapshot[index]))
            {
                index++;
            }

            if (index == regionEnd)
            {
                tail = new SliceRange(runStart, regionEnd);
                break;
            }

            var run = new SliceRange(runStart, index);
            var startsGroup = HasBlankLine(snapshot, run);
            var (separator, leadingFullLine, leadingInline) = SplitSeparator(
                snapshot,
                run,
                snapshot[index],
                startsGroup,
                withinGroups,
                headerRule);
            separators.Add(separator);

            var trailingEnd = FindTrailingRunEnd(snapshot, index + 1, regionEnd);
            var trailing = new SliceRange(index + 1, trailingEnd);
            int? comma = null;
            for (var t = trailing.Start; t < trailing.End; t++)
            {
                if (snapshot[t].IsComma)
                {
                    comma = t;
                    break;
                }
            }

            groups.Add(new SortableGroup
            {
                Index = groups.Count,
                StartsGroup = startsGroup,
                LeadingFullLine = leadingFullLine,
                LeadingInline = leadingInline,
                Element = snapshot[index],
                Trailing = trailing,
                Comma = comma,
            });

            index = trailing.End;
        }

        if (groups.Count < 2)
        {
            return;
        }

        var endsWithComma = groups[groups.Count - 1].Comma.HasValue;
        if (withinGroups)
        {
            var chunkStart = 0;
            while (chunkStart < groups.Count)
            {
                var chunkEnd = chunkStart + 1;
                while (chunkEnd < groups.Count && !groups[chunkEnd].StartsGroup)
                {
                    chunkEnd++;
                }

                if (chunkEnd - chunkStart > 1)
                {
                    var chunk = groups.GetRange(chunkStart, chunkEnd - chunkStart);
                    sortChunk(chunk);
                    for (var c = 0; c < chunk.Count; c++)
                    {
                        groups[chunkStart + c] = chunk[c];
                    }
                }

                chunkStart = chunkEnd;
            }
        }
        else
        {
            sortChunk(groups);
        }

        // abort write-back if a callback mutated the container during sorting
        if (!IsUnchanged(container, snapshot))
        {
            return;
        }

        var alreadySorted = true;
        for (var i = 0; i < groups.Count; i++)
        {
            if (groups[i].Index != i)
            {
                alreadySorted = false;
                break;
            }
        }
        if (alreadySorted)
        {
            return;
        }

        // drop any blank line that would land directly under the opening token
        var first = groups[0];
        first.LeadingFullLine = new SliceRange(
            first.LeadingFullLine.Start + LeadingBlankLineLen(snapshot, first.LeadingFullLine),
            first.LeadingFullLine.End);
        groups[0] = first;

        var newlineKind = container.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed;
        var lastIndex = groups.Count - 1;
        var newChildren = new List<CstNode>(snapshot.Length);
        newChildren.Add(snapshot[0]);
        for (var pos = 0; pos < groups.Count; pos++)
        {
            var sep = separators[pos];
            var grp = groups[pos];
            if (!grp.LeadingFullLine.IsEmpty && !sep.IsMultiline)
            {
                // a full-line leading comment landing in an inline slot breaks onto a new line with copied indentation
                var breakKind = newlineKind == CstNewlineKind.CarriageReturn &&
                    snapshot[grp.LeadingFullLine.Start] is CstNewline { Kind: CstNewlineKind.LineFeed }
                    ? CstNewlineKind.LineFeed
                    : newlineKind;
                newChildren.Add(new CstNewline(breakKind));
                AddRange(newChildren, snapshot, grp.LeadingFullLine);
                AddClonedWhitespaceRange(newChildren, snapshot, separators[grp.Index].Indent);
            }
            else
            {
                AddRange(newChildren, snapshot, sep.Before);
                AddRange(newChildren, snapshot, grp.LeadingFullLine);
                AddRange(newChildren, snapshot, sep.Indent);
            }
            AddRange(newChildren, snapshot, grp.LeadingInline);
            newChildren.Add(grp.Element);
            var wantsComma = pos < lastIndex || endsWithComma;
            PushTrailing(newChildren, snapshot, grp.Trailing, grp.Comma, wantsComma);
        }
        AddRange(newChildren, snapshot, tail);
        newChildren.Add(snapshot[snapshot.Length - 1]);

        newChildren = RestoreLineCommentLineEnds(newChildren, newlineKind);
        container.RawSetChildren(newChildren);
    }

    public static void StableSort(List<SortableGroup> groups, Comparison<SortableGroup> comparison)
    {
        if (groups.Count < 2)
        {
            return;
        }

        var buffer = new SortableGroup[groups.Count];
        MergeSort(groups, buffer, 0, groups.Count, comparison);
    }

    public static void StableSortByCachedKeys<TKey>(
        List<SortableGroup> groups,
        (bool HasKey, TKey? Key)[] keys,
        IComparer<TKey> comparer)
    {
        if (groups.Count < 2)
        {
            return;
        }

        var indices = new int[groups.Count];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = i;
        }

        var buffer = new int[indices.Length];
        MergeSortIndices(indices, buffer, 0, indices.Length, (a, b) =>
        {
            var ka = keys[a];
            var kb = keys[b];
            if (!ka.HasKey && !kb.HasKey) return 0;
            if (!ka.HasKey) return -1;
            if (!kb.HasKey) return 1;
            return comparer.Compare(ka.Key!, kb.Key!);
        });

        var reordered = new SortableGroup[groups.Count];
        for (var i = 0; i < indices.Length; i++)
        {
            reordered[i] = groups[indices[i]];
        }
        for (var i = 0; i < reordered.Length; i++)
        {
            groups[i] = reordered[i];
        }
    }

    private static void MergeSort(
        List<SortableGroup> list,
        SortableGroup[] buffer,
        int left,
        int right,
        Comparison<SortableGroup> comparison)
    {
        if (right - left <= 1)
        {
            return;
        }

        var mid = left + ((right - left) / 2);
        MergeSort(list, buffer, left, mid, comparison);
        MergeSort(list, buffer, mid, right, comparison);

        var i = left;
        var j = mid;
        var k = left;
        while (i < mid && j < right)
        {
            if (comparison(list[i], list[j]) <= 0)
            {
                buffer[k++] = list[i++];
            }
            else
            {
                buffer[k++] = list[j++];
            }
        }
        while (i < mid) buffer[k++] = list[i++];
        while (j < right) buffer[k++] = list[j++];

        for (var idx = left; idx < right; idx++)
        {
            list[idx] = buffer[idx];
        }
    }

    private static void MergeSortIndices(
        int[] indices,
        int[] buffer,
        int left,
        int right,
        Comparison<int> comparison)
    {
        if (right - left <= 1)
        {
            return;
        }

        var mid = left + ((right - left) / 2);
        MergeSortIndices(indices, buffer, left, mid, comparison);
        MergeSortIndices(indices, buffer, mid, right, comparison);

        var i = left;
        var j = mid;
        var k = left;
        while (i < mid && j < right)
        {
            if (comparison(indices[i], indices[j]) <= 0)
            {
                buffer[k++] = indices[i++];
            }
            else
            {
                buffer[k++] = indices[j++];
            }
        }
        while (i < mid) buffer[k++] = indices[i++];
        while (j < right) buffer[k++] = indices[j++];

        for (var idx = left; idx < right; idx++)
        {
            indices[idx] = buffer[idx];
        }
    }

    private static bool IsUnchanged(CstContainerNode container, IReadOnlyList<CstNode> originalChildren)
    {
        if (container.ChildCount != originalChildren.Count)
        {
            return false;
        }

        for (var i = 0; i < originalChildren.Count; i++)
        {
            var child = originalChildren[i];
            if (!ReferenceEquals(child.Parent, container) || child.ChildIndex != i)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSortableElement(CstNode node) => !node.IsTrivia && !node.IsToken;

    private static bool HasBlankLine(CstNode[] region, SliceRange range)
    {
        var endedALine = false;
        for (var i = range.Start; i < range.End; i++)
        {
            var node = region[i];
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

    private static int LastBlankLineEnd(CstNode[] region, SliceRange fullLine)
    {
        // fullLine begins immediately after the first newline in run
        var endedALine = true;
        var lastBlankEnd = fullLine.Start;
        for (var i = fullLine.Start; i < fullLine.End; i++)
        {
            var node = region[i];
            if (node.IsNewline)
            {
                if (endedALine)
                {
                    lastBlankEnd = i + 1;
                }
                endedALine = true;
            }
            else if (!node.IsWhitespace)
            {
                endedALine = false;
            }
        }

        return lastBlankEnd - fullLine.Start;
    }

    private static (Separator, SliceRange LeadingFullLine, SliceRange LeadingInline) SplitSeparator(
        CstNode[] region,
        SliceRange run,
        CstNode element,
        bool startsGroup,
        bool withinGroups,
        Func<CstNode, IReadOnlyList<CstComment>, int>? headerRule)
    {
        var firstNewline = -1;
        var lastNewline = -1;
        for (var i = run.Start; i < run.End; i++)
        {
            if (region[i].IsNewline)
            {
                if (firstNewline < 0)
                {
                    firstNewline = i;
                }
                lastNewline = i;
            }
        }

        if (firstNewline < 0)
        {
            var beforeEnd = run.Start;
            while (beforeEnd < run.End && region[beforeEnd].IsWhitespace)
            {
                beforeEnd++;
            }
            return (
                new Separator(
                    new SliceRange(run.Start, beforeEnd),
                    new SliceRange(run.End, run.End),
                    isMultiline: false),
                new SliceRange(run.End, run.End),
                new SliceRange(beforeEnd, run.End));
        }

        var afterFirstNewline = firstNewline + 1;
        var indentStart = lastNewline + 1;
        var indentEnd = indentStart;
        while (indentEnd < run.End && region[indentEnd].IsWhitespace)
        {
            indentEnd++;
        }

        var fullLineRange = new SliceRange(afterFirstNewline, indentStart);
        var pinBlankLines = startsGroup && withinGroups;
        var headerLen = headerRule is not null
            ? ComputeHeaderLen(region, fullLineRange, element, headerRule, pinBlankLines)
            : pinBlankLines
                ? fullLineRange.End - fullLineRange.Start
                : 0;

        var leadingStart = afterFirstNewline + headerLen;
        return (
            new Separator(
                new SliceRange(run.Start, leadingStart),
                new SliceRange(indentStart, indentEnd),
                isMultiline: true),
            new SliceRange(leadingStart, indentStart),
            new SliceRange(indentEnd, run.End));
    }

    private static int LeadingBlankLineLen(CstNode[] region, SliceRange range)
    {
        var len = 0;
        var index = range.Start;
        while (index < range.End)
        {
            var end = index;
            while (end < range.End && region[end].IsWhitespace)
            {
                end++;
            }
            if (end < range.End && region[end].IsNewline)
            {
                index = end + 1;
                len = index - range.Start;
            }
            else
            {
                break;
            }
        }
        return len;
    }

    private static int ComputeHeaderLen(
        CstNode[] region,
        SliceRange fullLine,
        CstNode element,
        Func<CstNode, IReadOnlyList<CstComment>, int> headerRule,
        bool pinBlankLines)
    {
        if (fullLine.IsEmpty)
        {
            return 0;
        }

        // in WithinGroups mode, everything up through the last group-separating blank line stays pinned
        var minPinned = pinBlankLines ? LastBlankLineEnd(region, fullLine) : 0;
        var ruleSlice = new SliceRange(fullLine.Start + minPinned, fullLine.End);
        if (ruleSlice.IsEmpty)
        {
            return minPinned;
        }

        if (ReferenceEquals(headerRule, BlankLineHeaderRule))
        {
            var hasComment = false;
            for (var i = ruleSlice.Start; i < ruleSlice.End; i++)
            {
                if (region[i].IsComment)
                {
                    hasComment = true;
                    break;
                }
            }

            if (!hasComment)
            {
                return minPinned;
            }

            return element.HasBlankLineBefore() ? fullLine.End - fullLine.Start : minPinned;
        }

        List<CstComment>? comments = null;
        for (var i = ruleSlice.Start; i < ruleSlice.End; i++)
        {
            if (region[i] is CstComment comment)
            {
                comments ??= new List<CstComment>();
                comments.Add(comment);
            }
        }

        if (comments is null)
        {
            return minPinned;
        }

        var pinned = headerRule(element, comments);
        if (pinned >= comments.Count)
        {
            return fullLine.End - fullLine.Start;
        }

        if (pinned <= 0)
        {
            return minPinned;
        }

        var commentCount = 0;
        var firstTravelling = ruleSlice.End;
        for (var i = ruleSlice.Start; i < ruleSlice.End; i++)
        {
            if (region[i].IsComment)
            {
                if (commentCount == pinned)
                {
                    firstTravelling = i;
                    break;
                }
                commentCount++;
            }
        }

        var split = firstTravelling;
        while (split > ruleSlice.Start && !region[split - 1].IsNewline)
        {
            split--;
        }

        var blankLines = LeadingBlankLineLen(region, ruleSlice);
        var splitOffset = split - ruleSlice.Start;
        return splitOffset <= blankLines ? minPinned : minPinned + splitOffset;
    }

    private static int FindTrailingRunEnd(CstNode[] region, int start, int regionEnd)
    {
        var end = start;
        for (var i = start; i < regionEnd; i++)
        {
            if (IsSortableElement(region[i]))
            {
                break;
            }
            if (region[i].IsComma)
            {
                end = i + 1;
                break;
            }
        }

        var committedEnd = end;
        var pendingEnd = end;
        for (var i = end; i < regionEnd; i++)
        {
            var node = region[i];
            if (node.IsNewline)
            {
                return pendingEnd;
            }

            if (node is CstComment comment)
            {
                if (comment.IsMultiline)
                {
                    // comments before a multiline block comment are separated from later lines
                    committedEnd = pendingEnd;
                }
                pendingEnd = i + 1;
                continue;
            }

            if (!node.IsWhitespace)
            {
                return committedEnd;
            }
        }

        return pendingEnd;
    }

    private static void PushTrailing(
        List<CstNode> output,
        CstNode[] region,
        SliceRange trailing,
        int? comma,
        bool wantsComma)
    {
        if (comma.HasValue && !wantsComma)
        {
            var commaIdx = comma.Value;
            var wsBeforeComma = commaIdx;
            while (wsBeforeComma > trailing.Start && region[wsBeforeComma - 1].IsWhitespace)
            {
                wsBeforeComma--;
            }

            var isLineLeadingComma = wsBeforeComma > trailing.Start && region[wsBeforeComma - 1].IsNewline;
            if (isLineLeadingComma)
            {
                if (commaIdx + 1 == trailing.End)
                {
                    // drop the newline, indent, and comma when the comma was alone on its line
                    AddRange(output, region, new SliceRange(trailing.Start, wsBeforeComma - 1));
                }
                else
                {
                    // keep the newline and indent when a comment follows the dropped comma on that line
                    var afterComma = commaIdx + 1;
                    while (afterComma < trailing.End && region[afterComma].IsWhitespace)
                    {
                        afterComma++;
                    }
                    AddRange(output, region, new SliceRange(trailing.Start, commaIdx));
                    AddRange(output, region, new SliceRange(afterComma, trailing.End));
                }
            }
            else
            {
                AddRange(output, region, new SliceRange(trailing.Start, wsBeforeComma));
                AddRange(output, region, new SliceRange(commaIdx + 1, trailing.End));
            }
        }
        else if (!comma.HasValue && wantsComma)
        {
            output.Add(new CstToken(','));
            AddRange(output, region, trailing);
        }
        else
        {
            AddRange(output, region, trailing);
        }
    }

    private static List<CstNode> RestoreLineCommentLineEnds(List<CstNode> children, CstNewlineKind newlineKind)
    {
        List<CstNode>? rebuilt = null;
        for (var i = 0; i < children.Count; i++)
        {
            var node = children[i];
            if (node is CstComment { IsLineComment: true })
            {
                var nextNonWs = i + 1;
                while (nextNonWs < children.Count && children[nextNonWs].IsWhitespace)
                {
                    nextNonWs++;
                }

                if (nextNonWs < children.Count && !children[nextNonWs].IsNewline)
                {
                    rebuilt ??= CopyPrefix(children, i);
                    rebuilt.Add(node);
                    rebuilt.Add(new CstNewline(newlineKind));
                    continue;
                }

                if (nextNonWs > i + 1)
                {
                    // drop horizontal whitespace between a line comment and its line break so reparsing preserves comment text
                    rebuilt ??= CopyPrefix(children, i);
                    rebuilt.Add(node);
                    i = nextNonWs - 1;
                    continue;
                }
            }

            rebuilt?.Add(node);
        }

        return rebuilt ?? children;
    }

    private static List<CstNode> CopyPrefix(List<CstNode> source, int count)
    {
        var copy = new List<CstNode>(source.Count + 4);
        for (var i = 0; i < count; i++)
        {
            copy.Add(source[i]);
        }
        return copy;
    }

    private static void AddRange(List<CstNode> output, CstNode[] region, SliceRange range)
    {
        for (var i = range.Start; i < range.End; i++)
        {
            output.Add(region[i]);
        }
    }

    private static void AddClonedWhitespaceRange(List<CstNode> output, CstNode[] region, SliceRange range)
    {
        for (var i = range.Start; i < range.End; i++)
        {
            if (region[i] is CstWhitespace ws && ws.Length > 0)
            {
                output.Add(new CstWhitespace(ws.ValueSlice));
            }
        }
    }
}
