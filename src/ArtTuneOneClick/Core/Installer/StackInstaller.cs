using Microsoft.Win32;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Models;
using Serilog;
namespace ArtTuneOneClick.Core.Installer;
public sealed record InstallProgress(int Step, string Message);
public sealed class RebootRequiredException() : Exception("虚拟声卡安装完成，需要重启电脑。登录后程序将自动继续部署。");
public sealed class StackInstaller(AppPaths paths, AppState state, StateStore store, EndpointManager endpoints)
{
    private readonly PayloadManager payloads = new(paths);
    public static string[] Steps => ["检查环境和离线组件", "安装并命名虚拟声卡", "配置声音转发方式", "部署 ReaPlugs", "部署并挂载音效引擎", "部署环绕组件与头模", "部署调音库和空间插件", "部署响度控制工具", "应用推荐预设并接通声音"];
    public async Task Install(IProgress<InstallProgress> progress, Func<Task> finish, CancellationToken ct = default)
    {
        if (state.RebootPending)
        {
            if (NormalizeBootId(state.RebootBootId) == NormalizeBootId(await BootId())) throw new RebootRequiredException();
            state.RebootPending = false; store.Save(state);
        }
        // Re-verify on every resume, before any external executable is run.
        progress.Report(new(1, "校验所有离线文件的 SHA256…")); await payloads.Verify(ct);
        await InstallSequence.Run(state, () => store.Save(state), async step =>
        {
            ct.ThrowIfCancellationRequested(); progress.Report(new(step, Steps[step - 1]));
            switch (step)
            {
                case 1:
                    if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.X64)
                        throw new PlatformNotSupportedException("需要 Windows 10 2004 或更高版本 / Windows 11 x64。");
                    if (!endpoints.Enumerate().Any(d => d.Id == state.OutputDeviceId && OutputDeviceSelection.CanSelect(d))) throw new InvalidOperationException("请先选择已连接的耳机或播放设备。");
                    Directory.CreateDirectory(paths.Config);
                    state.OriginalDefaultId ??= endpoints.DefaultId();
                    if (state.OriginalDefaultRoles.Count == 0) for (int role = 0; role < 3; role++) if (endpoints.DefaultId(role) is { } defaultId) state.OriginalDefaultRoles[role] = defaultId;
                    Directory.CreateDirectory(paths.Backups);
                    var config = Path.Combine(paths.Config, "config.txt");
                    var backup = Path.Combine(paths.Backups, "original-config.txt");
                    if (File.Exists(config) && !File.Exists(backup)) File.Copy(config, backup);
                    break;
                case 2: await InstallCable(ct); break;
                case 3:
                    if (AudioRoutingModes.Normalize(state) == AudioRoutingModes.ExternalMixer && DetectMixers().Count == 0)
                        throw new InvalidOperationException("未检测到现有混音器。请改用 Windows 原生侦听或内置声音转发。");
                    break;
                case 4:
                    var reaplugs = Path.Combine(paths.Vst, "ReaPlugs");
                    if (!File.Exists(Path.Combine(reaplugs, "reajs.dll")))
                    {
                        Own("reaplugs");
                        await ProcessRunner.Install(payloads.Package("reaplugs"), ["/S", "/D=" + reaplugs], ct);
                        if (!File.Exists(Path.Combine(reaplugs, "reajs.dll"))) throw new IOException("ReaPlugs 安装未生成所需插件。");
                    }
                    break;
                case 5: await InstallEapo(ct); break;
                case 6:
                    var hesuvi = Path.Combine(paths.Config, "HeSuVi");
                    if (!Directory.Exists(hesuvi)) Own("hesuvi");
                    string? heStage = null, hrir = null;
                    try
                    {
                        heStage = await payloads.ExtractInstaller(payloads.Package("hesuvi"), "hesuvi");
                        var heRoot = Directory.GetFiles(heStage, "HeSuVi.exe", SearchOption.AllDirectories).Select(Path.GetDirectoryName).FirstOrDefault() ?? throw new IOException("环绕安装包结构未知。");
                        var journal = new DeploymentJournal(paths);
                        journal.CopyTree(heRoot!, hesuvi);
                        hrir = payloads.StageZip("hrir");
                        var waves = Directory.GetFiles(hrir, "EAC_*.wav", SearchOption.AllDirectories).Where(f => Path.GetRelativePath(hrir, f).Contains("hrir", StringComparison.OrdinalIgnoreCase)).ToArray();
                        foreach (var wave in waves)
                        {
                            var relative = Path.GetRelativePath(hrir, wave); var index = relative.IndexOf("hrir" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                            var target = AtomicFile.Under(hesuvi, relative[index..]); journal.Copy(wave, target);
                        }
                        if (!File.Exists(Path.Combine(hesuvi, "hrir", "EAC_Default.wav"))) throw new IOException("默认 HRIR 缺失。");
                        journal.Copy(payloads.Package("hrir-refined48"), Path.Combine(hesuvi, "hrir", "EAC_Refined.wav"));
                        Directory.CreateDirectory(Path.Combine(hesuvi, "hrir", "44"));
                        journal.Copy(payloads.Package("hrir-refined44"), Path.Combine(hesuvi, "hrir", "44", "EAC_Refined.wav"));
                    }
                    finally { PayloadManager.TryCleanupDirectory(heStage); PayloadManager.TryCleanupDirectory(hrir); }
                    break;
                case 7:
                    if (!Directory.Exists(paths.Library)) Own("library");
                    new LibraryDeployer(paths).Deploy(payloads.Package("arttunedb")); break;
                case 8:
                    if (payloads.HasPackage("leq"))
                    {
                        var leq = Path.Combine(paths.TuneRoot, "LEQControlPanel.exe");
                        if (!File.Exists(leq)) Own("leq");
                        new DeploymentJournal(paths).Copy(payloads.Package("leq"), leq);
                    }
                    else if (!File.Exists(RegistryHelper.LeqScript))
                    {
                        throw new FileNotFoundException("内置响度均衡脚本缺失。", RegistryHelper.LeqScript);
                    }
                    break;
                case 9: await finish(); break;
            }
        }, ct);
        try { await RegistryHelper.ResumeOnce(false); }
        catch (Exception e) { Log.Warning(e, "Failed to clear resume task after install"); }
        state.Installed = true; state.RebootPending = false; state.UninstallPending = false; store.Save(state);
        progress.Report(new(9, "部署完成。请按游戏指南选择对应输出设备。"));
    }
    private void Own(string component) { if (!state.OwnedComponents.Contains(component)) state.OwnedComponents.Add(component); store.Save(state); }
    private static Task<string> BootId() => ProcessRunner.PowerShell("(Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime().ToString('o')");
    public static string NormalizeBootId(string? value) => value?.Split('\r', '\n').FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))?.Trim() ?? "";
    private async Task InstallCable(CancellationToken ct)
    {
        var devices = endpoints.Enumerate();
        if (state.OwnedComponents.Contains("vbcable") && (!devices.Any(d => d.Kind == EndpointKind.Cable8) || !devices.Any(d => d.Kind == EndpointKind.Cable16)))
        {
            for (int wait = 0; wait < 10; wait++)
            {
                await Task.Delay(1000, ct);
                devices = endpoints.Enumerate();
                if (devices.Any(d => d.Kind == EndpointKind.Cable8) && devices.Any(d => d.Kind == EndpointKind.Cable16)) break;
            }
        }
        if (!devices.Any(d => d.Kind == EndpointKind.Cable8) || !devices.Any(d => d.Kind == EndpointKind.Cable16))
        {
            if (devices.Any(d => d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16 or EndpointKind.CableCapture))
                throw new InvalidOperationException("检测到不完整的旧版 VB-CABLE。请先用其官方卸载程序移除并重启，再继续部署。");
            var stage = payloads.StageZip("vbcable");
            try
            {
                var setup = Directory.GetFiles(stage, "VBCABLE_Setup_x64.exe", SearchOption.AllDirectories).Single();
                // VB-CABLE's vendor-specific success codes are 0/1; reboot is always required.
                var result = await ProcessRunner.Run(setup, ["-i", "-h"], ct);
                if (result.ExitCode is not (0 or 1 or 3010)) throw new IOException("VB-CABLE 驱动安装失败：" + result.ExitCode);
                Own("vbcable");
            }
            finally { PayloadManager.TryCleanupDirectory(stage); }
            state.RebootPending = true; state.RebootBootId = await BootId(); store.Save(state);
            try { await RegistryHelper.ResumeOnce(true); }
            catch (Exception e) { Log.Warning(e, "Failed to register resume task; user can reopen ArtTune after reboot"); }
            throw new RebootRequiredException();
        }
        foreach (var (kind, name) in new[] { (EndpointKind.Cable8, "Art Tune"), (EndpointKind.Cable16, "Art Tune +"), (EndpointKind.CableCapture, "Art Tune Unified Output") })
        {
            var device = EndpointManager.Require(devices, kind);
            if (!state.EndpointSnapshots.ContainsKey(device.Id))
            {
                using var policy = new PolicyConfigInterop();
                state.EndpointSnapshots[device.Id] = new(device.Name, device.IsEnabled, device.Channels, device.SampleRate, device.Bits, policy.ReadFormat(device.Id)); store.Save(state);
            }
            await new RegistryHelper(paths).BackupEndpoint(device);
            await AudioPropertyStore.Rename(device, name);
        }
    }
    private async Task InstallEapo(CancellationToken ct)
    {
        var vc = await ProcessRunner.Run(payloads.Package("vcredist"), ["/install", "/quiet", "/norestart"], ct);
        if (vc.ExitCode is not (0 or 3010 or 1638)) throw new IOException("VC++ 运行库安装失败：" + vc.ExitCode);
        if (!File.Exists(Path.Combine(paths.Eapo, "EqualizerAPO.dll")) || state.OwnedComponents.Contains("eapo"))
        {
            Own("eapo");
            var stage = await payloads.ExtractInstaller(payloads.Package("eapo"), "eapo");
            try
            {
                var source = Directory.GetFiles(stage, "EqualizerAPO.dll", SearchOption.AllDirectories).Select(Path.GetDirectoryName).FirstOrDefault() ?? throw new IOException("APO 安装包结构未知。");
                Directory.CreateDirectory(paths.Eapo);
                foreach (var file in Directory.EnumerateFiles(source!, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(source!, file);
                    if (relative.StartsWith('$') || relative.StartsWith("config" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    var target = AtomicFile.Under(paths.Eapo, relative); new DeploymentJournal(paths).Copy(file, target);
                }
            }
            finally { PayloadManager.TryCleanupDirectory(stage); }
            using var key = Registry.LocalMachine.CreateSubKey("SOFTWARE\\EqualizerAPO"); key.SetValue("InstallPath", paths.Eapo); key.SetValue("ConfigPath", paths.Config);
        }
        using (var audio = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Audio"))
        {
            var oldProtected = audio.GetValue("DisableProtectedAudioDG");
            if (!File.Exists(Path.Combine(paths.Backups, "protected-audio.json"))) AtomicFile.Write(Path.Combine(paths.Backups, "protected-audio.json"), System.Text.Json.JsonSerializer.Serialize(oldProtected));
            audio.SetValue("DisableProtectedAudioDG", 1, RegistryValueKind.DWord);
        }
        var registration = await ProcessRunner.Run("regsvr32.exe", ["/s", Path.Combine(paths.Eapo, "EqualizerAPO.dll")], ct);
        if (registration.ExitCode != 0) throw new IOException("APO DLL 注册失败。");
        foreach (var device in endpoints.Enumerate().Where(d => d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16)) await new RegistryHelper(paths).AttachApo(device);
        await RegistryHelper.RestartAudio();
        await endpoints.WaitForCablesReady(ct);
    }
    public static IReadOnlyList<string> DetectMixers()
    {
        var found = new List<string>();
        foreach (var folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            foreach (var exe in new[] { "voicemeeterpro.exe", "voicemeeter8.exe", "voicemeeter.exe" })
                if (File.Exists(Path.Combine(folder, "VB", "Voicemeeter", exe))) found.Add(Path.GetFileNameWithoutExtension(exe));
            if (Directory.Exists(Path.Combine(folder, "Elgato", "WaveLink"))) found.Add("Elgato Wave Link");
        }
        using var packages = Registry.CurrentUser.OpenSubKey("Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\Repository\\Packages");
        if (packages?.GetSubKeyNames().Any(n => n.Contains("Elgato.WaveLink", StringComparison.OrdinalIgnoreCase)) == true) found.Add("Elgato Wave Link (Store)");
        return found.Distinct().ToArray();
    }
    public async Task Uninstall(WasapiRelayEngine relay)
    {
        var devices = endpoints.Enumerate();
        var physical = devices.FirstOrDefault(d => d.Id == state.OriginalDefaultId && d.IsEnabled) ?? devices.FirstOrDefault(d => d.Id == state.OutputDeviceId && d.IsEnabled && d.Kind == EndpointKind.Physical)
            ?? throw new InvalidOperationException("请连接物理耳机后再卸载，以便恢复系统声音。");
        Directory.CreateDirectory(paths.Backups);
        if (Directory.Exists(paths.Library)) new EqManager().Backup(paths.Library, Path.Combine(paths.Backups, "eq-before-uninstall-" + DateTime.Now.ToString("yyyyMMddHHmmssfff") + ".zip"));
        state.UninstallPending = true; store.Save(state);
        await relay.Stop();
        endpoints.SetDefaultAll(physical.Id);
        using (var policy = new PolicyConfigInterop()) foreach (var role in state.OriginalDefaultRoles)
            if (devices.Any(d => d.Id == role.Value && d.IsEnabled)) policy.SetDefault(role.Value, role.Key);
        foreach (var device in devices.Where(d => d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16 or EndpointKind.CableCapture))
        {
            await new RegistryHelper(paths).RestoreEndpoint(device);
            if (state.EndpointSnapshots.TryGetValue(device.Id, out var saved))
            {
                using var policy = new PolicyConfigInterop(); policy.SetEnabled(device.Id, true);
                if (saved.Format != null) policy.WriteFormat(device.Id, saved.Format);
                else if (saved.Channels > 0) policy.SetFormat(device.Id, saved.Channels, saved.SampleRate, saved.Bits);
                policy.SetEnabled(device.Id, saved.Enabled);
            }
        }
        var original = Path.Combine(paths.Backups, "original-config.txt");
        if (File.Exists(original)) File.Copy(original, Path.Combine(paths.Config, "config.txt"), true);
        else if (File.Exists(Path.Combine(paths.Config, "config.txt"))) AtomicFile.Write(Path.Combine(paths.Config, "config.txt"), "# ArtTune One-Click removed\n");
        if (state.OwnedComponents.Contains("vbcable") && devices.Any(d => d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16 or EndpointKind.CableCapture))
        {
            await payloads.VerifyPackage("vbcable");
            var stage = payloads.StageZip("vbcable");
            try
            {
                var code = (await ProcessRunner.Run(Directory.GetFiles(stage, "VBCABLE_Setup_x64.exe", SearchOption.AllDirectories).Single(), ["-u", "-h"])).ExitCode;
                if (code is not (0 or 1 or 3010)) throw new IOException("声卡卸载失败，请使用官方驱动安装包卸载。");
            }
            finally { PayloadManager.TryCleanupDirectory(stage); }
        }
        if (state.OwnedComponents.Contains("eapo"))
        {
            var apo = Path.Combine(paths.Eapo, "EqualizerAPO.dll");
            var code = File.Exists(apo) ? (await ProcessRunner.Run("regsvr32.exe", ["/u", "/s", apo])).ExitCode : 0;
            if (code != 0) throw new IOException("APO 注销失败。");
            // Shared/pre-existing directories are never recursively removed.
            using var key = Registry.LocalMachine.OpenSubKey("SOFTWARE\\EqualizerAPO", true); key?.DeleteValue("InstallPath", false); key?.DeleteValue("ConfigPath", false);
            var protectedBackup = Path.Combine(paths.Backups, "protected-audio.json");
            if (File.Exists(protectedBackup))
            {
                using var audio = Registry.LocalMachine.CreateSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Audio");
                using var value = System.Text.Json.JsonDocument.Parse(File.ReadAllText(protectedBackup));
                if (value.RootElement.ValueKind == System.Text.Json.JsonValueKind.Null) audio.DeleteValue("DisableProtectedAudioDG", false);
                else audio.SetValue("DisableProtectedAudioDG", value.RootElement.GetInt32(), RegistryValueKind.DWord);
            }
        }
        if (state.OwnedComponents.Contains("reaplugs") && Directory.Exists(Path.Combine(paths.Vst, "ReaPlugs")))
        {
            var uninstall = Directory.GetFiles(Path.Combine(paths.Vst, "ReaPlugs"), "*uninstall*.exe").FirstOrDefault();
            if (uninstall != null) await ProcessRunner.Install(uninstall, ["/S"], CancellationToken.None);
        }
        await RegistryHelper.RestartAudio(); new DeploymentJournal(paths).Restore();
        try { await RegistryHelper.AutoStart(false); } catch (Exception e) { Log.Warning(e, "Failed to clear AutoStart task during uninstall"); }
        try { await RegistryHelper.ResumeOnce(false); } catch (Exception e) { Log.Warning(e, "Failed to clear ResumeOnce task during uninstall"); }
        await RegistryHelper.RestartAudio();
        state.Installed = false; state.InstallStep = 0; state.RebootPending = false; state.UninstallPending = false; store.Save(state);
    }
}
