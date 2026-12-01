using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
namespace ArtTuneOneClick.Core.Installer;
public sealed record PayloadPackage(string Component, string File, string Version, string Sha256, long Size, string Source);
public sealed record PayloadManifest(int SchemaVersion, string LibraryVersion, IReadOnlyList<PayloadPackage> Packages);
public sealed class PayloadManager(AppPaths paths)
{
    private PayloadManifest? manifest;
    public PayloadManifest Manifest => manifest ??= LoadManifest();
    private PayloadManifest LoadManifest()
    {
        var manifestPath = Path.Combine(paths.Payloads, "manifest.json");
        if (!File.Exists(manifestPath))
            throw new FileNotFoundException("未找到离线载荷清单（payloads/manifest.json）。如通过轻量更新升级或仅复制了主程序，请下载最新完整离线安装包覆盖安装（个人设置和 EQ 会保留）。", manifestPath);
        return JsonSerializer.Deserialize<PayloadManifest>(File.ReadAllText(manifestPath),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("载荷清单无效。");
    }
    public bool HasPackage(string component) => Manifest.Packages.Any(p => p.Component == component);
    public string Package(string component) => AtomicFile.Under(paths.Payloads, Manifest.Packages.FirstOrDefault(p => p.Component == component)?.File
        ?? throw new FileNotFoundException($"离线载荷缺失组件「{component}」。如刚通过轻量包升级，请下载最新完整离线安装包覆盖安装（个人设置和 EQ 会保留）。"));
    public async Task VerifyPackage(string component, CancellationToken ct = default)
    {
        if (Manifest.SchemaVersion != 1) throw new InvalidDataException("不支持的载荷清单格式。");
        var matches = Manifest.Packages.Where(p => p.Component == component).ToArray();
        if (matches.Length == 0) throw new FileNotFoundException("离线载荷缺失：" + component);
        foreach (var p in matches) await VerifyEntry(p, ct);
    }
    public async Task Verify(CancellationToken ct = default)
    {
        if (Manifest.SchemaVersion != 1) throw new InvalidDataException("不支持的载荷清单格式。");
        // LEQ is handled natively via C# + bundled LEQ-Engine.ps1; LEQControlPanel.exe payload is optional.
        foreach (var required in new[] { "vbcable", "eapo", "hesuvi", "reaplugs", "arttunedb", "hrir", "vcredist" }) _ = Package(required);
        foreach (var p in Manifest.Packages) await VerifyEntry(p, ct);
    }
    private async Task VerifyEntry(PayloadPackage p, CancellationToken ct)
    {
        var path = AtomicFile.Under(paths.Payloads, p.File);
        if (!File.Exists(path) || new FileInfo(path).Length != p.Size) throw new InvalidDataException("离线文件缺失或大小异常：" + p.File);
        await using var stream = File.OpenRead(path);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        if (!hash.Equals(p.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("离线文件 SHA256 校验失败：" + p.File);
    }
    public static void ExtractZip(string zip, string destination)
    {
        Directory.CreateDirectory(destination);
        using var archive = ZipFile.OpenRead(zip);
        foreach (var entry in archive.Entries)
        {
            var target = AtomicFile.Under(destination, entry.FullName);
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new InvalidDataException("压缩包不能包含符号链接。");
            if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!); entry.ExtractToFile(target, true);
        }
    }
    public async Task<string> ExtractInstaller(string source, string name)
    {
        var destination = Path.Combine(paths.Data, "staging", name + "-" + Guid.NewGuid().ToString("N"));
        if (source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ExtractZip(source, destination);
            return destination;
        }
        var tools = Path.Combine(paths.Data, "tools", "7zip");
        var executable = Path.Combine(tools, "7z.exe");
        if (!File.Exists(executable))
        {
            var bootstrap = AtomicFile.Under(paths.Payloads, "tools/7zr.exe");
            var setup = AtomicFile.Under(paths.Payloads, "tools/7zip.exe");
            Directory.CreateDirectory(tools);
            var extracted = await ProcessRunner.Run(bootstrap, ["x", setup, "-o" + tools, "-y"]);
            if (extracted.ExitCode != 0 || !File.Exists(executable))
                throw new IOException("离线解压工具初始化失败（如被杀毒软件拦截，请将 ArtTuneOneClick 加入白名单后重试）。");
        }
        Directory.CreateDirectory(destination);
        var result = await ProcessRunner.Run(executable, ["x", source, "-o" + destination, "-y"]);
        if (result.ExitCode != 0)
            throw new IOException("组件解压失败（如被杀毒软件拦截，请放行后重试）：" + result.Output);
        return destination;
    }
    public string StageZip(string component)
    {
        var stage = Path.Combine(paths.Data, "staging", component + "-" + Guid.NewGuid().ToString("N"));
        ExtractZip(Package(component), stage); return stage;
    }
    public static void TryCleanupDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        try { Directory.Delete(path, true); } catch { }
    }
}
