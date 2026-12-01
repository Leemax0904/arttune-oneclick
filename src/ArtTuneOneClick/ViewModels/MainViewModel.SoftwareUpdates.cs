using System.Diagnostics;
using System.Windows;
using ArtTuneOneClick.Core.Updates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace ArtTuneOneClick.ViewModels;

public partial class MainViewModel
{
    private AppUpdateService? softwareUpdater;
    private AppUpdateService SoftwareUpdater => softwareUpdater ??= new(Paths);
    private readonly CancellationTokenSource updateLifetime = new();
    private readonly SemaphoreSlim updateCheckGate = new(1, 1);
    private CancellationTokenSource? updateDownload;
    private AppUpdateManifest? softwareOffer;
    private bool updatePreferencesReady;
    public string CurrentAppVersion => AppUpdateService.CurrentVersion;
    [ObservableProperty] private string appUpdateSourceInput = "";
    [ObservableProperty] private bool autoCheckAppUpdates = true;
    [ObservableProperty] private bool appUpdateAvailable;
    [ObservableProperty] private bool appUpdateDownloading;
    [ObservableProperty] private string appUpdateStatus = "尚未接通程序更新通道。";
    [ObservableProperty] private string appUpdateNotes = "";
    [ObservableProperty] private string appUpdateVersion = "";
    [ObservableProperty] private double appUpdateProgress;
    public bool ShowAppUpdateBanner => AppUpdateAvailable && !RebootPending && !UninstallPending;
    private IReadOnlyList<string> UpdateSources => State.AppUpdateManifestUrl != null
        ? (string.IsNullOrWhiteSpace(State.AppUpdateManifestUrl) ? [] : [State.AppUpdateManifestUrl])
        : AppUpdateService.BundledSources();
    private string UpdateSource => UpdateSources.FirstOrDefault() ?? "";
    private void InitializeSoftwareUpdates()
    {
        AppUpdateSourceInput = UpdateSource; AutoCheckAppUpdates = State.AutoCheckAppUpdates; updatePreferencesReady = true;
        AppUpdateStatus = UpdateSources.Count == 0 ? "尚未配置固定下载地址，在线更新通道暂未启用。" : "可检查程序新版本，个人 EQ 与设置保留。";
    }
    partial void OnAppUpdateAvailableChanged(bool value) => OnPropertyChanged(nameof(ShowAppUpdateBanner));
    partial void OnAutoCheckAppUpdatesChanged(bool value)
    {
        if (!updatePreferencesReady || Preview) return;
        State.AutoCheckAppUpdates = value;
        if (IsBusy) return;
        try { Store.Save(State); } catch (Exception e) { AppUpdateStatus = "更新偏好保存失败：" + e.Message; }
    }
    private async Task CheckAppUpdateOnStartup()
    {
        if (Preview || !AutoCheckAppUpdates || UpdateSources.Count == 0 || State.LastAppUpdateCheck > DateTimeOffset.UtcNow.AddHours(-6)) return;
        try { await Task.Delay(3000, updateLifetime.Token); await CheckSoftwareUpdateCore(updateLifetime.Token); }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Warning(e, "Automatic app update check failed"); AppUpdateStatus = "程序更新暂时无法检查，可稍后手动重试。"; }
    }
    private async Task CheckSoftwareUpdateCore(CancellationToken ct)
    {
        await updateCheckGate.WaitAsync(ct);
        try
        {
            var sources = UpdateSources;
            if (sources.Count == 0) { AppUpdateStatus = "尚未配置固定更新地址，等待 leegro 公布更新通道。"; return; }
            AppUpdateStatus = "正在检查程序更新…";
            var offer = await SoftwareUpdater.CheckMany(sources, CurrentAppVersion, ct);
            if (!sources.SequenceEqual(UpdateSources, StringComparer.OrdinalIgnoreCase)) return;
            softwareOffer = offer; AppUpdateAvailable = offer != null; AppUpdateNotes = offer?.ReleaseNotes ?? ""; AppUpdateVersion = offer?.Version ?? "";
            AppUpdateStatus = offer == null ? "当前已是该更新通道的最新版本。" : $"发现 v{offer.Version} · 安装包 {offer.Size / 1024d / 1024:F1} MB，点击下载并安装。";
            State.LastAppUpdateCheck = DateTimeOffset.UtcNow;
            // A background check must not serialize installer-owned collections mid-deployment.
            if (!Preview && !IsBusy) Store.Save(State);
        }
        finally { updateCheckGate.Release(); }
    }
    [RelayCommand] private async Task CheckSoftwareUpdate() => await Run(async () =>
    {
        try { await CheckSoftwareUpdateCore(updateLifetime.Token); }
        catch (OperationCanceledException) when (!updateLifetime.IsCancellationRequested) { AppUpdateStatus = "检查更新超时，请稍后重试。"; }
        catch (Exception e) { AppUpdateStatus = "检查更新失败：" + e.Message; throw; }
    }, "");
    [RelayCommand] private async Task SaveAppUpdateSource() => await Run(() =>
    {
        CanMutate(); string source = AppUpdateSourceInput.Trim();
        if (source.Length != 0) _ = AppUpdateService.Https(source);
        State.AppUpdateManifestUrl = source; State.LastAppUpdateCheck = null; Store.Save(State);
        softwareOffer = null; AppUpdateAvailable = false; AppUpdateNotes = ""; AppUpdateVersion = "";
        AppUpdateStatus = source.Length == 0 ? "在线更新通道未启用。" : "更新来源已保存，点击检查程序更新。";
        return Task.CompletedTask;
    }, "");
    [RelayCommand] private void CancelAppUpdate() => updateDownload?.Cancel();
    [RelayCommand] private async Task DownloadSoftwareUpdate() => await Run(async () =>
    {
        CanMutate();
        var offer = softwareOffer ?? throw new InvalidOperationException("请先检查程序更新。");
        updateDownload?.Dispose(); updateDownload = CancellationTokenSource.CreateLinkedTokenSource(updateLifetime.Token);
        var ct = updateDownload.Token; AppUpdateDownloading = true; AppUpdateProgress = 0;
        try
        {
            AppUpdateStatus = "正在下载并校验更新，当前程序保持运行…";
            var file = await SoftwareUpdater.Download(offer, new Progress<double>(p => { AppUpdateProgress = p; Progress = p; }), ct);
            AppUpdateDownloading = false; AppUpdateStatus = $"v{offer.Version} 已下载，SHA256 校验通过。";
            if (MessageBox.Show($"v{offer.Version} 已下载并通过校验。\n\n安装将关闭 ArtTune，游戏声音会暂时停止；请先退出对局。个人 EQ 和设置会保留，安装后自动重新打开程序。\n\n现在安装更新吗？", "ArtTune · 安装程序更新", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
            if (!await AppUpdateService.Verify(file, offer, ct)) throw new IOException("安装前更新包复核失败，请重新下载。");
            Store.Save(State);
            using var installer = Process.Start(SoftwareUpdater.InstallerStart(file, offer)) ?? throw new IOException("无法启动更新安装程序。");
            _ = Application.Current.Dispatcher.BeginInvoke(new Action(() => { App.Exiting = true; Application.Current.Shutdown(); }));
        }
        catch (OperationCanceledException) { AppUpdateStatus = "更新下载已取消，当前程序与个人 EQ 保持原样。"; }
        catch (Exception e) { AppUpdateStatus = "程序更新失败：" + e.Message; throw; }
        finally { AppUpdateDownloading = false; }
    }, "");
    private void DisposeSoftwareUpdates()
    {
        updateLifetime.Cancel(); updateDownload?.Cancel(); softwareUpdater?.Dispose();
    }
}
