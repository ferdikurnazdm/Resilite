namespace Resilite;

/// <summary>
/// Specifies the jitter algorithm applied to retry delays.
/// </summary>
public enum JitterMode
{
    /// <summary>
    /// No jitter is applied to the retry delay.
    /// </summary>
    None = 0,

    /// <summary>
    /// Applies jitter while preserving half of the calculated delay.
    /// </summary>
    Equal = 1,

    /// <summary>
    /// Randomizes the retry delay across the full calculated range.
    /// </summary>
    Full = 2
}