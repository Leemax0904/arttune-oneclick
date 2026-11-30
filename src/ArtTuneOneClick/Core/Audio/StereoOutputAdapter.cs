using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace ArtTuneOneClick.Core.Audio;

/// <summary>Keep binaural L/R in the front pair of a shared-mode headset; all other channels are silent.</summary>
public sealed class StereoOutputAdapter : ISampleProvider
{
    private readonly ISampleProvider source;
    private float[] input = [];
    private float? carry;
    public WaveFormat WaveFormat { get; }
    public StereoOutputAdapter(ISampleProvider source, int channels)
    {
        if (source.WaveFormat.Channels != 2) throw new ArgumentException("转发源必须为双声道。");
        Validate(channels, source.WaveFormat.SampleRate);
        this.source = source; WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(source.WaveFormat.SampleRate, channels);
    }
    public static void Validate(int channels, int sampleRate)
    {
        if (channels is < 1 or > 32 || sampleRate is < 8000 or > 384000) throw new InvalidOperationException($"输出设备共享格式无效（{channels} 声道 / {sampleRate} Hz），请在 Windows 声音设置中检查此设备。");
    }
    public int Read(float[] buffer, int offset, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset); ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (offset > buffer.Length - count) throw new ArgumentException("输出缓冲范围无效。");
        int frames = count / WaveFormat.Channels;
        if (frames == 0) return 0;
        if (input.Length < frames * 2) input = new float[frames * 2];
        int filled = 0;
        if (carry is { } sample) { input[filled++] = sample; carry = null; }
        while (filled < frames * 2)
        {
            int read = source.Read(input, filled, frames * 2 - filled);
            if (read == 0) break;
            filled += read;
        }
        int complete = filled / 2;
        if (filled % 2 != 0) carry = input[filled - 1];
        int samples = complete * WaveFormat.Channels;
        Array.Clear(buffer, offset, samples);
        for (int frame = 0; frame < complete; frame++)
        {
            int target = offset + frame * WaveFormat.Channels;
            buffer[target] = WaveFormat.Channels == 1 ? (input[2 * frame] + input[2 * frame + 1]) * 0.5f : input[2 * frame];
            if (WaveFormat.Channels > 1) buffer[target + 1] = input[2 * frame + 1];
        }
        return samples;
    }
}

/// <summary>NAudio sample providers use plain float; WASAPI gets the actual device speaker mask.</summary>
public sealed class SharedOutputWaveProvider : IWaveProvider
{
    private readonly SampleToWaveProvider source;
    public WaveFormat WaveFormat { get; }
    public SharedOutputWaveProvider(ISampleProvider samples, WaveFormat mix)
    {
        if (samples.WaveFormat.Channels != mix.Channels || samples.WaveFormat.SampleRate != mix.SampleRate) throw new ArgumentException("转发格式与输出设备不一致。");
        source = new(samples);
        if (mix.Encoding == WaveFormatEncoding.Extensible)
        {
            var target = WaveFormat.MarshalToPtr(new WaveFormatExtensible(mix.SampleRate, 32, mix.Channels));
            var original = WaveFormat.MarshalToPtr(mix);
            try
            {
                int mask = Marshal.ReadInt32(original, 20);
                if (mix.Channels > 1 && mask != 0 && (mask & 3) != 3) throw new InvalidOperationException("此输出布局不包含前置左右声道，请改用立体声或常规 5.1 / 7.1 输出。");
                Marshal.WriteInt32(target, 20, mask); WaveFormat = WaveFormat.MarshalFromPtr(target);
            }
            finally { Marshal.FreeHGlobal(target); Marshal.FreeHGlobal(original); }
        }
        else WaveFormat = samples.WaveFormat;
    }
    public int Read(byte[] buffer, int offset, int count) => source.Read(buffer, offset, count);
}
