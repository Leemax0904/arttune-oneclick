using System.Globalization;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public sealed class EapoConfigGenerator(AppPaths paths)
{
    public static string? Difference(string actual, string expected)
    {
        const string marker = "# DO NOT REMOVE HESUVI #";
        if (expected.Contains(marker) && !actual.Contains(marker)) return "缺少环绕组件保护标记，请重新应用预设";
        string[] commands(string text) => text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToArray();
        var active = commands(actual); var wanted = commands(expected);
        for (int i = 0; i < Math.Max(active.Length, wanted.Length); i++)
        {
            if (i >= active.Length) return "缺少配置项：" + wanted[i];
            if (i >= wanted.Length) return "多出的配置项：" + active[i];
            if (!active[i].Equals(wanted[i], StringComparison.OrdinalIgnoreCase)) return "配置项不同，应为「" + wanted[i] + "」，当前为「" + active[i] + "」";
        }
        return null;
    }
    public static string Generate(TuneVersion version, TuneProfile profile, string eqFile, string endpointId, bool bypass = false)
    {
        if (!version.Profiles.Contains(profile)) throw new ArgumentException("预设不属于当前版本。");
        var guid = System.Text.RegularExpressions.Regex.Match(endpointId, @"\{[0-9a-fA-F-]{36}\}$").Value;
        if (guid.Length == 0) throw new ArgumentException("音频设备 ID 无效。");
        if (Path.GetFileName(eqFile) != eqFile || eqFile.Contains('\n') || eqFile.Contains('\r')) throw new ArgumentException("EQ 文件名无效。");
        var basePath = $"ArtTuneDB\\library\\{version.Game}\\{version.Name}";
        string include(string file) => $"Include: {basePath}\\{file}\n";
        var name = version.Channels == 16 ? "Art Tune +" : "Art Tune";
        var result = $"# Managed by ArtTune One-Click\n# ---- {version.Channels}ch profile ({name}) ----\nDevice: {name} VB-Audio Virtual Cable {guid}\n";
        if (bypass) return result + "# BYPASS: tuning disabled; output gain and relay remain active\n# OUTPUT BOOST\nInclude: ArtTuneDB\\boost.txt\n";
        if (version.Channels == 16) result += "# 16ch TUNE\n" + include(profile.File);
        else result += "# PRE HESUVI\n" + include(profile.File) + "# DO NOT REMOVE HESUVI #\nInclude: HeSuVi\\hesuvi.txt\n";
        result += "# EQ\n" + include("eq\\" + eqFile);
        if (version.Channels == 8) result += "# POST HESUVI\n" + include(profile.PostFile ?? throw new InvalidDataException("缺少 POST 配置。"));
        return result + "# OUTPUT BOOST\nInclude: ArtTuneDB\\boost.txt\n";
    }
    public void ValidateFiles(TuneVersion version, TuneProfile profile, string eqFile)
    {
        foreach (var relative in new[] { profile.File, profile.PostFile, "eq/" + eqFile }.OfType<string>())
            if (!File.Exists(AtomicFile.Under(version.Directory, relative))) throw new FileNotFoundException("调音文件缺失：" + relative);
        if (version.Channels == 8 && !File.Exists(Path.Combine(paths.Config, "HeSuVi", "hesuvi.txt"))) throw new FileNotFoundException("环绕组件尚未部署。");
    }
    public void Write(string content) => AtomicFile.Write(Path.Combine(paths.Config, "config.txt"), content);
    public void UpdateBoostDb(double db)
    {
        if (!double.IsFinite(db) || db < -60 || db > 12) throw new ArgumentOutOfRangeException(nameof(db));
        AtomicFile.Write(Path.Combine(paths.TuneRoot, "boost.txt"), $"Preamp: {db.ToString("F1", CultureInfo.InvariantCulture)} dB\n");
    }
    public void EnsureBoost() { if (!File.Exists(Path.Combine(paths.TuneRoot, "boost.txt"))) UpdateBoostDb(0); }
}
