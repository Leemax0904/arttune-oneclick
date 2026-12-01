namespace ArtTuneOneClick.Models;

public static class AudioRoutingModes
{
    public const string WindowsListen = "WindowsListen";
    public const string BuiltInRelay = "BuiltInRelay";
    public const string ExternalMixer = "ExternalMixer";
    public static bool IsValid(string? mode) => mode is WindowsListen or BuiltInRelay or ExternalMixer;
    public static string Normalize(AppState state)
    {
        if (IsValid(state.RoutingMode)) return state.RoutingMode!;
        return state.UseRelay ? WindowsListen : ExternalMixer;
    }
}
public sealed record RoutingModeOption(string Id, string Label)
{
    public override string ToString() => Label;
}
public sealed class AppState
{
    public string? OutputDeviceId { get; set; }
    public bool ShowAllOutputs { get; set; }
    public bool AutoEqEnabled { get; set; }
    public string? AutoEqMeasurementId { get; set; }
    public string? OriginalDefaultId { get; set; }
    public string? Game { get; set; }
    public string? Version { get; set; }
    public string? ProfileFile { get; set; }
    public string EqFile { get; set; } = "Flat_EQ.txt";
    public double BoostDb { get; set; }
    public double ListeningVolumePercent { get; set; } = 100;
    public bool Bypass { get; set; }
    public string? RoutingMode { get; set; }
    public bool UseRelay { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool ListenOnExit { get; set; }
    public bool LeqAuto { get; set; } = true;
    public bool Installed { get; set; }
    public int InstallStep { get; set; }
    public bool RebootPending { get; set; }
    public bool UninstallPending { get; set; }
    public string? AppUpdateManifestUrl { get; set; }
    public bool AutoCheckAppUpdates { get; set; } = true;
    public DateTimeOffset? LastAppUpdateCheck { get; set; }
    public string? RebootBootId { get; set; }
    public List<string> OwnedComponents { get; set; } = [];
    public Dictionary<string, EndpointSnapshot> EndpointSnapshots { get; set; } = [];
    public Dictionary<int, string> OriginalDefaultRoles { get; set; } = [];
    public List<FavoriteProfile> Favorites { get; set; } = [];
    public Dictionary<string, string> EqSelections { get; set; } = [];
}
public sealed record EndpointSnapshot(string Name, bool Enabled, int Channels, int SampleRate, int Bits, byte[]? Format = null);
public sealed record FavoriteProfile(string Game, string Version, string File, string Eq)
{
    public override string ToString() => $"{Game} {Version} · {System.IO.Path.GetFileNameWithoutExtension(File)}";
}
