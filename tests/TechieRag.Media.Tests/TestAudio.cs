namespace TechieRag.Media.Tests;

/// <summary>Synthesised 16 kHz sounds for the offline tests, written as mono 16-bit WAV.</summary>
internal static class TestAudio
{
    /// <summary>The fixtures' sample rate.</summary>
    public const int Rate = 16000;

    /// <summary>Makes silence of a length.</summary>
    public static float[] Silence(double seconds) => new float[(int)(Rate * seconds)];

    /// <summary>Makes one steady tone, the made sound that must never pass as a voice.</summary>
    public static float[] Tone(double seconds, double hertz, double amplitude)
    {
        var samples = new float[(int)(Rate * seconds)];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = (float)(amplitude * Math.Sin(2 * Math.PI * hertz * i / Rate));
        }

        return samples;
    }

    /// <summary>Makes a speech-like burst: harmonics of a pitch that glides, which no steady tone does.</summary>
    public static float[] Burst(double seconds, double startPitch, double amplitude = 0.3)
    {
        var samples = new float[(int)(Rate * seconds)];
        var phase = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            var at = (double)i / samples.Length;
            phase += 2 * Math.PI * startPitch * (1 + (0.6 * at)) / Rate;
            var envelope = Math.Min(1, Math.Min(at, 1 - at) * 12);
            samples[i] = (float)(amplitude * envelope * (Math.Sin(phase) + (0.5 * Math.Sin(2 * phase)) + (0.3 * Math.Sin(3 * phase))) / 1.8);
        }

        return samples;
    }

    /// <summary>Joins parts end to end.</summary>
    public static float[] Join(params float[][] parts) => parts.SelectMany(p => p).ToArray();

    /// <summary>Writes samples as a mono 16-bit WAV file.</summary>
    public static string Write(string path, float[] samples, int rate = Rate)
    {
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples.Length * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples.Length * 2);
        foreach (var sample in samples)
        {
            writer.Write((short)(Math.Clamp(sample, -1f, 1f) * short.MaxValue));
        }

        return path;
    }

    /// <summary>Writes a voice-sample stand-in of a length, for the input checks that only measure it.</summary>
    public static string WriteVoice(string path, double seconds) => Write(path, Burst(seconds, 150));
}
