using Microsoft.Win32;
using NAudio.CoreAudioApi;
using ArtTuneOneClick.Models;
using ArtTuneOneClick.Core.Native;
using Serilog;
namespace ArtTuneOneClick.Core.Audio;
public sealed class EndpointManager
{
    public IReadOnlyList<string> ScanIssues { get; private set; } = [];
    public IReadOnlyList<AudioEndpointInfo> Enumerate()
    {
        using var enumerator = new MMDeviceEnumerator();
        var result = new List<AudioEndpointInfo>();
        var issues = new List<string>();
        foreach (var flow in new[] { DataFlow.Render, DataFlow.Capture })
        {
            var devices = EndpointDiscovery.ReadValue(() => enumerator.EnumerateAudioEndPoints(flow, DeviceState.All), null,
                e => Warn($"枚举 {flow}", e));
            if (devices == null) continue;
            var count = EndpointDiscovery.ReadValue(() => devices.Count, 0, e => Warn($"读取 {flow} 数量", e));
            result.AddRange(EndpointDiscovery.ReadMany(count, index =>
            {
            using var device = devices[index];
            var id = device.ID;
            var state = device.State;
            var guid = System.Text.RegularExpressions.Regex.Match(id, @"\{[\da-fA-F-]{36}\}$").Value;
            using var props = EndpointDiscovery.ReadValue(() => Registry.LocalMachine.OpenSubKey($"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\{flow}\\{guid}\\Properties"), null, e => Warn($"{id} 注册表", e));
            object? Persisted(string formatId, int pid) => EndpointDiscovery.ReadValue(() => props?.GetValue(formatId + "," + pid), null, e => Warn($"{id} 属性 {formatId},{pid}", e));
            object? Value(string formatId, int pid)
            {
                var persisted = Persisted(formatId, pid);
                if (persisted != null) return persisted;
                return EndpointDiscovery.ReadValue(() =>
                {
                    var store = device.Properties; var key = new PropertyKey(new Guid(formatId), pid);
                    return store.Contains(key) ? store[key].Value : null;
                }, null, e => Warn($"{id} Core Audio 属性 {formatId},{pid}", e));
            }
            var desc = Value("{b3f8fa53-0004-438e-9003-51a46e139bfc}", 6) as string ?? "";
            int factor = EndpointDiscovery.ReadValue(() => Convert.ToInt32(Value("{1da5d803-d492-4edd-8c23-e0c0ffee7f0e}", 0) ?? -1), -1, e => Warn($"{id} FormFactor", e));
            int channels = 0, rate = 0, bits = 0;
            if (state == DeviceState.Active)
            {
                EndpointDiscovery.ReadValue(() => { using var client = device.AudioClient; var f = client.MixFormat; channels = f.Channels; rate = f.SampleRate; bits = f.BitsPerSample; return true; }, false, e => Warn($"{id} 共享播放格式", e));
            }
            // Unplugged/ghost endpoints can throw from IPropertyStore.GetValue even
            // though enumeration succeeded. Read the persisted name as a fallback.
            var name = Value("{a45c254e-df1c-4efd-8020-67d146a850e0}", 2) as string;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = EndpointDiscovery.ReadValue(() => device.FriendlyName, desc.Length > 0 ? desc : id, e => Warn($"{id} 名称", e));
            }
            if (string.IsNullOrWhiteSpace(name)) name = desc.Length > 0 ? desc : id;
            if (channels == 0)
            {
                // MMDevices stores an 8-byte property header before WAVEFORMATEX.
                // The Core Audio property store returns the raw format without it.
                var persisted = Persisted("{f19f064d-082c-4e27-bc73-6882a1bb8e4c}", 0) as byte[];
                var stored = persisted ?? Value("{f19f064d-082c-4e27-bc73-6882a1bb8e4c}", 0) as byte[];
                if (stored != null) (channels, rate, bits) = EndpointDiscovery.ReadFormat(stored, persisted != null);
            }
            return new AudioEndpointInfo(id, name!, flow == DataFlow.Capture, state == DeviceState.Active, channels, rate, bits, desc, factor, state.ToString());
            }, (index, e) => Warn($"跳过 {flow} 第 {index + 1} 个失效端点", e)));
        }
        ScanIssues = issues.ToArray();
        return result;
        void Warn(string field, Exception e) { issues.Add(field + "：" + e.Message); Log.Warning(e, "Audio device discovery: {Field}", field); }
    }
    public async Task WaitForCablesReady(CancellationToken ct = default, int maxAttempts = 15, int delayMs = 300)
    {
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var devices = Enumerate();
            if (devices.Any(d => d.Kind == EndpointKind.Cable8)
                && devices.Any(d => d.Kind == EndpointKind.Cable16)
                && devices.Any(d => d.Kind == EndpointKind.CableCapture))
                return;
            await Task.Delay(delayMs, ct);
        }
    }
    public static AudioEndpointInfo Require(IEnumerable<AudioEndpointInfo> devices, EndpointKind kind)
    {
        var matches = devices.Where(d => d.Kind == kind).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidOperationException(matches.Length == 0
            ? $"未找到 {kind} 设备。请先安装完整 VB-CABLE 驱动并重启。" : $"发现多个 {kind} 设备，无法安全确定音频路由。请移除重复的虚拟声卡。");
    }
    public string? DefaultId(int role = 1)
    {
        using var enumerator = new MMDeviceEnumerator();
        try { using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, (Role)role); return device.ID; }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }
    public void SetDefaultAll(string id) { using var policy = new PolicyConfigInterop(); for (int role = 0; role < 3; role++) policy.SetDefault(id, role); }
    public static bool IsArtTuneDefault(string? defaultId, IEnumerable<AudioEndpointInfo> devices)
        => devices.Any(d => d.Id == defaultId && d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16);
    public void Restore(IEnumerable<AudioEndpointInfo> snapshot)
    {
        using var policy = new PolicyConfigInterop();
        foreach (var d in snapshot.Where(d => d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16))
        {
            policy.SetEnabled(d.Id, true);
            if (d.Channels > 0) policy.SetFormat(d.Id, d.Channels, d.SampleRate, d.Bits);
            policy.SetEnabled(d.Id, d.IsEnabled);
        }
    }
    public async Task<AudioEndpointInfo> Activate(int channels, string physicalOutputId, CancellationToken ct = default)
    {
        var devices = Enumerate();
        var physical = devices.SingleOrDefault(d => d.Id == physicalOutputId && OutputDeviceSelection.CanSelect(d))
            ?? throw new InvalidOperationException("选定的耳机未连接，请重新选择。");
        var target = Require(devices, channels == 16 ? EndpointKind.Cable16 : EndpointKind.Cable8);
        var other = Require(devices, channels == 16 ? EndpointKind.Cable8 : EndpointKind.Cable16);
        using (var policy = new PolicyConfigInterop())
        {
            // Keep Windows system audio on the physical device; only the game selects Art Tune.
            // Preserve an existing Voicemeeter/system route; correct only an Art Tune
            // default so ordinary system audio is not processed or routed in a loop.
            for (int role = 0; role < 3; role++) if (IsArtTuneDefault(DefaultId(role), devices)) policy.SetDefault(physical.Id, role);
            policy.SetEnabled(other.Id, false);
            policy.SetEnabled(target.Id, true);
            policy.SetFormat(target.Id, channels);
            var capture = Require(devices, EndpointKind.CableCapture);
            policy.SetEnabled(capture.Id, true); policy.SetFormat(capture.Id, 2, 48000, 24);
        }
        AudioEndpointInfo verified = target;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            await Task.Delay(300, ct);
            verified = Require(Enumerate(), target.Kind);
            if (verified.IsEnabled && verified.Channels == channels && verified.SampleRate == 48000) return verified;
        }
        throw new InvalidOperationException("Windows 未接受声道格式，已停止切换。请重启后重试。");
    }
}
