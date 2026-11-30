namespace ArtTuneOneClick.Models;
public enum EndpointKind { Physical, Cable8, Cable16, CableCapture, OtherVirtual }
public sealed record AudioEndpointInfo(string Id, string Name, bool Capture, bool IsEnabled,
    int Channels, int SampleRate, int Bits, string Description, int FormFactor, string State = "")
{
    public string Guid => System.Text.RegularExpressions.Regex.Match(Id, @"\{[0-9a-fA-F-]{36}\}$").Value;
    public EndpointKind Kind => Classify(Capture, Description, FormFactor, Name);
    public static EndpointKind Classify(bool capture, string description, int formFactor, string name)
    {
        // Driver family + form factor, never a substring of a user-editable endpoint name.
        if (description.Equals("VB-Audio Virtual Cable", StringComparison.OrdinalIgnoreCase))
            return capture ? EndpointKind.CableCapture : formFactor == 2 ? EndpointKind.Cable16 : EndpointKind.Cable8;
        return System.Text.RegularExpressions.Regex.IsMatch(description,
            "Voicemeeter|Wave Link|Virtual|VB-Audio|Hi-Fi Cable", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            ? EndpointKind.OtherVirtual : EndpointKind.Physical;
    }
    public string StateLabel => State switch { "Active" => "已连接", "Disabled" => "已禁用", "Unplugged" => "未插入", "NotPresent" => "设备不在场", _ => IsEnabled ? "已连接" : "未启用或未连接" };
    public string DisplayName => !string.IsNullOrWhiteSpace(Description) && !Name.Contains(Description, StringComparison.OrdinalIgnoreCase) ? $"{Name}（{Description}）" : Name;
    public override string ToString() => DisplayName;
}
