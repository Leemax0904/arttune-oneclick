using NAudio.Wave;
namespace ArtTuneOneClick.Core.Audio;
/// <summary>Attenuation after capture/EQ/LEQ. Gain is shared by all channels of a frame.</summary>
public sealed class ListeningVolumeProvider(ISampleProvider source, Func<float> targetGain) : ISampleProvider
{
    private float gain;
    private int channel;
    public WaveFormat WaveFormat => source.WaveFormat;
    public static float FromPercent(double percent)
    {
        if (!double.IsFinite(percent) || percent < 0 || percent > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        return (float)(percent / 100);
    }
    public int Read(float[] buffer, int offset, int count)
    {
        int read = source.Read(buffer, offset, count);
        float target = targetGain();
        if (!float.IsFinite(target) || target < 0 || target > 1) throw new InvalidOperationException("聆听音量必须在 0～100%。");
        float step = 1f / Math.Max(1, WaveFormat.SampleRate * 0.005f);
        for (int i = 0; i < read; i++)
        {
            if (channel == 0) gain += Math.Clamp(target - gain, -step, step);
            buffer[offset + i] *= gain;
            channel = (channel + 1) % WaveFormat.Channels;
        }
        return read;
    }
}
