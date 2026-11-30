using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Installer;
using ArtTuneOneClick.Models;
using Xunit;
namespace ArtTuneOneClick.Tests;
public sealed class TestDirectory : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "ArtTuneTests-" + Guid.NewGuid().ToString("N"));
    public TestDirectory() => Directory.CreateDirectory(Root);
    public string Write(string relative, string content = "# test\n") { var path = AtomicFile.Under(Root, relative); Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, content); return path; }
    public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
}
public sealed class LibraryTests
{
    [Fact] public void DiscoversFutureGamesWithoutHardcodedList()
    {
        using var dir = new TestDirectory();
        dir.Write("FutureGame/V42/FutureGame_V42_16ch_NewStyle-LoGun_HRIR-NewHead.txt");
        var library = new LibraryScanner().Scan(dir.Root); var version = Assert.Single(Assert.Single(library.Games).Versions);
        Assert.Equal(16, version.Channels); Assert.Equal("NewHead", Assert.Single(version.Profiles).Head); Assert.Contains("Flat_EQ.txt", version.EqFiles);
    }
    [Fact] public void EightChannelParsesStylesReleaseAndExperimentalFlag()
    {
        using var dir = new TestDirectory();
        foreach (var style in new[] { "", "_clean", "_streamer", "_ultra" }) dir.Write("BO7/V3/BO7_V3_pre" + style + ".txt");
        dir.Write("BO7/V3/BO7_V3_post.txt"); dir.Write("BO7/V3/LEQ - Release Time 2 (Insta).txt", "Set Release Time to 2");
        dir.Write("BO7/V4/BO7_V4_pre.txt"); dir.Write("BO7/V4/BO7_V4_post.txt");
        var versions = new LibraryScanner().Scan(dir.Root).Games.Single().Versions;
        Assert.True(versions.Single(v => v.Name == "V4").Experimental);
        var v3 = versions.Single(v => v.Name == "V3"); Assert.Equal(4, v3.Profiles.Count); Assert.Equal(2, v3.LeqRelease); Assert.Equal("Competitive", v3.Recommended.Style);
    }
    [Fact] public void MissingPostDoesNotProduceBrokenEightChannelPreset()
    { using var dir = new TestDirectory(); dir.Write("Game/V1/Game_V1_pre.txt"); Assert.Empty(new LibraryScanner().Scan(dir.Root).Games); }
    [Fact] public void SixteenChannelIgnoresMisleadingLeqNote()
    { using var dir = new TestDirectory(); dir.Write("Game/V1/Game_V1_16ch_ClassicPlus-UltraLoGun.txt"); dir.Write("Game/V1/LEQ - Release Time 2.txt"); Assert.Null(new LibraryScanner().Scan(dir.Root).Games.Single().Versions.Single().LeqRelease); }
    [Theory]
    [InlineData("TheaterClear", "KU100")]
    [InlineData("ClassicLEPlus", "KEMAR")]
    public void ParsesEveryDimension(string style, string head)
    { using var dir = new TestDirectory(); dir.Write($"MW4/V1/MW4_V1_16ch_{style}-UltraLoGun_HRIR-{head}.txt"); var p = new LibraryScanner().Scan(dir.Root).Games.Single().Versions.Single().Profiles.Single(); Assert.Equal(style, p.Style); Assert.Equal(head, p.Head); Assert.Equal("UltraLoGun", p.GunLevel); }
    [Fact] public void RealUpstreamReleaseHasAllExpectedProfiles()
    {
        using var temp = new TestDirectory();
        var root = Environment.GetEnvironmentVariable("ARTTUNE_TEST_LIBRARY");
        if (string.IsNullOrWhiteSpace(root))
        {
            var repository = new DirectoryInfo(AppContext.BaseDirectory);
            while (repository != null && !Directory.Exists(Path.Combine(repository.FullName, "payloads"))) repository = repository.Parent;
            Assert.NotNull(repository);
            var zip = Directory.GetFiles(Path.Combine(repository!.FullName, "payloads", "arttunedb"), "*.zip").Single();
            PayloadManager.ExtractZip(zip, temp.Root); root = temp.Root;
        }
        var library = new LibraryScanner().Scan(root!);
        Assert.True(library.Games.Count >= 5);
        var mw4 = library.Games.Single(g => g.Name == "MW4").Versions.Single(v => v.Name == "V1");
        Assert.Equal(60, mw4.Profiles.Count); Assert.Equal(6, mw4.Profiles.Select(p => p.Style).Distinct().Count()); Assert.Equal(5, mw4.Profiles.Select(p => p.GunLevel).Distinct().Count()); Assert.Equal(2, mw4.Profiles.Select(p => p.Head).Distinct().Count());
        Assert.Equal("MW4_V1_16ch_TheaterClear-UltraLoGun_HRIR-KU100.txt", mw4.Recommended.File);
        var bo7 = library.Games.Single(g => g.Name == "BO7").Versions;
        var v5 = bo7.Single(v => v.Name == "V5"); Assert.Equal(40, v5.Profiles.Count); Assert.Equal(15, v5.Profiles.Count(p => p.Deprecated)); Assert.Equal("ClassicPlus", v5.Recommended.Style);
        Assert.Equal(4, bo7.Single(v => v.Name == "V3").Profiles.Count);
        foreach (var v in library.Games.SelectMany(g => g.Versions)) foreach (var p in v.Profiles)
        {
            Assert.True(File.Exists(Path.Combine(v.Directory, p.File)));
            if (v.Channels == 8) { Assert.NotNull(p.PostFile); Assert.True(File.Exists(Path.Combine(v.Directory, p.PostFile))); }
        }
    }
}
public sealed class ConfigTests
{
    private const string Id = "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}";
    private static (TestDirectory Dir, TuneVersion Version) Fixture(bool sixteen)
    {
        var d = new TestDirectory(); d.Write(sixteen ? "Game/V1/Game_V1_16ch_Classic-UltraLoGun.txt" : "Game/V1/Game_V1_pre.txt");
        if (!sixteen) d.Write("Game/V1/Game_V1_post.txt");
        return (d, new LibraryScanner().Scan(d.Root).Games.Single().Versions.Single());
    }
    [Fact] public void EightChannelOutputMatchesSpecificationExactly()
    {
        var (d, v) = Fixture(false); using (d)
        {
            var actual = EapoConfigGenerator.Generate(v, v.Profiles[0], "Flat_EQ.txt", Id);
            Assert.Equal("# Managed by ArtTune One-Click\n# ---- 8ch profile (Art Tune) ----\nDevice: Art Tune VB-Audio Virtual Cable {11111111-2222-3333-4444-555555555555}\n# PRE HESUVI\nInclude: ArtTuneDB\\library\\Game\\V1\\Game_V1_pre.txt\n# DO NOT REMOVE HESUVI #\nInclude: HeSuVi\\hesuvi.txt\n# EQ\nInclude: ArtTuneDB\\library\\Game\\V1\\eq\\Flat_EQ.txt\n# POST HESUVI\nInclude: ArtTuneDB\\library\\Game\\V1\\Game_V1_post.txt\n# OUTPUT BOOST\nInclude: ArtTuneDB\\boost.txt\n", actual);
        }
    }
    [Fact] public void SixteenHasNoHesuviAndIncludesBoostLast()
    { var (d, v) = Fixture(true); using(d) { var actual=EapoConfigGenerator.Generate(v,v.Profiles[0],"Flat_EQ.txt",Id); Assert.Contains("Device: Art Tune + VB-Audio Virtual Cable",actual); Assert.DoesNotContain("HeSuVi\\",actual); Assert.Contains("# 16ch TUNE",actual); Assert.EndsWith("Include: ArtTuneDB\\boost.txt\n",actual); } }
    [Fact] public void BypassKeepsOutputGainButOmitsTuningAndHeadphoneEq()
    { var(d,v)=Fixture(true); using(d){var actual=EapoConfigGenerator.Generate(v,v.Profiles[0],"Flat_EQ.txt",Id,true); Assert.Contains("Device:",actual); Assert.Contains("Include: ArtTuneDB\\boost.txt",actual); Assert.DoesNotContain("HeSuVi\\",actual); Assert.DoesNotContain("\\library\\",actual);}}
    [Theory] [InlineData(13)] [InlineData(-61)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)]
    public void InvalidBoostRejected(double db) { using var d=new TestDirectory(); Assert.Throws<ArgumentOutOfRangeException>(()=>new EapoConfigGenerator(new(d.Root,d.Root)).UpdateBoostDb(db)); }
    [Fact] public void GainUsesInvariantDecimalAndIsNotOverwritten()
    { using var d=new TestDirectory(); var g=new EapoConfigGenerator(new(d.Root,d.Root)); var old=System.Globalization.CultureInfo.CurrentCulture; try {System.Globalization.CultureInfo.CurrentCulture=new("fr-FR");g.UpdateBoostDb(3.5);g.EnsureBoost();Assert.Equal("Preamp: 3.5 dB\n",File.ReadAllText(Path.Combine(d.Root,"ArtTuneDB","boost.txt")));}finally{System.Globalization.CultureInfo.CurrentCulture=old;} }
    [Theory] [InlineData("bad")] [InlineData("{not-a-guid}")]
    public void InvalidEndpointRejected(string id) { var(d,v)=Fixture(true);using(d)Assert.Throws<ArgumentException>(()=>EapoConfigGenerator.Generate(v,v.Profiles[0],"Flat_EQ.txt",id)); }
    [Theory] [InlineData("../config.txt")] [InlineData("a\nInclude: evil.txt")]
    public void EqPathInjectionRejected(string eq){var(d,v)=Fixture(true);using(d)Assert.Throws<ArgumentException>(()=>EapoConfigGenerator.Generate(v,v.Profiles[0],eq,Id));}
}
public sealed class SafetyTests
{
    [Theory]
    [InlineData(false,"VB-Audio Virtual Cable",1,"Anything",EndpointKind.Cable8)]
    [InlineData(false,"VB-Audio Virtual Cable",2,"Art Tune",EndpointKind.Cable16)]
    [InlineData(true,"VB-Audio Virtual Cable",2,"Output",EndpointKind.CableCapture)]
    [InlineData(false,"Realtek Audio",1,"Art Tune headphones",EndpointKind.Physical)]
    [InlineData(false,"VB-Audio Hi-Fi Cable",1,"Art Tune",EndpointKind.OtherVirtual)]
    public void DeviceMatchingUsesDriverAndFormFactor(bool capture,string description,int factor,string name,EndpointKind expected) => Assert.Equal(expected,AudioEndpointInfo.Classify(capture,description,factor,name));
    [Theory] [InlineData("../escape.txt")] [InlineData("C:\\Windows\\evil.txt")] [InlineData("nested/../../evil")]
    public void TraversalRejected(string relative){using var d=new TestDirectory();Assert.Throws<InvalidDataException>(()=>AtomicFile.Under(d.Root,relative));}
    [Fact] public void ZipSlipRejectedBeforeWritingOutsideStage()
    {using var d=new TestDirectory();var zip=Path.Combine(d.Root,"bad.zip");using(var a=System.IO.Compression.ZipFile.Open(zip,System.IO.Compression.ZipArchiveMode.Create)){using var w=new StreamWriter(a.CreateEntry("../escape.txt").Open());w.Write("bad");}Assert.Throws<InvalidDataException>(()=>PayloadManager.ExtractZip(zip,Path.Combine(d.Root,"stage")));Assert.False(File.Exists(Path.Combine(d.Root,"escape.txt")));}
    [Fact] public void DuplicateCableEndpointsAreNotChosenArbitrarily()
    {var d=new AudioEndpointInfo("id","name",false,true,8,48000,24,"VB-Audio Virtual Cable",1);Assert.Throws<InvalidOperationException>(()=>Core.Audio.EndpointManager.Require([d,d],EndpointKind.Cable8));}
    [Fact] public void StatePreservesResumeCheckpointAndCreatesRecoveryCopy()
    {using var d=new TestDirectory();var store=new StateStore(new(d.Root,d.Root));var state=new AppState{InstallStep=4,RebootPending=true,BoostDb=4.5};store.Save(state);state.InstallStep=5;store.Save(state);var loaded=store.Load();Assert.Equal(5,loaded.InstallStep);Assert.True(loaded.RebootPending);Assert.Equal(4.5,loaded.BoostDb);Assert.True(File.Exists(Path.Combine(d.Root,"state.json.bak")));}
    [Theory] [InlineData("Include: evil.txt")] [InlineData("VSTPlugin: Library evil.dll")] [InlineData("Copy: L=R")]
    public void EqImportRejectsNonEqDirectives(string content)
    {using var d=new TestDirectory();d.Write("Game/V1/Game_V1_16ch_Classic-LoGun.txt");var v=new LibraryScanner().Scan(d.Root).Games.Single().Versions.Single();var file=d.Write("input.txt",content);Assert.Throws<InvalidDataException>(()=>new EqManager().Import(v,file));}
    [Fact] public void EqBackupAndRestoreRoundTripPreservesExistingFile()
    {using var d=new TestDirectory();var eq=d.Write("Game/V1/eq/Custom.txt","Preamp: -3 dB");var zip=Path.Combine(d.Root,"backup.zip");new EqManager().Backup(d.Root,zip);File.WriteAllText(eq,"Preamp: 0 dB");new EqManager().Restore(d.Root,zip);Assert.Equal("Preamp: -3 dB",File.ReadAllText(eq));Assert.Equal("Preamp: 0 dB",File.ReadAllText(eq+".bak"));}
}
