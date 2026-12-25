namespace MultiRegex;

/// <summary>Vectorscan could not compile the patterns.</summary>
public sealed class MultiRegexCompileException : ArgumentException
{
    internal MultiRegexCompileException(string message, int patternIndex) : base(message)
        => PatternIndex = patternIndex;

    /// <summary>Index of the failing pattern, or -1 if the error is not specific to one.</summary>
    public int PatternIndex { get; }
}
