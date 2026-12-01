using Microsoft.Win32;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Native;
public sealed class RegistryHelper(AppPaths paths)
{
    public static string LeqScript => Path.Combine(AppContext.BaseDirectory, "Resources", "LEQ-Engine.ps1");
    public static string EndpointKey(AudioEndpointInfo d) => $"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\{(d.Capture ? "Capture" : "Render")}\\{d.Guid}";
    private const string FxBase = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d}";
    public static bool ApoAttached(AudioEndpointInfo d)
    {
        var access = new EndpointRegistryAccess(Registry.LocalMachine);
        using var key = access.Read(EndpointKey(d) + "\\FxProperties");
        using var child = access.Read("SOFTWARE\\EqualizerAPO\\Child APOs\\" + d.Guid);
        return child != null && Enumerable.Range(1, 7).Any(i => (key?.GetValue(FxBase + "," + i) as string)?.Equals("{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", StringComparison.OrdinalIgnoreCase) == true);
    }
    public async Task AttachApo(AudioEndpointInfo d)
    {
        EndpointRegistryAccess.Validate(d, renderOnly: true);
        await BackupEndpoint(d);
        var fx = EndpointKey(d) + "\\FxProperties";
        var child = "SOFTWARE\\EqualizerAPO\\Child APOs\\" + d.Guid;
        // LFX/GFX is the upstream LEQ engine's supported chain. Original slot values
        // are retained under Child APOs; rerunning never backs up our own APO as a child.
        var access = new EndpointRegistryAccess(Registry.LocalMachine);
        access.EnsureSubKey(EndpointKey(d), "FxProperties");
        access.PreflightWrite(fx);
        using (var existing = access.Read(child))
        if (existing == null)
        {
            using var original = access.Read(fx, required: true)!;
            using var key = Registry.LocalMachine.CreateSubKey(child);
            foreach (int slot in new[] { 1, 2, 5, 6, 7 })
            {
                var name = FxBase + "," + slot; var value = EndpointRegistryAccess.Value(original, name);
                key.SetValue(name, value?.Value ?? "!VALUE", value?.Kind ?? RegistryValueKind.String);
            }
            foreach (var item in new Dictionary<string, string> { ["Version"] = "2", ["PreMixChild"] = "", ["PostMixChild"] = "", ["AllowSilentBufferModification"] = "true" }) key.SetValue(item.Key, item.Value);
        }
        var values = new Dictionary<string, RegistryDatum?>
        {
            [FxBase + ",1"] = new(RegistryValueKind.String, "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}"),
            [FxBase + ",2"] = new(RegistryValueKind.String, "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}")
        };
        foreach (int slot in new[] { 5, 6, 7, 13, 14, 15 }) values[FxBase + "," + slot] = null;
        values["{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5"] = null;
        access.Apply(access.Changes(fx, values));
        if (!ApoAttached(d)) throw new IOException("APO 挂载校验失败。");
    }
    public async Task BackupEndpoint(AudioEndpointInfo d)
    {
        EndpointRegistryAccess.Validate(d);
        Directory.CreateDirectory(paths.Backups);
        var backup = Path.Combine(paths.Backups, "endpoint-" + d.Guid + ".reg");
        if (!File.Exists(backup))
        {
            var content = new EndpointRegistryAccess(Registry.LocalMachine).Capture(EndpointKey(d));
            AtomicFile.Write(backup, content, System.Text.Encoding.Unicode);
        }
        if (!EndpointRegistryBackup.Read(File.ReadAllText(backup), EndpointKey(d)).ContainsKey("Properties")) throw new IOException("原设备备份不完整，请保留备份并导出诊断报告：" + backup);
        var childMarker = backup + ".child-state";
        if (!File.Exists(childMarker))
        {
            using var child = new EndpointRegistryAccess(Registry.LocalMachine).Read("SOFTWARE\\EqualizerAPO\\Child APOs\\" + d.Guid);
            if (child != null)
            {
                var result = await ProcessRunner.Run("reg.exe", ["export", "HKLM\\SOFTWARE\\EqualizerAPO\\Child APOs\\" + d.Guid, backup + ".child.reg", "/y"]);
                if (result.ExitCode != 0) throw new IOException("备份原音效链失败：" + result.Output);
            }
            AtomicFile.Write(childMarker, child == null ? "absent" : "present");
        }
    }
    public async Task RestoreEndpoint(AudioEndpointInfo d)
    {
        if (d.Kind is not (EndpointKind.Cable8 or EndpointKind.Cable16 or EndpointKind.CableCapture) || !Guid.TryParse(d.Guid, out _)) throw new InvalidOperationException("仅允许恢复已识别的 ArtTune 虚拟声卡。");
        var backup = Path.Combine(paths.Backups, "endpoint-" + d.Guid + ".reg");
        if (!File.Exists(backup)) return;
        try
        {
            var restorer = new EndpointRegistryRestore(Registry.LocalMachine);
            restorer.Apply(restorer.Plan(EndpointKey(d), File.ReadAllText(backup)));
        }
        catch (Exception e) { throw new IOException($"恢复设备 {d.Name} 的音效注册表失败（{EndpointKey(d)}）。撤销尚未完成，请保留备份后重试。{e.Message}", e); }
        Registry.LocalMachine.DeleteSubKeyTree("SOFTWARE\\EqualizerAPO\\Child APOs\\" + d.Guid, false);
        if (File.Exists(backup + ".child.reg"))
        {
            var childResult = await ProcessRunner.Run("reg.exe", ["import", backup + ".child.reg"]);
            if (childResult.ExitCode != 0) throw new IOException("恢复原音效链失败：" + childResult.Output);
        }
    }
    public static Task RestartAudio() => ProcessRunner.PowerShell("Restart-Service -Name Audiosrv -Force -ErrorAction Stop; $svc = Get-Service Audiosrv; if($svc.Status -ne 'Running'){ Start-Service Audiosrv -ErrorAction SilentlyContinue }; $svc.WaitForStatus('Running', [TimeSpan]::FromSeconds(15)); if((Get-Service Audiosrv).Status -ne 'Running'){throw 'Windows Audio 服务未运行'}; Start-Sleep -Milliseconds 400");
    public static async Task ResumeOnce(bool enable)
    {
        // ! keeps the RunOnce entry until successful execution. Actual completion removes it.
        using var key = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\RunOnce");
        if (enable) key.SetValue("!ArtTuneOneClickResume", $"\"{Environment.ProcessPath}\" --resume"); else key.DeleteValue("!ArtTuneOneClickResume", false);
        if (enable)
            await ProcessRunner.PowerShell($"$a=New-ScheduledTaskAction -Execute {ProcessRunner.QuotePs(Environment.ProcessPath!)} -Argument '--resume'; $t=New-ScheduledTaskTrigger -AtLogOn -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name); Register-ScheduledTask -TaskName ArtTuneOneClickResume -Action $a -Trigger $t -RunLevel Highest -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -Force | Out-Null");
        else
            await ProcessRunner.PowerShell("if(Get-ScheduledTask -TaskName ArtTuneOneClickResume -ErrorAction SilentlyContinue){Unregister-ScheduledTask -TaskName ArtTuneOneClickResume -Confirm:$false}");
    }
    public static async Task AutoStart(bool enable)
    {
        // An elevated executable is skipped by the Run key. A per-user logon task
        // with highest privileges is required for this manifest.
        if (enable) await ProcessRunner.PowerShell($"$a=New-ScheduledTaskAction -Execute {ProcessRunner.QuotePs(Environment.ProcessPath!)} -Argument '--tray'; $t=New-ScheduledTaskTrigger -AtLogOn -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name); Register-ScheduledTask -TaskName ArtTuneOneClick -Action $a -Trigger $t -RunLevel Highest -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -Force | Out-Null");
        else await ProcessRunner.PowerShell("if(Get-ScheduledTask -TaskName ArtTuneOneClick -ErrorAction SilentlyContinue){Unregister-ScheduledTask -TaskName ArtTuneOneClick -Confirm:$false}");
    }
}
