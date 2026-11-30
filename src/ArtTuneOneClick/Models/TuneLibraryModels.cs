namespace ArtTuneOneClick.Models;

public sealed record TuneLibrary(string Root, string Version, IReadOnlyList<TuneGame> Games);
public sealed record TuneGame(string Name, IReadOnlyList<TuneVersion> Versions)
{
    public override string ToString() => Name;
}
public sealed record TuneVersion(string Game, string Name, string Directory, int Channels,
    IReadOnlyList<TuneProfile> Profiles, IReadOnlyList<string> EqFiles,
    IReadOnlyList<string> Presets, IReadOnlyList<string> Targets, int? LeqRelease, bool Experimental)
{
    public override string ToString() => $"{Name} · {(Channels == 16 ? "空间引擎 · 16 声道" : "经典环绕 · 8 声道")}{(Experimental ? " · 实验性" : "")}";
    public TuneProfile Recommended => Profiles.OrderBy(p => p.Deprecated)
        .ThenBy(p => p.Style is "TheaterClear" or "ClassicPlus" or "Competitive" ? 0 : 1)
        .ThenBy(p => p.GunLevel == "UltraLoGun" || p.GunLevel == "" ? 0 : 1)
        .ThenBy(p => p.Head == "KU100" || p.Head == "" ? 0 : 1).First();
}
public sealed record TuneProfile(string File, string? PostFile, string Style, string GunLevel, string Head, bool Deprecated)
{
    public override string ToString() => $"{ProfileLabels.Style(Style)}{(Deprecated ? " · 旧版" : "")}";
}
public static class ProfileLabels
{
    public static string Style(string style) => style switch
    {
        "TheaterClear" => "影院清晰 · 脚步突出，安静自然",
        "TheaterClearPlus" => "影院清晰+ · 更强的脚步细节",
        "ClassicLE" or "Classic" => "经典 · 平稳耐听",
        "ClassicLEPlus" or "ClassicPlus" => "经典+ · 更容易听见远处脚步",
        "ClassicLERaw" => "经典原声 · 保留环境声",
        "ClassicLERawPlus" => "经典原声+ · 压低自枪回声",
        "Competitive" => "竞技 · 优先脚步细节",
        "Clean" => "清爽 · 减少干扰",
        "Streamer" => "直播 · 保留更多枪声存在感",
        "Ultra" => "强化 · 更明显的处理",
        "Open" => "开放 · 保留更多原始声音",
        "Full" => "饱满 · 保留战斗动态",
        _ => style
    };
    public static string Gun(string gun) => gun switch
    { "UltraLoGun" => "极低（推荐）", "LoGun" => "低", "MedGun" => "中", "HiGun" => "高", "ExtraHiGun" => "原始音量", _ => gun };
}
