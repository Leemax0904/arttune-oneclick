using System.Security.Cryptography;
using System.Text.Json;
namespace ArtTuneOneClick.Core.Installer;
public sealed record DeployedFile(string Path, string? Backup, string Sha256);
/// <summary>Write-ahead file receipts. Restore only paths inside this audio stack.</summary>
public sealed class DeploymentJournal(AppPaths paths)
{
    private string JournalPath => Path.Combine(paths.Data, "deployment-files.json");
    private Dictionary<string, DeployedFile> Read() => File.Exists(JournalPath)
        ? JsonSerializer.Deserialize<Dictionary<string, DeployedFile>>(File.ReadAllText(JournalPath))! : new(StringComparer.OrdinalIgnoreCase);
    private void Validate(string file)
    {
        if (!new[] { paths.Eapo, paths.Vst }.Any(root => Path.GetFullPath(file).StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("文件不在音频组件目录内。");
    }
    public void Record(string source, string destination)
    {
        var entries = Read(); RecordCore(entries, source, destination);
        AtomicFile.Write(JournalPath, JsonSerializer.Serialize(entries));
    }
    public void RecordFiles(IEnumerable<FileUpdate> files)
    {
        var entries = Read(); foreach (var file in files) RecordCore(entries, file.Source, file.Destination);
        AtomicFile.Write(JournalPath, JsonSerializer.Serialize(entries));
    }
    private void RecordCore(Dictionary<string, DeployedFile> entries, string source, string destination)
    {
        Validate(destination);
        string? backup = entries.TryGetValue(destination, out var existing) ? existing.Backup : null;
        if (existing == null && File.Exists(destination))
        {
            backup = Path.Combine(paths.Backups, "files", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.GetDirectoryName(backup)!); File.Copy(destination, backup);
        }
        using var stream = File.OpenRead(source);
        entries[destination] = new(destination, backup, Convert.ToHexString(SHA256.HashData(stream)));
    }
    public void Copy(string source, string destination)
    { Record(source, destination); CopyIfDifferent(source, destination); }
    private static void CopyIfDifferent(string source, string destination)
    {
        if (File.Exists(destination) && new FileInfo(source).Length == new FileInfo(destination).Length)
        {
            using var left = File.OpenRead(source); using var right = File.OpenRead(destination);
            if (SHA256.HashData(left).AsSpan().SequenceEqual(SHA256.HashData(right))) return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!); File.Copy(source, destination, true);
    }
    public void CopyTree(string source, string destination)
    {
        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
        var entries = Read(); foreach (var file in files) RecordCore(entries, file, AtomicFile.Under(destination, Path.GetRelativePath(source, file)));
        AtomicFile.Write(JournalPath, JsonSerializer.Serialize(entries));
        foreach (var file in files) CopyIfDifferent(file, AtomicFile.Under(destination, Path.GetRelativePath(source, file)));
    }
    public void RecordTree(string source, string destination)
    {
        var entries = Read(); foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)) RecordCore(entries, file, AtomicFile.Under(destination, Path.GetRelativePath(source, file)));
        AtomicFile.Write(JournalPath, JsonSerializer.Serialize(entries));
    }
    public void Restore()
    {
        var entries = Read();
        foreach (var entry in entries.Values)
        {
            Validate(entry.Path);
            if (entry.Backup != null)
            {
                var backupRoot = Path.GetFullPath(paths.Backups).TrimEnd('\\') + "\\";
                if (!Path.GetFullPath(entry.Backup).StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(entry.Backup)) throw new IOException("原文件备份缺失：" + entry.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(entry.Path)!); File.Copy(entry.Backup, entry.Path, true);
            }
            else if (File.Exists(entry.Path))
            {
                using var stream = File.OpenRead(entry.Path); var hash = Convert.ToHexString(SHA256.HashData(stream)); stream.Dispose();
                if (hash != entry.Sha256)
                {
                    var modified = Path.Combine(paths.Backups, "modified-files", Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(entry.Path));
                    Directory.CreateDirectory(Path.GetDirectoryName(modified)!); File.Copy(entry.Path, modified);
                }
                File.Delete(entry.Path);
            }
        }
        foreach (var dir in entries.Keys.Select(Path.GetDirectoryName).OfType<string>().Distinct().OrderByDescending(d => d.Length))
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        if (File.Exists(JournalPath)) File.Move(JournalPath, JournalPath + ".removed-" + DateTime.Now.ToString("yyyyMMddHHmmss"));
    }
}
