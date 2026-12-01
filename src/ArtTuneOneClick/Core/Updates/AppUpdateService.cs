using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Serilog;

namespace ArtTuneOneClick.Core.Updates;

public sealed record AppUpdateManifest(int SchemaVersion, string Product, string Version, string DownloadUrl, long Size, string Sha256, string ReleaseNotes = "", IReadOnlyList<string>? DownloadUrls = null)
{
    public IReadOnlyList<string> AllDownloadUrls()
    {
        var urls = new List<string>();
        if (!string.IsNullOrWhiteSpace(DownloadUrl)) urls.Add(DownloadUrl);
        if (DownloadUrls != null)
            foreach (var url in DownloadUrls)
                if (!string.IsNullOrWhiteSpace(url) && !urls.Contains(url, StringComparer.OrdinalIgnoreCase))
                    urls.Add(url);
        return urls;
    }
}
public sealed record AppUpdateChannel(string? ManifestUrl, IReadOnlyList<string>? ManifestUrls = null)
{
    public IReadOnlyList<string> AllManifestUrls()
    {
        var urls = new List<string>();
        if (!string.IsNullOrWhiteSpace(ManifestUrl)) urls.Add(ManifestUrl);
        if (ManifestUrls != null)
            foreach (var url in ManifestUrls)
                if (!string.IsNullOrWhiteSpace(url) && !urls.Contains(url, StringComparer.OrdinalIgnoreCase))
                    urls.Add(url);
        return urls;
    }
}

public sealed class AppUpdateService : IDisposable
{
    public const string Product = "ArtTuneOneClick";
    public const long MaximumSize = 1024L * 1024 * 1024;
    private readonly AppPaths paths;
    private readonly HttpClient client;
    private readonly bool ownsClient;
    public static string CurrentVersion => typeof(AppUpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
    public AppUpdateService(AppPaths paths, HttpClient? client = null)
    {
        this.paths = paths; ownsClient = client == null;
        this.client = client ?? new HttpClient { Timeout = TimeSpan.FromMinutes(20) };
        if (ownsClient) this.client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(Product, CurrentVersion));
    }
    public static IReadOnlyList<string> BundledSources()
    {
        using var stream = typeof(AppUpdateService).Assembly.GetManifestResourceStream("ArtTuneOneClick.Resources.Updates.channel.json");
        if (stream == null) return [];
        var channel = JsonSerializer.Deserialize<AppUpdateChannel>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return channel?.AllManifestUrls() ?? [];
    }
    public static string BundledSource() => BundledSources().FirstOrDefault() ?? "";
    public static Uri Https(string text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0) throw new InvalidDataException("更新地址必须为公开的 HTTPS 地址。");
        return uri;
    }
    public static Version VersionNumber(string text)
    {
        if (text == null || !Regex.IsMatch(text, @"^\d+\.\d+\.\d+(?:\.\d+)?$") || !System.Version.TryParse(text, out var version)) throw new InvalidDataException("程序更新版本号无效。");
        return new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));
    }
    public static void Validate(AppUpdateManifest manifest)
    {
        if (manifest.SchemaVersion != 1 || manifest.Product != Product || manifest.Size is < 2 or > MaximumSize || manifest.Sha256 == null || !Regex.IsMatch(manifest.Sha256, "^[0-9a-fA-F]{64}$") || manifest.ReleaseNotes is { Length: > 12000 }) throw new InvalidDataException("程序更新信息不完整或与 ArtTune 不匹配。");
        _ = VersionNumber(manifest.Version); _ = Https(manifest.DownloadUrl);
        if (manifest.DownloadUrls != null)
        {
            if (manifest.DownloadUrls.Count > 8) throw new InvalidDataException("程序更新备用下载地址数量过多。");
            foreach (var mirror in manifest.DownloadUrls) _ = Https(mirror);
        }
    }
    public async Task<AppUpdateManifest?> Check(string source, string currentVersion, CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await client.GetAsync(Https(source), HttpCompletionOption.ResponseHeadersRead, timeout.Token); response.EnsureSuccessStatusCode();
        CheckFinalUri(response);
        if (response.Content.Headers.ContentLength is > 65536) throw new InvalidDataException("更新信息文件过大。");
        await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
        using var data = new MemoryStream(); byte[] bytes = new byte[8192];
        while (true)
        {
            int read = await input.ReadAsync(bytes, timeout.Token); if (read == 0) break;
            if (data.Length + read > 65536) throw new InvalidDataException("更新信息文件过大。");
            data.Write(bytes, 0, read);
        }
        AppUpdateManifest manifest;
        try { manifest = JsonSerializer.Deserialize<AppUpdateManifest>(data.ToArray(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new JsonException(); }
        catch (JsonException e) { throw new InvalidDataException("更新地址未返回有效的更新信息，请确认它是 JSON 文件直链。", e); }
        Validate(manifest);
        return VersionNumber(manifest.Version) > VersionNumber(currentVersion) ? manifest : null;
    }
    public async Task<AppUpdateManifest?> CheckMany(IEnumerable<string> sources, string currentVersion, CancellationToken ct = default)
    {
        var list = sources.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (list.Length == 0) throw new InvalidDataException("未配置程序更新地址。");
        foreach (var url in list) _ = Https(url);
        Exception? lastError = null;
        for (int i = 0; i < list.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            try { return await Check(list[i], currentVersion, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                lastError = e;
                Log.Warning(e, "App update check failed on source {Index}/{Total}: {Source}", i + 1, list.Length, list[i]);
            }
        }
        throw lastError!;
    }
    public async Task<string> Download(AppUpdateManifest manifest, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Validate(manifest); ct.ThrowIfCancellationRequested();
        string directory = Path.Combine(paths.Data, "updates"); Directory.CreateDirectory(directory);
        string target = AtomicFile.Under(directory, $"ArtTune_{manifest.Version}_{manifest.Sha256[..12]}_Setup.exe");
        if (await Verify(target, manifest, ct)) { progress?.Report(100); return target; }
        var urls = manifest.AllDownloadUrls();
        Exception? lastError = null;
        for (int i = 0; i < urls.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            string partial = target + "." + Guid.NewGuid().ToString("N") + ".partial";
            try
            {
                progress?.Report(0);
                using var response = await client.GetAsync(Https(urls[i]), HttpCompletionOption.ResponseHeadersRead, ct); response.EnsureSuccessStatusCode(); CheckFinalUri(response);
                if (response.Content.Headers.ContentLength is { } size && size != manifest.Size) throw new InvalidDataException("更新包大小与发布信息不一致，请稍后重试。");
                await using (var input = await response.Content.ReadAsStreamAsync(ct))
                await using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                {
                    byte[] buffer = new byte[81920]; long received = 0;
                    while (true)
                    {
                        int read = await input.ReadAsync(buffer, ct); if (read == 0) break;
                        received += read;
                        if (received > manifest.Size) throw new InvalidDataException("更新包超过声明的大小，已停止下载。");
                        await output.WriteAsync(buffer.AsMemory(0, read), ct); progress?.Report(received * 100d / manifest.Size);
                    }
                }
                if (!await Verify(partial, manifest, ct)) throw new InvalidDataException("更新包校验失败，文件可能不完整或链接指向了下载页面。当前版本与个人 EQ 保持原样。");
                ct.ThrowIfCancellationRequested(); File.Move(partial, target, true); return target;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                lastError = e;
                Log.Warning(e, "App update download failed on mirror {Index}/{Total}: {Url}", i + 1, urls.Count, urls[i]);
            }
            finally { if (File.Exists(partial)) File.Delete(partial); }
        }
        throw lastError!;
    }
    public static async Task<bool> Verify(string file, AppUpdateManifest manifest, CancellationToken ct = default)
    {
        Validate(manifest);
        if (!File.Exists(file) || new FileInfo(file).Length != manifest.Size) return false;
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        byte[] header = new byte[2]; if (await stream.ReadAsync(header, ct) != 2 || header[0] != 'M' || header[1] != 'Z') return false;
        stream.Position = 0; var hash = await SHA256.HashDataAsync(stream, ct);
        return Convert.ToHexString(hash).Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase);
    }
    public ProcessStartInfo InstallerStart(string file, AppUpdateManifest manifest)
    {
        Validate(manifest);
        string directory = Path.GetFullPath(Path.Combine(paths.Data, "updates")) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(file).StartsWith(directory, StringComparison.OrdinalIgnoreCase) || !file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("更新安装包不在程序下载目录中。");
        var start = new ProcessStartInfo(file) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file)! };
        start.ArgumentList.Add("/SP-"); start.ArgumentList.Add("/SILENT"); start.ArgumentList.Add("/NORESTART"); start.ArgumentList.Add("/ARTTUNEUPDATE=1");
        return start;
    }
    private static void CheckFinalUri(HttpResponseMessage response)
    {
        if (response.RequestMessage?.RequestUri is { } final) _ = Https(final.AbsoluteUri);
    }
    public void Dispose() { if (ownsClient) client.Dispose(); }
}
