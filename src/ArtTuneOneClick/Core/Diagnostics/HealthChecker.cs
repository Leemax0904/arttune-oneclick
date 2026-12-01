using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Models;
using Microsoft.Win32;
namespace ArtTuneOneClick.Core.Diagnostics;
public sealed class HealthChecker(AppPaths paths, EndpointManager endpoints, WasapiRelayEngine relay)
{
    public IReadOnlyList<DiagnosticResult> Check(AppState state, TuneVersion? version, TuneProfile? profile)
    {
        var result = new List<DiagnosticResult>(); var devices = endpoints.Enumerate();
        var eight = devices.FirstOrDefault(d => d.Kind == EndpointKind.Cable8);
        var sixteen = devices.FirstOrDefault(d => d.Kind == EndpointKind.Cable16);
        var capture = devices.FirstOrDefault(d => d.Kind == EndpointKind.CableCapture);
        string? registryError = null;
        bool ReadRegistry(Func<bool> read)
        {
            try { return read(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { registryError ??= e.Message; return false; }
        }
        var target = version?.Channels == 16 ? sixteen : eight;
        var config = Path.Combine(paths.Config, "config.txt");
        var difference = version == null || profile == null || target == null ? "未找到已应用的预设或音频端点"
            : !File.Exists(config) ? "config.txt 文件不存在"
            : EapoConfigGenerator.Difference(File.ReadAllText(config), EapoConfigGenerator.Generate(version, profile, state.EqFile, target.Id, state.Bypass));
        var configOk = difference == null;
        bool attached = target != null && ReadRegistry(() => RegistryHelper.ApoAttached(target));
        bool apo = attached && configOk;
        result.Add(new("音效引擎与配置", apo ? HealthStatus.Healthy : HealthStatus.Error,
            registryError ?? (target == null ? "未找到当前预设的虚拟声卡端点" : !attached ? "当前端点未检测到 Equalizer APO 挂载" : !configOk ? "引擎挂载正常；" + difference : state.Bypass ? "引擎挂载正常；当前为原声旁路，未加载游戏调音" : "引擎已挂载，配置与已应用的预设一致")));
        bool deviceOk = devices.Count(d => d.Kind == EndpointKind.Cable8) == 1 && devices.Count(d => d.Kind == EndpointKind.Cable16) == 1 && devices.Count(d => d.Kind == EndpointKind.CableCapture) == 1;
        result.Add(new("虚拟声卡识别", deviceOk ? HealthStatus.Healthy : HealthStatus.Error, deviceOk ? "两条游戏输出和统一录音端均可识别" : "缺少端点或存在重复设备，请检查驱动"));
        bool exclusive = target?.IsEnabled == true && (version?.Channels == 16 ? eight?.IsEnabled == false : sixteen?.IsEnabled == false);
        result.Add(new("输出通道互斥", exclusive ? HealthStatus.Healthy : HealthStatus.Error, exclusive ? "仅当前游戏通道处于启用状态" : "通道未启用或两条通道同时启用"));
        bool format = target != null && target.Channels == version?.Channels && target.SampleRate == 48000;
        result.Add(new("声音格式", format ? HealthStatus.Healthy : HealthStatus.Error, format ? $"{target!.Channels} 声道 · 48 kHz" : "声道数或采样率不匹配"));
        var plugins = version != null && profile != null ? PluginDependencies.Read(paths, version, profile) : new[] { Path.Combine(paths.TuneRoot, "not-deployed") };
        var missing = plugins.Where(f => !File.Exists(f)).Select(Path.GetFileName).ToArray();
        result.Add(new("空间插件与头模", missing.Length == 0 ? HealthStatus.Healthy : HealthStatus.Error, missing.Length == 0 ? "当前预设所需插件齐全" : "缺少：" + string.Join("、", missing)));
        var mode = AudioRoutingModes.Normalize(state);
        if (mode == AudioRoutingModes.WindowsListen)
        {
            bool listenOn = capture != null && ReadRegistry(() => WindowsListenController.IsEnabled(capture));
            string? listenTarget = capture != null ? WindowsListenController.TargetDeviceId(Registry.LocalMachine, RegistryHelper.EndpointKey(capture)) : null;
            bool targetMatch = listenOn && (string.IsNullOrWhiteSpace(state.OutputDeviceId) || string.Equals(listenTarget, state.OutputDeviceId, StringComparison.OrdinalIgnoreCase));
            result.Add(new("声音转发", targetMatch ? HealthStatus.Healthy : HealthStatus.Error,
                registryError ?? (targetMatch ? "Windows 原生侦听已启用 · 退出软件后仍保持出声" : "Windows 原生侦听未启用或目标耳机不一致，请重新应用预设")));
        }
        else if (mode == AudioRoutingModes.ExternalMixer)
        {
            result.Add(new("声音转发", HealthStatus.Warning, "使用现有混音器（Voicemeeter / Wave Link），请在混音器内确认路由"));
        }
        else
        {
            result.Add(new("声音转发", relay.IsRunning ? HealthStatus.Healthy : HealthStatus.Error,
                relay.IsRunning ? $"内置转发运行中 · 缓冲 {relay.BufferMilliseconds:F0} ms（非实测总延迟）" : relay.Error ?? "内置转发未运行"));
        }
        var leq = new LeqController(); bool expected = LeqPolicy.Required(version, state.LeqAuto, state.Bypass);
        bool chained = target != null && ReadRegistry(() => leq.IsChained(target));
        bool leqOk = registryError == null && target != null && ReadRegistry(() => leq.IsEnabled(target) == expected) && (!expected || (ReadRegistry(() => leq.Release(target) == version!.LeqRelease) && chained));
        result.Add(new("响度控制", leqOk ? HealthStatus.Healthy : HealthStatus.Error, registryError ?? (leqOk ? expected ? $"已开启 · 释放时间 {version!.LeqRelease} · 子链已配置" : state.Bypass ? "旁路中 · 响度均衡已关闭" : "当前预设关闭响度均衡" : expected && !chained ? "响度均衡子链缺失，请应用预设或修复；仅开关为开不足以确认生效" : "响度开关或释放时间与预设不符")));
        return result;
    }
}
