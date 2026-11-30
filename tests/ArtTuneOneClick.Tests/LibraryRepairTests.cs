using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Core.Installer;
using Xunit;
namespace ArtTuneOneClick.Tests;
public sealed class LibraryRepairTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, uint creation, uint flags, IntPtr template);
    private static (AppPaths Paths, string Zip) Fixture(TestDirectory d, string profileText = "# new profile", string version = "new")
    {
        var paths = new AppPaths(Path.Combine(d.Root, "eapo", "config"), Path.Combine(d.Root, "data"), vst: Path.Combine(d.Root, "vst"));
        var source = Path.Combine(d.Root, "release");
        Directory.CreateDirectory(Path.Combine(source, "Game", "V1", "eq"));
        File.WriteAllText(Path.Combine(source, "version.txt"), version);
        File.WriteAllText(Path.Combine(source, "Game", "V1", "Game_V1_16ch_Classic-LoGun.txt"), profileText);
        File.WriteAllText(Path.Combine(source, "Game", "V1", "eq", "Flat_EQ.txt"), "Preamp: 0 dB");
        var zip = Path.Combine(d.Root, "release.zip"); ZipFile.CreateFromDirectory(source, zip);
        return (paths, zip);
    }
    [Fact] public void ExistingLibraryCanBeUpdatedWhileDirectoryRenameIsDenied()
    {
        using var d = new TestDirectory(); var (paths, zip) = Fixture(d);
        Directory.CreateDirectory(Path.Combine(paths.Library, "Game", "V1", "eq"));
        var profile = Path.Combine(paths.Library, "Game", "V1", "Game_V1_16ch_Classic-LoGun.txt");
        File.WriteAllText(profile, "# old profile"); File.WriteAllText(Path.Combine(paths.Library, "version.txt"), "old");
        using var handle = CreateFile(paths.Library, 1, FileShare.Read | FileShare.Write, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
        Assert.False(handle.IsInvalid, "Unable to open directory handle: " + Marshal.GetLastWin32Error());
        Assert.ThrowsAny<IOException>(() => Directory.Move(paths.Library, paths.Library + "-rename-proof"));
        new LibraryDeployer(paths).Deploy(zip);
        Assert.Equal("# new profile", File.ReadAllText(profile));
        Assert.Equal("new", File.ReadAllText(Path.Combine(paths.Library, "version.txt")));
        Assert.True(Directory.Exists(paths.Library));
        Assert.Empty(Directory.GetDirectories(paths.TuneRoot, "library-stage-*"));
    }
    [Fact] public void UnchangedProfileIsNotReplacedEvenWhenLockedAgainstWriteAndDelete()
    {
        using var d = new TestDirectory(); var (paths, zip) = Fixture(d);
        new LibraryDeployer(paths).Deploy(zip);
        var profile = Path.Combine(paths.Library, "Game", "V1", "Game_V1_16ch_Classic-LoGun.txt");
        var before = File.GetLastWriteTimeUtc(profile);
        var backupsBefore = Directory.GetFiles(paths.Backups, "library-*.zip").Length;
        using (var locked = new FileStream(profile, FileMode.Open, FileAccess.Read, FileShare.Read)) new LibraryDeployer(paths).Deploy(zip);
        Assert.Equal(before, File.GetLastWriteTimeUtc(profile));
        Assert.Equal(backupsBefore, Directory.GetFiles(paths.Backups, "library-*.zip").Length);
    }
    [Fact] public void ChangedFileLockRollsBackEarlierFilesAndDoesNotCommitVersion()
    {
        using var d = new TestDirectory();
        var first = d.Write("live/first.txt", "original first");
        var lockedPath = d.Write("live/locked.txt", "original locked");
        var version = d.Write("live/version.txt", "old");
        var firstSource = d.Write("incoming/first.txt", "new first");
        var lockedSource = d.Write("incoming/locked.txt", "new locked");
        var versionSource = d.Write("incoming/version.txt", "new");
        using (var held = new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() => FileUpdateTransaction.Apply([new(firstSource, first), new(lockedSource, lockedPath), new(versionSource, version)], Path.Combine(d.Root, "rollback")));
            Assert.Equal("original first", File.ReadAllText(first));
            Assert.Equal("original locked", File.ReadAllText(lockedPath));
            Assert.Equal("old", File.ReadAllText(version));
        }
        Assert.Empty(Directory.GetFiles(Path.Combine(d.Root, "live"), "*.tmp"));
    }
    [Fact] public void NewlyCreatedFilesAreRemovedWhenLaterUpdateFails()
    {
        using var d = new TestDirectory(); var target = Path.Combine(d.Root, "live", "new.txt");
        var locked = d.Write("live/locked.txt", "original"); var source = d.Write("incoming/new.txt", "new");
        var other = d.Write("incoming/locked.txt", "replacement");
        using (var held = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<IOException>(() => FileUpdateTransaction.Apply([new(source, target), new(other, locked)], Path.Combine(d.Root, "rollback")));
        Assert.False(File.Exists(target)); Assert.Equal("original", File.ReadAllText(locked));
    }
    [Fact] public void LegacyBootIdIgnoresPowerShellProgressXml()
    {
        const string boot = "2026-11-28T02:17:43.5000000Z";
        Assert.Equal(StackInstaller.NormalizeBootId(boot + "\r\n\n#< CLIXML\n<Objs/>"), StackInstaller.NormalizeBootId(boot + "\r\n"));
    }
}
