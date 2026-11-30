using System.Diagnostics;
using System.Text;
using Serilog;
namespace ArtTuneOneClick.Core;
public static class ProcessRunner
{
    public static async Task<(int ExitCode, string Output)> Run(string file, IEnumerable<string> arguments, CancellationToken ct = default, int timeoutSeconds = 300)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in arguments) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("无法启动：" + file);
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var errors = process.StandardError.ReadToEndAsync(ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { if (!process.HasExited) process.Kill(true); if (!ct.IsCancellationRequested) throw new TimeoutException("操作超时：" + Path.GetFileName(file)); throw; }
        var log = await output + "\n" + await errors;
        Log.Information("Process {File} exit={Exit}: {Output}", file, process.ExitCode, log);
        return (process.ExitCode, log);
    }
    public static async Task<string> PowerShell(string script, CancellationToken ct = default, int timeoutSeconds = 120)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes("$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; try { " + script + "\n } catch { [Console]::Error.WriteLine($_.Exception.ToString()); exit 1 }"));
        var result = await Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", encoded], ct, timeoutSeconds);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.Output.Trim());
        return result.Output;
    }
    public static string QuotePs(string text) => "'" + text.Replace("'", "''") + "'";
    public static async Task<bool> Install(string file, IEnumerable<string> args, CancellationToken ct)
    {
        var (code, output) = await Run(file, args, ct);
        if (code is not (0 or 3010 or 1641)) throw new IOException($"{Path.GetFileName(file)} 安装失败（{code}）。{output}");
        return code is 3010 or 1641;
    }
}
