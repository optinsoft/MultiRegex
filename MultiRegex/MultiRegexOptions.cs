namespace MultiRegex;

/// <summary>Options applied to every pattern of a set.</summary>
[Flags]
public enum MultiRegexOptions
{
    /// <summary>No options.</summary>
    None = 0,
    /// <summary>Case-insensitive matching.</summary>
    IgnoreCase = 1,
    /// <summary>'.' also matches a new line.</summary>
    DotAll = 2,
    /// <summary>'^' and '$' match at line boundaries.</summary>
    Multiline = 4,
    /// <summary>
    /// Approximate unsupported constructs. Matches may include false positives
    /// and must be confirmed with another regex engine.
    /// </summary>
    Prefilter = 128,
}
