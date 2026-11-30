using System.Security.Cryptography;
namespace ArtTuneOneClick.Core.Installer;
public sealed record FileUpdate(string Source, string Destination);
/// <summary>Keep directory identities stable; commit changed files and restore them on failure.</summary>
public static class FileUpdateTransaction
{
    public static bool Different(string source, string destination)
    {
        if (!File.Exists(destination) || new FileInfo(source).Length != new FileInfo(destination).Length) return true;
        using var left = File.OpenRead(source); using var right = File.OpenRead(destination);
        return !SHA256.HashData(left).AsSpan().SequenceEqual(SHA256.HashData(right));
    }
    public static void Apply(IReadOnlyList<FileUpdate> changes, string rollbackDirectory)
    {
        if (changes.Count == 0) return;
        Directory.CreateDirectory(rollbackDirectory);
        var originals = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        // Capture every original before writing anything, including the version stamp.
        foreach (var change in changes)
        {
            if (!File.Exists(change.Destination)) { originals.Add(change.Destination, null); continue; }
            var backup = AtomicFile.Under(rollbackDirectory, Guid.NewGuid().ToString("N"));
            File.Copy(change.Destination, backup); originals.Add(change.Destination, backup);
        }
        var committed = new List<string>();
        try
        {
            foreach (var change in changes) { AtomicFile.Copy(change.Source, change.Destination); committed.Add(change.Destination); }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            var failures = new List<Exception> { failure };
            foreach (var destination in committed.AsEnumerable().Reverse())
            {
                try
                {
                    if (originals[destination] is { } backup) AtomicFile.Copy(backup, destination);
                    else if (File.Exists(destination)) File.Delete(destination);
                }
                catch (Exception rollbackFailure) when (rollbackFailure is IOException or UnauthorizedAccessException) { failures.Add(rollbackFailure); }
            }
            if (failures.Count > 1) throw new AggregateException("文件更新失败，部分文件恢复也失败。备份位于：" + rollbackDirectory, failures);
            throw new IOException("调音文件更新失败，已恢复本次修改。请关闭占用该文件的编辑器或游戏后重试。具体原因：" + failure.Message, failure);
        }
    }
}
