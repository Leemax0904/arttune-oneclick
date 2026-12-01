using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArtTuneOneClick.ViewModels;
using ArtTuneOneClick.Models;
using Wpf.Ui.Controls;
using Markdig;
namespace ArtTuneOneClick.Views;
public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel vm;
    private HwndSource? source;
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint message, uint action, IntPtr change);
    public MainWindow(MainViewModel model)
    {
        vm = model; InitializeComponent(); DataContext = model;
        Tray.ContextMenu.DataContext = model;
        Tray.TrayMouseDoubleClick += (_, _) => Restore();
        vm.PropertyChanged += UpdateGuide;
        SourceInitialized += (_, _) =>
        {
            source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle); source.AddHook(WndProc);
            ChangeWindowMessageFilterEx(source.Handle, App.ActivateMessage, 1, IntPtr.Zero);
            if (!vm.Preview)
            {
                var bypassKey = RegisterHotKey(source.Handle, 1, 0x4003, 0x42);
                var muteKey = RegisterHotKey(source.Handle, 2, 0x4003, 0x4D);
                var nextKey = RegisterHotKey(source.Handle, 3, 0x4003, 0x50);
                if (!bypassKey || !muteKey || !nextKey) vm.Message = "部分全局快捷键被其他程序占用，可继续使用窗口按钮。";
            }
        };
    }
    private void UpdateGuide(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(vm.Guide)) return;
        try
        {
            // Render bundled markdown locally; do not navigate or execute embedded links.
            var document = Markdig.Wpf.Markdown.ToFlowDocument(vm.Guide, new MarkdownPipelineBuilder().UsePipeTables().UseTaskLists().Build());
            document.PagePadding = new Thickness(12); document.FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"); document.FontSize = 14;
            var foreground = new SolidColorBrush(Color.FromRgb(214, 226, 242));
            document.Foreground = foreground;
            Recolor(document.Blocks, foreground);
            GuideViewer.Document = document;
        }
        catch { GuideViewer.Document = new FlowDocument(new Paragraph(new Run(vm.Guide))); }
    }
    private static void Recolor(BlockCollection blocks, Brush foreground)
    {
        foreach (Block block in blocks)
        {
            block.Foreground = foreground;
            if (block is Paragraph p && p.FontSize > 26) p.FontSize = 26;
            if (block is Section section) Recolor(section.Blocks, foreground);
            if (block is System.Windows.Documents.List list) foreach (ListItem item in list.ListItems) Recolor(item.Blocks, foreground);
            if (block is Table table) foreach (TableRowGroup group in table.RowGroups) foreach (TableRow row in group.Rows) foreach (TableCell cell in row.Cells) { cell.Foreground = foreground; Recolor(cell.Blocks, foreground); }
        }
    }
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp, ref bool handled)
    {
        if ((uint)msg == App.ActivateMessage) { Restore(); handled = true; }
        if (msg == 0x0312 && !vm.IsBusy)
        {
            if (wp.ToInt32() == 1) vm.ToggleBypassCommand.Execute(null);
            if (wp.ToInt32() == 2) { if (vm.IsBuiltInRelay) vm.Muted = !vm.Muted; else vm.Message = vm.IsExternalMixer ? "外部混音器模式请在 Voicemeeter／Wave Link 中静音。" : "Windows 原生侦听模式请直接调节系统或游戏音量。"; }
            if (wp.ToInt32() == 3) vm.NextFavoriteCommand.Execute(null);
            handled = true;
        }
        return IntPtr.Zero;
    }
    private void Restore() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void ShowWindow(object sender, RoutedEventArgs e) => Restore();
    private void NavigatePage(object sender, RoutedEventArgs e)
    {
        if (!vm.IsBusy && sender is FrameworkElement { Tag: string tag } && int.TryParse(tag, out var page) && page is >= 0 and < 5) vm.Page = page;
    }
    private void OpenAuthor(object sender, RoutedEventArgs e) => OpenProjectLink("https://youtube.com/artiswar");
    private void OpenUpstream(object sender, RoutedEventArgs e) => OpenProjectLink("https://github.com/ArtIsWar/ArtTuneDB");
    private void OpenProjectLink(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { vm.Message = "无法打开浏览器：" + ex.Message; }
    }
    private async void FavoriteClick(object sender, RoutedEventArgs e) { if (sender is System.Windows.Controls.MenuItem { DataContext: FavoriteProfile favorite }) await vm.ApplyFavorite(favorite); }
    private async void ExitApp(object sender, RoutedEventArgs e)
    {
        if (vm.IsBusy) { vm.Message = "当前操作尚未结束，请等待完成后退出。"; return; }
        App.Exiting = true;
        await vm.HandoverToWindowsListenOnExit();
        Close(); Application.Current.Shutdown();
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.Exiting && (vm.IsBusy || vm.ShouldMinimizeToTray)) { e.Cancel = true; if (!vm.IsBusy) Hide(); else vm.Message = "正在处理，请等待操作完成。"; }
        else if (!App.Exiting && vm.CanHandoverListenOnExit) { e.Cancel = true; ExitApp(this, new RoutedEventArgs()); }
        else { vm.PropertyChanged -= UpdateGuide; if (source != null) { UnregisterHotKey(source.Handle, 1); UnregisterHotKey(source.Handle, 2); UnregisterHotKey(source.Handle, 3); source.RemoveHook(WndProc); } Tray.Dispose(); }
        base.OnClosing(e);
    }
    private void EqDragOver(object sender, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
    private async void EqDrop(object sender, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1) await vm.ImportEqFile(files[0]); }
    public void SavePreview(string path)
    {
        UpdateLayout(); var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(this);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path); encoder.Save(stream);
    }
}
public sealed class StyleLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => ProfileLabels.Style(value as string ?? "");
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
public sealed class GunLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => ProfileLabels.Gun(value as string ?? "");
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is false;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
