using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Items;

/// <summary>
/// What the acting character's items add to a turn (docs/phase-3-completion-plan.md §3p, decision 1): a change to an ability of a half, an
/// ability of its own after the halves, a third half (Ring of Haste), and a shield against attacks on it. An item is used only when what it
/// does beats what keeping it is worth (<see cref="TurnItem.Keep"/>).
/// </summary>
internal static class ItemPlays
{
    private const string Heal = "Heal";
    private const string Recover = "RecoverDiscardedCards";
    private const string Infuse = "Infuse";
    private const string ExtraTurn = "ExtraTurn";
    private const string AreaKey = "AreaEffect";
    private const string SummonWord = "Summon";

    /// <summary>
    /// The plays of a half with one of the items that change its abilities used, for each it fits: an ability of its own action, or every
    /// ability that fits (<see cref="ItemWhen.EntireAction"/>). Only plays that perform a changed ability are given.
    /// </summary>
    public static IEnumerable<(Play Play, PlayValue Value)> Overridden(TurnState state, GreedyTurn.Slot slot, ImmutableArray<DeckGroup> deck)
    {
        foreach (var item in state.Items)
        {
            if (item.Kit.Override is not { } change)
                continue;

            foreach (var (effects, changed) in Variants(slot.Effects, change, item.Kit.When))
            {
                var performed = LegalPlays.Performed(state, effects).ToList();
                var use = new ItemUse(item.Kit.Id, item.Kit.Name, item.Keep, Words(change)) { Effects = effects };
                foreach (var (play, value) in PlayValues.OfEach(state, effects, deck))
                {
                    if (ElementPlays.Performs(state, performed, play, changed))
                        yield return (play, value with { Used = [use], Infused = slot.Infusions });
                }
            }
        }
    }

    /// <summary>The half's abilities with the change made to one that fits, one way for each, or to all of them at once.</summary>
    private static IEnumerable<(ImmutableArray<CardEffect> Effects, ImmutableArray<string> Changed)> Variants(
        ImmutableArray<CardEffect> effects,
        ItemOverride change,
        ItemWhen when)
    {
        var matches = CardEffects.Leaves(effects, IsCommand).Where(effect => Fits(effect, change)).ToList();
        if (matches.Count == 0)
            yield break;

        if (when == ItemWhen.EntireAction)
        {
            yield return (Replaced(effects, leaf => Fits(leaf, change) ? Changed(leaf, change) : leaf), [.. matches.Select(match => match.Name)]);
            yield break;
        }

        foreach (var match in matches)
            yield return (Replaced(effects, leaf => ReferenceEquals(leaf, match) ? Changed(leaf, change) : leaf), [match.Name]);
    }

    private static bool IsCommand(CardEffect effect) => effect.Type == Command.Type;

    private static ImmutableArray<CardEffect> Replaced(ImmutableArray<CardEffect> effects, Func<CardEffect, CardEffect> change) =>
        [.. effects.Select(effect => IsCommand(effect) ? effect : effect.Parts.IsEmpty ? change(effect) : effect with { Parts = Replaced(effect.Parts, change) })];

    private static bool Fits(CardEffect effect, ItemOverride change) =>
        effect.Type == change.Fits.AbilityType
        && (change.Fits.Targets is not { } targets || (effect.Targets ?? 1) == targets)
        && (!change.Fits.Ranged || effect.Range > 1)
        && (!change.Fits.Melee || effect.Range is null or <= 1)
        && (effect.Type != "Move" || effect.Amount > 0)
        && (change.Area is null || (effect.Raw[AreaKey] is null && effect.Raw.Entries.All(entry => entry.Value is not YMapping map || map[AreaKey] is null)));

    private static CardEffect Changed(CardEffect effect, ItemOverride change) => effect with
    {
        Amount = effect.Amount + change.Strength,
        Range = change.Range == 0 ? effect.Range : (effect.Range ?? 1) + change.Range,
        Jump = effect.Jump || change.Jump,
        Advantage = effect.Advantage || change.Advantage,
        SummonConditions = [.. effect.SummonConditions, .. change.Conditions],
        Raw = change.Area is { } area ? new YMapping([.. effect.Raw.RawEntries, new KeyValuePair<string, YNode>(AreaKey, new YScalar(area))]) : effect.Raw,
    };

    private static string Words(ItemOverride change)
    {
        var parts = new List<string>();
        var what = change.Fits.AbilityType.ToLowerInvariant();
        if (change.Strength != 0)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{change.Strength:+0;-0} {what}"));
        if (change.Advantage)
            parts.Add("advantage");
        if (change.Range != 0)
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{change.Range:+0;-0} range"));
        if (change.Jump)
            parts.Add("jump");
        parts.AddRange(change.Conditions);
        if (change.Area is not null)
            parts.Add("an area");
        return string.Join(", ", parts);
    }

    /// <summary>
    /// The items with abilities of their own worth using once the halves are played, each with what it does and what it is worth over keeping
    /// it. Each is weighed on the board the ones before it leave.
    /// </summary>
    public static ImmutableArray<(PlayValue Value, double Gain)> AtEnd(
        TurnState end,
        ImmutableDictionary<string, double> shields,
        GreedyTurn.ExposureCache exposure)
    {
        if (end.Items.IsEmpty)
            return [];

        var used = ImmutableArray.CreateBuilder<(PlayValue, double)>();
        var state = end;
        var expected = new Lazy<Expected>(() => exposure.On(end.Live));
        foreach (var item in end.Items.Where(item => item.Kit.When == ItemWhen.OwnTurn && !item.Kit.Abilities.IsEmpty))
        {
            if (ValueOf(state, item) is not { } value)
                continue;
            var gain = new PlayWeighing(state, shields, expected).Of(value);
            if (gain <= GreedyTurn.Tie)
                continue;
            used.Add((value, gain));
            state = HypotheticalBoard.Next(state, value);
        }
        return used.ToImmutable();
    }

    /// <summary>What the item's abilities do on the board; null when they do nothing there.</summary>
    private static PlayValue? ValueOf(TurnState state, TurnItem item)
    {
        PlayValue? value = null;
        var words = new List<string>();
        foreach (var ability in item.Kit.Abilities)
        {
            switch (ability.Type)
            {
                case Heal:
                    var targets = Targets(state, ability);
                    var healed = PlayValues.Healed(state, targets, ability.Amount);
                    if (healed.Heals.IsEmpty && healed.Cleansed.IsEmpty)
                        continue;
                    value = healed;
                    words.Add($"heal {ability.Amount} on {Whom(state, targets)}");
                    break;
                case Recover when state.Stamina.RecoveredFromDiscard(ability.Amount) > 0:
                    value = Nothing(state) with { Discards = ability.Amount };
                    words.Add($"recover {ability.Amount} discarded card{(ability.Amount == 1 ? "" : "s")}");
                    break;
                case Infuse when BestElement(state) is { Element: { } element, Worth: > 0 }:
                    value = Nothing(state) with { Infused = [element] };
                    words.Add($"infuse {element}");
                    break;
            }
        }
        return value is null ? null : value with { Used = [new ItemUse(item.Kit.Id, item.Kit.Name, item.Keep, string.Join(", ", words))] };
    }

    private static PlayValue Nothing(TurnState state) => new([], [], [], state.ActorHex, []) { Attacker = state.ActorIndex };

    /// <summary>
    /// Who an item's heal reaches: the character, or every summon on your side, other characters' too, as the game gives a filter that names
    /// summons and no owner (the Summoner's Robes of Summoning heals the Beast Tyrant's Bear).
    /// </summary>
    private static ImmutableArray<int> Targets(TurnState state, CardEffect ability)
    {
        if (ability.Raw["Filter"] is not YMapping filter || filter.Str("ActorType") != SummonWord)
            return [state.ActorIndex];

        return [.. Enumerable.Range(0, state.Live.Figures.Length).Where(figure => state.Live.Figures[figure].Role == FigureRole.HeroSummon)];
    }

    private static string Whom(TurnState state, ImmutableArray<int> targets) =>
        targets is [var one] && one == state.ActorIndex ? "yourself" : "every summon";

    /// <summary>The element whose infusion is worth the most to your other characters (§3o), of those not strong already.</summary>
    public static (string? Element, double Worth) BestElement(TurnState state)
    {
        (string? Element, double Worth) best = (null, 0);
        var from = state.Live.Elements;
        foreach (var element in ElementBoard.Names)
        {
            var (now, later) = state.ElementWorth.Change(from, from.Infuse(element));
            if (now + later > best.Worth)
                best = (element, now + later);
        }
        return best;
    }

    /// <summary>What the party is spared by the shields against attacks that the character still has, above what keeping them is worth.</summary>
    public static double Armour(TurnState end, Coming coming)
    {
        if (end.Items.IsEmpty)
            return 0;

        var mine = coming.Damage.GetValueOrDefault(end.Actor.ClassId);
        return end.Items
            .Where(item => item.Kit.Shield > 0)
            .Sum(item => Math.Max(0, Math.Min(item.Kit.Shield, mine) - item.Keep));
    }

    /// <summary>
    /// The turn with Ring of Haste used at its end on the best bottom of a card in hand, when that makes it better
    /// (<see cref="GreedyTurn.Beats"/>); as it is otherwise.
    /// </summary>
    public static TurnOption Hastened(
        TurnOption option,
        ImmutableArray<DeckGroup> deck,
        GreedyTurn.ExposureCache exposure,
        CommandRules? commands)
    {
        if (option.End is not var (end, shields))
            return option;
        var ring = end.Items.FirstOrDefault(item => item.Kit.When == ItemWhen.EndOfTurn && item.Kit.Abilities.Any(ability => ability.Type == ExtraTurn));
        if (ring is null)
            return option;

        var played = option.Halves.Select(half => half.CardId).ToHashSet();
        (GreedyTurn.Slot Slot, Play Play, PlayValue Value, double Benefit)? best = null;
        var expected = new Lazy<Expected>(() => exposure.On(end.Live));
        foreach (var card in end.Hand.Where(card => !played.Contains(card.Id)))
        {
            var slot = new GreedyTurn.Slot(card, HalfSlot.Bottom, false);
            var (play, value) = GreedyTurn.BestPlay(end, slot.Effects, deck, exposure, shields, hurry: () => true);
            var benefit = new PlayWeighing(end, shields, expected).Of(value);
            if (best is null || benefit > best.Value.Benefit + GreedyTurn.Tie)
                best = (slot, play, value, benefit);
        }
        if (best is not { } pick)
            return option;

        var use = new ItemUse(ring.Kit.Id, ring.Kit.Name, ring.Keep, "play one more bottom");
        var reached = GreedyTurn.Advance(end, pick.Slot, pick.Play, pick.Value with { Used = [use] }, shields, deck, exposure, commands);
        var third = reached.Half with { Item = ring.Kit.Name };
        var hastened = GreedyTurn.Finish([.. option.Halves, third], reached.State, reached.Shields, exposure, commands);
        if (option.Outcomes != 0.0)
            hastened = GreedyTurn.WithOutcomes(hastened, option.Outcomes);
        return GreedyTurn.Beats(hastened, option) ? hastened : option;
    }
}
