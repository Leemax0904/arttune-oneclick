using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ArtTuneOneClick.Core;
using ArtTuneOneClick.Views;
using ArtTuneOneClick.ViewModels;
using Serilog;
namespace ArtTuneOneClick;
public partial class App : Application
{
    private Mutex? mutex;
    private MainViewModel? vm;
    public static bool Exiting { get; set; }
    public static readonly uint ActivateMessage = RegisterWindowMessage("ArtTuneOneClick.Activate.v1");
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(System.Windows.Media.Color.FromRgb(120, 226, 195), Wpf.Ui.Appearance.ApplicationTheme.Dark);
        bool preview = e.Args.Contains("--preview") || e.Args.Contains("--render-preview");
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) || RuntimeInformation.OSArchitecture != Architecture.X64)
        { MessageBox.Show("需要 Windows 10 2004 或更新版本 / Windows 11 x64。暂不支持 ARM64。"); Shutdown(1); return; }
        mutex = new(true, "Local\\ArtTuneOneClick.v1" + (preview ? ".preview" : ""), out bool created);
        if (!created) { PostMessage(new IntPtr(0xffff), ActivateMessage, IntPtr.Zero, IntPtr.Zero); Shutdown(); return; }
        var paths = preview ? new AppPaths(data: Path.Combine(AppContext.BaseDirectory, "preview-data")) : new AppPaths();
        Directory.CreateDirectory(paths.Data);
        Log.Logger = new LoggerConfiguration().MinimumLevel.Information().WriteTo.File(Path.Combine(paths.Data, "logs", "arttune-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14).CreateLogger();
        DispatcherUnhandledException += (_, args) => { Log.Error(args.Exception, "Unhandled UI exception"); MessageBox.Show("操作发生错误：" + args.Exception.Message + "\n日志已保存到：" + paths.Data); args.Handled = true; };
        TaskScheduler.UnobservedTaskException += (_, args) => { Log.Error(args.Exception, "Background exception"); args.SetObserved(); };
        try
        {
            vm = new MainViewModel(paths, preview);
            var window = new MainWindow(vm); MainWindow = window; window.Show();
            await vm.Initialize();
            if (e.Args.Contains("--tray")) window.Hide();
            var renderIndex = Array.IndexOf(e.Args, "--render-preview");
            if (renderIndex >= 0 && renderIndex + 1 < e.Args.Length)
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                var destination = e.Args[renderIndex + 1];
                window.SavePreview(destination);
                if (e.Args.Contains("--render-all"))
                {
                    for (int page = 1; page < 5; page++)
                    {
                        vm.Page = page;
                        if (page == 3) await vm.CheckHealthCommand.ExecuteAsync(null);
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        window.SavePreview(Path.Combine(Path.GetDirectoryName(destination)!, Path.GetFileNameWithoutExtension(destination) + "-" + page + ".png"));
                    }
                }
                Exiting = true; Shutdown();
            }
        }
        catch (Exception ex) { Log.Fatal(ex, "Startup failed"); MessageBox.Show("启动失败：" + ex.Message); Shutdown(1); }
    }
    protected override void OnExit(ExitEventArgs e) { vm?.Dispose(); mutex?.Dispose(); Log.CloseAndFlush(); base.OnExit(e); }
}
