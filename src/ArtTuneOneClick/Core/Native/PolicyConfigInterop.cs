using System.Runtime.InteropServices;
namespace ArtTuneOneClick.Core.Native;

// The order of every method matters, including unused methods. These private Windows
// interfaces can fail on future Windows releases; all HRESULTs are checked by the caller.
[ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr format);
    [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out IntPtr format);
    [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
    [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpoint, IntPtr mix);
    [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out long period, out long minimum);
    [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, ref long period);
    [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
    [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
    [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
}
[ComImport, Guid("568b9108-44bf-40b4-9006-86afe5b5a620"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfigVista
{
    [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, out IntPtr format);
    [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out IntPtr format);
    [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpoint, IntPtr mix);
    [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int def, out long period, out long minimum);
    [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, ref long period);
    [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
    [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
    [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, int visible);
}
public sealed class PolicyConfigInterop : IDisposable
{
    private readonly object com;
    private readonly IPolicyConfig? modern;
    private readonly IPolicyConfigVista? vista;
    public PolicyConfigInterop()
    {
        try { com = Activator.CreateInstance(Type.GetTypeFromCLSID(new("870af99c-171d-4f9e-af0d-e63df40c2bc9"), true)!)!; modern = (IPolicyConfig)com; }
        catch (COMException) { com = Activator.CreateInstance(Type.GetTypeFromCLSID(new("294935CE-F637-4E7C-A41B-AB255460B862"), true)!)!; vista = (IPolicyConfigVista)com; }
    }
    public void SetDefault(string id, int role) => Marshal.ThrowExceptionForHR(modern?.SetDefaultEndpoint(id, role) ?? vista!.SetDefaultEndpoint(id, role));
    public void SetEnabled(string id, bool enabled) => Marshal.ThrowExceptionForHR(modern?.SetEndpointVisibility(id, enabled ? 1 : 0) ?? vista!.SetEndpointVisibility(id, enabled ? 1 : 0));
    public byte[] ReadFormat(string id)
    {
        IntPtr pointer;
        Marshal.ThrowExceptionForHR(modern != null ? modern.GetDeviceFormat(id, 0, out pointer) : vista!.GetDeviceFormat(id, 0, out pointer));
        try
        {
            int length = 18 + (ushort)Marshal.ReadInt16(pointer, 16);
            if (length > 4096) throw new InvalidDataException("音频格式结构无效。");
            var bytes = new byte[length]; Marshal.Copy(pointer, bytes, 0, length); return bytes;
        }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }
    public void WriteFormat(string id, byte[] format)
    {
        if (format.Length < 18 || format.Length != 18 + BitConverter.ToUInt16(format, 16)) throw new InvalidDataException("音频格式快照无效。");
        var pointer = Marshal.AllocCoTaskMem(format.Length);
        try { Marshal.Copy(format, 0, pointer, format.Length); Marshal.ThrowExceptionForHR(modern?.SetDeviceFormat(id, pointer, pointer) ?? vista!.SetDeviceFormat(id, pointer, pointer)); }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }
    public void SetFormat(string id, int channels, int sampleRate = 48000, int bits = 24)
    {
        if (channels is < 1 or > 32 || bits is not (16 or 24 or 32)) throw new ArgumentOutOfRangeException(nameof(channels));
        var wave = new byte[40];
        void put(int offset, byte[] bytes) => bytes.CopyTo(wave, offset);
        put(0, BitConverter.GetBytes((ushort)0xfffe)); put(2, BitConverter.GetBytes((ushort)channels));
        put(4, BitConverter.GetBytes(sampleRate)); put(8, BitConverter.GetBytes(sampleRate * channels * bits / 8));
        put(12, BitConverter.GetBytes((ushort)(channels * bits / 8))); put(14, BitConverter.GetBytes((ushort)bits));
        put(16, BitConverter.GetBytes((ushort)22)); put(18, BitConverter.GetBytes((ushort)bits));
        put(20, BitConverter.GetBytes(channels == 8 ? 0x63f : channels == 2 ? 3 : 0));
        put(24, new Guid("00000001-0000-0010-8000-00aa00389b71").ToByteArray());
        var pointer = Marshal.AllocCoTaskMem(40);
        try { Marshal.Copy(wave, 0, pointer, 40); Marshal.ThrowExceptionForHR(modern?.SetDeviceFormat(id, pointer, pointer) ?? vista!.SetDeviceFormat(id, pointer, pointer)); }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }
    public void Dispose() => Marshal.FinalReleaseComObject(com);
}
