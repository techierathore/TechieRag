namespace TechieRag.Media;

/// <summary>What a media model makes.</summary>
public enum MediaModelKind
{
    /// <summary>A picture from a line of text, run by stable-diffusion.cpp.</summary>
    Picture,

    /// <summary>A video with sound from a line, pictures and voice samples, run by the H3 engine.</summary>
    TalkingVideo,
}
