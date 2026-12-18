// AeroScout addition (not part of upstream FPV Studio): the sound track of the Scanning-view
// recording. Alert sounds (beeps now, voice lines later) are placed at the moment they played.
using System.Diagnostics;

namespace Goggles3.Core;

/// <summary>A video sink that can also take a mono 16-bit sound track at <see cref="AudioCues.SampleRate"/>.</summary>
internal interface IAudioSink
{
    /// <param name="timestamp">Start, in 100 ns units from the start of the file (like the video).</param>
    void WriteAudio(short[] samples, int count, long timestamp, long duration);
}

/// <summary>
/// Sounds to put into a recording, each at the <see cref="Stopwatch"/> time it played. The recorder
/// asks for the samples of each stretch of video as it writes it, so sound and picture stay in step,
/// including across 5/10-minute file splits. Thread-safe: the UI adds, the recorder renders.
/// </summary>
public sealed class AudioCues
{
    public const int SampleRate = 48_000;
    private readonly record struct Cue(long Start, short[] Samples);
    private readonly List<Cue> cues = [];

    /// <summary>Adds a sound (mono, 16-bit, 48 kHz) that starts at <paramref name="start"/> (Stopwatch ticks; default now).</summary>
    public void Add(short[] samples, long? start = null)
    {
        if (samples.Length == 0) return;
        lock (cues) cues.Add(new Cue(start ?? Stopwatch.GetTimestamp(), samples));
    }

    /// <summary>Fills <paramref name="destination"/>[0..count) with the sound from Stopwatch time <paramref name="from"/> on (silence where nothing plays).</summary>
    public void Render(long from, short[] destination, int count)
    {
        Array.Clear(destination, 0, count);
        lock (cues)
        {
            for (int i = cues.Count - 1; i >= 0; i--)
            {
                var cue = cues[i];
                long offset = (long)Math.Round((cue.Start - from) * (double)SampleRate / Stopwatch.Frequency);
                if (offset + cue.Samples.Length <= 0) { cues.RemoveAt(i); continue; }   // already played out
                if (offset >= count) continue;                                            // later
                int target = (int)Math.Max(0, offset), source = (int)Math.Max(0, -offset);
                int length = Math.Min(count - target, cue.Samples.Length - source);
                for (int k = 0; k < length; k++)
                    destination[target + k] = (short)Math.Clamp(destination[target + k] + cue.Samples[source + k], short.MinValue, short.MaxValue);
            }
        }
    }
}
