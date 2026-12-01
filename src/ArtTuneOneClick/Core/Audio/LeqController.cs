using Microsoft.Win32;
using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public sealed class LeqController
{
    public bool IsChained(AudioEndpointInfo device)
    {
        using var child = new EndpointRegistryAccess(Registry.LocalMachine).Read("SOFTWARE\\EqualizerAPO\\Child APOs\\" + device.Guid);
        return RegistryHelper.ApoAttached(device) && LeqPolicy.ChainMatches(child?.GetValue("PreMixChild") as string, child?.GetValue("PostMixChild") as string);
    }
    private async Task<bool> EnsureChain(AudioEndpointInfo device, bool deferRestart = false)
    {
        if (IsChained(device)) return false;
        if (!RegistryHelper.ApoAttached(device)) throw new InvalidOperationException("请先修复 Equalizer APO 挂载，再开启响度均衡。");
        // Keep Equalizer APO in LFX/GFX. The standalone LEQ installer replaces
        // those slots; for coexistence Windows LEQ must be its child APO instead.
        await ProcessRunner.PowerShell($". {ProcessRunner.QuotePs(RegistryHelper.LeqScript)}; if (!(Ensure-EnhancementCapability)) {{ throw 'Windows 响度均衡组件未就绪' }}");
        var access = new EndpointRegistryAccess(Registry.LocalMachine);
        var changes = access.Changes("SOFTWARE\\EqualizerAPO\\Child APOs\\" + device.Guid, new Dictionary<string, RegistryDatum?>
        {
            ["PreMixChild"] = new(RegistryValueKind.String, LeqPolicy.PreMixApo), ["PostMixChild"] = new(RegistryValueKind.String, LeqPolicy.PostMixApo)
        }).Concat(access.Changes(RegistryHelper.EndpointKey(device) + "\\FxProperties", new Dictionary<string, RegistryDatum?>
        {
            ["{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},3"] = new(RegistryValueKind.String, "{5860E1C5-F95C-4a7a-8EC8-8AEF24F379A1}")
        }));
        access.Apply(changes);
        if (!deferRestart) await RegistryHelper.RestartAudio();
        if (!IsChained(device)) throw new IOException("响度均衡子链校验失败。");
        return true;
    }
    public bool IsEnabled(AudioEndpointInfo device)
    {
        using var key = new EndpointRegistryAccess(Registry.LocalMachine).Read(RegistryHelper.EndpointKey(device) + "\\FxProperties");
        return key?.GetValue("{fc52a749-4be9-4510-896e-966ba6525980},3") is byte[] value && value.Length > 9 && value[8] != 0;
    }
    public int? Release(AudioEndpointInfo device)
    {
        using var key = new EndpointRegistryAccess(Registry.LocalMachine).Read(RegistryHelper.EndpointKey(device) + "\\FxProperties");
        return key?.GetValue("{9c00eeed-edce-4cd8-ae08-cb05e8ef57a0},3") is byte[] value && value.Length > 8 ? value[8] : null;
    }
    public async Task<bool> Apply(AudioEndpointInfo device, bool enabled, int? release, bool install = false, bool deferRestart = false)
    {
        EndpointRegistryAccess.Validate(device, renderOnly: true);
        int time = release ?? Release(device) ?? 4;
        bool restartNeeded = false;
        if (enabled && install) restartNeeded = await EnsureChain(device, deferRestart);
        SetValues(Registry.LocalMachine, RegistryHelper.EndpointKey(device), enabled, time);
        if (IsEnabled(device) != enabled || (enabled && (Release(device) != time || !IsChained(device)))) throw new IOException("LEQ 开关、释放时间或音效子链未生效。");
        return restartNeeded;
    }
    public static void SetValues(RegistryKey hive, string endpointKey, bool enabled, int release)
    {
        if (release is < 2 or > 7) throw new ArgumentOutOfRangeException(nameof(release), "响度均衡释放时间必须为 2～7。");
        var access = new EndpointRegistryAccess(hive);
        var fxPath = endpointKey + "\\FxProperties";
        const string leq = "{fc52a749-4be9-4510-896e-966ba6525980}";
        const string rt = "{9c00eeed-edce-4cd8-ae08-cb05e8ef57a0}";
        byte[] state = [11, 0, 0, 0, 1, 0, 0, 0, enabled ? (byte)255 : (byte)0, enabled ? (byte)255 : (byte)0, 0, 0];
        byte[] time = [3, 0, 0, 0, 1, 0, 0, 0, (byte)release, 0, 0, 0];
        string[] rtNames;
        using (var fx = access.Read(fxPath, required: true)!) rtNames = fx.GetValueNames().Where(n => n.StartsWith(rt + ",", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (rtNames.Length == 0) rtNames = [rt + ",3", rt + ",1599"];
        var values = new Dictionary<string, RegistryDatum?> { [leq + ",3"] = new(RegistryValueKind.Binary, state), [leq + ",1599"] = new(RegistryValueKind.Binary, state) };
        foreach (var name in rtNames) values[name] = new(RegistryValueKind.Binary, time);
        var changes = access.Changes(fxPath, values).Concat(access.Changes(endpointKey + "\\Properties", new Dictionary<string, RegistryDatum?>
        {
            ["{1e94c58f-3e40-4ddb-b10c-a86d8b870a31},2"] = new(RegistryValueKind.Binary, new byte[] { 2, 0, 0, 0, 1, 0, 0, 0, 251, enabled ? (byte)2 : (byte)1 })
        })).Concat(access.Changes(endpointKey + "\\FxProperties\\{b13412ee-07af-4c57-b08b-e327f8db085b}\\User", new Dictionary<string, RegistryDatum?>
        {
            [leq + ",3"] = new(RegistryValueKind.Binary, state), [rt + ",3"] = new(RegistryValueKind.Binary, time)
        }, required: false));
        access.Apply(changes);
    }
}
