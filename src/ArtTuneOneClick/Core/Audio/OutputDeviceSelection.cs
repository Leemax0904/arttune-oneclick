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
    public static string Advice(AudioEndpointInfo? device)
    {
        if (device == null) return "请选择输出；3.5mm 耳机通常显示为扬声器或声卡名称。";
        if (device.Channels > 2) return $"当前输出为 {device.Channels} 声道。内置转发会将游戏声音送到前置左右声道，其余声道静音，无需手动切成立体声。";
        return device.Kind == EndpointKind.OtherVirtual ? "已选音效或混音器输出，请确认它最终播放到耳机，避免回送到 Art Tune。" : "3.5mm 耳机通常显示为扬声器或声卡名称；可播放测试音确认。";
    }
}
