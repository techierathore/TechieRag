namespace TechieRag.Media;

/// <summary>Thrown when a native engine refuses or fails a generation; the message is the engine's.</summary>
public sealed class MediaGenerationException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What failed.</param>
    public MediaGenerationException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What failed.</param>
    /// <param name="innerException">The cause.</param>
    public MediaGenerationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
