using Microsoft.Win32;
using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
/// <summary>Manages Windows built-in "Listen to this device" on Art Tune Unified Output via minimal SetValue rights.</summary>
public static class WindowsListenController
{
    public const string TargetKey = "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},0";
    public const string EnableKey = "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},1";
    public static bool IsEnabled(RegistryKey hive, string endpointKey)
    {
        using var key = new EndpointRegistryAccess(hive).Read(endpointKey + "\\Properties");
        return key?.GetValue(EnableKey) is byte[] value && value.Length > 9 && value[8] != 0;
    }
    public static string? TargetDeviceId(RegistryKey hive, string endpointKey)
    {
        using var key = new EndpointRegistryAccess(hive).Read(endpointKey + "\\Properties");
        return key?.GetValue(TargetKey) as string;
    }
    public static bool SetValues(RegistryKey hive, string endpointKey, bool enabled, string? targetDeviceId = null)
    {
        var access = new EndpointRegistryAccess(hive);
        var propsPath = endpointKey + "\\Properties";
        byte[] state = [11, 0, 0, 0, 1, 0, 0, 0, enabled ? (byte)255 : (byte)0, enabled ? (byte)255 : (byte)0, 0, 0];
        var values = new Dictionary<string, RegistryDatum?>
        {
            [EnableKey] = new(RegistryValueKind.Binary, state),
            [TargetKey] = enabled && !string.IsNullOrWhiteSpace(targetDeviceId) ? new(RegistryValueKind.String, targetDeviceId) : null
        };
        var changes = access.Changes(propsPath, values);
        if (changes.Count == 0) return false;
        access.Apply(changes);
        return true;
    }
    public static bool IsEnabled(AudioEndpointInfo captureDevice)
    {
        if (captureDevice.Kind != EndpointKind.CableCapture || !captureDevice.Capture) return false;
        return IsEnabled(Registry.LocalMachine, RegistryHelper.EndpointKey(captureDevice));
    }
    public static async Task<bool> Apply(AudioEndpointInfo captureDevice, bool enabled, string? targetDeviceId = null, bool deferRestart = false)
    {
        EndpointRegistryAccess.Validate(captureDevice);
        if (captureDevice.Kind != EndpointKind.CableCapture || !captureDevice.Capture)
            throw new InvalidOperationException("仅允许在 Art Tune Unified Output 上配置 Windows 原生侦听。");
        bool changed = SetValues(Registry.LocalMachine, RegistryHelper.EndpointKey(captureDevice), enabled, targetDeviceId);
        if (changed && !deferRestart) await RegistryHelper.RestartAudio();
        return changed;
    }
}
