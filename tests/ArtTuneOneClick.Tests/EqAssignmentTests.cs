using System.IO.Compression;
using System.Text.Json;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Models;
using Xunit;
namespace ArtTuneOneClick.Tests;
public sealed class EqAssignmentTests
{
    private static TuneVersion Version(TestDirectory d, string game, string version, string target = "20 1\n1000 0\n20000 -2")
    {
        d.Write($"{game}/{version}/{game}_{version}_16ch_Classic-LoGun.txt");
        d.Write($"{game}/{version}/{game}_Target_{version}.txt", target);
        d.Write($"{game}/{version}/eq/Flat_EQ.txt", "Preamp: 0 dB");
        return new LibraryScanner().Scan(d.Root).Games.Single(g => g.Name == game).Versions.Single(v => v.Name == version);
    }
    [Fact] public void DifferentVersionsRememberDifferentEqEvenWhenFileNamesMatch()
    {
        using var d = new TestDirectory(); var first = Version(d, "BO7", "V3"); var second = Version(d, "BO7", "V5");
        d.Write("BO7/V3/eq/MyHeadphone.txt", "Preamp: -3 dB"); d.Write("BO7/V5/eq/MyHeadphone.txt", "Preamp: -5 dB");
        var state = new AppState(); EqAssignments.Remember(state, first, "MyHeadphone.txt"); EqAssignments.Remember(state, second, "Flat_EQ.txt");
        Assert.Equal("MyHeadphone.txt", EqAssignments.Resolve(state, first)); Assert.Equal("Flat_EQ.txt", EqAssignments.Resolve(state, second));
        EqAssignments.Remember(state, second, "MyHeadphone.txt");
        var restored = JsonSerializer.Deserialize<AppState>(JsonSerializer.Serialize(state))!;
        Assert.Equal("MyHeadphone.txt", EqAssignments.Resolve(restored, first)); Assert.Equal("MyHeadphone.txt", EqAssignments.Resolve(restored, second));
    }
    [Fact] public void LegacySelectionMigratesWithoutOverwritingAnExistingAssociation()
    {
        var state = new AppState { Game = "BO7", Version = "V3", EqFile = "Old.txt" };
        EqAssignments.MigrateLegacy(state); Assert.Equal("Old.txt", state.EqSelections["BO7/V3"]);
        state.EqSelections["BO7/V3"] = "New.txt"; EqAssignments.MigrateLegacy(state); Assert.Equal("New.txt", state.EqSelections["BO7/V3"]);
    }
    [Fact] public void MissingEqFallsBackWithoutDeletingTheRememberedAssociation()
    {
        using var d = new TestDirectory(); var v = Version(d, "BO7", "V3"); var state = new AppState(); state.EqSelections["BO7/V3"] = "Missing.txt";
        Assert.Equal("Flat_EQ.txt", EqAssignments.Resolve(state, v)); Assert.Equal("Missing.txt", EqAssignments.Remembered(state, v));
        Assert.Contains("文件缺失", EqAssignments.Overview(state, [new("BO7", [v])])[0].Status);
    }
    [Fact] public void ImportRecordsHeadphoneVersionAndTargetAndDoesNotOverwriteDuplicate()
    {
        using var d = new TestDirectory(); var v = Version(d, "BO7", "V3"); var source = d.Write("incoming/eq.txt", "Preamp: -3 dB\nFilter 1: ON PK Fc 1000 Hz Gain 1 dB Q 1");
        var manager = new EqManager(); var first = manager.Import(v, source, "我的耳机"); var second = manager.Import(v, source, "我的耳机");
        Assert.NotEqual(first, second); Assert.StartsWith("我的耳机_BO7_V3_", first);
        var metadata = EqAssignments.Index(v).Files[first]; Assert.Equal("我的耳机", metadata.Headphone); Assert.Equal("V3", metadata.SourceVersion); Assert.Equal(EqAssignments.Fingerprint(v), metadata.TargetFingerprint);
    }
    [Fact] public void EqualTargetsPermitReuseAcrossVersionsAndReusedFileBelongsToDestination()
    {
        using var d = new TestDirectory(); var first = Version(d, "BO7", "V3", "# Target A\n20   1\n1000 0\n20000 -2\n"); var second = Version(d, "OTHER", "V99");
        var source = d.Write("incoming.txt", "Preamp: -4 dB"); var manager = new EqManager(); var file = manager.Import(first, source, "Headphones");
        Assert.True(EqAssignments.CanReuse(first, file, second)); var reused = manager.Reuse(first, file, second);
        Assert.True(File.Exists(Path.Combine(second.Directory, "eq", reused))); Assert.Equal("OTHER", EqAssignments.Index(second).Files[reused].SourceGame);
    }
    [Fact] public void DifferentTargetRejectsReuseAndChangedTargetIsFlagged()
    {
        using var d = new TestDirectory(); var first = Version(d, "BO7", "V3"); var second = Version(d, "BO7", "V5", "20 8\n1000 0\n20000 -2");
        var file = new EqManager().Import(first, d.Write("incoming.txt", "Preamp: -4 dB"));
        Assert.False(EqAssignments.CanReuse(first, file, second)); Assert.Throws<InvalidDataException>(() => new EqManager().Reuse(first, file, second));
        File.WriteAllText(first.Targets[0], "20 12\n1000 0\n20000 -2"); Assert.Contains("已变化", EqAssignments.Status(first, file)); Assert.False(EqAssignments.CanReuse(first, file, second));
    }
    [Fact] public void UntrackedLegacyEqIsKeptButCannotBeAutomaticallyReused()
    {
        using var d = new TestDirectory(); var first = Version(d, "BO7", "V3"); var second = Version(d, "BO7", "V5"); d.Write("BO7/V3/eq/Legacy.txt", "Preamp: -3 dB");
        Assert.Contains("旧 EQ", EqAssignments.Status(first, "Legacy.txt")); Assert.False(EqAssignments.CanReuse(first, "Legacy.txt", second));
    }
    [Fact] public void LabellingALegacyEqDoesNotFalselyCertifyItsTarget()
    {
        using var d = new TestDirectory(); var first = Version(d, "BO7", "V3"); var second = Version(d, "BO7", "V5"); d.Write("BO7/V3/eq/Legacy.txt", "Preamp: -3 dB");
        EqAssignments.Label(first, "Legacy.txt", "My headphone");
        Assert.Equal("My headphone", EqAssignments.Index(first).Files["Legacy.txt"].Headphone);
        Assert.Contains("旧 EQ", EqAssignments.Status(first, "Legacy.txt")); Assert.False(EqAssignments.CanReuse(first, "Legacy.txt", second));
    }
    [Fact] public void EqBackupRestoresTargetMetadataAlongsideTheCurve()
    {
        using var d = new TestDirectory(); var v = Version(d, "BO7", "V3"); var file = new EqManager().Import(v, d.Write("incoming.txt", "Preamp: -4 dB"), "My Headphone");
        var backup = Path.Combine(d.Root, "backup.zip"); new EqManager().Backup(d.Root, backup);
        using (var zip = ZipFile.OpenRead(backup)) Assert.Contains(zip.Entries, e => e.FullName.EndsWith(EqAssignments.IndexFile));
        File.Delete(Path.Combine(v.Directory, "eq", file)); File.Delete(Path.Combine(v.Directory, "eq", EqAssignments.IndexFile));
        new EqManager().Restore(d.Root, backup); Assert.Equal("My Headphone", EqAssignments.Index(v).Files[file].Headphone); Assert.Contains("一致", EqAssignments.Status(v, file));
    }
    [Fact] public void LibraryUpdatePreservesEqMetadataAndExposesChangedTarget()
    {
        using var d = new TestDirectory(); var paths = new AppPaths(Path.Combine(d.Root, "eapo", "config"), Path.Combine(d.Root, "data"), vst: Path.Combine(d.Root, "vst"));
        Directory.CreateDirectory(Path.Combine(paths.Library, "Game", "V1", "eq"));
        var profile = Path.Combine(paths.Library, "Game", "V1", "Game_V1_16ch_Classic-LoGun.txt"); File.WriteAllText(profile, "# profile");
        var target = Path.Combine(paths.Library, "Game", "V1", "Game_Target_V1.txt"); File.WriteAllText(target, "20 1\n1000 0");
        File.WriteAllText(Path.Combine(paths.Library, "version.txt"), "old");
        var version = new LibraryScanner().Scan(paths.Library).Games.Single().Versions.Single();
        var imported = new EqManager().Import(version, d.Write("incoming.txt", "Preamp: -4 dB"), "My headphone");
        var release = Path.Combine(d.Root, "release"); Directory.CreateDirectory(Path.Combine(release, "Game", "V1"));
        File.WriteAllText(Path.Combine(release, "version.txt"), "new");
        File.WriteAllText(Path.Combine(release, "Game", "V1", Path.GetFileName(profile)), "# updated profile");
        File.WriteAllText(Path.Combine(release, "Game", "V1", Path.GetFileName(target)), "20 6\n1000 0");
        var zip = Path.Combine(d.Root, "release.zip"); ZipFile.CreateFromDirectory(release, zip); new LibraryDeployer(paths).Deploy(zip);
        var updated = new LibraryScanner().Scan(paths.Library).Games.Single().Versions.Single();
        Assert.Equal("My headphone", EqAssignments.Index(updated).Files[imported].Headphone); Assert.Contains("已变化", EqAssignments.Status(updated, imported));
    }
    [Theory] [InlineData("BO7", "V3", 8, "Art Tune")] [InlineData("MW4", "V1", 16, "Art Tune +")] [InlineData("BF6", "V1", 8, "Art Tune")]
    public void EmbeddedChineseGuidesLoadAndUseTheSelectedEndpoint(string game, string name, int channels, string endpoint)
    {
        var version = new TuneVersion(game, name, "unused", channels, [], [], [], [], null, false);
        var text = GameSettingsGuide.Chinese(version, true, "我的耳机");
        Assert.Contains("**本预设游戏输出：" + endpoint + "**", text); Assert.Contains("中文", text); Assert.Contains("我的耳机", text);
        Assert.True(System.Text.RegularExpressions.Regex.Matches(text, @"[\u4e00-\u9fff]").Count > 300);
        if (game == "BF6") Assert.Contains("音量合成器", text); else Assert.Contains("Speaker Output", text);
    }
    [Fact] public void CorrectingArtTuneDefaultsDoesNotClobberVoicemeeterOrPhysicalDefaults()
    {
        AudioEndpointInfo device(string id, string description, int formFactor = 1) => new(id, description, false, true, 2, 48000, 24, description, formFactor);
        var devices = new[] { device("8", "VB-Audio Virtual Cable"), device("16", "VB-Audio Virtual Cable", 2), device("vm", "VB-Audio Voicemeeter VAIO"), device("hp", "Realtek Audio") };
        Assert.True(EndpointManager.IsArtTuneDefault("8", devices)); Assert.True(EndpointManager.IsArtTuneDefault("16", devices));
        Assert.False(EndpointManager.IsArtTuneDefault("vm", devices)); Assert.False(EndpointManager.IsArtTuneDefault("hp", devices));
    }
}
