namespace JsoncMorph;

/// <summary>
/// Represents a half-open character range [<see cref="Start"/>, <see cref="End"/>) in a source string.
/// </summary>
public readonly struct TextSpan : IEquatable<TextSpan>
{
    /// <summary>
    /// Creates a new <see cref="TextSpan"/>.
    /// </summary>
    /// <param name="start">Zero-based start character index.</param>
    /// <param name="end">Zero-based exclusive end character index.</param>
    public TextSpan(int start, int end)
    {
        Start = start;
        End = end;
    }

    /// <summary>
    /// Zero-based inclusive start character index.
    /// </summary>
    public int Start { get; }

    /// <summary>
    /// Zero-based exclusive end character index.
    /// </summary>
    public int End { get; }

    /// <summary>
    /// Number of UTF-16 code units covered by this span, saturated to <c>0</c> when <see cref="End"/> is before <see cref="Start"/> and to <see cref="int.MaxValue"/> on overflow.
    /// </summary>
    public int Length
    {
        get
        {
            if (End <= Start)
            {
                return 0;
            }

            var diff = (long)End - Start;
            return diff > int.MaxValue ? int.MaxValue : (int)diff;
        }
    }

    /// <inheritdoc />
    public bool Equals(TextSpan other) => Start == other.Start && End == other.End;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is TextSpan other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => unchecked((Start * 397) ^ End);

    /// <inheritdoc />
    public override string ToString() => $"[{Start}..{End})";

    /// <summary>
    /// Determines whether two spans are equal.
    /// </summary>
    public static bool operator ==(TextSpan left, TextSpan right) => left.Equals(right);

    /// <summary>
    /// Determines whether two spans are not equal.
    /// </summary>
    public static bool operator !=(TextSpan left, TextSpan right) => !left.Equals(right);
}
