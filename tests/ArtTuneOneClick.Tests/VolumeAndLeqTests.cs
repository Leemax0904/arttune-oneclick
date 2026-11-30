using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Models;
using NAudio.Wave;
using Xunit;
namespace ArtTuneOneClick.Tests;
public sealed class VolumeAndLeqTests
{
    private sealed class ConstantSamples : ISampleProvider
    {
        public WaveFormat WaveFormat => WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        public int Read(float[] buffer, int offset, int count) { Array.Fill(buffer, 1f, offset, count); return count; }
    }
    [Theory] [InlineData(0, 0)] [InlineData(20, 0.2)] [InlineData(50, 0.5)] [InlineData(100, 1)]
    public void FinalVolumeAttenuatesSamplesAndPreservesStereoBalance(double percent, double expected)
    {
        var provider = new ListeningVolumeProvider(new ConstantSamples(), () => ListeningVolumeProvider.FromPercent(percent));
        var buffer = new float[4096]; provider.Read(buffer, 0, buffer.Length);
        Assert.InRange(buffer[^1], (float)expected - 0.0001f, (float)expected + 0.0001f);
        for (int i = 0; i < buffer.Length; i += 2) { Assert.Equal(buffer[i], buffer[i + 1]); Assert.InRange(buffer[i], 0f, (float)expected + 0.0001f); }
    }
    [Fact] public void FinalVolumeChangeAndMuteRampWithoutDiscontinuities()
    {
        float target = 1;
        var provider = new ListeningVolumeProvider(new ConstantSamples(), () => target);
        var buffer = new float[4096]; provider.Read(buffer, 0, buffer.Length); target = 0.2f; provider.Read(buffer, 0, buffer.Length);
        Assert.True(buffer[0] > 0.2f); Assert.Equal(0.2f, buffer[^1]);
        for (int i = 2; i < buffer.Length; i += 2) Assert.InRange(buffer[i - 2] - buffer[i], 0f, 0.005f);
        target = 0; provider.Read(buffer, 0, buffer.Length); Assert.Equal(0f, buffer[^1]);
    }
    [Theory] [InlineData(-1)] [InlineData(101)] [InlineData(double.NaN)]
    public void ListeningVolumeCannotAmplifyOrAcceptInvalidValues(double value) => Assert.Throws<ArgumentOutOfRangeException>(() => ListeningVolumeProvider.FromPercent(value));
    [Theory]
    [InlineData(8, 2, true, false, true)]
    [InlineData(8, 3, true, false, true)]
    [InlineData(8, 2, true, true, false)]
    [InlineData(8, 2, false, false, false)]
    [InlineData(8, null, true, false, false)]
    [InlineData(16, null, true, false, false)]
    [InlineData(16, 2, true, false, false)]
    public void LoudnessPolicyRespectsVersionNotesBypassAndAutoSwitch(int channels, int? release, bool auto, bool bypass, bool expected)
    {
        var v = new TuneVersion("Test", "V1", "unused", channels, [], [], [], [], release, false);
        Assert.Equal(expected, LeqPolicy.Required(v, auto, bypass));
    }
    [Fact] public void LoudnessToggleWithoutItsApoChildrenIsNotConsideredConnected()
    {
        Assert.False(LeqPolicy.ChainMatches("", "")); Assert.False(LeqPolicy.ChainMatches(LeqPolicy.PreMixApo, ""));
        Assert.True(LeqPolicy.ChainMatches(LeqPolicy.PreMixApo.ToUpperInvariant(), LeqPolicy.PostMixApo));
    }
    [Fact] public void OldStateKeepsListeningLevelAndExistingGainWhenUpgraded()
    {
        using var d = new TestDirectory(); d.Write("state.json", "{\"BoostDb\":-6,\"Bypass\":true}");
        var state = new StateStore(new(d.Root, d.Root)).Load(); Assert.Equal(100, state.ListeningVolumePercent); Assert.Equal(-6, state.BoostDb); Assert.True(state.Bypass);
    }
    [Fact] public void GainCanAttenuateToMinusSixtyDb()
    {
        using var d = new TestDirectory(); new EapoConfigGenerator(new(d.Root, d.Root)).UpdateBoostDb(-60);
        Assert.Equal("Preamp: -60.0 dB\n", File.ReadAllText(Path.Combine(d.Root, "ArtTuneDB", "boost.txt")));
    }
    [Fact] public void HarmlessCommentsAndNewlinesDoNotCreateAnEngineConfigError()
    {
        const string expected = "# DO NOT REMOVE HESUVI #\nDevice: Device {123}\nInclude: HeSuVi\\hesuvi.txt\nInclude: ArtTuneDB\\boost.txt\n";
        const string actual = "# added by editor\r\n# DO NOT REMOVE HESUVI #\r\n\r\nDevice: Device {123}\r\nInclude: HeSuVi\\hesuvi.txt\r\nInclude: ArtTuneDB\\boost.txt\r\n\r\n";
        Assert.Null(EapoConfigGenerator.Difference(actual, expected));
        Assert.Contains("保护标记", EapoConfigGenerator.Difference(actual.Replace("# DO NOT REMOVE HESUVI #", ""), expected));
    }
    [Fact] public void ExtraHesuviInBypassAndWrongDeviceAreReportedPrecisely()
    {
        const string expected = "Device: CorrectDevice\nInclude: ArtTuneDB\\boost.txt\n";
        Assert.Contains("HeSuVi", EapoConfigGenerator.Difference(expected + "Include: HeSuVi\\hesuvi.txt\n", expected));
        Assert.Contains("CorrectDevice", EapoConfigGenerator.Difference(expected.Replace("CorrectDevice", "WrongDevice"), expected));
    }
}
