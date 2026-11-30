using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public sealed class HeSuViController(AppPaths paths)
{
    public async Task Apply(TuneVersion version, TuneProfile profile)
    {
        if (version.Channels != 8) return;
        var pre = File.ReadAllText(Path.Combine(version.Directory, profile.File));
        var hint = Regex.Match(pre, @"(?im)^###\s*HESUVI:\s*(.+?\.lnk)\s*$").Groups[1].Value;
        var link = version.Presets.FirstOrDefault(p => Path.GetFileName(p).Equals(hint, StringComparison.OrdinalIgnoreCase))
            ?? version.Presets.FirstOrDefault(p => Path.GetFileName(p).Equals($"{version.Game}_{version.Name}.lnk", StringComparison.OrdinalIgnoreCase));
        if (link == null) throw new FileNotFoundException("该版本缺少环绕预设快捷方式。");
        object? shell = null, shortcut = null;
        string args;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(link);
            string target = ((dynamic)shortcut).TargetPath;
            args = ((dynamic)shortcut).Arguments;
            if (!Path.GetFileName(target).Equals("HeSuVi.exe", StringComparison.OrdinalIgnoreCase) || !Regex.IsMatch(args, @"^[-a-zA-Z0-9_ .;/]+$"))
                throw new InvalidDataException("环绕快捷方式含有不支持的目标或参数。");
        }
        finally { if (shortcut != null) Marshal.FinalReleaseComObject(shortcut); if (shell != null) Marshal.FinalReleaseComObject(shell); }
        var executable = Path.Combine(paths.Config, "HeSuVi", "HeSuVi.exe");
        if (!File.Exists(executable)) throw new FileNotFoundException("环绕程序尚未部署。", executable);
        var result = await ProcessRunner.Run(executable, args.Split(' ', StringSplitOptions.RemoveEmptyEntries), timeoutSeconds: 20);
        if (result.ExitCode != 0) throw new IOException("环绕预设加载失败：" + result.Output);
    }
}
