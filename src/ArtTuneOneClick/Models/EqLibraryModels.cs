namespace ArtTuneOneClick.Models;
public sealed class EqIndex
{
    public Dictionary<string, EqMetadata> Files { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
public sealed record EqMetadata(string Headphone, string TargetFingerprint, DateTime ImportedUtc, string SourceGame, string SourceVersion,
    string MeasurementId = "", string MeasurementHash = "", string MeasurementSource = "", string Generator = "", string ContentHash = "");
public sealed record EqAssignment(TuneVersion TuneVersion, string FileName, string Headphone, string Status, string TargetName)
{
    public string Game => TuneVersion.Game;
    public string Version => TuneVersion.Name;
    public override string ToString() => $"{Game} {Version} · {Headphone} · {FileName}";
}
