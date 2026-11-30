using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.ViewModels;
using ArtTuneOneClick.Views;
using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Core.Audio;
using Microsoft.Win32;
using ArtTuneOneClick.Core.Updates;
using System.Net;
using System.Net.Http;
using Wpf.Ui.Appearance;

internal class Program
{
    [STAThread] private static void Main()
    {
        var root = FindRoot();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var resourceSource = File.ReadAllText(Path.Combine(root, "src/ArtTuneOneClick/App.xaml"));
        var dictionaryXaml = System.Text.RegularExpressions.Regex.Match(resourceSource, "(?s)<ResourceDictionary>.*</ResourceDictionary>").Value
            .Replace("<ResourceDictionary>", "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" xmlns:ui=\"http://schemas.lepo.co/wpfui/2022/xaml\">");
        app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(dictionaryXaml);
        ApplicationAccentColorManager.Apply(Color.FromRgb(120, 226, 195), ApplicationTheme.Dark);
        var bindingLog = new BindingLog();
        PresentationTraceSources.DataBindingSource.Listeners.Add(bindingLog);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                using var vm = new MainViewModel(new AppPaths(config: Path.Combine(root, ".local/ui-smoke/config"), data: Path.Combine(root, ".local/ui-smoke/preview-data"), payloads: Path.Combine(root, "payloads")), preview: true);
                await vm.Initialize();
                Require(vm.Games.Count > 0, "Local library loads");
                var liveBackupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArtTuneOneClick/backups");
                var liveRestorer = new EndpointRegistryRestore(Registry.LocalMachine);
                foreach (var device in new EndpointManager().Enumerate().Where(d => d.Kind is ArtTuneOneClick.Models.EndpointKind.Cable8 or ArtTuneOneClick.Models.EndpointKind.Cable16 or ArtTuneOneClick.Models.EndpointKind.CableCapture))
                {
                    var backup = Path.Combine(liveBackupRoot, "endpoint-" + device.Guid + ".reg");
                    if (File.Exists(backup)) Console.WriteLine($"READ ONLY legacy backup: {device.Name}, {liveRestorer.Plan(RegistryHelper.EndpointKey(device), File.ReadAllText(backup)).Count} scoped value changes; not applied.");
                    var captured = new EndpointRegistryAccess(Registry.LocalMachine).Capture(RegistryHelper.EndpointKey(device));
                    Require(EndpointRegistryBackup.Read(captured, RegistryHelper.EndpointKey(device)).ContainsKey("Properties"), "Read-only targeted snapshot: " + device.Name);
                }
                vm.SelectedGame = vm.Games.First(g => g.Name == "BO7");
                vm.SelectedVersion = vm.Versions.First(v => v.Name == "V3");
                vm.AutoEqQuery = "EM6L";
                vm.SelectedAutoEqHeadphone = vm.AutoEqHeadphones.First();
                var window = new MainWindow(vm);
                window.Show();
                await Layout(window);
                var setup = (Border)window.FindName("SetupCard");
                var apply = (Button)window.FindName("ApplyPreset");
                var navigation = (ListBox)window.FindName("Navigation");
                Require(setup.IsVisible, "First setup is visible before deployment");
                Require(vm.SetupButtonText == "一键安装并配置" && vm.SetupSteps.Count == 9 && !vm.CanUseAudio, "Fresh setup shows installation action, nine steps, and blocks premature profile application");
                Require(vm.AppUpdateStatus.Contains("未启用") && !vm.AppUpdateAvailable, "No fixed public URL is shown as unconfigured, never up to date");
                await ApplyBlocked(vm, "一键安装");
                window.SavePreview(Path.Combine(root, ".local/previews/ArtTuneOneClick-0.1.9-preview.png"));
                Require(apply.TransformToAncestor(window).Transform(new Point(0, apply.ActualHeight)).Y < window.ActualHeight - 36, "Apply button is visible without scrolling at the default size");
                var applyText = Children<TextBlock>(apply).First(t => t.Text == "应用调音");
                Require(((SolidColorBrush)applyText.Foreground).Color.R < 40, "Primary button uses readable dark text on mint");
                foreach (var page in Enumerable.Range(0, 5))
                {
                    navigation.SelectedIndex = page;
                    await Layout(window);
                    Require(vm.Page == page, $"Navigation selects page {page}");
                }
                vm.Page = 4;
                await Layout(window);
                window.SavePreview(Path.Combine(root, ".local/previews/ArtTuneOneClick-0.1.9-updates-preview.png"));
                Require(Children<TextBlock>(window).Any(t => t.IsVisible && t.Text == "leegro"), "Packaging author is visible in About");
                Require(Children<Button>(window).Any(b => b.IsVisible && b.Content?.ToString() == "ArtIsWar  ·  YouTube ↗"), "Original author and YouTube link are visible in About");
                vm.Page = 1;
                await Layout(window);
                foreach (var expander in Children<Expander>(window).Where(e => e.IsVisible && e.Header?.ToString()?.Contains("手动 EQ") == true)) expander.IsExpanded = true;
                await Task.Delay(350);
                await Layout(window);
                Require(Children<Button>(window).Any(b => b.IsVisible && b.Command == vm.ImportEqCommand), "Advanced manual import remains reachable");
                var eqButton = Children<Button>(window).First(b => b.IsVisible && b.Tag?.ToString() == "0");
                eqButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Require(vm.Page == 0, "Quick link returns from EQ to game selection");
                vm.State.RebootPending = true; vm.RebootPending = true; vm.SetupStep = 1; vm.ShowSetupSteps = true;
                await ApplyBlocked(vm, "重启电脑");
                await Task.Delay(350); await Layout(window);
                Require(((Border)window.FindName("RebootBanner")).IsVisible && !apply.IsEnabled, "Pending reboot stays visible and disables profile application");
                Require(vm.SetupSteps[1].Status == "等待重启", "Driver step explicitly waits for a reboot");
                window.SavePreview(Path.Combine(root, ".local/previews/ArtTuneOneClick-0.1.9-reboot-preview.png"));
                vm.Page = 4; await Layout(window);
                Require(((Border)window.FindName("RebootBanner")).IsVisible, "Reboot prompt stays visible on settings page");
                vm.State.RebootPending = false; vm.RebootPending = false; vm.ShowSetupSteps = false; vm.Page = 0;
                vm.State.UninstallPending = true; vm.UninstallPending = true;
                await ApplyBlocked(vm, "撤销尚未完成");
                await Layout(window);
                Require(((Border)window.FindName("UninstallBanner")).IsVisible && !vm.CanUseAudio && !vm.NeedsSetupReboot, "Interrupted uninstall has its own warning and blocks audio activation");
                vm.State.UninstallPending = false; vm.UninstallPending = false;
                vm.SelectedGame = vm.Games.First(g => g.Name == "MW4");
                vm.State.Installed = true; vm.State.InstallStep = 9; vm.IsInstalled = true; vm.SetupStep = 9;
                window.Width = 1040; window.Height = 720;
                await Layout(window);
                Require(setup.IsVisible, "Installation entry remains visible after deployment");
                Require(vm.SetupButtonText == "重新配置" && vm.CanUseAudio, "Deployed state exposes reconfiguration and enables profile application");
                Require(vm.IsSixteen, "MW4 has 16 channels");
                foreach (var expander in Children<Expander>(window).Where(e => e.IsVisible && e.Header?.ToString() == "更多调音选项")) expander.IsExpanded = true;
                await Task.Delay(350);
                await Layout(window);
                Require(Children<ComboBox>(window).Any(b => b.IsVisible && b.ItemsSource == vm.GunLevels), "16-channel gun level remains reachable");
                window.SavePreview(Path.Combine(root, ".local/previews/ArtTuneOneClick-0.1.9-small-window.png"));
                vm.Bypass = true;
                vm.Page = 0;
                await Layout(window);
                Require(Children<TextBlock>(window).Any(t => t.IsVisible && t.Text.StartsWith("原声旁路中")), "Bypass warning is visible");
                window.Width = 1200; window.Height = 840; vm.Bypass = false;
                using var updateHttp = new HttpClient(new UpdateHandler());
                typeof(MainViewModel).GetField("softwareUpdater", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(vm, new AppUpdateService(vm.Paths, updateHttp));
                vm.State.AppUpdateManifestUrl = "https://updates.example.test/latest.json";
                await vm.CheckSoftwareUpdateCommand.ExecuteAsync(null); await Layout(window);
                Require(vm.AppUpdateAvailable && vm.AppUpdateVersion == "9.9.9" && vm.ShowAppUpdateBanner, "Test update manifest populates offer and banner");
                vm.Page = 4; await Layout(window);
                window.SavePreview(Path.Combine(root, ".local/previews/ArtTuneOneClick-0.1.9-updates-demo.png"));
                var cancel = new CancellationTokenSource();
                typeof(MainViewModel).GetField("updateDownload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(vm, cancel);
                vm.AppUpdateDownloading = true; vm.IsBusy = true; await Layout(window);
                var cancelButton = Children<Button>(window).First(b => b.Content?.ToString() == "取消下载");
                Require(cancelButton.IsEnabled && cancelButton.IsVisible, "Cancel stays accessible while main controls are busy");
                cancelButton.Command.Execute(cancelButton.CommandParameter); Require(cancel.IsCancellationRequested, "Cancel command reaches the download cancellation token");
                vm.AppUpdateDownloading = false; vm.IsBusy = false;
                Require(!vm.Relay.IsRunning, "Preview did not start live audio");
                Require(bindingLog.Errors.Count == 0, "No WPF binding errors in pages and expanded controls");
                Console.WriteLine("UI smoke passed. All writes stayed in .local/ui-smoke; no live audio changes.");
                ArtTuneOneClick.App.Exiting = true;
                window.Close();
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
            finally
            {
                foreach (var error in bindingLog.Errors) Console.Error.WriteLine(error);
                app.Shutdown(); app.Dispatcher.InvokeShutdown();
            }
        });
        Dispatcher.Run();
    }
    private static string FindRoot()
    {
        for (var current = new DirectoryInfo(AppContext.BaseDirectory); current != null; current = current.Parent)
            if (File.Exists(Path.Combine(current.FullName, "ArtTuneOneClick.sln"))) return current.FullName;
        throw new DirectoryNotFoundException("Could not locate ArtTuneOneClick.sln");
    }
    private static async Task Layout(Window window)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); window.UpdateLayout();
    }
    private static async Task ApplyBlocked(MainViewModel vm, string text)
    {
        var method = typeof(MainViewModel).GetMethod("ApplyCore", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        try { await (Task)method.Invoke(vm, null)!; throw new Exception("Audio application was not blocked"); }
        catch (InvalidOperationException ex) when (ex.Message.Contains(text)) { Console.WriteLine("PASS: Core application guard: " + text); }
    }
    private static void Require(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
        Console.WriteLine("PASS: " + message);
    }
    private static IEnumerable<T> Children<T>(DependencyObject node) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T result) yield return result;
            foreach (var nested in Children<T>(child)) yield return nested;
        }
    }
    private sealed class BindingLog : TraceListener
    {
        public List<string> Errors { get; } = [];
        public override void Write(string? message) { if (!string.IsNullOrWhiteSpace(message)) Errors.Add(message); }
        public override void WriteLine(string? message) => Write(message);
    }
    private sealed class UpdateHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var manifest = new AppUpdateManifest(1, AppUpdateService.Product, "9.9.9", "https://files.example.test/setup.exe", 100, new string('a', 64), "仅用于界面验证；未发布到公共更新源，未下载安装包。");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(manifest)) });
        }
    }
}
