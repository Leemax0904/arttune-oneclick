using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Serilog;
using ArtTuneOneClick.Models;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Core.Native;
using ArtTuneOneClick.Core.Installer;
using ArtTuneOneClick.Core.Diagnostics;
namespace ArtTuneOneClick.ViewModels;
public partial class MainViewModel : ObservableObject, IDisposable
{
    public AppPaths Paths { get; }
    public AppState State { get; }
    public StateStore Store { get; }
    public EndpointManager Endpoints { get; } = new();
    public WasapiRelayEngine Relay { get; } = new();
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly DispatcherTimer timer;
    private readonly DispatcherTimer deviceRefreshTimer;
    private bool initialized, disposed;
    private bool refreshing;
    private CancellationTokenSource? boostDebounce;
    private CancellationTokenSource? listeningDebounce;
    public bool Preview { get; }
    public ObservableCollection<TuneGame> Games { get; } = [];
    public ObservableCollection<TuneVersion> Versions { get; } = [];
    public ObservableCollection<string> Styles { get; } = [];
    public ObservableCollection<string> GunLevels { get; } = [];
    public ObservableCollection<string> Heads { get; } = [];
    public ObservableCollection<string> Eqs { get; } = [];
    public ObservableCollection<AudioEndpointInfo> Outputs { get; } = [];
    public ObservableCollection<DiagnosticResult> Diagnostics { get; } = [];
    public ObservableCollection<string> Measurements { get; } = [];
    public ObservableCollection<FavoriteProfile> Favorites { get; } = [];
    public ObservableCollection<EqAssignment> EqOverview { get; } = [];
    public ObservableCollection<EqAssignment> EqReuseSources { get; } = [];
    [ObservableProperty] private int page;
    [ObservableProperty] private TuneGame? selectedGame;
    [ObservableProperty] private TuneVersion? selectedVersion;
    [ObservableProperty] private string? selectedStyle;
    [ObservableProperty] private string? selectedGun;
    [ObservableProperty] private string? selectedHead;
    [ObservableProperty] private string? selectedEq;
    [ObservableProperty] private AudioEndpointInfo? selectedOutput;
    [ObservableProperty] private bool showAllOutputs;
    [ObservableProperty] private string outputScanStatus = "正在查找播放设备…";
    [ObservableProperty] private string outputAdvice = "3.5mm 耳机通常显示为扬声器或声卡名称。";
    [ObservableProperty] private string libraryVersion = "读取中…";
    [ObservableProperty] private string message = "欢迎。选择耳机，一次部署，之后自由切换。";
    [ObservableProperty] private string activityLog = "";
    [ObservableProperty] private string guide = "正在读取上游游戏设置指南…";
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool isInstalled;
    [ObservableProperty] private bool isSixteen;
    [ObservableProperty] private bool isExperimental;
    [ObservableProperty] private bool showLegacy;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(BypassButtonText))] private bool bypass;
    [ObservableProperty] private bool muted;
    public IReadOnlyList<RoutingModeOption> RoutingModes { get; } =
    [
        new(AudioRoutingModes.WindowsListen, "Windows 原生侦听（默认推荐 · 退出软件仍出声，0 后台进程）"),
        new(AudioRoutingModes.BuiltInRelay, "内置低延迟转发（留托盘运行 · 支持聆听音量与快捷键静音）"),
        new(AudioRoutingModes.ExternalMixer, "外部混音器（Voicemeeter / Wave Link · 不启内置转发也不改原生侦听）"),
    ];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsBuiltInRelay), nameof(IsExternalMixer), nameof(CanSetSystemHeadphones), nameof(ShouldMinimizeToTray))]
    private RoutingModeOption selectedRoutingMode;
    [ObservableProperty] private bool useRelay;
    [ObservableProperty] private bool leqAuto = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShouldMinimizeToTray))] private bool minimizeToTray = true;
    [ObservableProperty] private bool listenOnExit;
    public bool IsBuiltInRelay => SelectedRoutingMode.Id == AudioRoutingModes.BuiltInRelay;
    public bool IsExternalMixer => SelectedRoutingMode.Id == AudioRoutingModes.ExternalMixer;
    public bool CanSetSystemHeadphones => !IsExternalMixer;
    public bool ShouldMinimizeToTray => !Preview && IsBuiltInRelay && MinimizeToTray;
    [ObservableProperty] private double boostDb;
    [ObservableProperty] private double listeningVolumePercent = 100;
    [ObservableProperty] private double progress;
    [ObservableProperty] private string relayStatus = "未启动";
    [ObservableProperty] private string engineStatus = "尚未部署";
    [ObservableProperty] private string chainStatus = "请选择预设";
    [ObservableProperty] private string leqStatus = "随预设自动调整";
    [ObservableProperty] private string mixerNotice = "";
    [ObservableProperty] private double peak;
    [ObservableProperty] private string measurementQuery = "";
    [ObservableProperty] private string eqContext = "请选择游戏版本";
    [ObservableProperty] private string eqStatus = "尚未配置";
    [ObservableProperty] private string headphoneName = "";
    [ObservableProperty] private EqAssignment? selectedEqAssignment;
    [ObservableProperty] private EqAssignment? selectedReuseSource;
    [ObservableProperty] private string routingGuide = "";
    [ObservableProperty] private string systemOutputStatus = "正在读取系统声音输出…";
    private string libraryRoot = "";
    public MainViewModel(AppPaths paths, bool preview = false)
    {
        Paths = paths; Store = new(paths); State = Store.Load(); Preview = preview;
        InitializeSoftwareUpdates();
        InitializeAutomaticEq();
        ShowAllOutputs = State.ShowAllOutputs;
        EqAssignments.MigrateLegacy(State);
        var initialMode = AudioRoutingModes.Normalize(State);
        selectedRoutingMode = RoutingModes.First(m => m.Id == initialMode);
        IsInstalled = State.Installed; BoostDb = State.BoostDb; Bypass = State.Bypass; UseRelay = initialMode == AudioRoutingModes.BuiltInRelay; LeqAuto = State.LeqAuto; MinimizeToTray = State.MinimizeToTray; ListenOnExit = State.ListenOnExit;
        RefreshSetupState(); ShowSetupSteps = State.RebootPending || State.InstallStep is > 0 and < 9;
        ListeningVolumePercent = State.ListeningVolumePercent;
        Relay.ListeningGain = ListeningVolumeProvider.FromPercent(ListeningVolumePercent);
        foreach (var favorite in State.Favorites) Favorites.Add(favorite);
        timer = new(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background, (_, _) =>
        {
            var mode = AudioRoutingModes.Normalize(State);
            Peak = mode == AudioRoutingModes.BuiltInRelay ? Relay.Peak * 100 : 0;
            RelayStatus = mode == AudioRoutingModes.WindowsListen ? "Windows 原生侦听（退出软件仍有效）"
                : mode == AudioRoutingModes.ExternalMixer ? "外部混音器转发"
                : Relay.IsRunning ? "运行中 → " + (Outputs.FirstOrDefault(o => o.Id == State.OutputDeviceId)?.Name ?? "耳机") : Relay.Error ?? "未运行";
        }, Application.Current.Dispatcher);
        timer.Start();
        deviceRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        deviceRefreshTimer.Tick += RefreshAfterDeviceChange;
        Relay.DevicesChanged += ScheduleOutputRefresh;
    }
    public async Task Initialize()
    {
        await Run(async () =>
        {
            await RefreshOutputDevicesCore();
            RefreshSystemOutput();
            var mixers = await Task.Run(StackInstaller.DetectMixers);
            MixerNotice = mixers.Count > 0 ? "检测到 " + string.Join("、", mixers) + "。可在设置中选择保留现有路由。" : "内置声音转发会把游戏声音送到所选耳机。";
            await LoadLibrary();
            EngineStatus = State.Installed ? "已部署 · 可体检" : "等待首次部署";
            var mode = AudioRoutingModes.Normalize(State);
            Exception? startupRelayError = null;
            if (State.Installed && !State.RebootPending && !State.UninstallPending && !Preview)
            {
                if (mode != AudioRoutingModes.WindowsListen) await DisableWindowsListenIfActive();
                if (mode == AudioRoutingModes.BuiltInRelay && SelectedOutput != null)
                {
                    try { await Relay.Start(EndpointManager.Require(Endpoints.Enumerate(), EndpointKind.CableCapture).Id, SelectedOutput.Id); }
                    catch (Exception ex) { startupRelayError = ex; Log.Warning(ex, "Startup relay failed"); }
                }
            }
            if (State.Installed && !Preview) await CheckHealthCore();
            if (startupRelayError != null) throw startupRelayError;
        }, "初始化完成");
        initialized = true;
        if (State.RebootPending && !State.UninstallPending && !Preview) await Install();
        _ = CheckAppUpdateOnStartup();
    }
    private async Task LoadLibrary()
    {
        var root = Paths.Library;
        if (!Directory.Exists(root))
        {
            var pm = new PayloadManager(Paths); await pm.VerifyPackage("arttunedb");
            var preinstallStage = Path.Combine(Paths.Data, "staging", "preinstall-library");
            root = await Task.Run(() =>
            {
                PayloadManager.TryCleanupDirectory(preinstallStage);
                PayloadManager.ExtractZip(pm.Package("arttunedb"), preinstallStage);
                return preinstallStage;
            });
        }
        var library = await Task.Run(() => new LibraryScanner().Scan(root)); libraryRoot = root;
        ReloadAutomaticEqCatalog();
        LibraryVersion = library.Version; Games.Clear(); foreach (var g in library.Games) Games.Add(g);
        SelectedGame = Games.FirstOrDefault(g => g.Name == State.Game) ?? Games.FirstOrDefault(g => g.Versions.Any(v => v.Recommended.Style == "TheaterClear")) ?? Games.FirstOrDefault();
        RefreshEqOverview();
    }
    partial void OnSelectedGameChanged(TuneGame? value)
    {
        Versions.Clear(); if (value != null) foreach (var v in value.Versions) Versions.Add(v);
        SelectedVersion = Versions.FirstOrDefault(v => v.Name == State.Version && v.Game == State.Game) ?? Versions.FirstOrDefault(v => !v.Experimental) ?? Versions.FirstOrDefault();
    }
    partial void OnSelectedVersionChanged(TuneVersion? value)
    {
        if (value == null) return;
        refreshing = true;
        IsSixteen = value.Channels == 16; IsExperimental = value.Experimental;
        var profile = value.Profiles.FirstOrDefault(p => p.File == State.ProfileFile) ?? value.Recommended;
        if (profile.Deprecated) ShowLegacy = true;
        FillStyles(); SelectedStyle = profile.Style;
        GunLevels.Clear(); foreach (var gun in new[] { "UltraLoGun", "LoGun", "MedGun", "HiGun", "ExtraHiGun" }.Concat(value.Profiles.Select(p => p.GunLevel)).Distinct().Where(g => value.Profiles.Any(p => p.GunLevel == g))) GunLevels.Add(gun);
        Heads.Clear(); foreach (var h in value.Profiles.Select(p => p.Head).Where(h => h.Length > 0).Distinct().OrderBy(h => h == "KU100" ? 0 : 1)) Heads.Add(h);
        SelectedGun = profile.GunLevel; SelectedHead = profile.Head;
        Eqs.Clear(); foreach (var eq in EqAssignments.Files(value)) Eqs.Add(eq);
        SelectedEq = EqAssignments.Resolve(State, value);
        ChainStatus = IsSixteen ? "空间引擎 · 16 声道" : "经典环绕 · 8 声道";
        LeqStatus = value.LeqRelease != null ? "自动 · 释放时间 " + value.LeqRelease : "此预设关闭";
        refreshing = false;
        UpdateEqContext(); RefreshEqOverview(); RefreshRoutingGuide();
        RefreshAutomaticEqContext();
    }
    partial void OnSelectedEqChanged(string? value) { if (!refreshing) UpdateEqContext(); }
    private void UpdateEqContext()
    {
        if (SelectedVersion == null) return;
        EqContext = $"{SelectedVersion.Game} {SelectedVersion.Name} · 目标：{string.Join("、", SelectedVersion.Targets.Select(Path.GetFileName))}";
        var file = SelectedEq ?? "Flat_EQ.txt";
        var remembered = EqAssignments.Remembered(State, SelectedVersion);
        EqStatus = file == "Flat_EQ.txt" && remembered != "Flat_EQ.txt" && !Eqs.Contains(remembered)
            ? "上次的 EQ 文件缺失，已临时选择默认直通；不会自动覆盖旧关联。"
            : EqAssignments.Status(SelectedVersion, file);
        HeadphoneName = EqAssignments.Index(SelectedVersion).Files.GetValueOrDefault(file)?.Headphone ?? "";
    }
    private void RefreshEqOverview()
    {
        EqOverview.Clear(); foreach (var item in EqAssignments.Overview(State, Games)) EqOverview.Add(item);
        EqReuseSources.Clear();
        if (SelectedVersion != null) foreach (var row in EqOverview.Where(r => EqAssignments.Key(r.TuneVersion) != EqAssignments.Key(SelectedVersion) && EqAssignments.CanReuse(r.TuneVersion, r.FileName, SelectedVersion))) EqReuseSources.Add(row);
        SelectedReuseSource = EqReuseSources.FirstOrDefault();
    }
    private void RefreshRoutingGuide()
    {
        var name = SelectedOutput?.DisplayName ?? "所选耳机或输出设备";
        var mode = SelectedRoutingMode.Id;
        RoutingGuide = GameSettingsGuide.Routing(mode, name);
        if (SelectedVersion != null) Guide = GameSettingsGuide.Chinese(SelectedVersion, mode != AudioRoutingModes.ExternalMixer, name);
    }
    partial void OnSelectedRoutingModeChanged(RoutingModeOption value)
    {
        UseRelay = value.Id == AudioRoutingModes.BuiltInRelay;
        RefreshRoutingGuide();
    }
    private void RefreshSystemOutput()
    {
        var defaultId = Endpoints.DefaultId();
        var current = Endpoints.Enumerate().FirstOrDefault(d => d.Id == defaultId);
        SystemOutputStatus = "Windows 当前默认播放：" + (current?.Name ?? "未检测到") + (SelectedOutput?.Id == defaultId ? "（与所选耳机一致）" : "（与所选耳机不同；外部混音器模式可保持）");
    }
    partial void OnUseRelayChanged(bool value) => RefreshRoutingGuide();
    private void FillStyles()
    {
        var prior = SelectedStyle; Styles.Clear();
        if (SelectedVersion != null) foreach (var style in SelectedVersion.Profiles.Where(p => ShowLegacy || !p.Deprecated).Select(p => p.Style).Distinct().OrderBy(p => p == SelectedVersion.Recommended.Style ? 0 : 1)) Styles.Add(style);
        if (prior != null && Styles.Contains(prior)) SelectedStyle = prior; else SelectedStyle = Styles.FirstOrDefault();
    }
    partial void OnShowLegacyChanged(bool value) => FillStyles();
    public TuneProfile? CurrentProfile => SelectedVersion?.Profiles.FirstOrDefault(p => p.Style == SelectedStyle && p.GunLevel == (SelectedGun ?? "") && p.Head == (SelectedHead ?? ""));
    partial void OnSelectedOutputChanged(AudioEndpointInfo? value)
    {
        OutputAdvice = OutputDeviceSelection.Advice(value);
        if (value == null) return;
        bool changed = State.OutputDeviceId != value.Id;
        State.OutputDeviceId = value.Id;
        if (changed && !Preview && !IsBusy) Store.Save(State);
        RefreshRoutingGuide();
    }
    partial void OnShowAllOutputsChanged(bool value)
    {
        if (!initialized) return;
        State.ShowAllOutputs = value; Store.Save(State); ScheduleOutputRefresh();
    }
    partial void OnMutedChanged(bool value) => Relay.Muted = value;
    public string BypassButtonText => Bypass ? "当前：原声旁路 · 点击恢复调音" : "当前：调音开启 · 点击对比原声";
    partial void OnListeningVolumePercentChanged(double value)
    {
        Relay.ListeningGain = ListeningVolumeProvider.FromPercent(value);
        State.ListeningVolumePercent = value;
        if (Preview) return;
        listeningDebounce?.Cancel(); listeningDebounce = new(); var token = listeningDebounce.Token;
        _ = SaveListeningVolume(token);
    }
    private async Task SaveListeningVolume(CancellationToken token)
    {
        try { await Task.Delay(150, token); if (!Preview && !IsBusy && !disposed) Store.Save(State); }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Error(e, "Listening volume save failed"); Message = "音量已调整，但保存失败：" + e.Message; }
    }
    partial void OnBoostDbChanged(double value)
    {
        if (refreshing || !State.Installed || State.UninstallPending || State.RebootPending || Preview) return;
        boostDebounce?.Cancel(); boostDebounce = new(); var ct = boostDebounce.Token;
        _ = UpdateBoost(value, ct);
    }
    private async Task UpdateBoost(double value, CancellationToken ct)
    {
        try { await Task.Delay(120, ct); await Task.Run(() => new EapoConfigGenerator(Paths).UpdateBoostDb(value), ct); State.BoostDb = value; if (!Preview && !IsBusy && !disposed) Store.Save(State); }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Error(e, "Boost write failed"); Message = "音量调整失败：" + e.Message; }
    }
    private async Task Run(Func<Task> action, string success)
    {
        if (!await operation.WaitAsync(0)) return;
        IsBusy = true;
        try { await action(); if (success.Length > 0) Message = success; }
        catch (RebootRequiredException e)
        {
            Message = e.Message; RefreshSetupState(); Page = 0;
            if (!Preview) MessageBox.Show("虚拟声卡驱动安装完成，需要重启电脑后才能继续。\n\n安装进度已保存，登录后程序将自动接续；如果没有自动打开，手动打开本程序并点击继续配置即可。\n\n请先保存工作，再使用首页“重启电脑”按钮或 Windows 开始菜单重启。", "ArtTune · 需要重启电脑", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception e) { Log.Error(e, "Operation failed"); Message = "操作未完成：" + e.Message; }
        finally { IsInstalling = false; RefreshSetupState(); IsBusy = false; operation.Release(); ActivityLog = DateTime.Now.ToString("HH:mm:ss") + "  " + Message + "\n" + ActivityLog; }
    }
    private void CanMutate() { if (Preview) throw new InvalidOperationException("预览模式只展示界面。请运行正式程序后部署。"); }
    private async Task RefreshOutputDevicesCore()
    {
        var remembered = SelectedOutput?.Id ?? State.OutputDeviceId;
        var devices = await Task.Run(Endpoints.Enumerate);
        var visible = OutputDeviceSelection.Visible(devices, ShowAllOutputs, remembered);
        var selected = OutputDeviceSelection.Resolve(visible, remembered, Endpoints.DefaultId());
        Outputs.Clear(); foreach (var device in visible) Outputs.Add(device); SelectedOutput = selected;
        OutputAdvice = OutputDeviceSelection.Advice(selected);
        var hidden = devices.Count(d => OutputDeviceSelection.CanSelect(d) && visible.All(v => v.Id != d.Id));
        OutputScanStatus = visible.Count == 0 ? hidden > 0 ? "发现其他播放设备，请勾选下方选项显示。" : "Windows 未报告可用播放设备，请先在声音设置中连接或启用耳机。"
            : $"找到 {visible.Count} 个播放设备" + (hidden > 0 ? $"，另有 {hidden} 个音效或混音器输出可显示。" : "；插拔设备后会自动刷新。");
        if (remembered != null && selected == null) OutputScanStatus += " 上次的输出暂不可用，已保留选择记录，请重连或手动选择。";
        if (Endpoints.ScanIssues.Count > 0) OutputScanStatus += " 部分设备属性读取失败，可导出设备报告。";
    }
    private void ScheduleOutputRefresh()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (disposed || dispatcher == null || dispatcher.HasShutdownStarted) return;
        dispatcher.BeginInvoke(() => { if (!disposed) { deviceRefreshTimer.Stop(); deviceRefreshTimer.Start(); } });
    }
    private async void RefreshAfterDeviceChange(object? sender, EventArgs e)
    {
        if (!initialized || disposed || !await operation.WaitAsync(0)) return;
        deviceRefreshTimer.Stop();
        IsBusy = true;
        try { await RefreshOutputDevicesCore(); }
        catch (Exception error) { Log.Warning(error, "Automatic output discovery failed"); OutputScanStatus = "设备刷新失败，可手动刷新或导出设备报告。"; }
        finally { IsBusy = false; operation.Release(); }
    }
    [RelayCommand] private async Task RefreshDevices() => await Run(async () =>
    {
        await RefreshOutputDevicesCore();
        if (State.Installed && !State.RebootPending && !State.UninstallPending && AudioRoutingModes.Normalize(State) == AudioRoutingModes.BuiltInRelay && !Preview && SelectedOutput != null) await Relay.Start(EndpointManager.Require(Endpoints.Enumerate(), EndpointKind.CableCapture).Id, SelectedOutput.Id);
    }, "耳机列表已刷新");
    [RelayCommand] private void OpenSoundSettings() => Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true });
    [RelayCommand] private async Task ExportDevices() => await Run(async () =>
    {
        var dialog = new SaveFileDialog { Title = "导出诊断报告", Filter = "文本报告|*.txt", FileName = "ArtTune-诊断报告-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt" };
        if (dialog.ShowDialog() != true) return;
        var report = await Task.Run(() => { var devices = Endpoints.Enumerate(); return DeviceReport.Create(devices, State.OutputDeviceId, Endpoints.DefaultId(), ShowAllOutputs, Endpoints.ScanIssues) + DeviceReport.RegistryAccess(devices); });
        await File.WriteAllTextAsync(dialog.FileName, report, new System.Text.UTF8Encoding(false));
        Message = "诊断报告已导出：" + dialog.FileName;
    }, "");
    [RelayCommand] private async Task TestTone() => await Run(async () =>
    {
        if (SelectedOutput == null) throw new InvalidOperationException("请先选择耳机。");
        using var enumerator = new MMDeviceEnumerator(); using var device = enumerator.GetDevice(SelectedOutput.Id);
        using var client = device.AudioClient;
        var mix = client.MixFormat;
        StereoOutputAdapter.Validate(mix.Channels, mix.SampleRate);
        using var player = new WasapiOut(device, AudioClientShareMode.Shared, true, 50);
        var signal = new SignalGenerator(mix.SampleRate, 2) { Gain = 0.025, Frequency = 440, Type = SignalGeneratorType.Sin };
        var adapted = new SharedOutputWaveProvider(new StereoOutputAdapter(signal.Take(TimeSpan.FromSeconds(1)), mix.Channels), mix);
        player.Init(adapted); player.Play(); await Task.Delay(1200);
    }, "测试音播放完成。如果听见声音，可以继续部署。");
    [RelayCommand] private async Task Install() => await Run(async () =>
    {
        CanMutate(); if (SelectedOutput == null) throw new InvalidOperationException("请先选择耳机。");
        State.Game = SelectedGame?.Name; State.Version = SelectedVersion?.Name; State.ProfileFile = CurrentProfile?.File; State.EqFile = SelectedEq ?? "Flat_EQ.txt";
        State.RoutingMode = SelectedRoutingMode.Id; State.UseRelay = IsBuiltInRelay; State.LeqAuto = LeqAuto; Store.Save(State);
        IsInstalling = true; ShowSetupSteps = true;
        var progress = new Progress<InstallProgress>(ReportSetupProgress);
        await Task.Run(() => new StackInstaller(Paths, State, Store, Endpoints).Install(progress, async () =>
        {
            await Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                await LoadLibrary(); State.Installed = true;
                try { await ApplyCore(); } catch { State.Installed = false; Store.Save(State); throw; }
            }).Task.Unwrap();
        }));
        IsInstalled = true; EngineStatus = "部署完成"; await CheckHealthCore();
    }, "部署完成。请到游戏设置指南完成游戏内的 3 项设置。");
    private async Task ApplyCore()
    {
        if (State.RebootPending) throw new InvalidOperationException("请先重启电脑并完成剩余安装步骤。");
        if (State.UninstallPending && !IsInstalling) throw new InvalidOperationException("上次撤销尚未完成，请先重试撤销或重新配置。");
        if (!State.Installed && !IsInstalling) throw new InvalidOperationException("请先完成一键安装并配置。");
        var v = SelectedVersion ?? throw new InvalidOperationException("请选择游戏版本。");
        var p = CurrentProfile ?? throw new InvalidOperationException("当前参数组合不存在，请重新选择。");
        if (AutoEqEnabled) await PrepareAutomaticEq(v);
        State.RoutingMode = SelectedRoutingMode.Id; State.UseRelay = IsBuiltInRelay; State.LeqAuto = LeqAuto; State.Bypass = Bypass;
        await new ProfileSwitcher(Paths, State, Store, Endpoints, Relay).Apply(v, p, SelectedEq ?? "Flat_EQ.txt");
        RefreshEqOverview(); UpdateEqContext(); RefreshSystemOutput();
    }
    [RelayCommand] private async Task ApplyProfile() => await Run(async () => { CanMutate(); await ApplyCore(); await CheckHealthCore(); }, "预设已应用。切换 8/16 声道后，请在游戏中选择对应的 Art Tune 输出；正在游戏时建议回到大厅再测试。");
    [RelayCommand] private void SaveFavorite()
    {
        if (SelectedVersion == null || CurrentProfile == null) return;
        var favorite = new FavoriteProfile(SelectedVersion.Game, SelectedVersion.Name, CurrentProfile.File, SelectedEq ?? "Flat_EQ.txt");
        if (Favorites.Contains(favorite)) { Favorites.Remove(favorite); Message = "已取消收藏"; }
        else { Favorites.Add(favorite); Message = "已加入托盘收藏菜单"; }
        State.Favorites = Favorites.ToList(); Store.Save(State);
    }
    public async Task ApplyFavorite(FavoriteProfile favorite) => await Run(async () =>
    {
        CanMutate();
        SelectedGame = Games.FirstOrDefault(g => g.Name == favorite.Game) ?? throw new InvalidOperationException("收藏的游戏已不在当前库中。");
        SelectedVersion = Versions.FirstOrDefault(v => v.Name == favorite.Version) ?? throw new InvalidOperationException("收藏的版本已不在当前库中。");
        var profile = SelectedVersion.Profiles.FirstOrDefault(p => p.File == favorite.File) ?? throw new InvalidOperationException("收藏的预设文件已不在当前库中。");
        if (profile.Deprecated) ShowLegacy = true;
        SelectedStyle = profile.Style; SelectedGun = profile.GunLevel; SelectedHead = profile.Head; SelectedEq = favorite.Eq;
        await ApplyCore();
    }, "已应用收藏预设");
    [RelayCommand] private async Task NextFavorite()
    {
        if (Favorites.Count == 0) { Message = "请先收藏至少一个预设。"; return; }
        var current = Favorites.ToList().FindIndex(f => f.Game == State.Game && f.Version == State.Version && f.File == State.ProfileFile);
        await ApplyFavorite(Favorites[(current + 1) % Favorites.Count]);
    }
    [RelayCommand] private async Task ToggleBypass() => await Run(async () =>
    {
        CanMutate(); bool old = Bypass; Bypass = !Bypass;
        try { await ApplyCore(); await CheckHealthCore(); } catch { Bypass = old; State.Bypass = old; throw; }
    }, "已切换效果对比：旁路时保持游戏声音转发。");
    [RelayCommand] private async Task CheckHealth() => await Run(CheckHealthCore, "体检完成");
    private async Task CheckHealthCore()
    {
        // Browsing another preset must not make the currently applied engine look broken.
        var appliedVersion = State.Installed
            ? Games.FirstOrDefault(g => g.Name == State.Game)?.Versions.FirstOrDefault(v => v.Name == State.Version)
            : SelectedVersion;
        var appliedProfile = State.Installed
            ? appliedVersion?.Profiles.FirstOrDefault(p => p.File == State.ProfileFile)
            : CurrentProfile;
        var results = await Task.Run(() => new HealthChecker(Paths, Endpoints, Relay).Check(State, appliedVersion, appliedProfile));
        Diagnostics.Clear(); foreach (var r in results) Diagnostics.Add(r);
        EngineStatus = results[0].Status == HealthStatus.Healthy ? "引擎正常" : "需要检查";
        LeqStatus = results.Last(r => r.Name == "响度控制").Detail;
    }
    [RelayCommand] private async Task Repair() => await Run(async () =>
    {
        CanMutate(); if (!State.Installed) throw new InvalidOperationException("请先运行首次部署。");
        try
        {
            var payloads = new PayloadManager(Paths); await payloads.Verify();
            await Relay.Stop();
            // Re-run all idempotent deployment steps, preserving EQ and output gain.
            State.InstallStep = 0; Store.Save(State);
            IsInstalling = true; ShowSetupSteps = true; RefreshSetupState();
            var p = new Progress<InstallProgress>(ReportSetupProgress);
            await Task.Run(() => new StackInstaller(Paths, State, Store, Endpoints).Install(p, () => Application.Current.Dispatcher.InvokeAsync(ApplyCore).Task.Unwrap()));
            await LoadLibrary();
        }
        finally
        {
            // Failed file maintenance must not strand the user's game without its relay.
            if (State.Installed && !State.UninstallPending && !State.RebootPending && AudioRoutingModes.Normalize(State) == AudioRoutingModes.BuiltInRelay && !Relay.IsRunning && State.OutputDeviceId != null)
            {
                try { await Relay.Start(EndpointManager.Require(Endpoints.Enumerate(), EndpointKind.CableCapture).Id, State.OutputDeviceId); }
                catch (Exception recovery) { Log.Warning(recovery, "Relay recovery after repair failed"); }
            }
            try { await CheckHealthCore(); }
            catch (Exception diagnostic) { Log.Warning(diagnostic, "Health refresh after repair failed"); }
        }
        if (Diagnostics.Any(d => d.Status == HealthStatus.Error)) throw new InvalidOperationException("仍有异常，请查看体检结果与日志。");
    }, "修复完成，体检未发现错误");
    public async Task ImportEqFile(string file) => await Run(async () =>
    {
        CanMutate(); if (!State.Installed || SelectedVersion == null) throw new InvalidOperationException("请先部署并选择游戏版本。");
        AutoEqEnabled = false;
        var headphone = HeadphoneName;
        var name = await Task.Run(() => new EqManager().Import(SelectedVersion, file, headphone)); Eqs.Add(name); SelectedEq = name; await ApplyCore();
    }, "EQ 已导入并应用");
    [RelayCommand] private async Task ImportEq()
    { var dialog = new OpenFileDialog { Filter = "Equalizer APO EQ (*.txt)|*.txt" }; if (dialog.ShowDialog() == true) await ImportEqFile(dialog.FileName); }
    [RelayCommand] private void ManageEqVersion()
    {
        if (SelectedEqAssignment == null) { Message = "请先在版本列表中选择一行。"; return; }
        var item = SelectedEqAssignment;
        SelectedGame = Games.FirstOrDefault(g => g.Name == item.Game);
        SelectedVersion = Versions.FirstOrDefault(v => v.Name == item.Version);
        Page = 1; Message = "现在管理 " + item.Game + " " + item.Version + " 的耳机 EQ；其他版本的关联保持不变。";
    }
    [RelayCommand] private async Task ReuseEq() => await Run(async () =>
    {
        CanMutate(); if (!State.Installed || SelectedVersion == null || SelectedReuseSource == null) throw new InvalidOperationException("当前没有可复用的相同目标 EQ。请为本版本生成并导入。");
        AutoEqEnabled = false;
        var source = SelectedReuseSource; var destination = SelectedVersion;
        var file = await Task.Run(() => new EqManager().Reuse(source.TuneVersion, source.FileName, destination));
        Eqs.Add(file); SelectedEq = file; await ApplyCore();
    }, "已复制相同目标的 EQ，并应用到当前版本");
    [RelayCommand] private async Task ResetEq() => await Run(async () =>
    {
        CanMutate(); AutoEqEnabled = false; SelectedEq = "Flat_EQ.txt"; await ApplyCore();
    }, "当前版本已恢复默认直通 EQ；其他版本的选择保留");
    [RelayCommand] private async Task SaveEqLabel() => await Run(() =>
    {
        CanMutate(); var version = SelectedVersion ?? throw new InvalidOperationException("请先选择游戏版本。");
        EqAssignments.Label(version, SelectedEq ?? "Flat_EQ.txt", HeadphoneName);
        RefreshEqOverview(); UpdateEqContext(); return Task.CompletedTask;
    }, "耳机备注已保存；仅修改备注，不改变声音或目标曲线记录");
    [RelayCommand] private async Task SetSystemHeadphones() => await Run(() =>
    {
        CanMutate(); if (IsExternalMixer) throw new InvalidOperationException("外部混音器模式请在 Windows 中选择 Voicemeeter Input 作为系统默认输出。");
        var physical = SelectedOutput ?? throw new InvalidOperationException("请先选择物理耳机。");
        Endpoints.SetDefaultAll(physical.Id); RefreshSystemOutput(); return Task.CompletedTask;
    }, "系统声音已改为所选耳机；游戏仍通过 Art Tune 处理");
    [RelayCommand] private void OpenSquig()
    {
        if (SelectedVersion?.Targets.FirstOrDefault() is { } target) { Clipboard.SetText(target); Message = "目标曲线路径已复制。请在网页中上传该文件生成耳机 EQ：" + target; }
        Process.Start(new ProcessStartInfo("https://gadgetrytech.squig.link/") { UseShellExecute = true });
    }
    [RelayCommand] private void OpenTargetFolder() { if (SelectedVersion != null) Process.Start(new ProcessStartInfo("explorer.exe", SelectedVersion.Directory) { UseShellExecute = true }); }
    [RelayCommand] private void SearchMeasurements()
    {
        Measurements.Clear(); var root = Path.Combine(libraryRoot, "measurements");
        if (Directory.Exists(root)) foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f).Contains(MeasurementQuery, StringComparison.OrdinalIgnoreCase)).Take(100)) Measurements.Add(Path.GetFileName(file));
        Message = Measurements.Count > 0 ? "测量文件位于调音库 measurements 文件夹。" : "没有找到匹配的耳机测量文件。";
    }
    [RelayCommand] private async Task CheckUpdate() => await Run(async () =>
    {
        CanMutate(); if (!State.Installed) throw new InvalidOperationException("请先离线部署。");
        var service = new GitHubReleaseService(Paths); var release = await service.Latest();
        if (release.Version == LibraryVersion) { Message = "当前已是最新调音库。"; return; }
        if (MessageBox.Show($"发现调音库 {release.Version}，是否下载并更新？更新前会备份当前库，并保留耳机 EQ 和音量增益。", "更新调音库", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        await Relay.Stop();
        try { await service.DownloadAndApply(release); await LoadLibrary(); await ApplyCore(); Message = "调音库已更新至 " + release.Version; }
        finally { if (State.Installed && !State.RebootPending && !State.UninstallPending && AudioRoutingModes.Normalize(State) == AudioRoutingModes.BuiltInRelay && !Relay.IsRunning && State.OutputDeviceId != null) await Relay.Start(EndpointManager.Require(Endpoints.Enumerate(), EndpointKind.CableCapture).Id, State.OutputDeviceId); }
    }, "");
    [RelayCommand] private async Task BackupEq() => await Run(async () =>
    {
        var dialog = new SaveFileDialog { Filter = "EQ 备份 (*.zip)|*.zip", FileName = "ArtTune-EQ-" + DateTime.Now.ToString("yyyyMMdd") + ".zip" };
        if (dialog.ShowDialog() == true) { if (File.Exists(dialog.FileName)) File.Delete(dialog.FileName); await Task.Run(() => new EqManager().Backup(libraryRoot, dialog.FileName)); }
    }, "EQ 备份操作完成");
    [RelayCommand] private async Task RestoreEq() => await Run(async () =>
    {
        CanMutate(); if (!State.Installed) throw new InvalidOperationException("请先离线部署。");
        var dialog = new OpenFileDialog { Filter = "EQ 备份 (*.zip)|*.zip" };
        if (dialog.ShowDialog() == true) { await Task.Run(() => new EqManager().Restore(Paths.Library, dialog.FileName)); await LoadLibrary(); }
    }, "EQ 恢复操作完成");
    [RelayCommand] private async Task SaveSettings() => await Run(async () =>
    {
        CanMutate(); State.RoutingMode = SelectedRoutingMode.Id; State.UseRelay = IsBuiltInRelay; State.LeqAuto = LeqAuto; State.MinimizeToTray = MinimizeToTray; State.ListenOnExit = ListenOnExit; Store.Save(State);
        if (State.Installed) { await Relay.Stop(); await ApplyCore(); }
    }, "设置已保存");
    public bool CanHandoverListenOnExit => State.Installed && !State.RebootPending && !State.UninstallPending && IsBuiltInRelay && ListenOnExit && !Preview && !string.IsNullOrWhiteSpace(State.OutputDeviceId);
    private async Task DisableWindowsListenIfActive()
    {
        try
        {
            var capture = Endpoints.Enumerate().FirstOrDefault(d => d.Kind == EndpointKind.CableCapture);
            if (capture != null && WindowsListenController.IsEnabled(capture))
                await Task.Run(() => WindowsListenController.Apply(capture, false));
        }
        catch (Exception e) { Log.Warning(e, "Failed to disable Windows native listen"); }
    }
    public async Task HandoverToWindowsListenOnExit()
    {
        if (!CanHandoverListenOnExit) return;
        try
        {
            await Relay.Stop();
            var capture = Endpoints.Enumerate().FirstOrDefault(d => d.Kind == EndpointKind.CableCapture);
            if (capture != null)
                await Task.Run(() => WindowsListenController.Apply(capture, true, State.OutputDeviceId));
        }
        catch (Exception e) { Log.Warning(e, "Failed to hand over to Windows native listen on exit"); }
    }
    [RelayCommand] private async Task EnableAutoStart() => await Run(async () => { CanMutate(); await RegistryHelper.AutoStart(true); }, "已启用登录后启动");
    [RelayCommand] private async Task DisableAutoStart() => await Run(async () => { CanMutate(); await RegistryHelper.AutoStart(false); }, "已关闭登录后启动");
    [RelayCommand] private void OpenLogs() { Directory.CreateDirectory(Paths.Data); Process.Start(new ProcessStartInfo("explorer.exe", Paths.Data) { UseShellExecute = true }); }
    [RelayCommand] private async Task Uninstall() => await Run(async () =>
    {
        CanMutate();
        if (!State.Installed && !State.UninstallPending && State.InstallStep == 0) throw new InvalidOperationException("尚未部署音频组件，无需撤销。");
        if (MessageBox.Show("将恢复原音频配置，并移除本程序安装的组件。个人 EQ 会先备份；完成后请重启电脑。继续卸载？", "卸载音频组件", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Message = "正在备份 EQ 并撤销音频部署，请等待完成…";
        try { await Task.Run(() => new StackInstaller(Paths, State, Store, Endpoints).Uninstall(Relay)); }
        catch (Exception e) { throw new IOException("撤销尚未完成，请保留备份并重试撤销或重新配置。" + e.Message, e); }
        IsInstalled = false; EngineStatus = "已撤销部署";
        Message = "音频部署已撤销，请重启电脑。程序本体可在 Windows 已安装的应用中卸载。";
        MessageBox.Show(Message, "ArtTune · 撤销完成", MessageBoxButton.OK, MessageBoxImage.Information);
    }, "");
    public void Dispose() { disposed = true; DisposeSoftwareUpdates(); Relay.DevicesChanged -= ScheduleOutputRefresh; deviceRefreshTimer.Stop(); timer.Stop(); boostDebounce?.Cancel(); listeningDebounce?.Cancel(); Relay.Dispose(); }
}
