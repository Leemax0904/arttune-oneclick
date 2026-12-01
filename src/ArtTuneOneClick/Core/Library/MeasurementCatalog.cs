using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Library;
public static class MeasurementCatalog
{
    public const string LocalSource = "arttunedb-local";
    public static readonly string[] RemoteSources = ["gadgetry-iems", "gadgetry-headsets", "superreview-iems", "hbb-iems", "timmyv-iems"];
    public static Uri BaseUri(string source) => source switch
    {
        "gadgetry-iems" => new("https://gadgetrytech.squig.link/data/"),
        "gadgetry-headsets" => new("https://gadgetrytech.squig.link/headsets/data/"),
        "superreview-iems" => new("https://squig.link/data/"),
        "hbb-iems" => new("https://hbb.squig.link/data/"),
        "timmyv-iems" => new("https://timmyv.squig.link/data/"),
        _ => throw new InvalidDataException("未知的耳机测量来源。")
    };
    public static string SourceLabel(string source) => source switch
    {
        "gadgetry-iems" => "GadgetryTech · 入耳式 · IEC 711",
        "gadgetry-headsets" => "GadgetryTech · 头戴式 · KB006x",
        "superreview-iems" => "Super* Review · 入耳式 · IEC 711",
        "hbb-iems" => "HBB · 入耳式 · IEC 711",
        "timmyv-iems" => "TimmyV · 入耳式 · IEC 711",
        LocalSource => "ArtTuneDB · 调音库内置离线测量",
        _ => source
    };
    public static int SourcePriority(string source) => source switch
    {
        LocalSource => 0,
        "gadgetry-headsets" or "gadgetry-iems" => 1,
        "superreview-iems" => 2,
        "hbb-iems" => 3,
        "timmyv-iems" => 4,
        _ => 5
    };
    public static string Hash(string content) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
    public static string Id(string source, string file) => Hash(source + "\n" + file)[..24];
    public static void Validate(HeadphoneMeasurement item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Brand) || string.IsNullOrWhiteSpace(item.Model) || item.Brand.Length > 200 || item.Model.Length > 250 || item.Variant == null || item.Variant.Length > 300) throw new InvalidDataException("耳机型号无效。");
        if (item.Source == LocalSource)
        {
            if (string.IsNullOrWhiteSpace(item.File) || item.File.Length > 260 || item.File.IndexOfAny([':', '\r', '\n', '\0']) >= 0 || item.File.Contains("..") || item.File.StartsWith('/') || item.File.StartsWith('\\') || item.Id != Id(item.Source, item.File))
                throw new InvalidDataException("本地耳机测量条目无效。");
            return;
        }
        _ = BaseUri(item.Source);
        if (string.IsNullOrWhiteSpace(item.File) || item.File.Length > 220 || item.File.IndexOfAny(['/', '\\', '\r', '\n', '\0']) >= 0 || item.File.Contains("..") || item.Id != Id(item.Source, item.File))
            throw new InvalidDataException("耳机测量条目无效。");
    }
    public static AutoEqCatalog BuiltIn()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ArtTuneOneClick.Resources.AutoEq.catalog.json") ?? throw new FileNotFoundException("缺少耳机型号列表。");
        return Read(new StreamReader(stream).ReadToEnd());
    }
    public static AutoEqCatalog Read(string json)
    {
        if (json.Length > 12_000_000) throw new InvalidDataException("耳机列表过大。");
        var catalog = JsonSerializer.Deserialize<AutoEqCatalog>(json) ?? throw new InvalidDataException("耳机列表为空。");
        if (catalog.Items == null || catalog.Items.Count == 0 || catalog.Items.Count > 50000) throw new InvalidDataException("耳机列表数量无效。");
        foreach (var item in catalog.Items) Validate(item);
        if (catalog.Items.Select(i => i.Id).Distinct().Count() != catalog.Items.Count) throw new InvalidDataException("耳机列表包含重复条目。");
        return catalog;
    }
    public static IReadOnlyList<HeadphoneMeasurement> ScanLocalMeasurements(string? libraryRoot)
    {
        if (string.IsNullOrWhiteSpace(libraryRoot)) return [];
        var measurementsRoot = Path.Combine(libraryRoot, "measurements");
        if (!Directory.Exists(measurementsRoot)) return [];
        var grouped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fullPath in Directory.EnumerateFiles(measurementsRoot, "*.txt", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(measurementsRoot, fullPath).Replace('\\', '/');
            var match = Regex.Match(rel, @"^(?<stem>.+?)\s+[LR]\.txt$", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                var stem = match.Groups["stem"].Value;
                grouped[stem] = stem;
            }
            else
            {
                grouped[rel] = rel;
            }
        }
        var items = new List<HeadphoneMeasurement>();
        foreach (var key in grouped.Values.OrderBy(v => v, StringComparer.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileNameWithoutExtension(key.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ? key : key + ".txt").Trim();
            if (fileName.Length == 0) continue;
            var space = fileName.IndexOf(' ');
            string brand = space > 0 ? fileName[..space].Trim() : "ArtTuneDB";
            string model = space > 0 ? fileName[(space + 1)..].Trim() : fileName;
            var item = new HeadphoneMeasurement(Id(LocalSource, key), brand, model, "", LocalSource, key);
            Validate(item);
            items.Add(item);
        }
        return items;
    }
    public static AutoEqCatalog MergeLocal(AutoEqCatalog catalog, string? libraryRoot)
    {
        var local = ScanLocalMeasurements(libraryRoot);
        if (local.Count == 0) return catalog;
        var merged = local.Concat(catalog.Items).DistinctBy(i => i.Id).ToList();
        return catalog with { Items = merged };
    }
    public static IReadOnlyList<HeadphoneMeasurement> ParseSource(string json, string source)
    {
        _ = BaseUri(source); using var doc = JsonDocument.Parse(json); var result = new List<HeadphoneMeasurement>();
        foreach (var brand in doc.RootElement.EnumerateArray())
        foreach (var model in brand.GetProperty("phones").EnumerateArray())
        {
            if (!model.TryGetProperty("file", out var files)) continue;
            var fileNames = files.ValueKind == JsonValueKind.String ? new[] { files.GetString()! } : files.EnumerateArray().Select(f => f.GetString()!).ToArray();
            var suffixes = model.TryGetProperty("suffix", out var suffix) && suffix.ValueKind == JsonValueKind.Array ? suffix.EnumerateArray().Select(s => s.GetString() ?? "").ToArray() : [];
            for (int index = 0; index < fileNames.Length; index++)
            {
                string variant = index < suffixes.Length ? suffixes[index] : fileNames.Length > 1 ? fileNames[index] : "";
                var item = new HeadphoneMeasurement(Id(source, fileNames[index]), brand.GetProperty("name").GetString()!, model.GetProperty("name").GetString()!, variant, source, fileNames[index]);
                Validate(item); result.Add(item);
            }
        }
        return result.DistinctBy(i => i.Id).ToArray();
    }
    public static IEnumerable<HeadphoneMeasurement> Search(AutoEqCatalog catalog, string query, string kind)
    {
        var aliases = new Dictionary<string, string> { ["森海塞尔"] = "Sennheiser", ["森海"] = "Sennheiser", ["拜亚动力"] = "beyerdynamic", ["拜亚"] = "beyerdynamic", ["索尼"] = "Sony", ["铁三角"] = "Audio-Technica", ["水月雨"] = "Moondrop", ["舒尔"] = "Shure", ["雷蛇"] = "Razer", ["罗技"] = "Logitech", ["赛睿"] = "SteelSeries", ["飞傲"] = "FiiO", ["海盗船"] = "Corsair", ["极度未知"] = "HyperX", ["金士顿"] = "HyperX", ["兴戈"] = "Simgot", ["爱科技"] = "AKG", ["飞利浦"] = "Philips", ["海菲曼"] = "HIFIMAN", ["博士"] = "Bose", ["杰宝"] = "JBL", ["达音科"] = "DUNU", ["竹林鸟"] = "Zhulinniao", ["天使吉米"] = "Tanchjim", ["弱水时砂"] = "Rose Technics", ["唐族"] = "Tangzu", ["铄耳"] = "Letshuoer", ["七赫兹"] = "7Hz", ["绯乐"] = "Kiwi Ears", ["奇力"] = "Truthear" };
        foreach (var alias in aliases) query = query.Replace(alias.Key, alias.Value, StringComparison.OrdinalIgnoreCase);
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        static string Normalize(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();
        return catalog.Items.Where(i => (kind == "全部" || i.Kind == kind) && terms.All(t => Normalize(i.Label).Contains(Normalize(t), StringComparison.Ordinal)))
            .OrderBy(i => SourcePriority(i.Source)).ThenBy(i => i.Brand, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Model, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Variant, StringComparer.OrdinalIgnoreCase);
    }
}
