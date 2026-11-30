using System.Globalization;
using System.Text.RegularExpressions;
namespace ArtTuneOneClick.Core.Audio;
public sealed class FrequencyCurve
{
    public IReadOnlyList<(double Frequency, double Level)> Points { get; }
    public FrequencyCurve(IEnumerable<(double Frequency, double Level)> points)
    {
        var data = points.ToArray();
        if (data.Length < 8 || data.Length > 30000 || data.Any(p => !double.IsFinite(p.Frequency) || !double.IsFinite(p.Level) || p.Frequency <= 0 || Math.Abs(p.Level) > 300))
            throw new InvalidDataException("频响测量数据不完整或超出有效范围。");
        Points = data.GroupBy(p => p.Frequency).Select(g => (g.Key, g.Average(p => p.Level))).OrderBy(p => p.Key).ToArray();
        if (Points.Count < 8 || Points[0].Frequency > 30 || Points[^1].Frequency < 7500) throw new InvalidDataException("测量或目标需至少覆盖 30 Hz～7500 Hz，不能用不完整数据生成 EQ。");
    }
    public static FrequencyCurve Parse(string text)
    {
        if (text.Length > 2_000_000) throw new InvalidDataException("频响文件过大。");
        var points = new List<(double, double)>();
        foreach (var line in text.Split('\n'))
        {
            var row = line.Trim();
            if (row.Length == 0 || row.StartsWith('#') || row.StartsWith('*') || row.StartsWith(';')) continue;
            var values = Regex.Split(row, @"[\s,;]+");
            if (values.Length >= 2 && double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var db)) points.Add((f, db));
        }
        return new(points);
    }
    public double At(double frequency)
    {
        if (frequency <= Points[0].Frequency) return Points[0].Level;
        if (frequency >= Points[^1].Frequency) return Points[^1].Level;
        int low = 0, high = Points.Count - 1;
        while (high - low > 1) { int middle = (low + high) / 2; if (Points[middle].Frequency <= frequency) low = middle; else high = middle; }
        var a = Points[low]; var b = Points[high];
        return a.Level + (b.Level - a.Level) * Math.Log(frequency / a.Frequency) / Math.Log(b.Frequency / a.Frequency);
    }
    public static FrequencyCurve Average(IReadOnlyList<FrequencyCurve> channels)
    {
        if (channels.Count == 0) throw new InvalidDataException("未找到耳机左右声道测量。");
        if (channels.Count == 1) return channels[0];
        return new(channels[0].Points.Select(p => (p.Frequency, 20 * Math.Log10(channels.Average(c => Math.Pow(10, c.At(p.Frequency) / 20))))));
    }
}
