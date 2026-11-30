using System.Runtime.InteropServices;
using System.Security;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public static class EndpointDiscovery
{
    public static (int Channels, int Rate, int Bits) ReadFormat(byte[] data, bool registryHeader)
    {
        int offset = registryHeader ? 8 : 0;
        if (data.Length < offset + 16) return default;
        int channels = BitConverter.ToUInt16(data, offset + 2), rate = BitConverter.ToInt32(data, offset + 4), bits = BitConverter.ToUInt16(data, offset + 14);
        return channels is > 0 and <= 64 && rate is >= 8000 and <= 768000 && bits is >= 8 and <= 64 ? (channels, rate, bits) : default;
    }
    private static bool IsDeviceError(Exception e) => e is COMException or UnauthorizedAccessException or SecurityException or IOException or InvalidOperationException or ArgumentException or FormatException or OverflowException or InvalidCastException;
    public static T ReadValue<T>(Func<T> read, T fallback, Action<Exception> report)
    {
        try { return read(); }
        catch (Exception e) when (IsDeviceError(e)) { report(e); return fallback; }
    }
    public static IReadOnlyList<AudioEndpointInfo> ReadMany(int count, Func<int, AudioEndpointInfo> read, Action<int, Exception> report)
    {
        var result = new List<AudioEndpointInfo>();
        for (int index = 0; index < count; index++)
        {
            try { result.Add(read(index)); }
            catch (Exception e) when (IsDeviceError(e)) { report(index, e); }
        }
        return result;
    }
}
