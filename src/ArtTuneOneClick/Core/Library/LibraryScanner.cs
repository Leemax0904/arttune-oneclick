using System.Text.RegularExpressions;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Library;
public sealed class LibraryScanner
{
    private static readonly Regex Sixteen = new(@"_16ch_(?<style>[^-]+)-(?<gun>[^_.]+)(?:_HRIR-(?<head>[^.]+))?\.txt$", RegexOptions.IgnoreCase);
    public TuneLibrary Scan(string root)
    {
        if (!Directory.Exists(root)) return new(root, "未部署", []);
        var games = new List<TuneGame>();
        foreach (var game in Directory.GetDirectories(root).OrderBy(Path.GetFileName))
        {
            var versions = new List<TuneVersion>();
            foreach (var dir in Directory.GetDirectories(game).Where(d => Regex.IsMatch(Path.GetFileName(d), @"^V\d+$", RegexOptions.IgnoreCase))
                .OrderByDescending(d => int.Parse(Path.GetFileName(d)[1..])))
            {
                var files = Directory.GetFiles(dir, "*.txt");
                var profiles = new List<TuneProfile>();
                foreach (var file in files)
                {
                    var m = Sixteen.Match(Path.GetFileName(file));
                    if (m.Success) profiles.Add(new(Path.GetFileName(file), null, m.Groups["style"].Value,
                        m.Groups["gun"].Value, m.Groups["head"].Value, m.Groups["style"].Value is "Capped" or "Immersive" or "Balanced"));
                }
                int channels = profiles.Count > 0 ? 16 : 8;
                if (channels == 8)
                {
                    var post = files.FirstOrDefault(f => f.EndsWith("_post.txt", StringComparison.OrdinalIgnoreCase));
                    if (post == null) continue;
                    foreach (var file in files.Where(f => Regex.IsMatch(Path.GetFileName(f), @"_pre(?:_[^.]+)?\.txt$", RegexOptions.IgnoreCase)))
                    {
                        var suffix = Regex.Match(Path.GetFileName(file), @"_pre(?:_(?<style>[^.]+))?\.txt$", RegexOptions.IgnoreCase).Groups["style"].Value;
                        var style = suffix.Length == 0 ? "Competitive" : char.ToUpperInvariant(suffix[0]) + suffix[1..];
                        profiles.Add(new(Path.GetFileName(file), Path.GetFileName(post), style, "", "", false));
                    }
                }
                if (profiles.Count == 0) continue;
                int? release = null;
                foreach (var note in files.Where(f => Path.GetFileName(f).StartsWith("LEQ - ", StringComparison.OrdinalIgnoreCase)))
                {
                    var m = Regex.Match(Path.GetFileName(note) + " " + File.ReadAllText(note), @"Release\s*Time\s*(?<time>[2-7])", RegexOptions.IgnoreCase);
                    if (m.Success) release = int.Parse(m.Groups["time"].Value);
                }
                var eq = Directory.Exists(Path.Combine(dir, "eq")) ? Directory.GetFiles(Path.Combine(dir, "eq"), "*.txt").Select(Path.GetFileName).OfType<string>().ToList() : [];
                if (!eq.Contains("Flat_EQ.txt", StringComparer.OrdinalIgnoreCase)) eq.Insert(0, "Flat_EQ.txt");
                versions.Add(new(Path.GetFileName(game), Path.GetFileName(dir), dir, channels, profiles, eq,
                    Directory.GetFiles(dir, "*.lnk").Where(p => !Path.GetFileName(p).StartsWith("Edit ")).ToArray(),
                    files.Where(f => Path.GetFileName(f).Contains("_Target_", StringComparison.OrdinalIgnoreCase)).ToArray(),
                    channels == 16 ? null : release, Path.GetFileName(game) == "BO7" && Path.GetFileName(dir) == "V4"));
            }
            if (versions.Count > 0) games.Add(new(Path.GetFileName(game), versions));
        }
        return new(root, File.Exists(Path.Combine(root, "version.txt")) ? File.ReadAllText(Path.Combine(root, "version.txt")).Trim() : "版本未知", games);
    }
}
