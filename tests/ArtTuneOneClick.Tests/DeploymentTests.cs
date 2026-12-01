using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Installer;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Core.Audio;
using Xunit;
namespace ArtTuneOneClick.Tests;
public sealed class DeploymentTests
{
    private static string PayloadRoot()
    {
        var repository=new DirectoryInfo(AppContext.BaseDirectory);
        while(repository!=null&&!Directory.Exists(Path.Combine(repository.FullName,"payloads")))repository=repository.Parent;
        return Path.Combine(repository?.FullName??throw new DirectoryNotFoundException("Fetch payloads before integration tests."),"payloads");
    }
    [Fact] public async Task ActualOfflinePayloadsMatchEveryRecordedHash()
    {
        using var d=new TestDirectory();var p=new AppPaths(Path.Combine(d.Root,"eapo","config"),d.Root,PayloadRoot(),Path.Combine(d.Root,"vst"));
        var payloads=new PayloadManager(p);await payloads.Verify();Assert.True(payloads.Manifest.Packages.Count>=11);
    }
    [Fact] public void ActualReleaseHasEveryReferencedSpatialPlugin()
    {
        using var d=new TestDirectory();var p=new AppPaths(Path.Combine(d.Root,"eapo","config"),Path.Combine(d.Root,"data"),PayloadRoot(),Path.Combine(d.Root,"vst"));
        new LibraryDeployer(p).Deploy(new PayloadManager(p).Package("arttunedb"));
        foreach(var v in new LibraryScanner().Scan(p.Library).Games.SelectMany(g=>g.Versions))foreach(var profile in v.Profiles)
            foreach(var dep in PluginDependencies.Read(p,v,profile).Where(f=>f.EndsWith(".jsfx",StringComparison.OrdinalIgnoreCase)||(f.Contains("ArtTuneKit")&&f.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))))
                Assert.True(File.Exists(dep),"Referenced plugin missing: "+dep);
    }
    [Fact] public async Task FailedStepIsNotCommittedAndResumeSkipsCompletedSteps()
    {
        using var d=new TestDirectory(); var store=new StateStore(new(d.Root,d.Root)); var state=new Models.AppState();
        await Assert.ThrowsAsync<IOException>(()=>InstallSequence.Run(state,()=>store.Save(state),step=>step==3?Task.FromException(new IOException("simulated interruption")):Task.CompletedTask));
        Assert.Equal(2,store.Load().InstallStep);
        var restored=store.Load();var executed=new List<int>();await InstallSequence.Run(restored,()=>store.Save(restored),step=>{executed.Add(step);return Task.CompletedTask;});
        Assert.Equal(Enumerable.Range(3,7),executed);Assert.Equal(9,store.Load().InstallStep);
    }
    [Fact] public async Task CancellationDoesNotAdvanceCheckpoint()
    {
        var state=new Models.AppState{InstallStep=4};using var ct=new CancellationTokenSource();ct.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>InstallSequence.Run(state,()=>{},_=>Task.CompletedTask,ct.Token));Assert.Equal(4,state.InstallStep);
    }
    [Fact] public void JournalRestoresOriginalEvenAfterRepeatedDeployment()
    {
        using var d=new TestDirectory(); var paths=new AppPaths(Path.Combine(d.Root,"eapo","config"),Path.Combine(d.Root,"data"),vst:Path.Combine(d.Root,"vst"));
        var original=d.Write("eapo/config/HeSuVi/config.txt","original"); var update=d.Write("update.txt","first");
        new DeploymentJournal(paths).Copy(update,original);File.WriteAllText(update,"second");new DeploymentJournal(paths).Copy(update,original);
        new DeploymentJournal(paths).Restore();Assert.Equal("original",File.ReadAllText(original));
    }
    [Fact] public void JournalBacksUpModifiedNewFilesBeforeRemoval()
    {
        using var d=new TestDirectory();var paths=new AppPaths(Path.Combine(d.Root,"eapo","config"),Path.Combine(d.Root,"data"),vst:Path.Combine(d.Root,"vst"));
        var source=d.Write("source.txt","installed");var target=Path.Combine(paths.Config,"new.txt");new DeploymentJournal(paths).Copy(source,target);File.WriteAllText(target,"user modified");
        new DeploymentJournal(paths).Restore();Assert.False(File.Exists(target));Assert.Contains(Directory.GetFiles(Path.Combine(paths.Backups,"modified-files")),f=>File.ReadAllText(f)=="user modified");
    }
    [Fact] public void JournalRejectsFileOutsideComponentRoots()
    {using var d=new TestDirectory();var p=new AppPaths(Path.Combine(d.Root,"eapo","config"),Path.Combine(d.Root,"data"),vst:Path.Combine(d.Root,"vst"));var file=d.Write("source.txt");Assert.Throws<InvalidDataException>(()=>new DeploymentJournal(p).Copy(file,Path.Combine(d.Root,"outside.txt")));}
    [Fact] public void LibraryUpdateKeepsEqAndBoostAndBacksUpOldLibrary()
    {
        using var d=new TestDirectory();var p=new AppPaths(Path.Combine(d.Root,"eapo","config"),Path.Combine(d.Root,"data"),vst:Path.Combine(d.Root,"vst"));
        Directory.CreateDirectory(Path.Combine(p.Library,"Game","V1","eq"));File.WriteAllText(Path.Combine(p.Library,"Game","V1","eq","Custom.txt"),"Preamp: -4 dB");
        new EapoConfigGenerator(p).UpdateBoostDb(5.5);
        var src=Path.Combine(d.Root,"incoming");Directory.CreateDirectory(Path.Combine(src,"Game","V1","eq"));File.WriteAllText(Path.Combine(src,"version.txt"),"new");
        File.WriteAllText(Path.Combine(src,"Game","V1","Game_V1_16ch_Classic-UltraLoGun.txt"),"# new");File.WriteAllText(Path.Combine(src,"Game","V1","eq","Flat_EQ.txt"),"Preamp: 0 dB");
        var zip=Path.Combine(d.Root,"incoming.zip");System.IO.Compression.ZipFile.CreateFromDirectory(src,zip);new LibraryDeployer(p).Deploy(zip);
        Assert.Equal("Preamp: -4 dB",File.ReadAllText(Path.Combine(p.Library,"Game","V1","eq","Custom.txt")));Assert.Equal("Preamp: 5.5 dB\n",File.ReadAllText(Path.Combine(p.TuneRoot,"boost.txt")));Assert.NotEmpty(Directory.GetFiles(p.Backups,"library-*.zip"));
    }
    [Fact] public async Task CorruptedPayloadStopsBeforeDeployment()
    {
        using var d=new TestDirectory();var packages=new List<PayloadPackage>();foreach(var c in new[]{"vbcable","eapo","hesuvi","reaplugs","arttunedb","hrir","vcredist"}){d.Write(c+".zip","bad");packages.Add(new(c,c+".zip","1",new string('0',64),3,"https://example.com"));}
        d.Write("manifest.json",System.Text.Json.JsonSerializer.Serialize(new PayloadManifest(1,"test",packages)));await Assert.ThrowsAsync<InvalidDataException>(()=>new PayloadManager(new(d.Root,d.Root,d.Root)).Verify());
    }
    [Fact] public async Task SinglePackageVerificationDoesNotRequireUnrelatedPayloads()
    {
        using var d=new TestDirectory();
        var file=d.Write("vbcable.zip","ok");
        var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("ok")));
        var packages=new PayloadPackage[]{new("vbcable","vbcable.zip","45",hash,2,"https://example.com"),new("leq","missing.exe","1",new string('0',64),10,"https://example.com")};
        d.Write("manifest.json",System.Text.Json.JsonSerializer.Serialize(new PayloadManifest(1,"test",packages)));
        var pm=new PayloadManager(new(d.Root,d.Root,d.Root));
        await pm.VerifyPackage("vbcable");
        await Assert.ThrowsAsync<FileNotFoundException>(()=>pm.Verify());
    }

    [Fact] public void ExistingCustomEqualizerApoIsReusedAndZombieRegistryIsIgnored()
    {
        var custom = AppPaths.ResolveExistingEapo(@"D:\Audio\EqualizerAPO", @"D:\Audio\EqualizerAPO\config", p => p.Equals(@"D:\Audio\EqualizerAPO\EqualizerAPO.dll", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(@"D:\Audio\EqualizerAPO", custom.InstallPath);
        Assert.Equal(@"D:\Audio\EqualizerAPO\config", custom.ConfigPath);
        var zombie = AppPaths.ResolveExistingEapo(@"D:\Deleted\EqualizerAPO", @"D:\Deleted\EqualizerAPO\config", _ => false);
        Assert.NotEqual(@"D:\Deleted\EqualizerAPO", zombie.InstallPath);
    }
    [Fact] public void RoutingModeDefaultsToWindowsListenAndPreservesExternalMixer()
    {
        Assert.Equal(Models.AudioRoutingModes.WindowsListen, Models.AudioRoutingModes.Normalize(new Models.AppState()));
        Assert.Equal(Models.AudioRoutingModes.ExternalMixer, Models.AudioRoutingModes.Normalize(new Models.AppState { UseRelay = false }));
        Assert.Equal(Models.AudioRoutingModes.BuiltInRelay, Models.AudioRoutingModes.Normalize(new Models.AppState { RoutingMode = Models.AudioRoutingModes.BuiltInRelay }));
    }
    [Fact] public async Task VerifySucceedsWithoutOptionalLeqPayload()
    {
        using var d = new TestDirectory();
        var packages = new List<PayloadPackage>();
        foreach (var c in new[] { "vbcable", "eapo", "hesuvi", "reaplugs", "arttunedb", "hrir", "vcredist" })
        {
            d.Write(c + ".bin", "ok-" + c);
            var bytes = System.Text.Encoding.UTF8.GetBytes("ok-" + c);
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            packages.Add(new(c, c + ".bin", "1", hash, bytes.Length, "https://example.com"));
        }
        d.Write("manifest.json", System.Text.Json.JsonSerializer.Serialize(new PayloadManifest(1, "test", packages)));
        var pm = new PayloadManager(new(d.Root, d.Root, d.Root));
        await pm.Verify();
        Assert.False(pm.HasPackage("leq"));
    }
    [Fact] public async Task ExtractInstallerHandlesZipDirectlyWithoutSevenZip()
    {
        using var d = new TestDirectory();
        var src = Path.Combine(d.Root, "src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "EqualizerAPO.dll"), "stub");
        var zip = Path.Combine(d.Root, "eapo.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(src, zip);
        var pm = new PayloadManager(new(d.Root, d.Root, d.Root));
        var staged = await pm.ExtractInstaller(zip, "eapo");
        try { Assert.True(File.Exists(Path.Combine(staged, "EqualizerAPO.dll"))); }
        finally { PayloadManager.TryCleanupDirectory(staged); }
    }
}
