using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor;

/// <summary>
/// What the traps a card laid do, for a map line that doesn't say (docs/phase-3-plan.md §3j, "Traps the cards lay"). A trap an ability lays
/// does what its card says, and every other trap does the scenario level's damage (<c>CObjectTrap.cs:195-197</c>). A map line written
/// before plugin 0.3.0 lists no trap's damage, but the journal does say that a card laid one (<c>SEventAbilityTrap</c>), and the next map
/// line shows where: a trap on a hex that was already revealed, which the line before did not have.
/// </summary>
public static class PlacedTraps
{
    private const string TrapProp = "Trap";
    private const string PlacementEvent = "SEventAbilityTrap";
    private const string TrapOnTheBoard = "SpawnTrap";
    private const string Done = "AbilityComplete";
    private const string MonsterCardType = "MonsterAbility";
    private const string ClassCardType = "CharacterAbility";

    /// <summary>
    /// The map with what the placed traps on it do, for each that its own line didn't describe; a trap that no placement explains stays out
    /// and is priced at the level's damage. A trap the line describes keeps what it says.
    /// </summary>
    /// <param name="before">The journal's lines before the moment, of its scenario. The map may be the last of them or a later line.</param>
    public static BoardMap Complete(BoardMap map, IReadOnlyList<JournalEvent> before, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(rules);

        var listed = map.Traps.Select(trap => (trap.X, trap.Y)).ToHashSet();
        var unlisted = map.Props.Where(prop => prop.Kind == TrapProp && !listed.Contains((prop.X, prop.Y))).ToList();
        if (unlisted.Count == 0)
            return map;

        var laid = Laid(map, before, rules);
        var found = new List<BoardTrap>();
        foreach (var prop in unlisted)
        {
            if (laid.TryGetValue((prop.X, prop.Y), out var card))
                found.Add(new BoardTrap(prop.X, prop.Y, card.Damage, card.Conditions, card.AdjacentRange));
        }
        return found.Count == 0 ? map : map with { Traps = map.Traps.AddRange(found) };
    }

    /// <summary>
    /// What each trap that was laid does, by its hex, walking the lines in order. The placements since the last map line are paired with the
    /// traps that turned up on that line on hexes the line before already showed, when they all do the same thing; where they don't, the
    /// trap's card is not known.
    /// </summary>
    private static Dictionary<(int X, int Y), TrapCard> Laid(BoardMap last, IReadOnlyList<JournalEvent> before, RulesDatabase rules)
    {
        var laid = new Dictionary<(int X, int Y), TrapCard>();
        var placements = new List<TrapCard?>();
        Seen? previous = null;

        void Meet(BoardMap map)
        {
            var now = Seen.Of(map);
            if (previous is { } then && placements.Count > 0 && Agreed(placements) is { } card)
            {
                foreach (var hex in now.Traps.Where(hex => !then.Traps.Contains(hex) && then.Revealed.Contains(hex)))
                    laid[hex] = card;
            }
            previous = now;
            placements.Clear();
        }

        foreach (var line in before)
        {
            if (line.Kind == JournalKind.Map)
                Meet(BoardMap.From(line));
            else if (IsPlacement(line))
                placements.Add(CardTrap(rules, line));
        }
        Meet(last);
        return laid;
    }

    /// <summary>The event after which a laid trap is on the board; the others of its steps say nothing more.</summary>
    private static bool IsPlacement(JournalEvent line) =>
        line is { Kind: JournalKind.Event, Type: PlacementEvent } && line.Str("TrapState") == TrapOnTheBoard && line.Str("AbilitySubType") == Done;

    /// <summary>The trap the placing card lays; null when the rules don't have the card, or it lays traps that differ and the event doesn't say which.</summary>
    private static TrapCard? CardTrap(RulesDatabase rules, JournalEvent placement)
    {
        var id = placement.Int("CardID");
        ImmutableArray<Ability> abilities = placement.Str("CardType") switch
        {
            MonsterCardType when rules.MonsterCards.TryGetValue(id, out var monster) => monster.Abilities,
            ClassCardType when rules.AbilityCards.TryGetValue(id, out var card) => [.. card.Top.Abilities, .. card.Bottom.Abilities],
            _ => [],
        };
        var traps = TrapReader.Of(abilities);
        return !traps.IsEmpty && traps.All(trap => trap.DoesTheSameAs(traps[0])) ? traps[0] : null;
    }

    /// <summary>The one trap every placement laid; null when one is not known or two differ.</summary>
    private static TrapCard? Agreed(List<TrapCard?> placements) =>
        placements[0] is { } first && placements.All(placement => placement is { } one && one.DoesTheSameAs(first)) ? first : null;

    /// <summary>What a map line showed: the hexes that were revealed and the ones with a trap prop.</summary>
    private sealed record Seen(HashSet<(int X, int Y)> Revealed, HashSet<(int X, int Y)> Traps)
    {
        public static Seen Of(BoardMap map) => new(
            [.. map.Hexes.Select(hex => (hex.X, hex.Y))],
            [.. map.Props.Where(prop => prop.Kind == TrapProp).Select(prop => (prop.X, prop.Y))]);
    }
}
