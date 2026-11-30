using System.Windows;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.Core.Installer;
using ArtTuneOneClick.Core.Native;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArtTuneOneClick.ViewModels;

public sealed record SetupStepView(int Number, string Name, string Status);

public partial class MainViewModel
{
    [ObservableProperty] private bool rebootPending;
    [ObservableProperty] private bool uninstallPending;
    [ObservableProperty] private bool isInstalling;
    [ObservableProperty] private bool showSetupSteps;
    [ObservableProperty] private int setupStep;
    [ObservableProperty] private int setupActiveStep;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SetupDescription))] private string setupActivity = "";

    private bool SetupInterrupted => SetupStep is > 0 and < 9;
    public string SetupTitle => UninstallPending ? "上次撤销未完成，可重试撤销或重新配置"
        : RebootPending ? "需要重启电脑，安装尚未完成"
        : IsInstalling ? "正在安装与配置音频组件"
        : SetupInterrupted ? "安装与配置尚未完成"
        : IsInstalled ? "音频组件已部署" : "首次使用：安装音频组件";
    public string SetupDescription => UninstallPending ? "已保留备份与部署记录，未标记为撤销成功。可到设置重试撤销，或重新配置音频组件。"
        : RebootPending ? "安装进度已保存。重启并登录后自动接续，也可重新打开程序继续。"
        : IsInstalling ? SetupActivity
        : SetupInterrupted ? $"已完成 {SetupStep}/9 步。点击继续安装，可从已保存的进度接续。"
        : IsInstalled ? "需要重新部署时点击重新配置；个人 EQ 和设置会保留。"
        : "选好上方耳机后，点击一键安装并配置。驱动安装可能需要重启。";
    public string SetupButtonText => UninstallPending ? "重新配置" : RebootPending ? "重启后继续配置"
        : SetupInterrupted ? "继续安装" : IsInstalled ? "重新配置" : "一键安装并配置";
    public string SetupStepsHeader => $"安装流程 · 已完成 {(IsInstalled && !SetupInterrupted && !IsInstalling && !RebootPending ? 9 : SetupStep)}/9 步";
    public double SetupPercent => (IsInstalled && !SetupInterrupted && !IsInstalling && !RebootPending ? 9 : SetupStep) / 9d * 100;
    public bool CanUseAudio => IsInstalled && !RebootPending && !UninstallPending && !IsInstalling;
    public bool NeedsSetupReboot => RebootPending && !UninstallPending;
    public IReadOnlyList<SetupStepView> SetupSteps => StackInstaller.Steps.Select((name, index) =>
    {
        var number = index + 1;
        var status = RebootPending && number == 2 ? "等待重启"
            : IsInstalled && !SetupInterrupted && !IsInstalling && !RebootPending || number <= SetupStep ? "已完成"
            : IsInstalling && number == SetupActiveStep ? "进行中"
            : !IsInstalling && number == SetupStep + 1 && SetupInterrupted ? "待继续" : "待完成";
        return new SetupStepView(number, name, status);
    }).ToArray();

    private void RefreshSetupState()
    {
        IsInstalled = State.Installed; RebootPending = State.RebootPending; UninstallPending = State.UninstallPending; SetupStep = State.InstallStep;
        if (UninstallPending) EngineStatus = "撤销尚未完成";
        else if (RebootPending) { ShowSetupSteps = true; EngineStatus = "安装等待重启"; }
        NotifySetupBindings();
    }
    private void NotifySetupBindings()
    {
        OnPropertyChanged(nameof(SetupTitle)); OnPropertyChanged(nameof(SetupDescription));
        OnPropertyChanged(nameof(SetupButtonText)); OnPropertyChanged(nameof(SetupStepsHeader));
        OnPropertyChanged(nameof(SetupPercent)); OnPropertyChanged(nameof(SetupSteps));
        OnPropertyChanged(nameof(CanUseAudio)); OnPropertyChanged(nameof(NeedsSetupReboot));
        OnPropertyChanged(nameof(ShowAppUpdateBanner));
    }
    partial void OnIsInstalledChanged(bool value) => NotifySetupBindings();
    partial void OnRebootPendingChanged(bool value) => NotifySetupBindings();
    partial void OnUninstallPendingChanged(bool value) => NotifySetupBindings();
    partial void OnIsInstallingChanged(bool value) => NotifySetupBindings();
    partial void OnSetupStepChanged(int value) => NotifySetupBindings();
    partial void OnSetupActiveStepChanged(int value) => NotifySetupBindings();
    private void ReportSetupProgress(InstallProgress progress)
    {
        SetupActiveStep = progress.Step; SetupStep = State.InstallStep; SetupActivity = progress.Message;
        Progress = progress.Step / 9d * 100; Message = $"{progress.Step}/9 · {progress.Message}";
        ActivityLog = Message + "\n" + ActivityLog;
    }
    [RelayCommand] private async Task ConfigureAudio()
    {
        if (State.Installed && !State.RebootPending && !SetupInterrupted) await Repair();
        else await Install();
    }
    [RelayCommand] private async Task RestartComputer() => await Run(async () =>
    {
        CanMutate();
        if (!NeedsSetupReboot) throw new InvalidOperationException("当前没有等待重启的安装任务。");
        if (MessageBox.Show("请先保存其他程序中的工作。\n\n确认后将立即重启 Windows；登录后 ArtTune 会自动继续安装。\n现在重启电脑吗？", "重启以继续 ArtTune 安装", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var result = await ProcessRunner.Run("shutdown.exe", ["/r", "/t", "0"]);
        if (result.ExitCode != 0) throw new IOException("Windows 未接受重启请求，请从开始菜单手动重启。");
        Message = "已请求重启。登录后程序将继续安装。";
    }, "");
}
