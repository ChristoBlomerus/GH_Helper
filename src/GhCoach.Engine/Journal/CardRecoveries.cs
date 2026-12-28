using System.Collections.Immutable;

namespace GhCoach.Engine.Journal;

/// <summary>Cards that came back to a character's hand (docs/phase-4-play-plan.md §4o).</summary>
/// <param name="Provider">The character whose card did it; the performer when the source is an item (a potion). The recipient itself for a self-recovery.</param>
/// <param name="Recipient">The character who got the cards back.</param>
/// <param name="Amount">How many: the cards found when they could be told, else the event's strength.</param>
/// <param name="Ids">The cards, or default when the piles around the event do not say (a round or a rest between the lines, or nothing changed).</param>
public sealed record RecoveredCards(string Provider, string Recipient, int Amount, ImmutableArray<int> Ids)
{
    /// <summary>True when the cards are known, so that their next play can be traced.</summary>
    public bool IdsKnown => !Ids.IsDefault;
}

/// <summary>
/// Finds the cards a recovery brought back. The event names who got how many, never which: the cards are the ones that left the recipient's
/// discard pile (or lost pile, for a lost recovery) around the event without going into the other pile, which is what a card lost to
/// avoid damage does. Only the first change after the event, in the same round, is read; anything else (a rest, a new round) leaves the cards
/// unknown, and so does a change of a size the event did not ask for.
/// </summary>
public static class CardRecoveries
{
    private const string FromDiscard = "RecoverDiscardedCards";
    private const string FromLost = "RecoverLostCards";
    private const string AbilityTargeting = "SEventAbilityTargeting";
    private const string ApplyToActor = "ApplyToActor";
    private const string PlayerType = "Player";

    /// <summary>The event that says who got cards back: the ability being applied to the recipient.</summary>
    public static bool IsRecovery(JournalEvent entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Type == AbilityTargeting && entry.Str("AbilitySubType") == ApplyToActor && entry.Str("AbilityType") is FromDiscard or FromLost;
    }

    /// <param name="entry">A recovery event (<see cref="IsRecovery"/>).</param>
    /// <param name="eventIndex">How many events came before it in the segment.</param>
    /// <param name="stamps">The segment's pile stamps.</param>
    /// <param name="cards">Who owns each card, to find the provider; without it the performer is the provider.</param>
    public static RecoveredCards? Find(JournalEvent entry, int eventIndex, IReadOnlyList<PileStamp> stamps, CardOwnership? cards)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(stamps);
        if (entry.Str("ActedOnByClassID") is not { Length: > 0 } recipient || entry.Str("ActedOnType") != PlayerType)
            return null;

        var performer = entry.Str("ActorClassID") ?? "";
        var provider = entry.Str("CardType") == "CharacterAbility" && cards is not null && cards.Owners.TryGetValue(entry.Int("CardID"), out var owner) && cards.Characters.Contains(owner)
            ? owner
            : performer;
        if (provider.Length == 0)
            return null;

        var strength = Math.Max(0, entry.Int("Strength"));
        var ids = Resolve(entry, eventIndex, stamps, recipient, strength);
        return new RecoveredCards(provider, recipient, ids.IsDefault ? strength : ids.Length, ids);
    }

    private static ImmutableArray<int> Resolve(JournalEvent entry, int eventIndex, IReadOnlyList<PileStamp> stamps, string recipient, int strength)
    {
        var before = stamps.LastOrDefault(stamp => stamp.EventCount <= eventIndex);
        if (before is null || !before.ByClass.TryGetValue(recipient, out var was))
            return default;

        var after = stamps.FirstOrDefault(stamp => stamp.EventCount > eventIndex && stamp.ByClass.TryGetValue(recipient, out var piles) && !piles.SameAs(was));
        if (after is null || after.Round != entry.Round || before.Round > entry.Round)
            return default;

        var now = after.ByClass[recipient];
        var left = entry.Str("AbilityType") == FromLost
            ? was.Lost.Except(now.Lost).Except(now.Discard)
            : was.Discard.Except(now.Discard).Except(now.Lost);
        var found = left.ToImmutableArray();
        return found.Length > 0 && (strength == 0 || found.Length <= strength) ? found : default;
    }
}
