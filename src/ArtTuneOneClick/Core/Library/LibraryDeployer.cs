using ArtTuneOneClick.Core.Installer;
namespace ArtTuneOneClick.Core.Library;
public sealed class LibraryDeployer(AppPaths paths)
{
    public void Deploy(string zip)
    {
        Directory.CreateDirectory(paths.TuneRoot); Directory.CreateDirectory(paths.Backups);
        // Unpack outside the APO-watched config tree; extraction must not trigger
        // thousands of hot reloads while the current profile is active.
        var stage = Path.Combine(paths.Data, "staging", "library-" + Guid.NewGuid().ToString("N"));
        bool keepRollback = false;
        try
        {
            PayloadManager.ExtractZip(zip, stage);
            var candidates = new[] { stage }.Concat(Directory.GetDirectories(stage)).Concat(Directory.GetDirectories(stage).Select(d => Path.Combine(d, "library")));
            var source = candidates.FirstOrDefault(d => File.Exists(Path.Combine(d, "version.txt")) && new LibraryScanner().Scan(d).Games.Count > 0)
                ?? throw new InvalidDataException("压缩包不包含可识别的调音库。");
            if (Directory.Exists(paths.Library))
            {
                foreach (var file in Directory.EnumerateFiles(paths.Library, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "eq" && (f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(f) == EqAssignments.IndexFile)))
                {
                    var target = AtomicFile.Under(source, Path.GetRelativePath(paths.Library, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.Copy(file, target, true);
                }
            }
            var files = new List<FileUpdate>();
            void AddTree(string from, string to)
            {
                if (Directory.Exists(from)) foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                {
                    var target = AtomicFile.Under(to, Path.GetRelativePath(from, file));
                    if (FileUpdateTransaction.Different(file, target)) files.Add(new(file, target));
                }
            }
            AddTree(Path.Combine(source, "jsfx"), Path.Combine(paths.Vst, "ReaPlugs", "JS", "Effects", "ArtTuneKit"));
            AddTree(Path.Combine(source, "vst"), Path.Combine(paths.Vst, "ArtTuneKit"));
            AddTree(source, paths.Library);
            // No directory rename: an audio process, directory watcher or open working
            // directory can deny rename even when Administrators have FullControl.
            if (files.Count == 0) { new Audio.EapoConfigGenerator(paths).EnsureBoost(); return; }
            if (Directory.Exists(paths.Library))
            {
                var backup = Path.Combine(paths.Backups, "library-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".zip");
                System.IO.Compression.ZipFile.CreateFromDirectory(paths.Library, backup);
            }
            var journal = new DeploymentJournal(paths);
            journal.RecordFiles(files);
            // Publish the release stamp only after all configuration/plugin files commit.
            var ordered = files.OrderBy(f => f.Destination.Equals(Path.Combine(paths.Library, "version.txt"), StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToArray();
            try { FileUpdateTransaction.Apply(ordered, Path.Combine(stage, "rollback")); }
            catch (AggregateException) { keepRollback = true; throw; }
            new Audio.EapoConfigGenerator(paths).EnsureBoost();
        }
        finally
        {
            if (!keepRollback) PayloadManager.TryCleanupDirectory(stage);
        }
    }
}
