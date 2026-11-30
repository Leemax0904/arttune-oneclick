using System.Collections.ObjectModel;
using System.Net.Http;
using ArtTuneOneClick.Core.Audio;
using ArtTuneOneClick.Core.Library;
using ArtTuneOneClick.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
namespace ArtTuneOneClick.ViewModels;
public partial class MainViewModel
{
    private AutoEqCatalog? autoEqCatalog;
    private AutoEqService? autoEqService;
    private AutoEqService AutomaticEq => autoEqService ??= new(Paths);
    public ObservableCollection<HeadphoneMeasurement> AutoEqHeadphones { get; } = [];
    public IReadOnlyList<string> AutoEqKinds { get; } = ["全部", "头戴式", "入耳式"];
    [ObservableProperty] private string autoEqQuery = "";
    [ObservableProperty] private string autoEqKind = "全部";
    [ObservableProperty] private HeadphoneMeasurement? selectedAutoEqHeadphone;
    [ObservableProperty] private bool autoEqEnabled;
    [ObservableProperty] private string autoEqCatalogStatus = "正在读取耳机型号列表…";
    [ObservableProperty] private string autoEqStatus = "搜索并确认实际佩戴的耳机型号，然后点击生成。";
    [ObservableProperty] private string autoEqContext = "请先选择游戏与调音版本。";
    private void InitializeAutomaticEq()
    {
        autoEqCatalog = AutomaticEq.Catalog(); AutoEqEnabled = State.AutoEqEnabled; RefreshAutomaticHeadphones();
    }
    partial void OnAutoEqQueryChanged(string value) => RefreshAutomaticHeadphones();
    partial void OnAutoEqKindChanged(string value) => RefreshAutomaticHeadphones();
    partial void OnAutoEqEnabledChanged(bool value) { State.AutoEqEnabled = value; RefreshAutomaticEqContext(); }
    partial void OnSelectedAutoEqHeadphoneChanged(HeadphoneMeasurement? value)
    {
        if (value != null) State.AutoEqMeasurementId = value.Id;
        AutoEqStatus = value == null ? "请选择实际耳机型号；没有对应型号时可先使用默认调音。" : "已选择：" + value.Label + "。请确认连接模式、降噪和耳罩与测量版本一致。";
        RefreshAutomaticEqContext();
    }
    private void RefreshAutomaticHeadphones()
    {
        if (autoEqCatalog == null) return;
        var remembered = SelectedAutoEqHeadphone?.Id ?? State.AutoEqMeasurementId;
        var matches = MeasurementCatalog.Search(autoEqCatalog, AutoEqQuery, AutoEqKind).ToArray();
        var visible = matches.Take(100).ToList();
        var previous = matches.FirstOrDefault(h => h.Id == remembered);
        if (previous != null && visible.All(h => h.Id != previous.Id)) visible.Insert(0, previous);
        AutoEqHeadphones.Clear(); foreach (var item in visible) AutoEqHeadphones.Add(item); SelectedAutoEqHeadphone = previous;
        AutoEqCatalogStatus = $"内置 {autoEqCatalog.Items.Count} 个测量版本；本次匹配 {matches.Length} 个" + (matches.Length > 100 ? "，请继续输入型号缩小范围。" : "。") + "首次生成需联网，已缓存的型号可离线使用。";
    }
    private void RefreshAutomaticEqContext()
    {
        AutoEqContext = SelectedVersion == null ? "先在游戏调音页选择游戏和调音版本。"
            : $"当前：{SelectedVersion.Game} {SelectedVersion.Name} · 程序自动匹配本版本目标曲线。" + (AutoEqEnabled ? "应用或切换调音时自动生成／复用对应 EQ。" : "点击生成后将开启自动匹配。");
    }
    private async Task PrepareAutomaticEq(TuneVersion version)
    {
        var item = SelectedAutoEqHeadphone ?? autoEqCatalog?.Items.FirstOrDefault(h => h.Id == State.AutoEqMeasurementId)
            ?? throw new InvalidOperationException("请到“耳机 EQ”搜索并选择耳机型号，再生成自动 EQ。");
        AutoEqStatus = Message = $"正在为 {item.Label} 匹配 {version.Game} {version.Name} 的 EQ…";
        GeneratedEq generated;
        try { generated = await AutomaticEq.Generate(version, item); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        { throw new IOException("测量数据暂时无法下载，请检查网络后重试。当前生效的 EQ 没有被替换。", e); }
        if (!Eqs.Contains(generated.FileName)) Eqs.Add(generated.FileName);
        SelectedEq = generated.FileName;
        AutoEqStatus = generated.Reused ? "已找到本耳机与当前版本的缓存 EQ，将直接应用。" : $"EQ 已生成（{generated.Result!.Filters.Count} 段），已保存为当前耳机和游戏版本的专属文件。";
    }
    [RelayCommand] private async Task GenerateAutoEq() => await Run(async () =>
    {
        CanMutate(); if (!State.Installed) throw new InvalidOperationException("请先完成一键安装并配置，再生成耳机 EQ。");
        if (SelectedAutoEqHeadphone == null) throw new InvalidOperationException("请先搜索并选择你的耳机型号。");
        bool old = AutoEqEnabled; AutoEqEnabled = true;
        try { await ApplyCore(); await CheckHealthCore(); }
        catch { AutoEqEnabled = old; throw; }
    }, "耳机 EQ 已生成并应用；以后应用其他游戏版本时会自动匹配。");
    [RelayCommand] private async Task ApplyManualEq() => await Run(async () =>
    {
        CanMutate(); AutoEqEnabled = false; await ApplyCore(); await CheckHealthCore();
    }, "已应用手动选择的 EQ，并关闭自动匹配。");
    [RelayCommand] private async Task RefreshAutoEqCatalog() => await Run(async () =>
    {
        autoEqCatalog = await AutomaticEq.RefreshCatalog(); RefreshAutomaticHeadphones();
    }, "耳机型号列表已更新，已有 EQ 和测量缓存保留。");
}
