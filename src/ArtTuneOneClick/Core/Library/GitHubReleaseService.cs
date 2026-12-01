using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using ArtTuneOneClick.Core.Updates;
namespace ArtTuneOneClick.Core.Library;
public sealed record LibraryRelease(string Version, string Name, string DownloadUrl, long Size, string? Sha256);
public sealed class GitHubReleaseService(AppPaths paths, HttpClient? http = null)
{
    private static readonly HttpClient Shared = CreateClient();
    private HttpClient Client => http ?? Shared;
    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(AppUpdateService.Product, AppUpdateService.CurrentVersion));
        return client;
    }
    public async Task<LibraryRelease> Latest(CancellationToken ct = default)
    {
        using var response = await Client.GetAsync("https://api.github.com/repos/ArtIsWar/ArtTuneDB/releases/latest", ct); response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = json.RootElement;
        var asset = root.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString()!.StartsWith("ArtTuneDB") && a.GetProperty("name").GetString()!.EndsWith(".zip"));
        if (asset.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("上游未发布调音库压缩包。");
        return new(root.GetProperty("tag_name").GetString()!, asset.GetProperty("name").GetString()!, asset.GetProperty("browser_download_url").GetString()!,
            asset.GetProperty("size").GetInt64(), asset.TryGetProperty("digest", out var digest) ? digest.GetString()?.Replace("sha256:", "") : null);
    }
    public async Task DownloadAndApply(LibraryRelease release, CancellationToken ct = default)
    {
        var uri = new Uri(release.DownloadUrl);
        if (uri.Scheme != "https" || uri.Host != "github.com" || !uri.AbsolutePath.StartsWith("/ArtIsWar/ArtTuneDB/releases/download/", StringComparison.Ordinal)) throw new InvalidDataException("更新来源无效。");
        var temp = Path.Combine(paths.Data, "downloads", Guid.NewGuid().ToString("N") + ".zip");
        Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        try
        {
            using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct); response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(ct))
            await using (var output = File.Create(temp)) { await input.CopyToAsync(output, ct); }
            if (new FileInfo(temp).Length != release.Size) throw new InvalidDataException("更新包大小不匹配。");
            if (release.Sha256 != null)
            {
                await using var stream = File.OpenRead(temp);
                if (!Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("更新包校验失败。");
            }
            ct.ThrowIfCancellationRequested();
            await Task.Run(() => new LibraryDeployer(paths).Deploy(temp), ct);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
