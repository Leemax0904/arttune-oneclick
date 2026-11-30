using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Library;
public static class MeasurementCatalog
{
    public static Uri BaseUri(string source) => source switch
    {
        "gadgetry-iems" => new("https://gadgetrytech.squig.link/data/"),
        "gadgetry-headsets" => new("https://gadgetrytech.squig.link/headsets/data/"),
        _ => throw new InvalidDataException("未知的耳机测量来源。")
    };
    public static string SourceLabel(string source) => source == "gadgetry-iems" ? "GadgetryTech · 入耳式 · IEC 711" : "GadgetryTech · 头戴式 · KB006x";
    public static string Hash(string content) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
    public static string Id(string source, string file) => Hash(source + "\n" + file)[..24];
    public static void Validate(HeadphoneMeasurement item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.Brand) || string.IsNullOrWhiteSpace(item.Model) || item.Brand.Length > 200 || item.Model.Length > 250 || item.Variant == null || item.Variant.Length > 300) throw new InvalidDataException("耳机型号无效。");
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
        if (json.Length > 4_000_000) throw new InvalidDataException("耳机列表过大。");
        var catalog = JsonSerializer.Deserialize<AutoEqCatalog>(json) ?? throw new InvalidDataException("耳机列表为空。");
        if (catalog.Items == null || catalog.Items.Count == 0 || catalog.Items.Count > 20000) throw new InvalidDataException("耳机列表数量无效。");
        foreach (var item in catalog.Items) Validate(item);
        if (catalog.Items.Select(i => i.Id).Distinct().Count() != catalog.Items.Count) throw new InvalidDataException("耳机列表包含重复条目。");
        return catalog;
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
        var aliases = new Dictionary<string, string> { ["森海塞尔"] = "Sennheiser", ["森海"] = "Sennheiser", ["拜亚动力"] = "beyerdynamic", ["拜亚"] = "beyerdynamic", ["索尼"] = "Sony", ["铁三角"] = "Audio-Technica", ["水月雨"] = "Moondrop", ["舒尔"] = "Shure", ["雷蛇"] = "Razer", ["罗技"] = "Logitech", ["赛睿"] = "SteelSeries", ["飞傲"] = "FiiO", ["海盗船"] = "Corsair", ["极度未知"] = "HyperX", ["金士顿"] = "HyperX", ["兴戈"] = "Simgot", ["爱科技"] = "AKG", ["飞利浦"] = "Philips", ["海菲曼"] = "HIFIMAN", ["博士"] = "Bose", ["杰宝"] = "JBL" };
        foreach (var alias in aliases) query = query.Replace(alias.Key, alias.Value, StringComparison.OrdinalIgnoreCase);
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        static string Normalize(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();
        return catalog.Items.Where(i => (kind == "全部" || i.Kind == kind) && terms.All(t => Normalize(i.Label).Contains(Normalize(t), StringComparison.Ordinal)))
            .OrderBy(i => i.Brand, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Model, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Variant, StringComparer.OrdinalIgnoreCase);
    }
}
