using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>The abilities few cards have (docs/phase-3-completion-plan.md §3q): Null Targeting, Remove Conditions, Swap, recovering lost cards.</summary>
public static partial class LegalPlays
{
    private const string Recover = "RecoverLostCards";
    private const string Swapping = "Swap";

    private static IEnumerable<(PlayStep Step, TurnState Next)>? Rare(TurnState state, CardEffect effect) => effect.Type switch
    {
        "NullTargeting" => Nulled(state, effect),
        "RemoveConditions" => Removed(state, effect),
        Swapping => Swaps(state, effect),
        // A recovery from the discard pile is parsed under the same type, and changes little: it stays as printed.
        Recover when effect.Raw["RecoverDiscardedCards"] is null =>
        [
            (new TargetStep(effect.Type, effect.Amount, []), state),
            (new TargetStep(effect.Type, effect.Amount, [state.ActorIndex]), state),
        ],
        _ => null,
    };

    /// <summary>A condition on every enemy next to one of the figures the ability picks: your summons, or the enemies that have a condition.</summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Nulled(TurnState state, CardEffect effect)
    {
        var conditions = SubMaps(effect)
            .SelectMany(sub => new[] { CardConditions.Curse, CardConditions.Poison }.Where(word => sub.Str(word) is "True"))
            .ToImmutableArray();
        var parents = CardConditions.FilterOf(effect.Raw).Contains("Enemy")
            ? FoeFilter.Of(effect) is { } poisoned ? [.. EveryFoe(state).Where(foe => poisoned.Passes(state, foe))] : ImmutableArray<int>.Empty
            : Targeting.Friends(state, state.ActorHex, FriendFilter.Of(effect), reach: null);
        if (conditions.IsEmpty)
            return [(new UnchosenStep(effect.Type, "a sub-ability the advisor does not read"), state)];

        ImmutableArray<int> victims = [.. EveryFoe(state).Where(foe => parents.Any(parent => parent != foe && state.Grid.IsAdjacent(state.HexOf(parent), state.HexOf(foe))))];
        return [(new TargetStep(conditions[0], 0, victims) { Inflicts = conditions }, state)];
    }

    /// <summary>Conditions taken off your side, or, on a poisoned enemy, the damage the card deals with it.</summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Removed(TurnState state, CardEffect effect)
    {
        if (CardConditions.FilterOf(effect.Raw).Contains("Enemy"))
        {
            var damage = SubMaps(effect).Select(sub => sub.Int("Damage")).FirstOrDefault(amount => amount is > 0);
            return damage is { } dealt && FoeFilter.Of(effect) is { } filter
                ? Struck(state, effect with { Type = "Damage", Amount = dealt }, filter)
                : [(new UnchosenStep(effect.Type, "removing conditions from an enemy is not priced"), state)];
        }

        var named = CardEffects.Words(effect.Raw["Conditions"] ?? effect.Raw["Condition"]);
        if (!named.IsEmpty && !named.Contains(CardConditions.Poison) && !named.Contains(CardConditions.Wound))
            return [(new UnchosenStep(effect.Type, "curses taken out of a deck are not priced"), state)];
        var friend = FriendFilter.Of(effect);
        if (!friend.Unread.IsEmpty)
            return [(new UnchosenStep(effect.Type, $"a filter the advisor does not read: {string.Join(", ", friend.Unread)}"), state)];

        ImmutableArray<int> ailing = [.. Targeting.Friends(state, state.ActorHex, friend, Targeting.ReachOf(effect)).Where(figure => state.Live.Figures[figure].IsPoisonedOrWounded)];
        return SetsOf(state, effect, ailing, effect.Targets).Select(set => ((PlayStep)new TargetStep(effect.Type, 0, set), state));
    }

    /// <summary>Each pair the card may swap, after leaving it out: both figures change hexes (no trap is taken to go off).</summary>
    private static IEnumerable<(PlayStep Step, TurnState Next)> Swaps(TurnState state, CardEffect effect)
    {
        var pairs = PairsOf(state, effect);
        return pairs is null
            ? [(new UnchosenStep(effect.Type, "a swap the advisor does not read"), state)]
            : pairs.Select(pair => ((PlayStep)new SwapStep(effect.Type, pair.First, pair.Second), Swapped(state, pair.First, pair.Second)))
                .Prepend((new SwapStep(effect.Type, -1, -1), state));
    }

    private static List<(int First, int Second)>? PairsOf(TurnState state, CardEffect effect)
    {
        var all = Enumerable.Range(0, state.Live.Figures.Length).ToList();
        if (effect.Raw[Swapping] is YMapping map)
        {
            if (map.Str("FirstTargetFilter") != "Self" || map["SecondTargetFilter"] is not { } second)
                return null;
            var companion = second is YScalar word && word.Value.Trim() == "Companion";
            return all
                .Where(figure => state.Live.Figures[figure].Role == FigureRole.HeroSummon
                    && (!companion || state.Live.Figures[figure].ClassId.EndsWith("BearID", StringComparison.Ordinal)))
                .Select(figure => (state.ActorIndex, figure))
                .ToList();
        }

        var enemies = CardConditions.FilterOf(effect.Raw).Contains("Enemy");
        var candidates = all.Where(figure => enemies ? state.SideOf(figure) == Side.Foe : state.Live.Figures[figure].Role == FigureRole.Player).ToList();
        return candidates.SelectMany((first, index) => candidates.Skip(index + 1).Select(second => (first, second))).ToList();
    }

    /// <summary>The state with the two figures in each other's places, the acting one among them or not.</summary>
    private static TurnState Swapped(TurnState state, int first, int second)
    {
        var (firstHex, secondHex) = (state.HexOf(first), state.HexOf(second));
        if (first == state.ActorIndex)
            return state.Pushed(second, firstHex, []).MovedTo(secondHex);
        if (second == state.ActorIndex)
            return state.Pushed(first, secondHex, []).MovedTo(firstHex);
        return state.Pushed(first, secondHex, []).Pushed(second, firstHex, []);
    }

    private static IEnumerable<YMapping> SubMaps(CardEffect effect) =>
        effect.Raw["SubAbilities"] is YMapping subs ? subs.Entries.Select(entry => entry.Value).OfType<YMapping>() : [];
}
