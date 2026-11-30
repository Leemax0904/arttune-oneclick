namespace ArtTuneOneClick.Core;
public sealed class AppPaths
{
    public string Data { get; }
    public string Config { get; }
    public string Payloads { get; }
    public string TuneRoot => Path.Combine(Config, "ArtTuneDB");
    public string Library => Path.Combine(TuneRoot, "library");
    public string Eapo => Path.GetDirectoryName(Config)!;
    public string Vst { get; }
    public string Backups => Path.Combine(Data, "backups");
    public AppPaths(string? config = null, string? data = null, string? payloads = null, string? vst = null)
    {
        Config = config ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO", "config");
        Data = data ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArtTuneOneClick");
        Payloads = payloads ?? Path.Combine(AppContext.BaseDirectory, "payloads");
        Vst = vst ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VSTPlugins");
    }
}
