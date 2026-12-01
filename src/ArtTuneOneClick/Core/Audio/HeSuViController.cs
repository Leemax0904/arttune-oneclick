using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public sealed class HeSuViController(AppPaths paths)
{
    public static IReadOnlyList<string> ParseArguments(string args)
    {
        if (string.IsNullOrWhiteSpace(args) || args.IndexOfAny(['\r', '\n', '\0']) >= 0) throw new InvalidDataException("环绕快捷方式含有不支持的目标或参数。");
        var parsed = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;
        foreach (char c in args)
        {
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (current.Length > 0) { parsed.Add(current.ToString()); current.Clear(); }
                continue;
            }
            current.Append(c);
        }
        if (inQuotes) throw new InvalidDataException("环绕快捷方式参数引号未闭合。");
        if (current.Length > 0) parsed.Add(current.ToString());
        if (parsed.Count == 0 || parsed.Any(token => !Regex.IsMatch(token, @"^[-a-zA-Z0-9_ .;/+()\\]+$")))
            throw new InvalidDataException("环绕快捷方式含有不支持的目标或参数。");
        return parsed;
    }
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
            if (!Path.GetFileName(target).Equals("HeSuVi.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("环绕快捷方式含有不支持的目标或参数。");
        }
        finally { if (shortcut != null) Marshal.FinalReleaseComObject(shortcut); if (shell != null) Marshal.FinalReleaseComObject(shell); }
        var arguments = ParseArguments(args);
        var executable = Path.Combine(paths.Config, "HeSuVi", "HeSuVi.exe");
        if (!File.Exists(executable)) throw new FileNotFoundException("环绕程序尚未部署。", executable);
        var result = await ProcessRunner.Run(executable, arguments, timeoutSeconds: 20);
        if (result.ExitCode != 0) throw new IOException("环绕预设加载失败：" + result.Output);
    }
}
