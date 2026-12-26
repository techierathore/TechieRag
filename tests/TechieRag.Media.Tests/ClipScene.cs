using TechieRag.Tests;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>The talking scene of 24 December and the speech check service, as the test settings name them.</summary>
internal sealed record ClipScene(string Picture1, string Picture2, string Voice, string Direction, string Line, string Language, double Seconds)
{
    /// <summary>The setting that holds the speech check service's address.</summary>
    public const string ServiceKey = "Live:SpeechCheckUrl";

    /// <summary>Reads the scene; call only after <see cref="SkipReason"/> gave none.</summary>
    public static ClipScene Read() => new(
        TestFolder.Full(Get("Picture1")),
        TestFolder.Full(Get("Picture2")),
        TestFolder.Full(Get("Voice")),
        Get("Direction"),
        Get("Line"),
        Get("Language"),
        double.Parse(Get("Seconds"), System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Gets why the scene cannot be used here, or <see langword="null"/> when it can.</summary>
    public static string? SkipReason()
    {
        foreach (var name in new[] { "Picture1", "Picture2", "Voice", "Direction", "Line", "Language", "Seconds" })
        {
            if (TestSettings.Get($"Live:ClipScene:{name}") is null)
            {
                return $"Set Live:ClipScene:{name} in tests/verify/testsettings.Local.json.";
            }
        }

        var missing = new[] { Get("Picture1"), Get("Picture2"), Get("Voice") }.Select(TestFolder.Full).FirstOrDefault(f => !File.Exists(f));
        return missing is not null ? $"The scene file does not exist: {missing}" : ServiceSkipReason();
    }

    /// <summary>Gets why the speech check service cannot be used, or <see langword="null"/> when it answers ready.</summary>
    public static string? ServiceSkipReason()
    {
        if (TestSettings.Get(ServiceKey) is not { } address)
        {
            return $"Set {ServiceKey} in tests/verify/testsettings.Local.json.";
        }

        try
        {
            using var speech = new SpeechCheckServiceSpeechToText(new Uri(address));
            return speech.IsReadyAsync().GetAwaiter().GetResult() ? null : "The speech check service is not ready.";
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return $"The speech check service does not answer: {exception.Message}";
        }
    }

    /// <summary>Opens the speech check service, ready.</summary>
    public static async Task<SpeechCheckServiceSpeechToText> OpenSpeechAsync()
    {
        var speech = new SpeechCheckServiceSpeechToText(new Uri(TestSettings.Get(ServiceKey)!));
        Assert.True(await speech.IsReadyAsync(), "The speech check service is not ready.");
        return speech;
    }

    private static string Get(string name) => TestSettings.Get($"Live:ClipScene:{name}")!;
}
