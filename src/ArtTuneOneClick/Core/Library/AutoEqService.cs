using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Library;
public sealed record GeneratedEq(string FileName, bool Reused, AutoEqResult? Result);
public sealed class AutoEqService(AppPaths paths, HttpClient? http = null)
{
    private static readonly HttpClient Shared = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(25) };
    private HttpClient Client => http ?? Shared;
    private string Root => Path.Combine(paths.Data, "auto-eq");
    public AutoEqCatalog Catalog(string? libraryRoot = null)
    {
        AutoEqCatalog baseCatalog;
        var file = Path.Combine(Root, "catalog.json");
        if (File.Exists(file))
        {
            try { baseCatalog = MeasurementCatalog.Read(File.ReadAllText(file)); }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                Serilog.Log.Warning(e, "Cached headphone catalog is unavailable");
                baseCatalog = MeasurementCatalog.BuiltIn();
            }
        }
        else baseCatalog = MeasurementCatalog.BuiltIn();
        return MeasurementCatalog.MergeLocal(baseCatalog, libraryRoot ?? paths.Library);
    }
    public async Task<AutoEqCatalog> RefreshCatalog(CancellationToken ct = default, string? libraryRoot = null)
    {
        var items = new List<HeadphoneMeasurement>();
        int succeeded = 0;
        foreach (var source in MeasurementCatalog.RemoteSources)
        {
            try
            {
                var raw = await Download(new Uri(MeasurementCatalog.BaseUri(source), "phone_book.json"), 4_000_000, ct);
                if (raw == null) continue;
                items.AddRange(MeasurementCatalog.ParseSource(raw, source));
                succeeded++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e) { Serilog.Log.Warning(e, "Failed to refresh headphone source {Source}", source); }
        }
        if (succeeded == 0 || items.Count == 0) throw new IOException("耳机列表暂时不可用，请检查网络后重试。");
        var catalog = new AutoEqCatalog(DateTime.UtcNow.ToString("O"), items.DistinctBy(i => i.Id).ToList());
        var json = JsonSerializer.Serialize(catalog); _ = MeasurementCatalog.Read(json);
        AtomicFile.Write(Path.Combine(Root, "catalog.json"), json);
        return MeasurementCatalog.MergeLocal(catalog, libraryRoot ?? paths.Library);
    }
    private async Task<string?> Download(Uri uri, int limit, CancellationToken ct)
    {
        using var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException("测量文件超过允许大小。");
        using var input = await response.Content.ReadAsStreamAsync(ct); using var output = new MemoryStream();
        var buffer = new byte[8192]; int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0) { if (output.Length + read > limit) throw new InvalidDataException("测量文件超过允许大小。"); await output.WriteAsync(buffer.AsMemory(0, read), ct); }
        return Encoding.UTF8.GetString(output.ToArray());
    }
    public async Task<(FrequencyCurve Curve, string Hash)> Measurement(HeadphoneMeasurement item, CancellationToken ct = default, string? libraryRoot = null)
    {
        MeasurementCatalog.Validate(item);
        if (item.Source == MeasurementCatalog.LocalSource) return ReadLocalMeasurement(item, libraryRoot ?? paths.Library);
        var channels = new List<FrequencyCurve>(); var texts = new List<string>();
        foreach (var channel in new[] { "L", "R" })
        {
            var file = Path.Combine(Root, "measurements", item.Id + "-" + channel + ".txt");
            if (!File.Exists(file) && File.Exists(file + ".missing")) continue;
            string? text = null;
            if (File.Exists(file))
            {
                try { text = File.ReadAllText(file); _ = FrequencyCurve.Parse(text); }
                catch (InvalidDataException) { text = null; }
            }
            if (text == null)
            {
                text = await Download(new Uri(MeasurementCatalog.BaseUri(item.Source), Uri.EscapeDataString(item.File + " " + channel + ".txt")), 2_000_000, ct);
                if (text != null) { _ = FrequencyCurve.Parse(text); AtomicFile.Write(file, text); }
                else AtomicFile.Write(file + ".missing", "404: source does not provide this channel");
            }
            if (text != null) { channels.Add(FrequencyCurve.Parse(text)); texts.Add(channel + "\n" + text); }
        }
        return (FrequencyCurve.Average(channels), MeasurementCatalog.Hash(string.Join("\n", texts)));
    }
    private static (FrequencyCurve Curve, string Hash) ReadLocalMeasurement(HeadphoneMeasurement item, string libraryRoot)
    {
        var measurementsRoot = Path.Combine(libraryRoot, "measurements");
        var channels = new List<FrequencyCurve>(); var texts = new List<string>();
        if (item.File.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
        {
            var path = AtomicFile.Under(measurementsRoot, item.File);
            if (!File.Exists(path)) throw new FileNotFoundException("本地耳机测量文件不存在：" + item.File);
            var text = File.ReadAllText(path);
            channels.Add(FrequencyCurve.Parse(text)); texts.Add("AVG\n" + text);
        }
        else
        {
            foreach (var channel in new[] { "L", "R" })
            {
                var path = AtomicFile.Under(measurementsRoot, item.File + " " + channel + ".txt");
                if (!File.Exists(path)) continue;
                var text = File.ReadAllText(path);
                channels.Add(FrequencyCurve.Parse(text)); texts.Add(channel + "\n" + text);
            }
        }
        return (FrequencyCurve.Average(channels), MeasurementCatalog.Hash(string.Join("\n", texts)));
    }
    public async Task<GeneratedEq> Generate(TuneVersion version, HeadphoneMeasurement item, CancellationToken ct = default, string? libraryRoot = null)
    {
        if (version.Targets.Count != 1 || !File.Exists(version.Targets[0])) throw new InvalidDataException("当前调音版本没有唯一的目标曲线，不能自动生成 EQ。");
        var targetText = File.ReadAllText(version.Targets[0]); var target = FrequencyCurve.Parse(targetText);
        var targetHash = EqAssignments.Fingerprint(version); var measurement = await Measurement(item, ct, libraryRoot);
        foreach (var entry in EqAssignments.Index(version).Files)
        {
            var m = entry.Value; var file = AtomicFile.Under(Path.Combine(version.Directory, "eq"), entry.Key);
            if (m.MeasurementId == item.Id && m.MeasurementHash == measurement.Hash && m.Generator == AutoEqOptimizer.Algorithm && m.TargetFingerprint == targetHash && File.Exists(file) && m.ContentHash == MeasurementCatalog.Hash(File.ReadAllText(file))) return new(entry.Key, true, null);
        }
        var result = await Task.Run(() => AutoEqOptimizer.Generate(measurement.Curve, target, ct), ct);
        string content = result.ToEapo(item.Label, version.Game, version.Name, MeasurementCatalog.SourceLabel(item.Source));
        var temporary = Path.Combine(Root, "generated", "Auto_" + item.Id[..6] + "_" + targetHash[..6] + ".txt");
        AtomicFile.Write(temporary, content);
        var name = new EqManager().Import(version, temporary, item.Label);
        var index = EqAssignments.Index(version);
        index.Files[name] = index.Files[name] with { MeasurementId = item.Id, MeasurementHash = measurement.Hash, MeasurementSource = item.Source, Generator = AutoEqOptimizer.Algorithm, ContentHash = MeasurementCatalog.Hash(content) };
        AtomicFile.Write(Path.Combine(version.Directory, "eq", EqAssignments.IndexFile), JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true }));
        return new(name, false, result);
    }
}
