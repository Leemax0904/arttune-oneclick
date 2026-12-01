using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Models;
using Serilog;
namespace ArtTuneOneClick.Core.Audio;
public sealed class ProfileSwitcher(AppPaths paths, AppState state, StateStore store, EndpointManager endpoints, WasapiRelayEngine relay)
{
    private readonly SemaphoreSlim gate = new(1, 1);
    public async Task Apply(TuneVersion version, TuneProfile profile, string eq)
    {
        await gate.WaitAsync();
        try
        {
        if (!state.Installed) throw new InvalidOperationException("请先完成离线部署。");
        var mode = AudioRoutingModes.Normalize(state);
        if (mode == AudioRoutingModes.BuiltInRelay) relay.ValidateOutput(state.OutputDeviceId ?? throw new InvalidOperationException("请先选择耳机或 DAC。"));
        else if (mode == AudioRoutingModes.WindowsListen && string.IsNullOrWhiteSpace(state.OutputDeviceId)) throw new InvalidOperationException("请先选择耳机或 DAC。");
        var snapshot = endpoints.Enumerate();
        using var policySnapshot = new PolicyConfigInterop();
        var formats = snapshot.Where(d => d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16 or EndpointKind.CableCapture).ToDictionary(d => d.Id, d => policySnapshot.ReadFormat(d.Id));
        var originalDefaults = Enumerable.Range(0, 3).Select(role => (Role: role, Id: endpoints.DefaultId(role))).ToArray();
        var configPath = Path.Combine(paths.Config, "config.txt");
        var oldConfig = File.Exists(configPath) ? File.ReadAllText(configPath) : null;
        var leq = new LeqController();
        var leqSnapshot = snapshot.Where(d => d.Kind == EndpointKind.Cable8 || (d.Kind == EndpointKind.Cable16 && leq.IsEnabled(d)))
            .Select(d => (Device: d, Enabled: leq.IsEnabled(d), Release: leq.Release(d))).ToArray();
        var captureSnapshot = snapshot.FirstOrDefault(d => d.Kind == EndpointKind.CableCapture);
        bool oldListenEnabled = captureSnapshot != null && WindowsListenController.IsEnabled(captureSnapshot);
        string? oldListenTarget = captureSnapshot != null ? WindowsListenController.TargetDeviceId(Microsoft.Win32.Registry.LocalMachine, RegistryHelper.EndpointKey(captureSnapshot)) : null;
        var hesuvi = Path.Combine(paths.Config, "HeSuVi");
        var hesuviSnapshot = Directory.Exists(hesuvi) ? Directory.GetFiles(hesuvi, "*.txt", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllText) : [];
        bool wasRunning = relay.IsRunning;
        bool mutated = false;
        try
        {
            if (!state.Installed) throw new InvalidOperationException("请先完成离线部署。");
            new EqManager().EnsureFlat(version);
            var generator = new EapoConfigGenerator(paths); generator.ValidateFiles(version, profile, eq);
            var missing = PluginDependencies.Read(paths, version, profile).Where(p => !File.Exists(p)).ToArray();
            if (missing.Length > 0) throw new FileNotFoundException("空间插件缺失：" + string.Join("、", missing.Select(Path.GetFileName)));
            var target = EndpointManager.Require(snapshot, version.Channels == 16 ? EndpointKind.Cable16 : EndpointKind.Cable8);
            if (!RegistryHelper.ApoAttached(target)) throw new InvalidOperationException("音效引擎未挂载，请先运行体检修复。");
            var content = EapoConfigGenerator.Generate(version, profile, eq, target.Id, state.Bypass);
            mutated = true;
            await relay.Stop();
            // Write the complete chain before enabling the target endpoint.
            generator.Write(content);
            // HeSuVi can auto-insert its Include when absent. Do not invoke it in
            // bypass, and restore our complete config after normal preset loading.
            if (!state.Bypass) await new HeSuViController(paths).Apply(version, profile);
            generator.Write(content);
            bool needsAudioRestart = false;
            foreach (var item in leqSnapshot)
            {
                bool enableLeq = LeqPolicy.Required(version, state.LeqAuto, state.Bypass) && item.Device.Kind == EndpointKind.Cable8;
                bool installChain = version.Channels == 8 && item.Device.Kind == EndpointKind.Cable8 && version.LeqRelease != null;
                if (await leq.Apply(item.Device, enableLeq, version.LeqRelease, install: installChain, deferRestart: true))
                    needsAudioRestart = true;
            }
            var captureBeforeRestart = EndpointManager.Require(snapshot, EndpointKind.CableCapture);
            if (mode == AudioRoutingModes.WindowsListen)
            {
                if (await WindowsListenController.Apply(captureBeforeRestart, true, state.OutputDeviceId, deferRestart: true))
                    needsAudioRestart = true;
            }
            else if (WindowsListenController.IsEnabled(captureBeforeRestart))
            {
                if (await WindowsListenController.Apply(captureBeforeRestart, false, deferRestart: true))
                    needsAudioRestart = true;
            }
            if (needsAudioRestart)
            {
                await RegistryHelper.RestartAudio();
                await endpoints.WaitForCablesReady();
            }
            target = await endpoints.Activate(version.Channels, state.OutputDeviceId ?? "");
            if (mode == AudioRoutingModes.BuiltInRelay)
            {
                var captureDevice = EndpointManager.Require(endpoints.Enumerate(), EndpointKind.CableCapture);
                await relay.Start(captureDevice.Id, state.OutputDeviceId!);
            }
            EqAssignments.MigrateLegacy(state);
            state.Game = version.Game; state.Version = version.Name; state.ProfileFile = profile.File; state.EqFile = eq;
            state.RoutingMode = mode; state.UseRelay = mode == AudioRoutingModes.BuiltInRelay;
            EqAssignments.Remember(state, version, eq);
            store.Save(state);
        }
        catch (Exception original)
        {
            if (!mutated) throw;
            var recovery = new List<(string Name, Func<Task> Action)> { ("停止声音转发", () => relay.Stop()), ("恢复主配置", () =>
            {
                if (oldConfig != null) AtomicFile.Write(configPath, oldConfig); else if (File.Exists(configPath)) File.Delete(configPath);
                return Task.CompletedTask;
            }) };
            foreach (var item in hesuviSnapshot) recovery.Add(("恢复环绕预设 " + Path.GetFileName(item.Key), () => { AtomicFile.Write(item.Key, item.Value); return Task.CompletedTask; }));
            foreach (var device in snapshot.Where(d => formats.ContainsKey(d.Id))) recovery.Add(("恢复格式 " + device.Name, () =>
            {
                using var policy = new PolicyConfigInterop(); policy.SetEnabled(device.Id, true); policy.WriteFormat(device.Id, formats[device.Id]); policy.SetEnabled(device.Id, device.IsEnabled); return Task.CompletedTask;
            }));
            foreach (var item in originalDefaults.Where(d => d.Id != null)) recovery.Add(("恢复默认输出 " + item.Role, () => { using var policy = new PolicyConfigInterop(); policy.SetDefault(item.Id!, item.Role); return Task.CompletedTask; }));
            foreach (var item in leqSnapshot) recovery.Add(("恢复响度控制 " + item.Device.Name, () => leq.Apply(item.Device, item.Enabled, item.Release)));
            if (captureSnapshot != null) recovery.Add(("恢复系统原生侦听状态", () => WindowsListenController.Apply(captureSnapshot, oldListenEnabled, oldListenTarget)));
            if (wasRunning && state.OutputDeviceId != null) recovery.Add(("恢复原声音转发", async () => { await endpoints.WaitForCablesReady(); await relay.Start(EndpointManager.Require(endpoints.Enumerate(), EndpointKind.CableCapture).Id, state.OutputDeviceId); }));
            var failures = await ProfileRecovery.Run(recovery);
            if (failures.Count > 0)
            {
                foreach (var failure in failures) Log.Error(failure, "Profile rollback failed");
                throw new AggregateException($"切换失败：{original.Message}；恢复未完成：{string.Join("；", failures.Select(f => f.Message))}。请运行体检修复。", new[] { original }.Concat(failures));
            }
            throw;
        }
        }
        finally { gate.Release(); }
    }
}
