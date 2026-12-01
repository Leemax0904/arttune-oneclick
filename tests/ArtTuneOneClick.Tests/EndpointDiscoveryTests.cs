using System.Runtime.InteropServices;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Diagnostics;
using ArtTuneOneClick.Models;
using Xunit;
namespace ArtTuneOneClick.Tests;
public sealed class EndpointDiscoveryTests
{
    private static AudioEndpointInfo Device(string id = "headphones", string name = "Headphones", string driver = "USB Audio Device", bool active = true, bool capture = false, int channels = 2)
        => new(id, name, capture, active, channels, 48000, 24, driver, 1, active ? "Active" : "Disabled");

    [Theory]
    [InlineData("Virtual 7.1 Headphones", "USB Audio Device")]
    [InlineData("Voicemeeter monitor headphones", "Realtek Audio")]
    [InlineData("Wave Link 监听耳机", "USB DAC")]
    public void RenamedPhysicalHeadphonesAreNotHiddenAsVirtualDevices(string name, string driver)
    {
        var device = Device(name: name, driver: driver);
        Assert.Equal(EndpointKind.Physical, device.Kind);
        Assert.Equal(device, Assert.Single(OutputDeviceSelection.Visible([device], false)));
    }
    [Fact] public void AnalogHeadphonesRemainVisibleUnderTheirSoundCardName()
    {
        var device = Device(name: "扬声器", driver: "Realtek Audio");
        Assert.Equal("扬声器（Realtek Audio）", Assert.Single(OutputDeviceSelection.Visible([device], false)).ToString());
    }
    [Fact] public void ExistingFullFriendlyNameDoesNotDuplicateItsDriver()
        => Assert.Equal("Headphones (USB Audio Device)", Device(name: "Headphones (USB Audio Device)").ToString());
    [Fact] public void OtherAudioOutputsCanBeShownAndSelectedButAreHiddenInitially()
    {
        var sonar = Device(driver: "SteelSeries Sonar Virtual Audio Device");
        Assert.Empty(OutputDeviceSelection.Visible([sonar], false));
        Assert.Equal(sonar, Assert.Single(OutputDeviceSelection.Visible([sonar], true)));
        Assert.True(OutputDeviceSelection.CanSelect(sonar));
    }
    [Theory] [InlineData(false, 1)] [InlineData(false, 2)] [InlineData(true, 1)]
    public void ManagedCablesNeverBecomeListeningDestinationsEvenWhenShowingAll(bool capture, int factor)
    {
        var cable = new AudioEndpointInfo("cable", "My headphones", capture, true, 2, 48000, 24, "VB-Audio Virtual Cable", factor);
        Assert.Empty(OutputDeviceSelection.Visible([cable], true, "cable"));
        Assert.False(OutputDeviceSelection.CanSelect(cable));
    }
    [Fact] public void HidingOtherOutputsKeepsTheExplicitlySelectedMixerVisible()
    {
        var mixer = Device(id: "mixer", driver: "Voicemeeter Virtual Input");
        Assert.Equal(mixer, Assert.Single(OutputDeviceSelection.Visible([mixer], false, "mixer")));
    }
    [Fact] public void FailedFormatQueryDoesNotHideAnActiveHeadphone()
    {
        var headphones = Device(channels: 0);
        Assert.Equal(headphones, Assert.Single(OutputDeviceSelection.Visible([headphones], false)));
    }
    [Theory] [InlineData(false, false)] [InlineData(true, true)]
    public void DisabledAndCaptureEndpointsCannotBeChosen(bool active, bool capture)
        => Assert.Empty(OutputDeviceSelection.Visible([Device(active: active, capture: capture)], true));
    [Fact] public void ReconnectingHeadphonesAreResolvedByIdRatherThanTheirRenamedLabel()
    {
        var headphones = Device(id: "saved", name: "Renamed headphones");
        Assert.Equal(headphones, OutputDeviceSelection.Resolve([Device(id: "other"), headphones], "saved", "other"));
    }
    [Fact] public void DisconnectDoesNotSilentlyMoveAudioToSpeakers()
        => Assert.Null(OutputDeviceSelection.Resolve([Device(id: "speakers")], "missing-headphones", "speakers"));
    [Fact] public void FirstLaunchPrefersWindowsDefaultPlayback()
    {
        var preferred = Device(id: "default");
        Assert.Equal(preferred, OutputDeviceSelection.Resolve([Device(id: "other"), preferred], null, "default"));
    }
    [Theory] [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void OneBrokenEndpointDoesNotDiscardHealthyDevices(int failure)
    {
        var warnings = new List<int>();
        var devices = EndpointDiscovery.ReadMany(3, index => index == 1 ? throw failure switch
        {
            0 => new COMException("device invalidated", unchecked((int)0x88890004)),
            1 => new UnauthorizedAccessException("property access denied"),
            _ => new InvalidOperationException("endpoint disconnected")
        } : Device(id: "headphones-" + index), (index, _) => warnings.Add(index));
        Assert.Equal(new[] { "headphones-0", "headphones-2" }, devices.Select(d => d.Id));
        Assert.Equal(new[] { 1 }, warnings);
    }
    [Fact] public void UnavailableRegistryMetadataCanFallBackToCoreAudio()
    {
        var warnings = new List<Exception>();
        var name = EndpointDiscovery.ReadValue<string?>(() => throw new UnauthorizedAccessException(), null, warnings.Add)
            ?? EndpointDiscovery.ReadValue(() => "USB DAC", "Unknown", warnings.Add);
        Assert.Equal("USB DAC", name); Assert.Single(warnings);
    }
    [Fact] public void ProgrammingErrorsAreNotSilencedAsDeviceFailures()
        => Assert.Throws<NullReferenceException>(() => EndpointDiscovery.ReadMany(1, _ => throw new NullReferenceException(), (_, _) => { }));
    [Theory] [InlineData(false)] [InlineData(true)]
    public void RawAndRegistryFormatBlobsUseTheirCorrectOffsets(bool registryHeader)
    {
        var bytes = new byte[40 + (registryHeader ? 8 : 0)]; var offset = registryHeader ? 8 : 0;
        BitConverter.GetBytes((ushort)2).CopyTo(bytes, offset + 2);
        BitConverter.GetBytes(48000).CopyTo(bytes, offset + 4);
        BitConverter.GetBytes((ushort)24).CopyTo(bytes, offset + 14);
        Assert.Equal((2, 48000, 24), EndpointDiscovery.ReadFormat(bytes, registryHeader));
        Assert.Equal((0, 0, 0), EndpointDiscovery.ReadFormat(new byte[4], registryHeader));
    }
    [Fact] public void DiagnosticReportIncludesHiddenDisconnectedDevicesAndReadFailures()
    {
        var inactive = Device(name: "Bluetooth headphones", active: false) with { State = "Unplugged" };
        var report = DeviceReport.Create([Device(), inactive, Device(driver: "Voicemeeter Virtual Input")], "saved", "windows-default", false, ["ghost: device invalidated"]);
        Assert.Contains("Bluetooth headphones", report); Assert.Contains("未插入", report); Assert.Contains("OtherVirtual", report);
        Assert.Contains("ghost: device invalidated", report); Assert.Contains("windows-default", report);
    }
    [Theory] [InlineData(1)] [InlineData(2)] [InlineData(6)] [InlineData(8)]
    public void MultiChannelOutputExplainsAutomaticFrontPairRouting(int channels)
    {
        var advice = OutputDeviceSelection.Advice(Device(channels: channels));
        Assert.Equal(channels > 2, advice.Contains("前置左右声道"));
        Assert.Equal(channels > 2, advice.Contains("虚拟 7.1"));
        Assert.Equal(channels != 2, advice.Contains("切回双声道"));
        Assert.Equal(channels == 1, advice.Contains("单声道"));
        Assert.Equal(channels == 2, advice.Contains("符合推荐模式"));
    }
    [Fact] public void DeviceNotificationsArePublishedWithoutStartingAudio()
    {
        using var relay = new WasapiRelayEngine(); int changes = 0;
        relay.DevicesChanged += () => changes++;
        relay.OnDeviceAdded("test-added"); relay.OnDeviceRemoved("test-removed");
        relay.OnDeviceStateChanged("test-state", NAudio.CoreAudioApi.DeviceState.Active);
        Assert.Equal(3, changes); Assert.False(relay.IsRunning);
    }
}
