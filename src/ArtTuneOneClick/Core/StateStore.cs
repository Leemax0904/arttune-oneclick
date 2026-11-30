using System.Text.Json;
using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core;
public sealed class StateStore(AppPaths paths)
{
    private readonly object gate = new();
    private string FilePath => Path.Combine(paths.Data, "state.json");
    public AppState Load()
    {
        if (!File.Exists(FilePath)) return new();
        try { return JsonSerializer.Deserialize<AppState>(File.ReadAllText(FilePath)) ?? throw new JsonException(); }
        catch (JsonException e) { throw new InvalidDataException($"状态文件已损坏，请从备份恢复：{FilePath}", e); }
    }
    public void Save(AppState state)
    {
        lock (gate)
        {
            if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".bak", true);
            AtomicFile.Write(FilePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
