using System.Security.AccessControl;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ArtTuneOneClick.Core.Native;

public sealed record RegistryDatum(RegistryValueKind Kind, object Value)
{
    public bool Same(RegistryDatum? other) => other != null && Kind == other.Kind && (Value switch
    {
        byte[] bytes => other.Value is byte[] right && bytes.SequenceEqual(right),
        string[] strings => other.Value is string[] right && strings.SequenceEqual(right),
        _ => Equals(Value, other.Value)
    });
}

/// <summary>Read legacy reg.exe backups without importing a protected endpoint tree.</summary>
public static class EndpointRegistryBackup
{
    public static readonly string[] Scopes = ["FxProperties", "Properties", @"FxProperties\{b13412ee-07af-4c57-b08b-e327f8db085b}\User"];
    public static bool ManagedValue(string scope, string name)
    {
        if (scope.Equals("Properties", StringComparison.OrdinalIgnoreCase))
            return new[] { "{a45c254e-df1c-4efd-8020-67d146a850e0},2", "{259abffc-50a7-47ce-af08-68c9a7d73366},12", "{1e94c58f-3e40-4ddb-b10c-a86d8b870a31},2", "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},0", "{24dbb0fc-9311-4b3d-9cf0-18ff155639d4},1" }.Contains(name, StringComparer.OrdinalIgnoreCase);
        bool leq = Regex.IsMatch(name, @"^\{(?:fc52a749-4be9-4510-896e-966ba6525980|9c00eeed-edce-4cd8-ae08-cb05e8ef57a0)\},\d+$", RegexOptions.IgnoreCase);
        if (scope.Equals(Scopes[2], StringComparison.OrdinalIgnoreCase)) return leq;
        return scope.Equals("FxProperties", StringComparison.OrdinalIgnoreCase) && (leq || Regex.IsMatch(name,
            @"^\{d04e05a6-594b-4fb6-a80d-01af5eed7d1d\},(?:1|2|3|5|6|7|13|14|15)$|^\{1da5d803-d492-4edd-8c23-e0c0ffee7f0e\},5$", RegexOptions.IgnoreCase));
    }
    public static IReadOnlyDictionary<string, Dictionary<string, RegistryDatum>> Read(string text, string endpointKey)
    {
        if (!text.TrimStart('\uFEFF', ' ', '\r', '\n').StartsWith("Windows Registry Editor Version 5.00", StringComparison.Ordinal)) throw new InvalidDataException("设备注册表备份格式无效。");
        string root = "HKEY_LOCAL_MACHINE\\" + endpointKey;
        var result = new Dictionary<string, Dictionary<string, RegistryDatum>>(StringComparer.OrdinalIgnoreCase);
        string? scope = null; bool foundRoot = false;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith("Windows Registry Editor", StringComparison.Ordinal)) continue;
            if (line.StartsWith('['))
            {
                if (!line.EndsWith(']')) throw new InvalidDataException("设备注册表备份分段无效。");
                var path = line[1..^1];
                if (path.Equals(root, StringComparison.OrdinalIgnoreCase)) { foundRoot = true; scope = null; }
                else if (path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    var relative = path[(root.Length + 1)..];
                    scope = Scopes.FirstOrDefault(s => s.Equals(relative, StringComparison.OrdinalIgnoreCase));
                    if (scope != null) result.TryAdd(scope, new(StringComparer.OrdinalIgnoreCase));
                }
                else throw new InvalidDataException("设备注册表备份包含其他设备或路径，已停止恢复。");
                continue;
            }
            while (line.EndsWith('\\'))
            {
                var continuation = reader.ReadLine() ?? throw new InvalidDataException("设备注册表备份在数据中间结束。");
                line = line[..^1] + continuation.Trim();
            }
            if (scope == null) continue;
            if (line.StartsWith("@=", StringComparison.Ordinal)) continue; // Default values are not managed by this app.
            var match = Regex.Match(line, "^\"((?:\\\\.|[^\"])*)\"=(.*)$");
            if (!match.Success) throw new InvalidDataException("设备注册表备份的值格式无效。");
            var name = Unescape(match.Groups[1].Value);
            if (ManagedValue(scope, name)) result[scope][name] = ParseDatum(match.Groups[2].Value);
        }
        if (!foundRoot) throw new InvalidDataException("设备注册表备份缺少对应设备的根分段。");
        return result;
    }
    private static string Unescape(string value)
    {
        var output = new StringBuilder();
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '\\')
            {
                if (++i >= value.Length || value[i] is not ('\\' or '"')) throw new InvalidDataException("注册表备份字符串转义无效。");
                c = value[i];
            }
            output.Append(c);
        }
        return output.ToString();
    }
    private static RegistryDatum ParseDatum(string value)
    {
        if (value.StartsWith('"') && value.EndsWith('"')) return new(RegistryValueKind.String, Unescape(value[1..^1]));
        if (value.StartsWith("dword:", StringComparison.OrdinalIgnoreCase) && uint.TryParse(value[6..], System.Globalization.NumberStyles.HexNumber, null, out var number)) return new(RegistryValueKind.DWord, unchecked((int)number));
        var match = Regex.Match(value, @"^hex(?:\(([0-9a-f]+)\))?:(.*)$", RegexOptions.IgnoreCase);
        if (!match.Success) throw new InvalidDataException("注册表备份包含不支持的值格式。");
        int kind = match.Groups[1].Success ? Convert.ToInt32(match.Groups[1].Value, 16) : 3;
        byte[] bytes;
        try { bytes = string.IsNullOrWhiteSpace(match.Groups[2].Value) ? [] : match.Groups[2].Value.Split(',').Select(s => Convert.ToByte(s.Trim(), 16)).ToArray(); }
        catch (Exception e) when (e is FormatException or OverflowException) { throw new InvalidDataException("注册表备份二进制数据无效。", e); }
        if (kind is 1 or 2 or 7 && bytes.Length % 2 != 0) throw new InvalidDataException("注册表备份字符串长度无效。");
        return kind switch
        {
            0 => new(RegistryValueKind.None, bytes),
            1 => new(RegistryValueKind.String, Encoding.Unicode.GetString(bytes).TrimEnd('\0')),
            2 => new(RegistryValueKind.ExpandString, Encoding.Unicode.GetString(bytes).TrimEnd('\0')),
            3 => new(RegistryValueKind.Binary, bytes),
            4 when bytes.Length == 4 => new(RegistryValueKind.DWord, BitConverter.ToInt32(bytes)),
            7 => new(RegistryValueKind.MultiString, MultiString(bytes)),
            11 when bytes.Length == 8 => new(RegistryValueKind.QWord, BitConverter.ToInt64(bytes)),
            _ => throw new InvalidDataException("注册表备份值类型或长度不受支持。")
        };
    }
    private static string[] MultiString(byte[] bytes)
    {
        var text = Encoding.Unicode.GetString(bytes).TrimEnd('\0');
        return text.Length == 0 ? [] : text.Split('\0');
    }
}

public sealed record RegistryValueChange(string Key, string Name, RegistryDatum? Before, RegistryDatum? After);

/// <summary>Use only QueryValues / SetValue rights. Never create or delete MMDevices keys.</summary>
public sealed class EndpointRegistryRestore(RegistryKey hive)
{
    public IReadOnlyList<RegistryValueChange> Plan(string endpointKey, string backup)
    {
        var snapshot = EndpointRegistryBackup.Read(backup, endpointKey);
        var changes = new List<RegistryValueChange>();
        foreach (var scope in EndpointRegistryBackup.Scopes)
        {
            string path = endpointKey + "\\" + scope;
            using var key = hive.OpenSubKey(path, RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.QueryValues);
            var expected = snapshot.GetValueOrDefault(scope) ?? new Dictionary<string, RegistryDatum>(StringComparer.OrdinalIgnoreCase);
            if (key == null && expected.Count > 0) throw new IOException("原音效注册表项已缺失，无法恢复：" + path);
            if (key == null) continue;
            var names = key.GetValueNames().Where(n => EndpointRegistryBackup.ManagedValue(scope, n)).Union(expected.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
            {
                var current = Get(key, name); var original = expected.GetValueOrDefault(name);
                if (current == null && original == null || current?.Same(original) == true) continue;
                changes.Add(new(path, name, current, original));
            }
        }
        return changes;
    }
    public void Apply(IReadOnlyList<RegistryValueChange> changes)
    {
        var handles = new Dictionary<string, RegistryKey>(StringComparer.OrdinalIgnoreCase);
        var written = new List<RegistryValueChange>();
        try
        {
            // Preflight every key before the first write, including protected User subkeys.
            foreach (var path in changes.Select(c => c.Key).Distinct(StringComparer.OrdinalIgnoreCase))
                handles[path] = hive.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.SetValue) ?? throw new IOException("注册表项不存在：" + path);
            foreach (var change in changes)
            {
                using var read = hive.OpenSubKey(change.Key, RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.QueryValues) ?? throw new IOException("注册表项不存在：" + change.Key);
                var current = Get(read, change.Name);
                if (!(current == null && change.Before == null || current?.Same(change.Before) == true)) throw new IOException("注册表值在恢复前已变化，请重试：" + change.Name);
            }
            foreach (var change in changes) { Set(handles[change.Key], change.Name, change.After); written.Add(change); }
            foreach (var change in changes)
            {
                using var read = hive.OpenSubKey(change.Key, RegistryKeyPermissionCheck.ReadSubTree, RegistryRights.QueryValues)!;
                var current = Get(read, change.Name);
                if (!(current == null && change.After == null || current?.Same(change.After) == true)) throw new IOException("注册表恢复后校验失败：" + change.Name);
            }
        }
        catch (Exception error)
        {
            var failures = new List<Exception>();
            foreach (var change in written.AsEnumerable().Reverse())
                try { Set(handles[change.Key], change.Name, change.Before); } catch (Exception rollback) { failures.Add(rollback); }
            if (failures.Count > 0) throw new AggregateException("注册表恢复失败，部分值回滚失败；请保留备份并重新配置或重试撤销。", new[] { error }.Concat(failures));
            throw;
        }
        finally { foreach (var key in handles.Values) key.Dispose(); }
    }
    private static RegistryDatum? Get(RegistryKey key, string name)
    {
        var value = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return value == null ? null : new(key.GetValueKind(name), value);
    }
    private static void Set(RegistryKey key, string name, RegistryDatum? value)
    {
        if (value == null) key.DeleteValue(name, false); else key.SetValue(name, value.Value, value.Kind);
    }
}
