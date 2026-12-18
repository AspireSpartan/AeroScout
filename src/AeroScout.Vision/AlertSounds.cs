namespace AeroScout.Vision;

/// <summary>
/// Alert sounds as samples (mono, 16-bit, 48 kHz), so the same sound that plays on the laptop can be
/// put into the Scanning-view recording. The person beep is made here; voice lines are loaded from
/// WAV files (see <see cref="LoadWav"/>).
/// </summary>
public static class AlertSounds
{
    public const int SampleRate = 48_000;

    /// <summary>Two short rising tones (1100 Hz 140 ms, then 1600 Hz 200 ms), like the beep on the laptop.</summary>
    public static short[] PersonFound()
    {
        var first = Tone(1100, 0.140);
        var second = Tone(1600, 0.200);
        var result = new short[first.Length + second.Length];
        first.CopyTo(result, 0); second.CopyTo(result, first.Length);
        return result;
    }

    /// <summary>A sine tone at 50% volume with 5 ms fades, so it does not click.</summary>
    public static short[] Tone(double hertz, double seconds, double volume = 0.5)
    {
        int count = (int)Math.Round(seconds * SampleRate), fade = SampleRate * 5 / 1000;
        var samples = new short[count];
        for (int i = 0; i < count; i++)
        {
            double envelope = Math.Min(1, Math.Min(i, count - 1 - i) / (double)fade);
            samples[i] = (short)Math.Round(Math.Sin(2 * Math.PI * hertz * i / SampleRate) * volume * envelope * short.MaxValue);
        }
        return samples;
    }

    /// <summary>
    /// Reads a PCM WAV file (8, 16, 24 or 32-bit integer, or 32-bit float; any rate; mono or stereo)
    /// and returns it as mono 16-bit at 48 kHz.
    /// </summary>
    public static short[] LoadWav(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        if (new string(reader.ReadChars(4)) != "RIFF") throw new InvalidDataException("Not a WAV file (no RIFF header).");
        reader.ReadInt32();
        if (new string(reader.ReadChars(4)) != "WAVE") throw new InvalidDataException("Not a WAV file (no WAVE tag).");
        int format = 0, channels = 0, rate = 0, bits = 0;
        byte[]? data = null;
        while (stream.Position + 8 <= stream.Length)
        {
            string id = new(reader.ReadChars(4));
            int size = reader.ReadInt32();
            long next = stream.Position + size + (size & 1);
            if (id == "fmt ")
            {
                format = reader.ReadInt16(); channels = reader.ReadInt16(); rate = reader.ReadInt32();
                reader.ReadInt32(); reader.ReadInt16(); bits = reader.ReadInt16();
                if (format == 0xFFFE && size >= 40) { reader.ReadInt16(); reader.ReadInt16(); reader.ReadInt32(); format = reader.ReadInt16(); }
            }
            else if (id == "data") { data = reader.ReadBytes(size); }
            if (data != null && format != 0) break;
            stream.Position = Math.Min(next, stream.Length);
        }
        if (data == null || channels <= 0 || rate <= 0) throw new InvalidDataException("The WAV file has no sound data.");
        if (!(format == 1 && bits is 8 or 16 or 24 or 32) && !(format == 3 && bits == 32))
            throw new InvalidDataException($"Unsupported WAV format {format} / {bits}-bit. Save it as 16-bit PCM.");

        int bytes = bits / 8, frames = data.Length / (bytes * channels);
        var mono = new float[frames];
        for (int f = 0; f < frames; f++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++)
            {
                int at = (f * channels + c) * bytes;
                sum += (format, bits) switch
                {
                    (3, 32) => BitConverter.ToSingle(data, at),
                    (_, 8) => (data[at] - 128) / 128.0,
                    (_, 16) => BitConverter.ToInt16(data, at) / 32768.0,
                    (_, 24) => ((data[at] | data[at + 1] << 8 | data[at + 2] << 16) << 8 >> 8) / 8388608.0,
                    _ => BitConverter.ToInt32(data, at) / 2147483648.0,
                };
            }
            mono[f] = (float)(sum / channels);
        }
        // Linear resampling to 48 kHz (good enough for speech and alert sounds).
        int outCount = (int)((long)frames * SampleRate / rate);
        var result = new short[outCount];
        for (int i = 0; i < outCount; i++)
        {
            double position = (double)i * rate / SampleRate;
            int left = (int)position; double t = position - left;
            float a = mono[Math.Min(left, frames - 1)], b = mono[Math.Min(left + 1, frames - 1)];
            result[i] = (short)Math.Clamp(Math.Round((a + (b - a) * t) * 32767), short.MinValue, short.MaxValue);
        }
        return result;
    }
}
