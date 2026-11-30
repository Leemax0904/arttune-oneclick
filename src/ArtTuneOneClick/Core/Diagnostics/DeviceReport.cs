using System.Text;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Models;
using ArtTuneOneClick.Core.Native;
using Microsoft.Win32;
namespace ArtTuneOneClick.Core.Diagnostics;
public static class DeviceReport
{
    public static string Create(IEnumerable<AudioEndpointInfo> devices, string? selectedId, string? defaultId, bool showAll, IEnumerable<string> issues)
    {
        var report = new StringBuilder();
        report.AppendLine("ArtTune 设备识别报告");
        report.AppendLine("程序版本：" + typeof(DeviceReport).Assembly.GetName().Version);
        report.AppendLine("系统：" + System.Runtime.InteropServices.RuntimeInformation.OSDescription);
        report.AppendLine("已保存的输出：" + (selectedId ?? "无"));
        report.AppendLine("Windows 默认播放：" + (defaultId ?? "无"));
        report.AppendLine("显示其他播放设备：" + showAll);
        foreach (var d in devices)
        {
            report.AppendLine(); report.AppendLine(d.Name);
            report.AppendLine($"方向：{(d.Capture ? "录音" : "播放")}；状态：{d.StateLabel}；分类：{d.Kind}；可选输出：{OutputDeviceSelection.CanSelect(d)}");
            report.AppendLine($"驱动名称：{d.Description}；FormFactor：{d.FormFactor}");
            report.AppendLine($"格式：{d.Channels} 声道 / {d.SampleRate} Hz / {d.Bits} bit");
            report.AppendLine("端点 ID：" + d.Id);
        }
        report.AppendLine(); report.AppendLine("读取问题：");
        var warnings = issues.ToArray();
        if (warnings.Length == 0) report.AppendLine("无"); else foreach (var issue in warnings) report.AppendLine(issue);
        return report.ToString();
    }
    public static string RegistryAccess(IEnumerable<AudioEndpointInfo> devices)
    {
        var report = new StringBuilder("\n具体设备注册表访问检查（仅读取和打开句柄，不写值、不修改权限）：\n");
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        report.AppendLine("管理员运行：" + new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator));
        var access = new EndpointRegistryAccess(Registry.LocalMachine);
        foreach (var device in devices.Where(d => d.Kind is EndpointKind.Cable8 or EndpointKind.Cable16 or EndpointKind.CableCapture))
        foreach (var scope in new[] { "Properties", "FxProperties" })
        {
            string path = Native.RegistryHelper.EndpointKey(device) + "\\" + scope;
            report.AppendLine(device.Name + " · HKEY_LOCAL_MACHINE\\" + path);
            try { using var key = access.Read(path); report.AppendLine(key == null ? "读取：项不存在" : "读取具体值：允许"); }
            catch (IOException e) { report.AppendLine("读取：" + e.Message); }
            try { access.PreflightWrite(path); report.AppendLine("仅写值权限：允许"); }
            catch (IOException e) { report.AppendLine("仅写值权限：" + e.Message); }
        }
        return report.ToString();
    }
}
