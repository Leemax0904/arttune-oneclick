namespace ArtTuneOneClick.Core.Audio;
public static class ProfileRecovery
{
    public static async Task<IReadOnlyList<Exception>> Run(IEnumerable<(string Name, Func<Task> Action)> actions)
    {
        var errors = new List<Exception>();
        foreach (var action in actions)
            try { await action.Action(); } catch (Exception e) { errors.Add(new IOException(action.Name + "：" + e.Message, e)); }
        return errors;
    }
}
