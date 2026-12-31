using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using TechieRag.Media.Interop;

namespace TechieRag.Media.Tests;

/// <summary>
/// The check of a clip's sound that is apart from its words (REQ-RAG-191): steady tones and music outside the words,
/// and a tone held under them.
/// </summary>
internal static class ClipSound
{
    private const int Rate = 16000;
    private const int Size = 1024;
    private const int Hop = 512;
    private const double QuietFloorDecibels = -50;
    private const double TonalShare = 0.7;
    private const double PeakShare = 0.1;
    private const double WordMarginSeconds = 0.15;
    private const double OutsideSeconds = 0.4;
    private const double UnderSeconds = 1.0;

    /// <summary>Writes a file's sound as a 16 kHz mono WAV, the form the speech check and the analysis read.</summary>
    public static void Extract(string source, string wav)
    {
        var start = new ProcessStartInfo(NativeEnvironment.FindProgram("H3_FFMPEG", "ffmpeg")) { RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "-v", "error", "-nostdin", "-y", "-i", source, "-vn", "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", wav })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidDataException($"No sound could be read from {source}: {error}");
        }
    }

    /// <summary>Reads the samples of a WAV that <see cref="Extract"/> wrote.</summary>
    public static float[] Read(string wav)
    {
        var bytes = File.ReadAllBytes(wav);
        var at = 12;
        while (at + 8 <= bytes.Length)
        {
            var length = BitConverter.ToInt32(bytes, at + 4);
            if (System.Text.Encoding.ASCII.GetString(bytes, at, 4) == "data")
            {
                var samples = new float[Math.Min(length, bytes.Length - at - 8) / 2];
                for (var i = 0; i < samples.Length; i++)
                {
                    samples[i] = BitConverter.ToInt16(bytes, at + 8 + (i * 2)) / 32768f;
                }

                return samples;
            }

            at += 8 + length + (length % 2);
        }

        throw new InvalidDataException($"No data block in {wav}.");
    }

    /// <summary>Finds sound that was not asked for.</summary>
    /// <param name="samples">The clip's sound, 16 kHz mono.</param>
    /// <param name="words">When each word is spoken; <see langword="null"/> when a time is missing, so only held tones can be judged.</param>
    /// <returns>One line per finding; empty when there is none.</returns>
    public static List<string> Unwanted(float[] samples, IReadOnlyList<(double Start, double End)>? words)
    {
        var frames = Frames(samples);
        var findings = new List<string>();
        if (words is not null)
        {
            Runs(
                frames,
                f => f.Loud && f.Concentration >= TonalShare
                    && !words.Any(w => f.Time >= w.Start - WordMarginSeconds && f.Time <= w.End + WordMarginSeconds),
                OutsideSeconds,
                (from, to, run) => findings.Add(Describe(from, to, run)));
        }

        // A spoken sound moves its pitch; one frequency held for a second is a tone or music under the words.
        var held = new HashSet<string>();
        foreach (var bin in frames.SelectMany(f => f.Peaks).Distinct().Order().ToList())
        {
            Runs(
                frames,
                f => f.Loud && f.Peaks.Any(p => Math.Abs(p - bin) <= 1),
                UnderSeconds,
                (from, to, _) =>
                {
                    var span = $"held tone, possible music, {Seconds(from)} to {Seconds(to)} s";
                    if (held.Add(span))
                    {
                        findings.Add($"{span} at about {bin * Rate / Size} Hz");
                    }
                });
        }

        return findings;
    }

    private static string Describe(double from, double to, List<Frame> run)
    {
        var bin = run.SelectMany(f => f.Peaks.Take(1)).GroupBy(p => p).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        var level = run.Max(f => f.Decibels).ToString("0", CultureInfo.InvariantCulture);
        return $"tone or music outside the words, {Seconds(from)} to {Seconds(to)} s, strongest near {bin * Rate / Size} Hz, up to {level} dB";
    }

    private static string Seconds(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static void Runs(IReadOnlyList<Frame> frames, Func<Frame, bool> test, double atLeast, Action<double, double, List<Frame>> found)
    {
        var run = new List<Frame>();
        var gap = 0;
        for (var index = 0; index <= frames.Count; index++)
        {
            var last = index == frames.Count;
            if (!last && test(frames[index]))
            {
                run.Add(frames[index]);
                gap = 0;
                continue;
            }

            // One frame that drops out does not end a run.
            if (!last && run.Count > 0 && ++gap <= 1)
            {
                continue;
            }

            if (run.Count > 0)
            {
                var from = run[0].Time - ((double)Hop / Rate / 2);
                var to = run[^1].Time + ((double)Hop / Rate / 2);
                if (to - from >= atLeast)
                {
                    found(from, to, run);
                }
            }

            run = [];
            gap = 0;
        }
    }

    private static List<Frame> Frames(float[] samples)
    {
        var frames = new List<Frame>();
        for (var start = 0; start + Size <= samples.Length; start += Hop)
        {
            var spectrum = new Complex[Size];
            var energy = 0.0;
            for (var i = 0; i < Size; i++)
            {
                var sample = samples[start + i];
                energy += sample * sample;
                spectrum[i] = sample * (0.5 - (0.5 * Math.Cos(2 * Math.PI * i / Size)));
            }

            var decibels = 10 * Math.Log10((energy / Size) + 1e-20);
            var time = (start + (Size / 2.0)) / Rate;
            if (decibels < QuietFloorDecibels)
            {
                frames.Add(new Frame(time, decibels, 0, []));
                continue;
            }

            Transform(spectrum);
            var power = new double[Size / 2];
            for (var i = 1; i < power.Length; i++)
            {
                power[i] = (spectrum[i].Real * spectrum[i].Real) + (spectrum[i].Imaginary * spectrum[i].Imaginary);
            }

            var total = power.Sum() + 1e-20;
            var top = Enumerable.Range(2, (Size / 2) - 4)
                .Where(k => power[k] >= power[k - 1] && power[k] >= power[k + 1])
                .OrderByDescending(k => power[k])
                .Take(4)
                .Select(k => (Bin: k, Share: (power[k - 1] + power[k] + power[k + 1]) / total))
                .ToList();
            frames.Add(new Frame(time, decibels, top.Sum(p => p.Share), top.Where(p => p.Share >= PeakShare).Select(p => p.Bin).ToList()));
        }

        return frames;
    }

    private static void Transform(Complex[] values)
    {
        for (int i = 1, j = 0; i < values.Length; i++)
        {
            var bit = values.Length >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }

            j |= bit;
            if (i < j)
            {
                (values[i], values[j]) = (values[j], values[i]);
            }
        }

        for (var length = 2; length <= values.Length; length <<= 1)
        {
            var step = Complex.FromPolarCoordinates(1, -2 * Math.PI / length);
            for (var i = 0; i < values.Length; i += length)
            {
                var twiddle = Complex.One;
                for (var k = 0; k < length / 2; k++)
                {
                    var even = values[i + k];
                    var odd = values[i + k + (length / 2)] * twiddle;
                    values[i + k] = even + odd;
                    values[i + k + (length / 2)] = even - odd;
                    twiddle *= step;
                }
            }
        }
    }

    private sealed record Frame(double Time, double Decibels, double Concentration, List<int> Peaks)
    {
        public bool Loud => Decibels >= QuietFloorDecibels;
    }
}
