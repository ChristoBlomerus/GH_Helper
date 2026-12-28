namespace GhCoach.Engine.Journal;

/// <summary>
/// Follows the cards a character got back from someone else's card to their next play (docs/phase-4-play-plan.md §4o). While the recipient plays
/// such a card, what that play does counts for the provider too, as an assist; the recipient keeps all of it. Only the first play of a recovered
/// card counts, and it counts until the recipient plays another card, or the turn or the round ends. A card is used up when its ability ends
/// (<c>AbilityEnded</c>), not when its events first appear: the game logs an attempt that the player then undoes (journal 11880, lines 4583 to
/// 4610: the attack started, the tile was deselected and the Action phase ended without the ability ending, then the turn began again at 4618),
/// and that attempt must leave the recovered card waiting for the real play. Across the saved journals every heal, shield or recovery a card
/// applied, and every attack's damage, comes before an <c>AbilityEnded</c> of the same actor and card.
/// </summary>
internal sealed class RecoveryWindows
{
    private readonly Dictionary<(string Recipient, int Card), string> _pending = [];
    private (string Recipient, int Card, string Provider)? _window;

    /// <summary>Cards that came back from another character's card wait for their recipient to play them. A card recovered twice counts once, for the later provider.</summary>
    public void Pending(RecoveredCards recovered)
    {
        ArgumentNullException.ThrowIfNull(recovered);
        if (!recovered.IdsKnown || recovered.Provider == recovered.Recipient)
            return;
        foreach (var card in recovered.Ids)
            _pending[(recovered.Recipient, card)] = recovered.Provider;
    }

    /// <summary>A character's card has an ability event: a pending one opens the window (it stays pending until the ability ends), and the recipient playing any other card closes it.</summary>
    public void Played(string performer, int card)
    {
        if (_window is { } open && open.Recipient == performer && open.Card != card)
            _window = null;
        if (_window is null && _pending.TryGetValue((performer, card), out var provider))
            _window = (performer, card, provider);
    }

    /// <summary>The card's ability ran to its end: this was the card's first play, so it is no longer waiting. The window stays open for the rest of the play.</summary>
    public void Ended(string performer, int card)
    {
        if (_window is { } open && open.Recipient == performer && open.Card == card)
            _pending.Remove((performer, card));
    }

    /// <summary>A new turn or round, or the end of an Action phase: the play, if there was one, is over.</summary>
    public void EndPlay() => _window = null;

    /// <summary>The provider that gets what this card does when the character plays it now; null when it is not the first play of a recovered card.</summary>
    public string? ProviderOf(string performer, int card) =>
        _window is { } open && open.Recipient == performer && open.Card == card ? open.Provider : null;
}
