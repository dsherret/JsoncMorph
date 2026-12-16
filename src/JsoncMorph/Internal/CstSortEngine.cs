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
}

internal struct SortableGroup
{
    public int Index;
    public bool StartsGroup;
    public SliceRange Leading;
    public CstNode Element;
    public SliceRange Trailing;
    public int? Comma;
}

internal readonly struct Separator
{
    public Separator(SliceRange before, SliceRange indent)
    {
        Before = before;
        Indent = indent;
    }

    public SliceRange Before { get; }
    public SliceRange Indent { get; }
}

internal static class CstSortEngine
{
    public static int BlankLineHeaderRule(CstNode element, IReadOnlyList<CstComment> comments) =>
        element.HasBlankLineBefore() ? comments.Count : 0;

    public static void SortContainer(
        CstContainerNode container,
        Func<CstNode, IReadOnlyList<CstComment>, int>? headerRule,
        bool withinGroups,
        Action<List<SortableGroup>> sortChunk)
    {
        var children = container.Children;
        if (children.Count < 2 || !children[0].IsToken || !children[children.Count - 1].IsToken)
        {
            return;
        }

        var regionLen = children.Count - 2;
        var region = new CstNode[regionLen];
        for (var i = 0; i < regionLen; i++)
        {
            region[i] = children[i + 1];
        }

        var separators = new List<Separator>();
        var groups = new List<SortableGroup>();
        var index = 0;
        SliceRange tail;
        while (true)
        {
            var runStart = index;
            while (index < region.Length && !IsSortableElement(region[index]))
            {
                index++;
            }

            if (index == region.Length)
            {
                tail = new SliceRange(runStart, region.Length);
                break;
            }

            var run = new SliceRange(runStart, index);
            var startsGroup = CstMutationHelpers.HasBlankLine(EnumerateRange(region, run));
            var (separator, leading) = SplitSeparator(region, run, region[index], startsGroup, withinGroups, headerRule);
            separators.Add(separator);

            var trailingEnd = FindTrailingRunEnd(region, index + 1);
            var trailing = new SliceRange(index + 1, trailingEnd);
            int? comma = null;
            for (var t = trailing.Start; t < trailing.End; t++)
            {
                if (region[t].IsComma)
                {
                    comma = t;
                    break;
                }
            }

            groups.Add(new SortableGroup
            {
                Index = groups.Count,
                StartsGroup = startsGroup,
                Leading = leading,
                Element = region[index],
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
        if (!IsUnchanged(container, children))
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
        first.Leading = new SliceRange(
            first.Leading.Start + LeadingBlankLineLen(region, first.Leading),
            first.Leading.End);
        groups[0] = first;

        var lastIndex = groups.Count - 1;
        var newChildren = new List<CstNode>(children.Count);
        newChildren.Add(children[0]);
        for (var pos = 0; pos < groups.Count; pos++)
        {
            var sep = separators[pos];
            var grp = groups[pos];
            AddRange(newChildren, region, sep.Before);
            AddRange(newChildren, region, grp.Leading);
            AddRange(newChildren, region, sep.Indent);
            newChildren.Add(grp.Element);
            var wantsComma = pos < lastIndex || endsWithComma;
            PushTrailing(newChildren, region, grp.Trailing, grp.Comma, wantsComma);
        }
        AddRange(newChildren, region, tail);
        newChildren.Add(children[children.Count - 1]);

        var newlineKind = container.RootNode?.NewlineKind() ?? CstNewlineKind.LineFeed;
        RestoreLineCommentLineEnds(newChildren, newlineKind);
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

    private static (Separator, SliceRange) SplitSeparator(
        CstNode[] region,
        SliceRange run,
        CstNode element,
        bool startsGroup,
        bool withinGroups,
        Func<CstNode, IReadOnlyList<CstComment>, int>? headerRule)
    {
        var newlineOffset = -1;
        for (var i = run.Start; i < run.End; i++)
        {
            if (region[i].IsNewline)
            {
                newlineOffset = i - run.Start;
                break;
            }
        }

        if (newlineOffset < 0)
        {
            var beforeLen = 0;
            while (run.Start + beforeLen < run.End && region[run.Start + beforeLen].IsWhitespace)
            {
                beforeLen++;
            }
            return (
                new Separator(
                    new SliceRange(run.Start, run.Start + beforeLen),
                    new SliceRange(run.End, run.End)),
                new SliceRange(run.Start + beforeLen, run.End));
        }

        var afterNewline = run.Start + newlineOffset + 1;
        var indentStart = run.End;
        while (indentStart > afterNewline && region[indentStart - 1].IsWhitespace)
        {
            indentStart--;
        }

        var leadingRange = new SliceRange(afterNewline, indentStart);
        var headerLen = startsGroup && withinGroups
            ? leadingRange.End - leadingRange.Start
            : ComputeHeaderLen(region, leadingRange, element, headerRule);

        var leadingStart = afterNewline + headerLen;
        return (
            new Separator(
                new SliceRange(run.Start, leadingStart),
                new SliceRange(indentStart, run.End)),
            new SliceRange(leadingStart, indentStart));
    }

    private static int ComputeHeaderLen(
        CstNode[] region,
        SliceRange leading,
        CstNode element,
        Func<CstNode, IReadOnlyList<CstComment>, int>? headerRule)
    {
        if (headerRule is null)
        {
            return 0;
        }

        var comments = new List<CstComment>();
        for (var i = leading.Start; i < leading.End; i++)
        {
            if (region[i] is CstComment comment)
            {
                comments.Add(comment);
            }
        }

        var pinned = headerRule(element, comments);
        if (pinned >= comments.Count)
        {
            return leading.End - leading.Start;
        }

        var blankLines = LeadingBlankLineLen(region, leading);
        if (pinned <= 0)
        {
            return blankLines;
        }

        var commentCount = 0;
        var firstTravelling = leading.End;
        for (var i = leading.Start; i < leading.End; i++)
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
        while (split > leading.Start && !region[split - 1].IsNewline)
        {
            split--;
        }

        return Math.Max(split - leading.Start, blankLines);
    }

    private static int FindTrailingRunEnd(CstNode[] region, int start)
    {
        var end = start;
        for (var i = start; i < region.Length; i++)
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

        if (RestOfLineIsTrivia(region, end))
        {
            for (var i = end; i < region.Length; i++)
            {
                if (region[i].IsNewline)
                {
                    break;
                }
                if (region[i].IsComment)
                {
                    end = i + 1;
                }
            }
        }

        return end;
    }

    private static bool RestOfLineIsTrivia(CstNode[] region, int start)
    {
        for (var i = start; i < region.Length; i++)
        {
            if (region[i].IsNewline)
            {
                return true;
            }
            if (!region[i].IsWhitespace && !region[i].IsComment)
            {
                return false;
            }
        }
        return true;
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
            var end = commaIdx > trailing.Start && region[commaIdx - 1].IsWhitespace
                ? commaIdx - 1
                : commaIdx;
            AddRange(output, region, new SliceRange(trailing.Start, end));
            AddRange(output, region, new SliceRange(commaIdx + 1, trailing.End));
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

    private static void RestoreLineCommentLineEnds(List<CstNode> children, CstNewlineKind newlineKind)
    {
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i] is CstComment { IsLineComment: true })
            {
                var nextIdx = i + 1;
                while (nextIdx < children.Count && children[nextIdx].IsWhitespace)
                {
                    nextIdx++;
                }

                if (nextIdx < children.Count && !children[nextIdx].IsNewline)
                {
                    children.Insert(i + 1, new CstNewline(newlineKind));
                }
            }
        }
    }

    private static void AddRange(List<CstNode> output, CstNode[] region, SliceRange range)
    {
        for (var i = range.Start; i < range.End; i++)
        {
            output.Add(region[i]);
        }
    }

    private static IEnumerable<CstNode> EnumerateRange(CstNode[] region, SliceRange range)
    {
        for (var i = range.Start; i < range.End; i++)
        {
            yield return region[i];
        }
    }
}
