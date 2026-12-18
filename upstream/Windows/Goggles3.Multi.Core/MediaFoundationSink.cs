using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static Goggles3.Core.MediaFoundation;

namespace Goggles3.Core;

[SupportedOSPlatform("windows")]
internal sealed class MediaFoundationSink : IVideoSink, IAudioSink
{
    private const int Width = FfmpegVideoSession.Width, Height = FfmpegVideoSession.Height;
    private readonly byte[] converted = new byte[Width * Height * 3 / 2];
    private IMFSinkWriter? writer;
    private int stream, audioStream = -1;
    private bool started, initialized;

    /// <summary>True when the file has a sound track (AeroScout: requested and accepted by Windows).</summary>
    public bool HasAudio => audioStream >= 0;

    internal MediaFoundationSink(string path, int fps, RecordingProfile profile, bool audio = false)
    {
        try
        {
            CoInitializeEx(0, 0); // COINIT_MULTITHREADED
            initialized = true;
            MFStartup(0x00020070, 0);
            started = true;
            // A GPU can run out of concurrent sessions during Multi: retry using the software transform
            // for the same codec. AeroScout: if the sound track cannot be set up, record without it
            // rather than not at all.
            (bool Hardware, bool Audio)[] attempts = audio
                ? [(true, true), (false, true), (true, false), (false, false)]
                : [(true, false), (false, false)];
            for (int i = 0; ; i++)
            {
                try { Configure(path, fps, profile, attempts[i].Hardware, attempts[i].Audio); break; }
                catch (Exception error) when (i < attempts.Length - 1 && error is COMException or ArgumentException or NotSupportedException)
                {
                    ReleaseWriter();
                    audioStream = -1;
                    File.Delete(path);
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void Configure(string path, int fps, RecordingProfile profile, bool hardware, bool audio = false)
    {
        MFCreateAttributes(out var options, 1);
        try
        {
            options.SetUInt32(EnableHardwareTransforms, hardware ? 1 : 0);
            MFCreateSinkWriterFromURL(path, 0, options, out writer);
        }
        finally { Marshal.ReleaseComObject(options); }

        MFCreateMediaType(out var output);
        try
        {
            bool hevc = profile.Codec == RecordingCodec.Hevc;
            var attributes = (IMFAttributes)output;
            SetVideoType(attributes, hevc ? Hevc : H264, fps);
            attributes.SetUInt32(AverageBitrate, profile.Mbps * 1_000_000);
            attributes.SetUInt32(VideoProfile, hevc ? 1 : 100); // HEVC Main / AVC High
            writer.AddStream(output, out stream);
        }
        finally { Marshal.ReleaseComObject(output); }

        MFCreateMediaType(out var input);
        try
        {
            var attributes = (IMFAttributes)input;
            SetVideoType(attributes, Nv12Format, fps);
            attributes.SetUInt32(DefaultStride, Width);
            writer.SetInputMediaType(stream, input, 0);
        }
        finally { Marshal.ReleaseComObject(input); }
        if (audio) AddAudioStream();
        writer.BeginWriting();
    }

    // AeroScout: mono 48 kHz 16-bit PCM in, AAC 96 kb/s out.
    private void AddAudioStream()
    {
        MFCreateMediaType(out var output);
        try
        {
            var attributes = (IMFAttributes)output;
            attributes.SetGuid(MajorType, Audio);
            attributes.SetGuid(Subtype, AacFormat);
            attributes.SetUInt32(AudioBitsPerSample, 16);
            attributes.SetUInt32(AudioSamplesPerSecond, AudioCues.SampleRate);
            attributes.SetUInt32(AudioChannels, 1);
            attributes.SetUInt32(AudioAverageBytesPerSecond, 12000);
            writer!.AddStream(output, out audioStream);
        }
        finally { Marshal.ReleaseComObject(output); }

        MFCreateMediaType(out var input);
        try
        {
            var attributes = (IMFAttributes)input;
            attributes.SetGuid(MajorType, Audio);
            attributes.SetGuid(Subtype, PcmFormat);
            attributes.SetUInt32(AudioBitsPerSample, 16);
            attributes.SetUInt32(AudioSamplesPerSecond, AudioCues.SampleRate);
            attributes.SetUInt32(AudioChannels, 1);
            attributes.SetUInt32(AudioBlockAlignment, 2);
            attributes.SetUInt32(AudioAverageBytesPerSecond, AudioCues.SampleRate * 2);
            attributes.SetUInt32(AllSamplesIndependent, 1);
            writer!.SetInputMediaType(audioStream, input, 0);
        }
        finally { Marshal.ReleaseComObject(input); }
    }

    public void WriteAudio(short[] samples, int count, long timestamp, long duration)
    {
        if (audioStream < 0 || count <= 0) return;
        int bytes = count * 2;
        MFCreateMemoryBuffer(bytes, out var buffer);
        try
        {
            buffer.Lock(out var address, out _, out _);
            try { Marshal.Copy(samples, 0, address, count); }
            finally { buffer.Unlock(); }
            buffer.SetCurrentLength(bytes);
            MFCreateSample(out var sample);
            try
            {
                sample.AddBuffer(buffer);
                sample.SetSampleTime(timestamp);
                sample.SetSampleDuration(duration);
                writer!.WriteSample(audioStream, sample);
            }
            finally { Marshal.ReleaseComObject(sample); }
        }
        finally { Marshal.ReleaseComObject(buffer); }
    }

    private static void SetVideoType(IMFAttributes attributes, Guid format, int fps)
    {
        attributes.SetGuid(MajorType, Video);
        attributes.SetGuid(Subtype, format);
        attributes.SetUInt64(FrameSize, ((long)Width << 32) | Height);
        attributes.SetUInt64(FrameRate, ((long)fps << 32) | 1);
        attributes.SetUInt64(PixelAspectRatio, (1L << 32) | 1);
        attributes.SetUInt32(Interlace, 2); // Progressive
        attributes.SetUInt32(Matrix, 1); // BT.709
        attributes.SetUInt32(Primaries, 2);
        attributes.SetUInt32(TransferFunction, 5);
        attributes.SetUInt32(NominalRange, 2); // 16…235
    }

    public void Write(byte[] pixels, long timestamp, long duration)
    {
        Nv12.Convert(pixels, converted, Width, Height);
        MFCreateMemoryBuffer(converted.Length, out var buffer);
        try
        {
            buffer.Lock(out var address, out _, out _);
            try { Marshal.Copy(converted, 0, address, converted.Length); }
            finally { buffer.Unlock(); }
            buffer.SetCurrentLength(converted.Length);

            MFCreateSample(out var sample);
            try
            {
                sample.AddBuffer(buffer);
                sample.SetSampleTime(timestamp);
                sample.SetSampleDuration(duration);
                writer!.WriteSample(stream, sample);
            }
            finally { Marshal.ReleaseComObject(sample); }
        }
        finally { Marshal.ReleaseComObject(buffer); }
    }

    public void Finish() => writer!.FinalizeFile();

    private void ReleaseWriter()
    {
        if (writer == null) return;
        Marshal.ReleaseComObject(writer);
        writer = null;
    }

    public void Dispose()
    {
        try
        {
            ReleaseWriter();
            if (started) { started = false; MFShutdown(); }
        }
        finally
        {
            if (initialized) { initialized = false; CoUninitialize(); }
        }
    }
}
