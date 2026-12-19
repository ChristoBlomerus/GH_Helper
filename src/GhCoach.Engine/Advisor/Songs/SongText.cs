namespace GhCoach.Engine.Advisor.Songs;

/// <summary>How a song, and what is done with it, is written for the player (docs/phase-3-plan.md §3g).</summary>
public static class SongText
{
    /// <summary>What the step does with its song half: "sing the song (Shield 1 for every ally)", "take the song slot", or leaving it out.</summary>
    public static string Of(SongStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (step.Sung is { } song)
            return $"sing the song ({Describe(song)})";
        if (step.SlotsAdded > 0)
            return "take the song slot";
        return step.Type == SongReader.AddSong ? "leave out the song slot" : "leave out the song";
    }

    /// <summary>What the song does for whom, as its card prints it; "effect not counted" for one the advisor does not price.</summary>
    public static string Describe(Song song)
    {
        ArgumentNullException.ThrowIfNull(song);
        return song.Kind switch
        {
            SongKind.Shield => $"Shield {song.Amount} for {Whom(song)}",
            SongKind.Retaliate => $"Retaliate {song.Amount}, range {song.Range}, for {Whom(song)}",
            SongKind.Heal => $"Heal {song.Amount} at the start of each turn of {Whom(song)}",
            SongKind.Disadvantage => "the enemies attack with disadvantage",
            SongKind.AttackBonus => $"+{song.Amount} attack for {Whom(song)}{(song.OncePerTurn ? ", once a turn" : "")}",
            SongKind.Wounding => $"the attacks of {Whom(song)} wound",
            SongKind.Cursing => "curse an enemy at the start of each of her turns",
            _ => "effect not counted",
        };
    }

    private static string Whom(Song song) =>
        song.Covers.HasFlag(SongCover.Allies) ? "every ally" : song.Covers.HasFlag(SongCover.Self) ? "her" : "the enemies";
}
