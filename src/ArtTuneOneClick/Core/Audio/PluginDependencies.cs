using System.Text;
using System.Text.RegularExpressions;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public static class PluginDependencies
{
    public static IReadOnlyList<string> Read(AppPaths paths, TuneVersion version, TuneProfile profile)
    {
        var dependencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in new[] { profile.File, profile.PostFile }.OfType<string>())
        {
            var content = File.ReadAllText(AtomicFile.Under(version.Directory, file));
            foreach (Match m in Regex.Matches(content, "VSTPlugin:.*?Library\\s+\"(?<path>[^\"]+)\"", RegexOptions.IgnoreCase))
            {
                var name = Path.GetFileName(m.Groups["path"].Value);
                dependencies.Add(Path.Combine(paths.Vst, name.StartsWith("rea", StringComparison.OrdinalIgnoreCase) ? "ReaPlugs" : "ArtTuneKit", name));
            }
            foreach (Match m in Regex.Matches(content, "ChunkData\\s+\"(?<chunk>[A-Za-z0-9+/=]+)\""))
            {
                var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups["chunk"].Value)).Split('\0')[0];
                if (decoded.StartsWith("ArtTuneKit/", StringComparison.Ordinal)) dependencies.Add(AtomicFile.Under(Path.Combine(paths.Vst, "ReaPlugs", "JS", "Effects"), decoded));
            }
        }
        if (version.Channels == 8) dependencies.Add(Path.Combine(paths.Config, "HeSuVi", "hrir", "EAC_Default.wav"));
        return dependencies.ToArray();
    }
}
