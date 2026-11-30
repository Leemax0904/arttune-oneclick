using ArtTuneOneClick.Models;
namespace ArtTuneOneClick.Core.Audio;
public static class LeqPolicy
{
    public const string PreMixApo = "{62dc1a93-ae24-464c-a43e-452f824c4250}";
    public const string PostMixApo = "{637c490d-eee3-4c0a-973f-371958802da2}";
    public static bool Required(TuneVersion? version, bool auto, bool bypass)
        => auto && !bypass && version?.Channels == 8 && version.LeqRelease is >= 2 and <= 7;
    public static bool ChainMatches(string? preMix, string? postMix)
        => string.Equals(preMix, PreMixApo, StringComparison.OrdinalIgnoreCase) && string.Equals(postMix, PostMixApo, StringComparison.OrdinalIgnoreCase);
}
