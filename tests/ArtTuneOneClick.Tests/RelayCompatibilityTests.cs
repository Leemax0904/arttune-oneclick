using System.Runtime.InteropServices;
using ArtTuneOneClick.Core.Audio;
using NAudio.Wave;
using Xunit;
namespace ArtTuneOneClick.Tests;

public sealed class RelayCompatibilityTests
{
    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(6)] [InlineData(8)] [InlineData(16)] [InlineData(32)]
    public void StereoRemainsInFrontPairWithAllOtherSpeakersSilent(int channels)
    {
        var adapter = new StereoOutputAdapter(new Samples([0.6f, -0.2f, -0.4f, 0.8f]), channels);
        var output = Enumerable.Repeat(99f, 2 * channels + 4).ToArray();
        Assert.Equal(2 * channels, adapter.Read(output, 2, 2 * channels));
        Assert.Equal(99f, output[0]); Assert.Equal(99f, output[^1]);
        Assert.Equal(channels == 1 ? 0.2f : 0.6f, output[2], 5);
        Assert.Equal(channels == 1 ? 0.2f : -0.4f, output[2 + channels], 5);
        if (channels > 1) { Assert.Equal(-0.2f, output[3]); Assert.Equal(0.8f, output[3 + channels]); }
        for (int frame = 0; frame < 2; frame++) for (int channel = 2; channel < channels; channel++) Assert.Equal(0, output[2 + frame * channels + channel]);
        Assert.Equal(0, adapter.Read(output, 0, channels));
    }
    [Fact] public void OddSourceReadsAndNonAlignedOutputRequestsPreserveChannelPairs()
    {
        var source = new Samples([1, 2, 3, 4, 5, 6], maxRead: 3);
        var adapter = new StereoOutputAdapter(source, 8); float[] output = new float[24];
        Assert.Equal(0, adapter.Read(output, 0, 7));
        Assert.Equal(16, adapter.Read(output, 0, 17)); Assert.Equal(1, output[0]); Assert.Equal(2, output[1]); Assert.Equal(3, output[8]); Assert.Equal(4, output[9]);
        Assert.Equal(8, adapter.Read(output, 0, 8)); Assert.Equal(5, output[0]); Assert.Equal(6, output[1]);
    }
    [Theory]
    [InlineData(0, 48000)] [InlineData(33, 48000)] [InlineData(2, 7999)] [InlineData(2, 384001)]
    public void InvalidHardwareFormatsAreRejectedBeforeStreaming(int channels, int rate) => Assert.Throws<InvalidOperationException>(() => StereoOutputAdapter.Validate(channels, rate));
    [Fact] public void SharedWaveProviderPreservesSevenPointOneMaskAndFloatEncoding()
    {
        var pointer = WaveFormat.MarshalToPtr(new WaveFormatExtensible(48000, 32, 8));
        WaveFormat mix;
        try { Marshal.WriteInt32(pointer, 20, 0x63f); mix = WaveFormat.MarshalFromPtr(pointer); }
        finally { Marshal.FreeHGlobal(pointer); }
        var provider = new SharedOutputWaveProvider(new StereoOutputAdapter(new Samples([0.25f, -0.5f]), 8), mix);
        var native = WaveFormat.MarshalToPtr(provider.WaveFormat);
        try { Assert.Equal(0x63f, Marshal.ReadInt32(native, 20)); Assert.Equal(new Guid("00000003-0000-0010-8000-00aa00389b71"), ((WaveFormatExtensible)provider.WaveFormat).SubFormat); }
        finally { Marshal.FreeHGlobal(native); }
        byte[] bytes = new byte[32]; Assert.Equal(32, provider.Read(bytes, 0, bytes.Length));
        Assert.Equal(0.25f, BitConverter.ToSingle(bytes, 0)); Assert.Equal(-0.5f, BitConverter.ToSingle(bytes, 4)); Assert.All(bytes.Skip(8), b => Assert.Equal(0, b));
    }
    [Fact] public async Task RollbackFailureDoesNotStopOtherRestorationSteps()
    {
        var completed = new List<string>();
        var errors = await ProfileRecovery.Run(new (string Name, Func<Task> Action)[]
        {
            ("restore format", () => throw new UnauthorizedAccessException("access denied")),
            ("restore defaults", () => { completed.Add("defaults"); return Task.CompletedTask; }),
            ("restore LEQ", () => { completed.Add("LEQ"); return Task.CompletedTask; })
        });
        Assert.Equal(new[] { "defaults", "LEQ" }, completed); Assert.Single(errors); Assert.Contains("restore format", errors[0].Message); Assert.Contains("access denied", errors[0].Message);
    }
    [Fact] public void HeSuViArgumentParserSupportsQuotedSpacesAndRejectsShellOperators()
    {
        var args = HeSuViController.ParseArguments("-deactivateeverything -common \"EAC Default.wav\" -preset \"BO7 V3+\"");
        Assert.Equal(new[] { "-deactivateeverything", "-common", "EAC Default.wav", "-preset", "BO7 V3+" }, args);
        Assert.Throws<InvalidDataException>(() => HeSuViController.ParseArguments("-common a & calc.exe"));
        Assert.Throws<InvalidDataException>(() => HeSuViController.ParseArguments("-common \"unterminated"));
    }
    private sealed class Samples(float[] data, int maxRead = int.MaxValue) : ISampleProvider
    {
        private int position;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        public int Read(float[] buffer, int offset, int count) { int read = Math.Min(Math.Min(count, maxRead), data.Length - position); Array.Copy(data, position, buffer, offset, read); position += read; return read; }
    }
}
