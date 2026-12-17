using System.Diagnostics.CodeAnalysis;
#if NET8_0_OR_GREATER
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
#endif
using JsoncMorph.Internal;

namespace JsoncMorph;

/// <summary>
/// Trailing comma policy used by <see cref="CstRootNode.SetTrailingCommas"/>,
/// <see cref="CstObject.SetTrailingCommas"/>, and <see cref="CstArray.SetTrailingCommas"/>.
/// </summary>
public enum TrailingCommaMode
{
    /// <summary>Never include trailing commas.</summary>
    Never,
    /// <summary>Include trailing commas on multi-line objects and arrays.</summary>
    IfMultiline,
}

/// <summary>
/// Root node of a parsed JSONC document, containing at most one root value along with surrounding whitespace and comments.
/// </summary>
public sealed class CstRootNode : CstContainerNode
{
    internal CstRootNode()
    {
    }

    /// <summary>
    /// Parses JSONC text into a mutable <see cref="CstRootNode"/>.
    /// </summary>
    /// <param name="text">JSONC text to parse.</param>
    /// <param name="options">Optional parse options; defaults to <see cref="ParseOptions.Default"/> (standard JSONC).</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    /// <exception cref="JsoncParseException">The input is not valid under the specified <paramref name="options"/>.</exception>
    public static CstRootNode Parse(string text, ParseOptions? options = null)
    {
        if (text is null)
        {
            throw new ArgumentNullException(nameof(text));
        }

        return AstParser.ParseToCst(text, options ?? ParseOptions.Default);
    }

    /// <summary>
    /// Attempts to parse JSONC text using <see cref="ParseOptions.Default"/>.
    /// </summary>
    public static bool TryParse(string text, [NotNullWhen(true)] out CstRootNode? root) =>
        TryParse(text, null, out root, out _);

    /// <summary>
    /// Attempts to parse JSONC text using the specified <paramref name="options"/>.
    /// </summary>
    public static bool TryParse(string text, ParseOptions? options, [NotNullWhen(true)] out CstRootNode? root) =>
        TryParse(text, options, out root, out _);

    /// <summary>
    /// Attempts to parse JSONC text using the specified <paramref name="options"/>, returning any parse error.
    /// </summary>
    public static bool TryParse(
        string text,
        ParseOptions? options,
        [NotNullWhen(true)] out CstRootNode? root,
        [NotNullWhen(false)] out JsoncParseException? error)
    {
        if (text is null)
        {
            throw new ArgumentNullException(nameof(text));
        }

        try
        {
            root = AstParser.ParseToCst(text, options ?? ParseOptions.Default);
            error = null;
            return true;
        }
        catch (JsoncParseException ex)
        {
            root = null;
            error = ex;
            return false;
        }
    }

    /// <summary>
    /// Parses JSONC text directly to a <see cref="JsoncValue"/>, or returns <c>null</c> if the document contains no value.
    /// </summary>
    /// <param name="text">JSONC text to parse.</param>
    /// <param name="options">Optional parse options; defaults to <see cref="ParseOptions.Default"/> (standard JSONC).</param>
    public static JsoncValue? ParseToValue(string text, ParseOptions? options = null) =>
        Parse(text, options).ToValue();

#if NET8_0_OR_GREATER
    /// <summary>
    /// Parses JSONC text and deserializes the root value into an instance of <typeparamref name="T"/> using <see cref="JsonSerializer"/>.
    /// </summary>
    /// <param name="text">JSONC text to parse.</param>
    /// <param name="parseOptions">Optional JSONC parse options; defaults to <see cref="ParseOptions.Default"/>.</param>
    /// <param name="serializerOptions">Optional <see cref="JsonSerializerOptions"/> passed to <see cref="JsonSerializer"/>.</param>
    [RequiresUnreferencedCode("JSON serialization and deserialization might require types that cannot be statically analyzed. Use the overload that takes a JsonTypeInfo.")]
    [RequiresDynamicCode("JSON serialization and deserialization might require types that cannot be statically analyzed and might need runtime code generation. Use the overload that takes a JsonTypeInfo.")]
    public static T? Deserialize<T>(
        string text,
        ParseOptions? parseOptions = null,
        JsonSerializerOptions? serializerOptions = null) =>
        Parse(text, parseOptions).Deserialize<T>(serializerOptions);

    /// <summary>
    /// Parses JSONC text and deserializes the root value into an instance of <typeparamref name="T"/> using source-generated <see cref="JsonTypeInfo{T}"/> metadata (NativeAOT-compatible).
    /// </summary>
    /// <param name="text">JSONC text to parse.</param>
    /// <param name="jsonTypeInfo">Source-generated type metadata.</param>
    /// <param name="parseOptions">Optional JSONC parse options; defaults to <see cref="ParseOptions.Default"/>.</param>
    public static T? Deserialize<T>(
        string text,
        JsonTypeInfo<T> jsonTypeInfo,
        ParseOptions? parseOptions = null) =>
        Parse(text, parseOptions).Deserialize(jsonTypeInfo);
#endif

    /// <summary>
    /// Root JSON value node in the document, or <c>null</c> if the document is empty or contains only trivia.
    /// </summary>
    public CstNode? Value
    {
        get
        {
            for (var i = 0; i < _children.Count; i++)
            {
                if (!_children[i].IsTrivia)
                {
                    return _children[i];
                }
            }
            return null;
        }
    }

    /// <summary>
    /// Root value if it is a <see cref="CstObject"/>; otherwise <c>null</c>.
    /// </summary>
    public CstObject? ObjectValue => Value as CstObject;

    /// <summary>
    /// Root value if it is a <see cref="CstArray"/>; otherwise <c>null</c>.
    /// </summary>
    public CstArray? ArrayValue => Value as CstArray;

    /// <summary>
    /// Sets or replaces the root value of the document.
    /// </summary>
    public void SetValue(JsoncValue value)
    {
        var styleInfo = new StyleInfo(NewlineKind(), CstMutationHelpers.UsesTrailingCommas(this));
        var indents = CstMutationHelpers.ComputeIndents(this);

        int insertIndex;
        if (Value is { } existing)
        {
            insertIndex = existing.ChildIndex;
            existing.RemoveRaw();
        }
        else
        {
            var count = _children.Count;
            insertIndex = count > 0 && _children[count - 1].IsNewline ? count - 1 : count;
            if (insertIndex > 0 && _children[insertIndex - 1].IsComment)
            {
                // separate the inserted root value from a trailing comment on the preceding line
                RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
            }
            if (ChildAtIndex(insertIndex) is null)
            {
                // add a trailing newline when inserting into an empty/newline-less document
                RawInsertChild(ref insertIndex, new CstNewline(styleInfo.NewlineKind));
                insertIndex--;
            }
        }

        CstMutationHelpers.RawInsertValue(this, ref insertIndex, value ?? JsoncValue.Null, styleInfo, indents);
    }

    /// <summary>
    /// Returns the root object, creating one if the document has no root value, or <c>null</c> if the existing root value is not an object.
    /// </summary>
    public CstObject? ObjectValueOrCreate()
    {
        return Value switch
        {
            CstObject obj => obj,
            not null => null,
            null => SetAndGetEmptyObject(),
        };
    }

    /// <summary>
    /// Returns the root object, replacing the root value with an empty object if absent or not an object.
    /// </summary>
    public CstObject ObjectValueOrSet()
    {
        return Value is CstObject obj ? obj : SetAndGetEmptyObject();
    }

    /// <summary>
    /// Returns the root array, creating one if the document has no root value, or <c>null</c> if the existing root value is not an array.
    /// </summary>
    public CstArray? ArrayValueOrCreate()
    {
        return Value switch
        {
            CstArray arr => arr,
            not null => null,
            null => SetAndGetEmptyArray(),
        };
    }

    /// <summary>
    /// Returns the root array, replacing the root value with an empty array if absent or not an array.
    /// </summary>
    public CstArray ArrayValueOrSet()
    {
        return Value is CstArray arr ? arr : SetAndGetEmptyArray();
    }

    /// <summary>
    /// Detects the single-level indentation text used in this document, or <c>null</c> if it cannot be determined.
    /// </summary>
    public string? SingleIndentText()
    {
        var rootValue = Value;
        if (rootValue is null)
        {
            return null;
        }

        var nonTrivia = rootValue.ChildrenExcludeTriviaAndTokens();
        if (nonTrivia.Count == 0)
        {
            return null;
        }

        CstWhitespace? lastWhitespace = null;
        foreach (var prev in nonTrivia[0].PreviousSiblings())
        {
            if (prev is CstWhitespace ws)
            {
                lastWhitespace = ws;
            }
            else if (prev.IsNewline)
            {
                return lastWhitespace?.Value;
            }
            else
            {
                lastWhitespace = null;
            }
        }

        return null;
    }

    /// <summary>
    /// Detects the newline style used in this document, defaulting to <see cref="CstNewlineKind.LineFeed"/>.
    /// </summary>
    public CstNewlineKind NewlineKind()
    {
        var queue = new Queue<CstContainerNode>();
        queue.Enqueue(this);
        while (queue.Count > 0)
        {
            var container = queue.Dequeue();
            for (var i = 0; i < container._children.Count; i++)
            {
                var child = container._children[i];
                if (child is CstContainerNode childContainer)
                {
                    queue.Enqueue(childContainer);
                }
                else if (child is CstNewline newline)
                {
                    return newline.Kind;
                }
            }
        }

        return CstNewlineKind.LineFeed;
    }

    /// <summary>
    /// Updates trailing commas recursively on the root value according to <paramref name="mode"/>.
    /// </summary>
    public void SetTrailingCommas(TrailingCommaMode mode)
    {
        switch (Value)
        {
            case CstObject obj:
                obj.SetTrailingCommas(mode);
                break;
            case CstArray arr:
                arr.SetTrailingCommas(mode);
                break;
        }
    }

    /// <summary>
    /// Removes all children from the root node, making the document empty.
    /// </summary>
    public void ClearChildren()
    {
        for (var i = 0; i < _children.Count; i++)
        {
            _children[i].Parent = null;
            _children[i].ChildIndex = -1;
        }
        _children.Clear();
    }

    /// <inheritdoc />
    public override void Remove() => ClearChildren();

    private CstObject SetAndGetEmptyObject()
    {
        SetValue(new JsoncObject());
        return ObjectValue!;
    }

    private CstArray SetAndGetEmptyArray()
    {
        SetValue(new JsoncArray());
        return ArrayValue!;
    }
}
