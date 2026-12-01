using System.Security;
using System.Security.AccessControl;
using System.Text;
using Microsoft.Win32;
using ArtTuneOneClick.Models;

namespace ArtTuneOneClick.Core.Native;

/// <summary>Known endpoint paths only: query and set values without enumerating Render or changing ACLs.</summary>
public sealed class EndpointRegistryAccess(RegistryKey hive)
{
    public static void Validate(AudioEndpointInfo device, bool renderOnly = false)
    {
        if (!Guid.TryParse(device.Guid, out _) || device.Kind is not (EndpointKind.Cable8 or EndpointKind.Cable16 or EndpointKind.CableCapture) || renderOnly && device.Capture)
            throw new InvalidOperationException("仅允许修改已识别的 ArtTune / VB-CABLE 设备。");
    }
    public RegistryKey? Read(string path, bool required = false)
    {
        try
        {
            var key = hive.OpenSubKey(path, RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.QueryValues);
            return key ?? (required ? throw new IOException("设备音频属性不存在，请确认驱动完整并重启后重试：" + path) : null);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException) { throw Denied(path, "读取", e); }
    }
    public void EnsureSubKey(string parentPath, string subKeyName)
    {
        var fullPath = parentPath + "\\" + subKeyName;
        using (var existing = Read(fullPath))
            if (existing != null) return;
        try
        {
            using var parent = hive.OpenSubKey(parentPath, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.CreateSubKey)
                ?? throw new IOException("设备音频属性不存在：" + parentPath);
            using var created = parent.CreateSubKey(subKeyName, RegistryKeyPermissionCheck.ReadWriteSubTree)
                ?? throw new IOException("无法创建设备音效属性项：" + fullPath);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException) { throw Denied(fullPath, "创建", e); }
    }
    public void PreflightWrite(string path)
    {
        try
        {
            using var key = hive.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.SetValue)
                ?? throw new IOException("设备音频属性不存在：" + path);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException) { throw Denied(path, "写入", e); }
    }
    public static RegistryDatum? Value(RegistryKey key, string name)
    {
        var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value == null ? null : new(key.GetValueKind(name), value);
    }
    public IReadOnlyList<RegistryValueChange> Changes(string path, IReadOnlyDictionary<string, RegistryDatum?> values, bool required = true)
    {
        using var key = Read(path, required);
        if (key == null) return [];
        var changes = new List<RegistryValueChange>();
        foreach (var item in values)
        {
            var before = Value(key, item.Key);
            if (before == null && item.Value == null || before?.Same(item.Value) == true) continue;
            changes.Add(new(path, item.Key, before, item.Value));
        }
        return changes;
    }
    public void Apply(IEnumerable<RegistryValueChange> changes)
    {
        var batch = changes.ToArray();
        foreach (var path in batch.Select(c => c.Key).Distinct(StringComparer.OrdinalIgnoreCase)) PreflightWrite(path);
        new EndpointRegistryRestore(hive).Apply(batch);
    }
    public string Capture(string endpointKey)
    {
        var text = new StringBuilder("Windows Registry Editor Version 5.00\r\n\r\n[HKEY_LOCAL_MACHINE\\" + endpointKey + "]\r\n");
        foreach (var scope in EndpointRegistryBackup.Scopes)
        {
            using var key = Read(endpointKey + "\\" + scope, required: scope == "Properties");
            if (key == null) continue;
            text.Append("\r\n[HKEY_LOCAL_MACHINE\\").Append(endpointKey).Append('\\').Append(scope).Append("]\r\n");
            foreach (var name in key.GetValueNames().Where(n => EndpointRegistryBackup.ManagedValue(scope, n)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                text.Append('"').Append(Escape(name)).Append("\"=").Append(Encode(Value(key, name)!)).Append("\r\n");
        }
        return text.ToString();
    }
    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
    private static string Encode(RegistryDatum value)
    {
        if (value.Kind == RegistryValueKind.String) return "\"" + Escape((string)value.Value) + "\"";
        if (value.Kind == RegistryValueKind.DWord) return "dword:" + unchecked((uint)(int)value.Value).ToString("x8");
        byte[] bytes = value.Kind switch
        {
            RegistryValueKind.Binary or RegistryValueKind.None => (byte[])value.Value,
            RegistryValueKind.ExpandString => Encoding.Unicode.GetBytes((string)value.Value + '\0'),
            RegistryValueKind.MultiString => Encoding.Unicode.GetBytes(string.Join('\0', (string[])value.Value) + "\0\0"),
            RegistryValueKind.QWord => BitConverter.GetBytes((long)value.Value),
            _ => throw new InvalidDataException("不能备份音频属性类型：" + value.Kind)
        };
        string tag = value.Kind == RegistryValueKind.Binary ? "hex:" : value.Kind == RegistryValueKind.None ? "hex(0):" : $"hex({(int)value.Kind:x}):";
        return tag + string.Join(',', bytes.Select(b => b.ToString("x2")));
    }
    private static IOException Denied(string path, string action, Exception error) => new(
        $"系统拒绝{action}该设备的注册表值：HKEY_LOCAL_MACHINE\\{path}。请确认以管理员运行；若仍被拒绝，需检查系统权限、安全软件或精简系统的音频组件。未更改整棵注册表权限。", error);
}
