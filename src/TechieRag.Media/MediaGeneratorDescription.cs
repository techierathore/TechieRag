namespace TechieRag.Media;

/// <summary>What a generator says about its model (REQ-RAG-185).</summary>
/// <param name="Route">The route the factory knows the model by, for example <c>sd-turbo</c>.</param>
/// <param name="Inputs">The <see cref="MediaInput"/> types the generator takes.</param>
/// <param name="Outputs">What the made file holds: picture, video, sound.</param>
/// <param name="Limits">The limits an input is checked against before anything is downloaded.</param>
/// <param name="Platform">The platform the generator runs on.</param>
/// <param name="Files">The model's files, each with its source repository and revision.</param>
/// <param name="Engine">The engine that runs the model.</param>
public sealed record MediaGeneratorDescription(
    string Route,
    IReadOnlyList<Type> Inputs,
    MediaOutputs Outputs,
    MediaLimits Limits,
    string Platform,
    IReadOnlyList<MediaModelFile> Files,
    MediaEngine Engine);
