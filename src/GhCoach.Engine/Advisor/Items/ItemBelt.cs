using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Items;

/// <summary>An item the acting character can still use this turn.</summary>
/// <param name="Keep">What keeping it for later is worth, which using it now gives up (§3p, decision 2).</param>
internal sealed record TurnItem(ItemKit Kit, double Keep);

/// <summary>One use of an item: in a play, or after the turn's halves.</summary>
/// <param name="What">What it does, in words.</param>
public sealed record ItemUse(int Id, string Name, double Keep, string What)
{
    /// <summary>The half's abilities as the item changes them; not set for an item with abilities of its own.</summary>
    internal ImmutableArray<CardEffect> Effects { get; init; }
}

/// <summary>
/// The items the acting character has that the advisor plays (docs/phase-3-completion-plan.md §3p, I2), each with what keeping it is worth.
/// </summary>
/// <remarks>
/// <c>keep = κ × u</c>. <c>u</c> is what the item does at a typical use. <c>κ</c> is 1/2 for an item that is used up, 1/4 for one that comes
/// back on a long rest the character is likely to take before the scenario ends, and nothing in the last round. One thing differs from the
/// design: an attack bonus counts twice for <c>u</c>, so that +1 on a single attack that kills nothing is not worth a potion; the journals
/// show the player takes about one chance in ten to use one.
/// </remarks>
internal static class ItemBelt
{
    private const double UsedUpShare = 0.5;
    private const double RestShare = 0.25;

    /// <summary>The least an extra bottom is worth at a typical use: a move, which <see cref="CardValues"/> gives no health.</summary>
    private const double TypicalBottom = 2.0;

    /// <summary>What a Stun on an attack is worth at a typical use.</summary>
    private const double TypicalStun = 3.0;

    /// <summary>The states in which the game lets an item still be used.</summary>
    private static readonly HashSet<string> Ready = new(StringComparer.Ordinal) { "Equipped", "Useable", "Selected", "Active" };

    /// <summary>The acting character's items and hand, put on the state; nothing for a summon, or when the line lists no items.</summary>
    public static TurnState Equip(TurnState state, RulesDatabase rules, IEnumerable<LivePlayer> players, ImmutableArray<DeckGroup> deck)
    {
        if (state.Actor.Role != FigureRole.Player || players.FirstOrDefault(player => player.ClassId == state.Actor.ClassId) is not { } mine)
            return state;
        var kits = Kits(rules, mine);
        if (kits.IsEmpty)
            return state;

        ImmutableArray<AbilityCard> hand =
        [
            .. mine.HandCards.Where(id => !mine.RoundCards.Contains(id) && rules.AbilityCards.ContainsKey(id)).Select(id => rules.AbilityCards[id]),
        ];
        var equipped = state.WithItems([.. kits.Select(kit => new TurnItem(kit, Keep(kit, state, hand, deck)))], hand);
        return kits.Any(kit => kit.IgnoresHazards) ? equipped.WithIgnoresHazards(true) : equipped;
    }

    /// <summary>The names of the character's items the advisor weighs.</summary>
    public static ImmutableArray<string> Names(RulesDatabase rules, IEnumerable<LivePlayer> players, string classId) =>
        players.FirstOrDefault(player => player.ClassId == classId) is { } mine ? [.. Kits(rules, mine).Select(kit => kit.Name)] : [];

    /// <summary>The character's items still to be used that the advisor plays any of, in the order of their ids.</summary>
    private static ImmutableArray<ItemKit> Kits(RulesDatabase rules, LivePlayer player)
    {
        if (player.Items is not { IsDefaultOrEmpty: false } items)
            return [];

        var ready = items.Where(item => Ready.Contains(item.State)).Select(item => item.Id).ToHashSet();
        return
        [
            .. rules.Items.Values
                .Where(card => ready.Contains(card.Id))
                .DistinctBy(card => card.Id)
                .OrderBy(card => card.Id)
                .Select(ItemKit.Read)
                .Where(kit => kit.IsPlayed),
        ];
    }

    internal static double Keep(ItemKit kit, TurnState state, ImmutableArray<AbilityCard> hand, ImmutableArray<DeckGroup> deck)
    {
        var needed = state.Stamina.RoundsNeeded;
        if (needed <= 1)
            return 0;

        var share = kit.Usage switch
        {
            ItemUsage.Consumed => UsedUpShare,
            ItemUsage.Spent => needed > state.RoundsKept(state.Actor) ? RestShare : UsedUpShare,
            _ => 0.0,
        };
        return share * Typical(kit, state, hand, deck);
    }

    /// <summary>What the item does at a typical use, in health.</summary>
    private static double Typical(ItemKit kit, TurnState state, ImmutableArray<AbilityCard> hand, ImmutableArray<DeckGroup> deck)
    {
        if (kit.Shield > 0)
            return kit.Shield;

        if (kit.Override is { } change)
        {
            if (change.Strength > 0 && change.Fits.AbilityType == "Attack")
                return 2 * change.Strength;
            if (change.Conditions.Contains("Stun"))
                return TypicalStun;
            if (change.Advantage)
                return state.AttackOf(state.Actor).Strengthen;
            return change.Area is not null ? state.AttackOf(state.Actor).Drawn : 1;
        }

        return kit.Abilities.Sum(ability => ability.Type switch
        {
            "Heal" => ability.Amount,
            "RecoverDiscardedCards" => state.Stamina.RecoveredFromDiscard(ability.Amount),
            "Infuse" => ItemPlays.BestElement(state).Worth,
            "ExtraTurn" => Math.Max(TypicalBottom, MedianBottom(hand, state, deck)),
            _ => 0.0,
        });
    }

    /// <summary>The middle of what the bottoms of the cards in hand do, in damage, healing and shield.</summary>
    private static double MedianBottom(ImmutableArray<AbilityCard> hand, TurnState state, ImmutableArray<DeckGroup> deck)
    {
        var values = hand
            .Select(card => CardValues.Of(card, deck, hand.Length, state.Stamina.Discard).Bottom)
            .Select(half => half.Damage + half.Heal + half.Shield)
            .Order()
            .ToList();
        return values.Count == 0 ? 0 : values[(values.Count - 1) / 2];
    }
}
