namespace TechieRag.Media;

/// <summary>What a generator's file holds.</summary>
[Flags]
public enum MediaOutputs
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A still picture.</summary>
    Picture = 1,

    /// <summary>Moving pictures.</summary>
    Video = 2,

    /// <summary>A sound track.</summary>
    Sound = 4,
}
