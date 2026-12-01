using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public static class OutputDeviceSelection
{
    public static bool CanSelect(AudioEndpointInfo d) => !d.Capture && d.IsEnabled && d.Kind is EndpointKind.Physical or EndpointKind.OtherVirtual;
    public static IReadOnlyList<AudioEndpointInfo> Visible(IEnumerable<AudioEndpointInfo> devices, bool includeVirtual, string? rememberedId = null)
        => devices.Where(d => CanSelect(d) && (includeVirtual || d.Kind == EndpointKind.Physical || d.Id == rememberedId)).OrderBy(d => d.Kind == EndpointKind.OtherVirtual).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    public static AudioEndpointInfo? Resolve(IReadOnlyList<AudioEndpointInfo> devices, string? rememberedId, string? defaultId)
    {
        // A disconnected selection must not silently move the game to speakers.
        if (!string.IsNullOrWhiteSpace(rememberedId)) return devices.FirstOrDefault(d => d.Id == rememberedId);
        return devices.FirstOrDefault(d => d.Id == defaultId) ?? devices.FirstOrDefault();
    }
    public static string ChannelLabel(int channels) => channels switch
    {
        1 => "单声道（1 声道）",
        2 => "双声道（立体声）",
        4 => "四声道（4.0）",
        6 => "5.1 环绕（6 声道）",
        8 => "7.1 环绕（8 声道）",
        > 0 => $"{channels} 声道",
        _ => "未知声道"
    };
    public static string Advice(AudioEndpointInfo? device)
    {
        if (device == null) return "请选择输出；3.5mm 耳机通常显示为扬声器或声卡名称。";
        if (device.Channels == 1)
            return "检测到当前耳机工作在单声道（1 声道）模式。请切回双声道（立体声）或关闭 Windows 单声道音频，否则会丢失空间定位；未切换前内置转发会混音播放。";
        if (device.Channels > 2)
            return $"检测到当前耳机工作在 {ChannelLabel(device.Channels)} 模式。请关闭耳机驱动中的虚拟 7.1／空间音效并切回双声道（立体声），以获得准确听声辨位；未切换前内置转发会仅将声音送到前置左右声道，其余声道静音。";
        if (device.Kind == EndpointKind.OtherVirtual)
            return "当前输出为双声道音效或混音器设备，请确认它最终播放到耳机且未开启额外虚拟环绕，避免回送到 Art Tune。";
        if (device.Channels == 2)
            return $"检测到当前耳机工作在双声道（立体声{(device.SampleRate > 0 ? $" / {device.SampleRate} Hz" : "")}），符合推荐模式；3.5mm 耳机通常显示为扬声器或声卡名称，可播放测试音确认。";
        return "3.5mm 耳机通常显示为扬声器或声卡名称；可播放测试音确认。";
    }
}
