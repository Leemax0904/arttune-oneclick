using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Updates;
using Xunit;

namespace ArtTuneOneClick.Tests;
public sealed class AppUpdateTests
{
    private const string Feed = "https://updates.example.test/latest.json";
    private static readonly byte[] Package = Encoding.UTF8.GetBytes("MZ-isolated-test-fixture-never-executed");
    private static AppUpdateManifest Manifest(string version = "0.2.0") => new(1, AppUpdateService.Product, version, "https://files.example.test/setup.exe", Package.Length, Convert.ToHexString(SHA256.HashData(Package)), "新的版本说明");
    [Fact] public async Task NewerVersionIsOfferedAndEquivalentVersionIsNot()
    {
        using var temp = new TestDirectory(); using var http = Client(_ => Json(Manifest("0.1.9.0"))); using var updater = new AppUpdateService(new(data: temp.Root), http);
        Assert.Null(await updater.Check(Feed, "0.1.9")); Assert.Equal("0.1.9.0", (await updater.Check(Feed, "0.1.8"))!.Version);
    }
    [Fact] public async Task DownloadIsVerifiedCachedAndNeverTouchesUserSettings()
    {
        using var temp = new TestDirectory(); var settings = temp.Write("state.json", "keep settings"); var eq = temp.Write("personal-eq.txt", "Preamp: -5 dB"); int calls = 0;
        using var http = Client(_ => { calls++; return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Package) }; }); using var updater = new AppUpdateService(new(data: temp.Root), http);
        var file = await updater.Download(Manifest()); Assert.True(await AppUpdateService.Verify(file, Manifest()));
        Assert.Equal(file, await updater.Download(Manifest())); Assert.Equal(1, calls);
        Assert.Equal("keep settings", File.ReadAllText(settings)); Assert.Equal("Preamp: -5 dB", File.ReadAllText(eq)); Assert.Empty(Directory.GetFiles(temp.Root, "*.partial", SearchOption.AllDirectories));
        var start = updater.InstallerStart(file, Manifest()); Assert.Equal(file, start.FileName); Assert.Contains("/NORESTART", start.ArgumentList); Assert.Contains("/ARTTUNEUPDATE=1", start.ArgumentList); // Do not execute.
    }
    [Fact] public async Task ChangedCachedInstallerMustBeDownloadedAgain()
    {
        using var temp = new TestDirectory(); int calls = 0; using var http = Client(_ => { calls++; return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Package) }; }); using var updater = new AppUpdateService(new(data: temp.Root), http);
        var file = await updater.Download(Manifest()); File.WriteAllBytes(file, Package.Select(b => (byte)(b ^ 1)).ToArray());
        await updater.Download(Manifest()); Assert.Equal(2, calls); Assert.True(await AppUpdateService.Verify(file, Manifest()));
    }
    [Fact] public async Task HashMismatchLeavesNoPartialOrInstaller()
    {
        using var temp = new TestDirectory(); using var http = Client(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Package) }); using var updater = new AppUpdateService(new(data: temp.Root), http);
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.Download(Manifest() with { Sha256 = new string('0', 64) }));
        Assert.Empty(Directory.GetFiles(temp.Root, "*", SearchOption.AllDirectories));
    }
    [Fact] public async Task HtmlDownloadPageIsRejectedEvenWithMatchingLengthAndHash()
    {
        using var temp = new TestDirectory(); byte[] html = Encoding.UTF8.GetBytes("<html>download page</html>");
        using var http = Client(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(html) }); using var updater = new AppUpdateService(new(data: temp.Root), http);
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.Download(Manifest() with { Size = html.Length, Sha256 = Convert.ToHexString(SHA256.HashData(html)) }));
        Assert.Empty(Directory.GetFiles(temp.Root, "*", SearchOption.AllDirectories));
    }
    [Fact] public async Task CancellationDuringDownloadRemovesPartialData()
    {
        using var temp = new TestDirectory(); using var cancellation = new CancellationTokenSource();
        using var http = Client(_ => new(HttpStatusCode.OK) { Content = new StreamContent(new CancelStream(Package, cancellation)) }); using var updater = new AppUpdateService(new(data: temp.Root), http);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updater.Download(Manifest(), ct: cancellation.Token));
        Assert.Empty(Directory.GetFiles(temp.Root, "*", SearchOption.AllDirectories));
    }
    [Theory] [InlineData("http://example.test/latest.json")] [InlineData("https://user:secret@example.test/latest.json")] [InlineData("file:///C:/test.json")] [InlineData("https://example.test/latest.json#fragment")]
    public void UpdateSourceMustBePublicHttps(string source) => Assert.Throws<InvalidDataException>(() => AppUpdateService.Https(source));
    [Theory] [InlineData("../0.2.0")] [InlineData("0.2.0/other")] [InlineData("0.2.0-beta")] [InlineData("v0.2.0")] [InlineData("0.2")]
    public void UnsafeOrUnsupportedVersionsCannotBecomeFileNames(string version) => Assert.Throws<InvalidDataException>(() => AppUpdateService.Validate(Manifest(version)));
    [Fact] public void InvalidProductSizeSchemaAndHashAreRejected()
    {
        foreach (var manifest in new[] { Manifest() with { Product = "OtherApp" }, Manifest() with { SchemaVersion = 2 }, Manifest() with { Size = 0 }, Manifest() with { Size = AppUpdateService.MaximumSize + 1 }, Manifest() with { Sha256 = "bad" }, Manifest() with { DownloadUrl = "http://files.test/setup.exe" } })
            Assert.Throws<InvalidDataException>(() => AppUpdateService.Validate(manifest));
    }
    [Fact] public async Task BadAndOversizedFeedsDoNotReportNoUpdates()
    {
        using var temp = new TestDirectory();
        foreach (var text in new[] { "<html>not JSON</html>", new string(' ', 65537) })
        {
            using var http = Client(_ => new(HttpStatusCode.OK) { Content = new StringContent(text) }); using var updater = new AppUpdateService(new(data: temp.Root), http);
            await Assert.ThrowsAsync<InvalidDataException>(() => updater.Check(Feed, "0.1.9"));
        }
    }
    [Fact] public async Task OlderReleaseDoesNotOfferDowngrade()
    {
        using var temp = new TestDirectory(); using var http = Client(_ => Json(Manifest("0.1.8"))); using var updater = new AppUpdateService(new(data: temp.Root), http);
        Assert.Null(await updater.Check(Feed, "0.1.9"));
    }
    [Fact] public void InstallerLaunchCannotEscapeDownloadDirectory()
    {
        using var temp = new TestDirectory(); using var updater = new AppUpdateService(new(data: temp.Root));
        Assert.Throws<InvalidDataException>(() => updater.InstallerStart(Path.Combine(temp.Root, "elsewhere.exe"), Manifest()));
    }
    [Fact] public async Task CheckManyFallsBackToSecondarySourceWhenPrimaryFails()
    {
        using var temp = new TestDirectory();
        const string mirror1 = "https://primary.example.test/latest.json";
        const string mirror2 = "https://fallback.example.test/latest.json";
        using var http = Client(req => req.RequestUri!.AbsoluteUri == mirror1
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : Json(Manifest("0.2.0")));
        using var updater = new AppUpdateService(new(data: temp.Root), http);
        var offer = await updater.CheckMany([mirror1, mirror2], "0.1.9");
        Assert.NotNull(offer);
        Assert.Equal("0.2.0", offer!.Version);
    }
    [Fact] public async Task DownloadFallsBackToSecondaryMirrorWhenPrimaryFails()
    {
        using var temp = new TestDirectory();
        const string primary = "https://primary.example.test/setup.exe";
        const string fallback = "https://fallback.example.test/setup.exe";
        var manifest = Manifest() with { DownloadUrl = primary, DownloadUrls = [primary, fallback] };
        using var http = Client(req => req.RequestUri!.AbsoluteUri == primary
            ? new HttpResponseMessage(HttpStatusCode.BadGateway)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Package) });
        using var updater = new AppUpdateService(new(data: temp.Root), http);
        var file = await updater.Download(manifest);
        Assert.True(await AppUpdateService.Verify(file, manifest));
    }
    [Fact] public void InvalidFallbackDownloadUrlsAreRejected()
    {
        var bad = Manifest() with { DownloadUrls = ["https://ok.example.test/a.exe", "http://insecure.example.test/b.exe"] };
        Assert.Throws<InvalidDataException>(() => AppUpdateService.Validate(bad));
    }
    private static HttpResponseMessage Json(AppUpdateManifest manifest) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(manifest), Encoding.UTF8, "application/json") };
    private static HttpClient Client(Func<HttpRequestMessage, HttpResponseMessage> response) => new(new Handler(response));
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) { cancellationToken.ThrowIfCancellationRequested(); var result = response(request); result.RequestMessage ??= request; return Task.FromResult(result); } }
    private sealed class CancelStream(byte[] bytes, CancellationTokenSource cancellation) : MemoryStream(bytes)
    {
        private int reads;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        { if (reads++ > 0) { cancellation.Cancel(); ct.ThrowIfCancellationRequested(); } return base.ReadAsync(buffer[..Math.Min(buffer.Length, (int)Length / 2)], ct); }
    }
}
