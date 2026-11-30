using ArtTuneOneClick.Models;
using Microsoft.Win32;
namespace ArtTuneOneClick.Core.Native;
public static class AudioPropertyStore
{
    public static Task Rename(AudioEndpointInfo device, string name, string? icon = null)
    {
        EndpointRegistryAccess.Validate(device);
        var key = RegistryHelper.EndpointKey(device) + "\\Properties";
        var values = new Dictionary<string, RegistryDatum?> { ["{a45c254e-df1c-4efd-8020-67d146a850e0},2"] = new(RegistryValueKind.String, name) };
        if (icon != null) values["{259abffc-50a7-47ce-af08-68c9a7d73366},12"] = new(RegistryValueKind.String, icon + ",0");
        var access = new EndpointRegistryAccess(Registry.LocalMachine); access.Apply(access.Changes(key, values));
        return Task.CompletedTask;
    }
}
