using System.IO.Compression;
using System.Text.RegularExpressions;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Library;
public sealed class EqManager
{
    public string EnsureFlat(TuneVersion version)
    {
        var path = Path.Combine(version.Directory, "eq", "Flat_EQ.txt");
        if (!File.Exists(path)) AtomicFile.Write(path, "# No headphone correction\nPreamp: 0 dB\n");
        return path;
    }
    public string Import(TuneVersion version, string source, string? headphone = null)
    {
        var content = File.ReadAllText(source);
        if (content.Length > 512_000) throw new InvalidDataException("EQ 文件过大。");
        // EQ import must not introduce arbitrary Include, VSTPlugin or command instructions.
        foreach (var line in content.Split('\n').Select(l => l.Trim()))
            if (line.Length != 0 && !line.StartsWith('#') && !Regex.IsMatch(line, @"^(Preamp|Filter(?:\s+\d+)?|GraphicEQ):", RegexOptions.IgnoreCase))
                throw new InvalidDataException("请导入 Squig.link 的 Equalizer APO 文本格式，仅支持 Preamp / Filter / GraphicEQ。");
        if (!Regex.IsMatch(content, @"(?im)^\s*(Filter|GraphicEQ|Preamp)")) throw new InvalidDataException("未找到 EQ 参数。");
        var label = string.IsNullOrWhiteSpace(headphone) ? "" : Regex.Replace(headphone.Trim(), @"[\\/:*?""<>|\p{C}]", "_") + "_";
        if (label.Length > 60) label = label[..60] + "_";
        var name = label + version.Game + "_" + version.Name + "_" + Path.GetFileNameWithoutExtension(source) + ".txt";
        var target = AtomicFile.Under(Path.Combine(version.Directory, "eq"), name);
        if (File.Exists(target)) target = Path.Combine(Path.GetDirectoryName(target)!, Path.GetFileNameWithoutExtension(name) + "_" + Guid.NewGuid().ToString("N")[..8] + ".txt");
        AtomicFile.Write(target, content);
        EqAssignments.RecordImport(version, Path.GetFileName(target), headphone);
        return Path.GetFileName(target);
    }
    public string Reuse(TuneVersion source, string file, TuneVersion destination)
    {
        if (!EqAssignments.CanReuse(source, file, destination)) throw new InvalidDataException("两个版本的目标曲线不同，或源 EQ 未记录目标曲线，不能直接复用。请为当前版本生成 EQ。");
        var metadata = EqAssignments.Index(source).Files[file];
        return Import(destination, Path.Combine(source.Directory, "eq", file), metadata.Headphone);
    }
    public void Backup(string library, string zip)
    {
        using var archive = ZipFile.Open(zip, ZipArchiveMode.Create);
        foreach (var file in Directory.EnumerateFiles(library, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "eq" && (f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(f) == EqAssignments.IndexFile)))
            archive.CreateEntryFromFile(file, Path.GetRelativePath(library, file).Replace('\\', '/'));
    }
    public void Restore(string library, string zip)
    {
        using var archive = ZipFile.OpenRead(zip);
        foreach (var entry in archive.Entries)
        {
            var target = AtomicFile.Under(library, entry.FullName);
            if (Path.GetFileName(Path.GetDirectoryName(target)) != "eq" || (!target.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(target) != EqAssignments.IndexFile)) throw new InvalidDataException("备份包含非 EQ 文件。");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) File.Copy(target, target + ".bak", true);
            using var reader = new StreamReader(entry.Open()); AtomicFile.Write(target, reader.ReadToEnd());
        }
    }
}
