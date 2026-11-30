namespace ArtTuneOneClick.Models;
public enum HealthStatus { Healthy, Warning, Error }
public sealed record DiagnosticResult(string Name, HealthStatus Status, string Detail)
{
    public string Symbol => Status == HealthStatus.Healthy ? "✓" : Status == HealthStatus.Error ? "✕" : "!";
}
