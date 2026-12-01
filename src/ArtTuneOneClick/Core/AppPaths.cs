using Microsoft.Win32;
namespace ArtTuneOneClick.Core;
public sealed class AppPaths
{
    public string Data { get; }
    public string Config { get; }
    public string Payloads { get; }
    public string TuneRoot => Path.Combine(Config, "ArtTuneDB");
    public string Library => Path.Combine(TuneRoot, "library");
    public string Eapo { get; }
    public string Vst { get; }
    public string Backups => Path.Combine(Data, "backups");
    public AppPaths(string? config = null, string? data = null, string? payloads = null, string? vst = null)
    {
        if (config != null)
        {
            Config = config;
            Eapo = Path.GetDirectoryName(config)!;
        }
        else
        {
            var resolved = ResolveExistingEapo();
            Eapo = resolved.InstallPath;
            Config = resolved.ConfigPath;
        }
        Data = data ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArtTuneOneClick");
        Payloads = payloads ?? Path.Combine(AppContext.BaseDirectory, "payloads");
        Vst = vst ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VSTPlugins");
    }
    public static (string InstallPath, string ConfigPath) ResolveExistingEapo(string? registryInstallPath = null, string? registryConfigPath = null, Func<string, bool>? dllExists = null)
    {
        var defaultInstall = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO");
        var defaultConfig = Path.Combine(defaultInstall, "config");
        if (registryInstallPath == null && OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey("SOFTWARE\\EqualizerAPO");
                registryInstallPath = key?.GetValue("InstallPath") as string;
                registryConfigPath = key?.GetValue("ConfigPath") as string;
            }
            catch { }
        }
        if (!string.IsNullOrWhiteSpace(registryInstallPath))
        {
            try
            {
                var installFull = Path.GetFullPath(registryInstallPath.Trim()).TrimEnd('\\');
                var checkDll = dllExists ?? File.Exists;
                if (checkDll(Path.Combine(installFull, "EqualizerAPO.dll")))
                {
                    var configFull = !string.IsNullOrWhiteSpace(registryConfigPath)
                        ? Path.GetFullPath(registryConfigPath.Trim()).TrimEnd('\\')
                        : Path.Combine(installFull, "config");
                    return (installFull, configFull);
                }
            }
            catch { }
        }
        return (defaultInstall, defaultConfig);
    }
}
