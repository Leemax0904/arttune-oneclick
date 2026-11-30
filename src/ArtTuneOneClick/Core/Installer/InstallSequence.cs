using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Installer;
public static class InstallSequence
{
    public static async Task Run(AppState state, Action persist, Func<int, Task> execute, CancellationToken ct = default)
    {
        if (state.InstallStep is < 0 or > 9) throw new InvalidDataException("安装检查点无效，请恢复状态备份。");
        for (int step = state.InstallStep + 1; step <= 9; step++)
        {
            ct.ThrowIfCancellationRequested();
            await execute(step);
            state.InstallStep = step;
            persist();
        }
    }
}
