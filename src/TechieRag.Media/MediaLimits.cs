namespace TechieRag.Media;

/// <summary>A model's limits. A value of 0 means the limit does not apply.</summary>
public sealed record MediaLimits
{
    /// <summary>Gets the number width and height must be a multiple of.</summary>
    public int SizeMultiple { get; init; }

    /// <summary>Gets the fewest sampling or denoising steps.</summary>
    public int MinSteps { get; init; }

    /// <summary>Gets the longest clip in seconds.</summary>
    public double MaxSeconds { get; init; }

    /// <summary>Gets the most reference pictures.</summary>
    public int MaxPictures { get; init; }

    /// <summary>Gets the most voice samples.</summary>
    public int MaxVoices { get; init; }

    /// <summary>Gets the most reference files (pictures and voices together).</summary>
    public int MaxReferences { get; init; }

    /// <summary>Gets the shortest voice sample in seconds.</summary>
    public double MinVoiceSeconds { get; init; }

    /// <summary>Gets the longest voice sample in seconds.</summary>
    public double MaxVoiceSeconds { get; init; }

    /// <summary>Gets the longest all voice samples may be together, in seconds.</summary>
    public double MaxVoiceSecondsTogether { get; init; }
}
