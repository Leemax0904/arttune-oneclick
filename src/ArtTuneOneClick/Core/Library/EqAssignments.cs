using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Library;
public static class EqAssignments
{
    public const string IndexFile = "ArtTune-EQ-index.json";
    public static string Key(TuneVersion version) => version.Game + "/" + version.Name;
    public static void MigrateLegacy(AppState state)
    {
        if (!string.IsNullOrWhiteSpace(state.Game) && !string.IsNullOrWhiteSpace(state.Version) && !string.IsNullOrWhiteSpace(state.EqFile))
            state.EqSelections.TryAdd(state.Game + "/" + state.Version, state.EqFile);
    }
    public static string Remembered(AppState state, TuneVersion version)
    {
        MigrateLegacy(state);
        return state.EqSelections.GetValueOrDefault(Key(version)) ?? "Flat_EQ.txt";
    }
    public static IReadOnlyList<string> Files(TuneVersion version)
    {
        var directory = Path.Combine(version.Directory, "eq");
        var files = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.txt").Select(Path.GetFileName).OfType<string>().ToList() : [];
        if (!files.Contains("Flat_EQ.txt", StringComparer.OrdinalIgnoreCase)) files.Add("Flat_EQ.txt");
        return files.OrderBy(f => f.Equals("Flat_EQ.txt", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static string Resolve(AppState state, TuneVersion version)
    {
        var remembered = Remembered(state, version);
        return Files(version).FirstOrDefault(f => f.Equals(remembered, StringComparison.OrdinalIgnoreCase)) ?? "Flat_EQ.txt";
    }
    public static void Remember(AppState state, TuneVersion version, string file)
    {
        if (Path.GetFileName(file) != file || !Files(version).Contains(file, StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException("该 EQ 不属于当前游戏版本。");
        state.EqSelections[Key(version)] = file;
    }
    public static EqIndex Index(TuneVersion version)
    {
        var file = Path.Combine(version.Directory, "eq", IndexFile);
        if (!File.Exists(file)) return new();
        try { return JsonSerializer.Deserialize<EqIndex>(File.ReadAllText(file)) ?? new(); }
        catch (JsonException e) { throw new InvalidDataException("EQ 版本记录已损坏，请从备份恢复：" + file, e); }
    }
    public static string Fingerprint(TuneVersion version)
    {
        // Refuse automatic cross-version reuse when no unambiguous target exists.
        if (version.Targets.Count != 1 || !File.Exists(version.Targets[0])) return "";
        var normalized = string.Join("\n", File.ReadLines(version.Targets[0]).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).Select(l => Regex.Replace(l, @"\s+", " ")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
    public static void RecordImport(TuneVersion version, string file, string? headphone)
    {
        var index = Index(version);
        index.Files[file] = new(headphone?.Trim() ?? "", Fingerprint(version), DateTime.UtcNow, version.Game, version.Name);
        AtomicFile.Write(Path.Combine(version.Directory, "eq", IndexFile), JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true }));
    }
    public static void Label(TuneVersion version, string file, string? headphone)
    {
        if (file.Equals("Flat_EQ.txt", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(file) != file || !File.Exists(Path.Combine(version.Directory, "eq", file))) throw new InvalidDataException("请选择已有的个人 EQ 后再保存耳机备注。");
        var index = Index(version);
        // Labelling a legacy file does not establish which target generated it.
        index.Files[file] = index.Files.TryGetValue(file, out var existing)
            ? existing with { Headphone = headphone?.Trim() ?? "" }
            : new(headphone?.Trim() ?? "", "", DateTime.MinValue, version.Game, version.Name);
        AtomicFile.Write(Path.Combine(version.Directory, "eq", IndexFile), JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true }));
    }
    public static string Status(TuneVersion version, string file)
    {
        if (file.Equals("Flat_EQ.txt", StringComparison.OrdinalIgnoreCase)) return "默认直通 · 未做耳机补偿";
        if (Path.GetFileName(file) != file || !File.Exists(AtomicFile.Under(Path.Combine(version.Directory, "eq"), file))) return "文件缺失 · 临时使用默认 EQ";
        if (!Index(version).Files.TryGetValue(file, out var metadata)) return "旧 EQ · 未记录目标曲线";
        var current = Fingerprint(version);
        if (metadata.TargetFingerprint.Length == 0) return "旧 EQ · 未记录目标曲线";
        if (current.Length == 0) return "待核对 · 未找到唯一的目标曲线";
        return current == metadata.TargetFingerprint ? "已配置 · 目标曲线记录一致" : "目标曲线已变化 · 建议重新生成 EQ";
    }
    public static IReadOnlyList<EqAssignment> Overview(AppState state, IEnumerable<TuneGame> games)
    {
        return games.SelectMany(g => g.Versions).Select(v =>
        {
            var file = Remembered(state, v); var index = Index(v);
            return new EqAssignment(v, file, index.Files.GetValueOrDefault(file)?.Headphone ?? "", Status(v, file),
                string.Join("、", v.Targets.Select(Path.GetFileName)));
        }).ToArray();
    }
    public static bool CanReuse(TuneVersion source, string file, TuneVersion destination)
    {
        if (file.Equals("Flat_EQ.txt", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(file) != file || !File.Exists(Path.Combine(source.Directory, "eq", file))) return false;
        if (!Index(source).Files.TryGetValue(file, out var metadata)) return false;
        var fingerprint = Fingerprint(destination);
        return fingerprint.Length > 0 && fingerprint == Fingerprint(source) && fingerprint == metadata.TargetFingerprint;
    }
}
