using System.Reflection;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Library;
public static class GameSettingsGuide
{
    public static string SpeakerLayout(TuneVersion version) => version.Game == "BO7" && version.Channels == 8 ? "7.1 声道（7.1 Surround）" : "Windows 默认（Windows Default）";
    public static string Chinese(TuneVersion version, bool relay, string physicalName)
    {
        var resource = "ArtTuneOneClick.Resources.Guides." + (version.Game == "BF6" ? "BF6_SETTINGS.zh-CN.md" : "COD_SETTINGS.zh-CN.md");
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new FileNotFoundException("缺少内置中文游戏指南：" + resource);
        using var reader = new StreamReader(stream);
        var device = version.Channels == 16 ? "Art Tune +" : "Art Tune";
        var body = reader.ReadToEnd();
        if (version.Game != "BF6") body = body.Replace("{{GAME_DEVICE}}", device).Replace("{{SPEAKER_LAYOUT}}", SpeakerLayout(version))
            .Replace("{{AUDIO_MIX}}", version.Game == "MW4" ? "耳机（Headphones）" : "耳机低音削减（Headphones Bass Cut）")
            .Replace("{{VERSION_NOTE}}", version.Channels == 16 ? "当前是 16 声道预设：游戏声音设备用 Art Tune +，扬声器输出用 Windows Default；不要固定为 7.1。"
                : version.Game == "BO7" ? "当前是 BO7 的 8 声道预设：游戏声音设备用 Art Tune，扬声器输出明确选择 7.1 声道。BO7 V5 属于 16 声道，设置不同。" : "当前是 8 声道预设：游戏声音设备用 Art Tune；按本页扬声器输出设置，让游戏跟随该端点的 7.1 格式。");
        return $"# {version.Game} {version.Name} · 中文设置指南\n\n" +
            $"**本预设游戏输出：{(version.Channels == 16 ? "Art Tune +" : "Art Tune")}**　\n" +
            (version.Game == "BF6" ? "" : $"**扬声器输出：{SpeakerLayout(version)}**　\n") +
            $"声音转发：{(relay ? "内置转发 → " + physicalName : "由外部混音器转发，请在 Voicemeeter／Wave Link 中设置最终耳机")}\n\n---\n\n" + body;
    }
    public static string Routing(string mode, string physicalName) => mode switch
    {
        AudioRoutingModes.WindowsListen => $"当前选择：Windows 原生侦听（默认推荐 · 退出软件后仍有效）\n\n游戏 → Art Tune / Art Tune + → 调音 → Unified Output → Windows 系统侦听 → {physicalName}\n系统 / 浏览器 / 聊天 → Windows 默认播放设备 → 耳机\n\n应用预设后即可直接关闭本程序，后台 0 自研进程。如需更低延迟、聆听音量滑块或快捷键静音，可在设置中切到“内置低延迟转发”。",
        AudioRoutingModes.BuiltInRelay => Routing(true, physicalName),
        _ => Routing(false, physicalName)
    };
    public static string Routing(bool relay, string physicalName) => relay
        ? $"当前选择：内置转发（保存后生效）\n\n游戏 → Art Tune / Art Tune + → 调音 → Unified Output → 本程序 → {physicalName}\n系统 / 浏览器 / 聊天 → Windows 默认播放设备 → 耳机\n\n如需两类声音都从同一副耳机播放，请把 Windows 默认播放设备设为上方选中的物理耳机。使用共享播放模式，不需要安装 Voicemeeter。耳机 EQ 只作用于经过 Art Tune 的游戏声音。"
        : "当前选择：外部混音器（保存后生效）\n\n1. 取消“使用内置声音转发”，点击保存设置。\n2. 在 Voicemeeter 的一个硬件输入中选择 WDM: Art Tune Unified Output，打开该输入的 A1。\n3. Voicemeeter 右上角 A1 选择物理耳机。\n4. Windows 系统默认播放设备选择 Voicemeeter Input（对应 VAIO／设备名称可能带 VB-Audio Voicemeeter），打开该虚拟输入的 A1。\n5. 游戏仍输出到 Art Tune / Art Tune +；语音聊天走物理耳机或 Voicemeeter 的日常播放输入。\n\n游戏和系统声音在 Voicemeeter 的 A1 混合后送到耳机。请只保留一条游戏监听路径：不要同时启用内置转发或 Windows“侦听此设备”，也不要把混音输出送回 Art Tune，避免重音或回授。混音器各旋钮由你自行配置，本程序不会自动更改 Voicemeeter 的总线或插件。";
}
