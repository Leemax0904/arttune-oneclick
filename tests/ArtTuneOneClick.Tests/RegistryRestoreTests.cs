using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Models;
using Microsoft.Win32;
using Xunit;

namespace ArtTuneOneClick.Tests;

public sealed class RegistryRestoreTests
{
    private const string Slot = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},1";
    private const string NewSlot = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},2";
    private const string Name = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
    private const string Leq = "{fc52a749-4be9-4510-896e-966ba6525980},3";
    private static string Backup(string root, string values, string properties = "") => $"Windows Registry Editor Version 5.00\n\n[HKEY_LOCAL_MACHINE\\{root}]\n\n[HKEY_LOCAL_MACHINE\\{root}\\FxProperties]\n{values}\n\n[HKEY_LOCAL_MACHINE\\{root}\\Properties]\n{properties}\n";

    [Fact] public void ParsesMultilineAndEscapedBackupValues()
    {
        var data = EndpointRegistryBackup.Read(Backup("device", $"@=\"unchanged default\"\n\"{Slot}\"=\"C:\\\\原声\\\"插件\\\"\"\n\"{Leq}\"=hex:0b,00,\\\n  00,01\n\"unrelated\"=unsupported:invalid"), "device");
        Assert.Equal("C:\\原声\"插件\"", data["FxProperties"][Slot].Value);
        Assert.Equal(new byte[] { 11, 0, 0, 1 }, data["FxProperties"][Leq].Value);
        Assert.DoesNotContain("unrelated", data["FxProperties"].Keys);
    }
    [Theory]
    [InlineData("not a reg file")]
    [InlineData("Windows Registry Editor Version 5.00\n[HKEY_LOCAL_MACHINE\\other]")]
    [InlineData("Windows Registry Editor Version 5.00\n[-HKEY_LOCAL_MACHINE\\device]")]
    public void InvalidOrOtherDeviceBackupIsRejected(string text) => Assert.Throws<InvalidDataException>(() => EndpointRegistryBackup.Read(text, "device"));
    [Fact] public void TruncatedManagedValueIsRejectedBeforeRestore()
        => Assert.Throws<InvalidDataException>(() => EndpointRegistryBackup.Read(Backup("device", $"\"{Leq}\"=hex:zz,01"), "device"));
    [Theory]
    [InlineData("{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},999")]
    [InlineData("{d3993a3f-99c2-4402-b5ec-a92a0367664b},5")]
    [InlineData("ManufacturerSetting")]
    public void WindowsAndManufacturerPropertiesAreOutsideRestoreScope(string name)
        => Assert.False(EndpointRegistryBackup.ManagedValue("FxProperties", name));

    [Fact] public void MinimalSetValueRightsRestoreWhileBroadWriteIsDenied()
    {
        using var temp = new RegistryFixture();
        temp.Set("FxProperties", Slot, "managed APO"); temp.Set("FxProperties", NewSlot, "added by app");
        temp.Set("FxProperties", "ManufacturerSetting", "keep"); temp.Set("FxProperties\\WindowsOwned\\User", "Default", "keep child");
        temp.Deny("FxProperties", RegistryRights.CreateSubKey);
        var broadError = Record.Exception(() => { using var key = Registry.CurrentUser.OpenSubKey(temp.Root + "\\FxProperties", true); });
        Assert.True(broadError is SecurityException or UnauthorizedAccessException, "Broad writable open must reproduce the denied permission.");
        var restorer = new EndpointRegistryRestore(Registry.CurrentUser);
        var backup = Backup(temp.Root, $"\"{Slot}\"=\"original APO\"");
        restorer.Apply(restorer.Plan(temp.Root, backup));
        Assert.Equal("original APO", temp.Get("FxProperties", Slot)); Assert.Null(temp.Get("FxProperties", NewSlot));
        Assert.Equal("keep", temp.Get("FxProperties", "ManufacturerSetting")); Assert.Equal("keep child", temp.Get("FxProperties\\WindowsOwned\\User", "Default"));
        Assert.Empty(restorer.Plan(temp.Root, backup));
    }
    [Fact] public void PreflightFailureLeavesEarlierKeysUnchanged()
    {
        using var temp = new RegistryFixture(); temp.Set("FxProperties", Slot, "current"); temp.Set("Properties", Name, "Art Tune");
        temp.Deny("Properties", RegistryRights.SetValue);
        var restorer = new EndpointRegistryRestore(Registry.CurrentUser);
        var plan = restorer.Plan(temp.Root, Backup(temp.Root, $"\"{Slot}\"=\"old\"", $"\"{Name}\"=\"CABLE Input\""));
        Assert.NotNull(Record.Exception(() => restorer.Apply(plan)));
        Assert.Equal("current", temp.Get("FxProperties", Slot)); Assert.Equal("Art Tune", temp.Get("Properties", Name));
    }
    [Fact] public void ConcurrentEditStopsRestoreBeforeFirstWrite()
    {
        using var temp = new RegistryFixture(); temp.Set("FxProperties", Slot, "current");
        var restorer = new EndpointRegistryRestore(Registry.CurrentUser);
        var plan = restorer.Plan(temp.Root, Backup(temp.Root, $"\"{Slot}\"=\"original\""));
        temp.Set("FxProperties", Slot, "external change");
        Assert.Throws<IOException>(() => restorer.Apply(plan)); Assert.Equal("external change", temp.Get("FxProperties", Slot));
    }
    [Fact] public void LaterWriteFailureRollsBackEarlierValues()
    {
        using var temp = new RegistryFixture(); temp.Set("FxProperties", Slot, "before"); temp.Set("FxProperties", NewSlot, "before two");
        string key = temp.Root + "\\FxProperties";
        var changes = new RegistryValueChange[]
        {
            new(key, Slot, new(RegistryValueKind.String, "before"), new(RegistryValueKind.String, "changed")),
            new(key, NewSlot, new(RegistryValueKind.String, "before two"), new(RegistryValueKind.DWord, "invalid dword"))
        };
        Assert.NotNull(Record.Exception(() => new EndpointRegistryRestore(Registry.CurrentUser).Apply(changes)));
        Assert.Equal("before", temp.Get("FxProperties", Slot)); Assert.Equal("before two", temp.Get("FxProperties", NewSlot));
    }
    [Fact] public void BinaryAndExpandableValuesKeepTheirOriginalTypes()
    {
        using var temp = new RegistryFixture(); temp.Set("FxProperties", Leq, new byte[] { 9 }, RegistryValueKind.Binary); temp.Set("Properties", Name, "Art Tune");
        var restorer = new EndpointRegistryRestore(Registry.CurrentUser);
        restorer.Apply(restorer.Plan(temp.Root, Backup(temp.Root, $"\"{Leq}\"=hex:0b,00,01", $"\"{Name}\"=hex(2):25,00,54,00,45,00,4d,00,50,00,25,00,00,00")));
        Assert.Equal(new byte[] { 11, 0, 1 }, temp.Get("FxProperties", Leq)); Assert.Equal("%TEMP%", temp.Get("Properties", Name));
        using var props = Registry.CurrentUser.OpenSubKey(temp.Root + "\\Properties"); Assert.Equal(RegistryValueKind.ExpandString, props!.GetValueKind(Name));
    }
    [Fact] public void MissingKeyWithOriginalValuesStopsBeforeAnyMutation()
    {
        using var temp = new RegistryFixture();
        var restorer = new EndpointRegistryRestore(Registry.CurrentUser);
        Assert.Throws<IOException>(() => restorer.Plan(temp.Root, Backup(temp.Root, $"\"{Slot}\"=\"original\"")));
    }
    [Fact] public void OldStateDefaultsToNoPendingUninstall()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<AppState>("{\"Installed\":true,\"InstallStep\":9}")!;
        Assert.False(old.UninstallPending);
        old.UninstallPending = true;
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<AppState>(System.Text.Json.JsonSerializer.Serialize(old))!.UninstallPending);
    }
    [Fact] public void KnownDeviceBackupAndLeqWorkWhenParentEnumerationIsDenied()
    {
        using var temp = new RegistryFixture();
        temp.Set("Properties", Name, "原始耳机"); temp.Set("FxProperties", Slot, "original APO");
        temp.Set("FxProperties", "{9c00eeed-edce-4cd8-ae08-cb05e8ef57a0},9", new byte[] { 3, 0, 0, 0, 1, 0, 0, 0, 4, 0, 0, 0 }, RegistryValueKind.Binary);
        temp.Set("FxProperties\\{b13412ee-07af-4c57-b08b-e327f8db085b}\\User", "unrelated", "keep");
        temp.Deny("", RegistryRights.EnumerateSubKeys); temp.Deny("FxProperties", RegistryRights.CreateSubKey); temp.Deny("Properties", RegistryRights.CreateSubKey);
        var broad = Record.Exception(() => { using var key = Registry.CurrentUser.OpenSubKey(temp.Root); }); Assert.NotNull(broad);
        var access = new EndpointRegistryAccess(Registry.CurrentUser); string backup = access.Capture(temp.Root);
        var snapshot = EndpointRegistryBackup.Read(backup, temp.Root); Assert.Equal("原始耳机", snapshot["Properties"][Name].Value);
        LeqController.SetValues(Registry.CurrentUser, temp.Root, true, 2);
        Assert.Equal(255, ((byte[])temp.Get("FxProperties", Leq)!)[8]); Assert.Equal(2, ((byte[])temp.Get("FxProperties", "{9c00eeed-edce-4cd8-ae08-cb05e8ef57a0},9")!)[8]);
        LeqController.SetValues(Registry.CurrentUser, temp.Root, false, 4); Assert.Equal(0, ((byte[])temp.Get("FxProperties", Leq)!)[8]);
        Assert.Equal("keep", temp.Get("FxProperties\\{b13412ee-07af-4c57-b08b-e327f8db085b}\\User", "unrelated"));
        var restore = new EndpointRegistryRestore(Registry.CurrentUser); restore.Apply(restore.Plan(temp.Root, backup)); Assert.Null(temp.Get("FxProperties", Leq));
    }
    [Fact] public void LeqPermissionPreflightStopsBeforeChangingAnyGroup()
    {
        using var temp = new RegistryFixture(); temp.Set("FxProperties", Leq, new byte[] { 8 }, RegistryValueKind.Binary); temp.Set("Properties", Name, "original");
        temp.Deny("Properties", RegistryRights.SetValue);
        Assert.Throws<IOException>(() => LeqController.SetValues(Registry.CurrentUser, temp.Root, true, 2));
        Assert.Equal(new byte[] { 8 }, temp.Get("FxProperties", Leq));
    }
    [Theory] [InlineData(RegistryValueKind.DWord)] [InlineData(RegistryValueKind.QWord)] [InlineData(RegistryValueKind.MultiString)] [InlineData(RegistryValueKind.ExpandString)] [InlineData(RegistryValueKind.None)]
    public void TargetedSnapshotRetainsRegistryValueKinds(RegistryValueKind kind)
    {
        using var temp = new RegistryFixture(); temp.Set("Properties", Name, "test");
        object value = kind switch { RegistryValueKind.DWord => -1, RegistryValueKind.QWord => 12345678901L, RegistryValueKind.MultiString => new[] { "one", "二" }, RegistryValueKind.ExpandString => "%SystemRoot%\\test", _ => new byte[] { 4, 0, 255 } };
        temp.Set("FxProperties", Slot, value, kind);
        var access = new EndpointRegistryAccess(Registry.CurrentUser); var data = EndpointRegistryBackup.Read(access.Capture(temp.Root), temp.Root)["FxProperties"][Slot];
        Assert.True(data.Same(new(kind, value)));
    }

    private sealed class RegistryFixture : IDisposable
    {
        public string Root { get; } = "Software\\ArtTuneOneClick.Tests-" + Guid.NewGuid().ToString("N");
        private readonly List<(string Path, RegistrySecurity Security)> aclBackups = [];
        public RegistryFixture() { using var key = Registry.CurrentUser.CreateSubKey(Root); }
        public void Set(string scope, string name, object value, RegistryValueKind kind = RegistryValueKind.String)
        { using var key = Registry.CurrentUser.CreateSubKey(Root + "\\" + scope); key.SetValue(name, value, kind); }
        public object? Get(string scope, string name)
        { using var key = Registry.CurrentUser.OpenSubKey(Root + "\\" + scope); return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); }
        public void Deny(string scope, RegistryRights rights)
        {
            string path = Root + "\\" + scope;
            using var key = Registry.CurrentUser.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadPermissions | RegistryRights.ChangePermissions)!;
            var acl = key.GetAccessControl(); aclBackups.Add((path, key.GetAccessControl()));
            acl.AddAccessRule(new RegistryAccessRule(WindowsIdentity.GetCurrent().User!, rights, AccessControlType.Deny)); key.SetAccessControl(acl);
        }
        public void Dispose()
        {
            foreach (var item in aclBackups)
            { using var key = Registry.CurrentUser.OpenSubKey(item.Path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ChangePermissions); key?.SetAccessControl(item.Security); }
            Registry.CurrentUser.DeleteSubKeyTree(Root, false);
        }
    }

    [Fact] public void WindowsListenPropertiesAreManagedForBackupAndRestore()
    {
        Assert.True(EndpointRegistryBackup.ManagedValue("Properties", WindowsListenController.TargetKey));
        Assert.True(EndpointRegistryBackup.ManagedValue("Properties", WindowsListenController.EnableKey));
    }
    [Fact] public void WindowsListenControllerTogglesAndCleansUpTargetInIsolatedKey()
    {
        var rootPath = "Software\\ArtTuneOneClickTests\\" + Guid.NewGuid().ToString("N");
        try
        {
            using (var props = Registry.CurrentUser.CreateSubKey(rootPath + "\\Properties")) { }
            Assert.False(WindowsListenController.IsEnabled(Registry.CurrentUser, rootPath));
            Assert.True(WindowsListenController.SetValues(Registry.CurrentUser, rootPath, true, "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}"));
            Assert.True(WindowsListenController.IsEnabled(Registry.CurrentUser, rootPath));
            Assert.Equal("{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}", WindowsListenController.TargetDeviceId(Registry.CurrentUser, rootPath));
            Assert.False(WindowsListenController.SetValues(Registry.CurrentUser, rootPath, true, "{0.0.0.00000000}.{11111111-1111-1111-1111-111111111111}"));
            Assert.True(WindowsListenController.SetValues(Registry.CurrentUser, rootPath, false));
            Assert.False(WindowsListenController.IsEnabled(Registry.CurrentUser, rootPath));
            Assert.Null(WindowsListenController.TargetDeviceId(Registry.CurrentUser, rootPath));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(rootPath, false); }
    }

    [Fact] public void EnsureSubKeyCreatesMissingFxPropertiesWithoutFailingWhenPresent()
    {
        var rootPath = "Software\\ArtTuneOneClickTests\\" + Guid.NewGuid().ToString("N");
        try
        {
            using (var parent = Registry.CurrentUser.CreateSubKey(rootPath)) { }
            var access = new EndpointRegistryAccess(Registry.CurrentUser);
            Assert.Null(access.Read(rootPath + "\\FxProperties"));
            access.EnsureSubKey(rootPath, "FxProperties");
            using (var created = access.Read(rootPath + "\\FxProperties")) Assert.NotNull(created);
            access.PreflightWrite(rootPath + "\\FxProperties");
            // Second call is a pure read no-op and never requires CreateSubKey again.
            access.EnsureSubKey(rootPath, "FxProperties");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(rootPath, false); }
    }
}
