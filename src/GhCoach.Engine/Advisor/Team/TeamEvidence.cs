using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.Team;

/// <summary>What the journal shows one character may have left another unable to do (docs/phase-4-play-plan.md §4p, part B).</summary>
public enum HeldBackKind
{
    /// <summary>An ally's lethal hit came before another's attack half, which then made no attack.</summary>
    NoTargetLeft,

    /// <summary>An element one character used up was one an ally's card, played later in the round, could have used.</summary>
    ElementTaken,
}

/// <summary>One thing found: class ids and an element name only, never a name or a verdict; the host words it.</summary>
/// <param name="Round">The round it happened in.</param>
/// <param name="Actor">The character who did it: the one whose hit killed, or who used the element up.</param>
/// <param name="Other">The character who may have been held back, acting later in the round.</param>
/// <param name="Subject">For <see cref="HeldBackKind.NoTargetLeft"/> the class of the monster that was killed; for <see cref="HeldBackKind.ElementTaken"/> the element.</param>
public sealed record HeldBack(HeldBackKind Kind, int Round, string Actor, string Other, string Subject);

/// <summary>
/// The facts of a journal that bear on how the party played together, without judging a choice: what each finding says is that something
/// happened and an ally acted after it, not that it was wrong. Nothing is reported when the ally acted first, or when the ally's cards were not
/// listed (no half was recorded for them).
/// </summary>
public static class TeamEvidence
{
    private const string Attack = "Attack";
    private const string Player = "Player";
    private const string Enemy = "Enemy";
    private const string Inert = "Inert";
    private const string AnyElement = "Any";

    /// <param name="events">The scenario's events, the same list <paramref name="halves"/> were read from: a half's position is an index into it.</param>
    /// <param name="halves">The halves the party played (<see cref="RecordedHalfExtractor"/>).</param>
    /// <param name="rules">The cards' rules, to know what a card could have used; without them no element is reported.</param>
    public static ImmutableArray<HeldBack> HeldBackIn(IReadOnlyList<JournalEvent> events, IReadOnlyList<RecordedHalf> halves, RulesDatabase? rules)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(halves);
        // A card started again in the round (the game lets a player try an attack, find nothing to hit and try again) is the same finding, and
        // the held-back count must not grow with the tries: one line for each round, pair of characters and monster or element.
        return [.. NoTargetLeft(events, halves).Concat(ElementTaken(halves, rules)).Distinct().OrderBy(found => found.Round)];
    }

    private sealed record Kill(int Index, int Round, string Killer, string Monster);

    /// <summary>The lethal hits characters made on monsters, in order, each monster once.</summary>
    private static List<Kill> KillsIn(IReadOnlyList<JournalEvent> events)
    {
        var kills = new List<Kill>();
        var dead = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < events.Count; index++)
        {
            var entry = events[index];
            if (entry.Kind != JournalKind.Event || entry.Type != "SEventActorDamaged" || entry.Str("ActorType") != Enemy || entry.Str("ActedOnType") != Player)
                continue;
            if (!entry.Has("Health") || entry.Int("Health") > 0)
                continue;
            if (entry.Str("ActorGuid") is { Length: > 0 } guid && !dead.Add(guid))
                continue;
            if (entry.Str("ActedOnByClassID") is { Length: > 0 } killer)
                kills.Add(new Kill(index, entry.Round, killer, entry.Str("ActorClassID") ?? ""));
        }
        return kills;
    }

    /// <summary>
    /// A half with an attack on its card that made none, after another character's kill in the same round, when no hostile monster was left
    /// alive as the half began: the latest such kill is named. With a monster still standing the attack was not made for another reason (out of
    /// reach, or a choice), so nothing is said: on the saved journals four of five such halves had monsters left, one of them eight.
    /// </summary>
    private static IEnumerable<HeldBack> NoTargetLeft(IReadOnlyList<JournalEvent> events, IReadOnlyList<RecordedHalf> halves)
    {
        var kills = KillsIn(events);
        foreach (var half in halves)
        {
            var actor = half.Actor;
            if (half.AttackDraws > 0 || !half.Victims.IsEmpty || !half.TypesOf(actor).Contains(Attack))
                continue;
            var kill = kills.LastOrDefault(known => known.Round == half.Round && known.Index < half.EntriesBefore && known.Killer != actor);
            if (kill is not null && half.BeforeLine is { } before && !LiveState.HostileMonsterAlive(before))
                yield return new HeldBack(HeldBackKind.NoTargetLeft, half.Round, kill.Killer, actor, kill.Monster);
        }
    }

    /// <summary>
    /// An element a character used up that was there when its turn began (so it did not infuse it itself), and an ally who acts later in the
    /// round with a card that names it, or can use any element, to find it used up.
    /// </summary>
    private static IEnumerable<HeldBack> ElementTaken(IReadOnlyList<RecordedHalf> halves, RulesDatabase? rules)
    {
        if (rules is null)
            yield break;
        // The search meets each half again for every element and every later turn, and reading a live line's elements is the costly part of it.
        var elementsOf = new Dictionary<RecordedHalf, ImmutableDictionary<string, string>?>(ReferenceEqualityComparer.Instance);
        ImmutableDictionary<string, string>? Elements(RecordedHalf half)
        {
            if (!elementsOf.TryGetValue(half, out var known))
                elementsOf[half] = known = ElementsAt(half);
            return known;
        }

        foreach (var round in RecordedTurns.Of(halves).GroupBy(turn => turn.Round))
        {
            var turns = round.ToList();
            for (var first = 0; first < turns.Count; first++)
            {
                var taker = turns[first];
                var atStart = Elements(taker.Start);
                foreach (var element in taker.Halves.SelectMany(half => half.ElementsUsed).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (atStart is null || StateOf(atStart, element) is null or Inert)
                        continue; // not there when its turn began: it infused the element it used, or the line does not say
                    for (var later = first + 1; later < turns.Count; later++)
                    {
                        var other = turns[later];
                        if (other.Actor != taker.Actor && other.Halves.Any(half => CouldHaveUsed(rules, half, Elements(half), element)))
                            yield return new HeldBack(HeldBackKind.ElementTaken, round.Key, taker.Actor, other.Actor, element);
                    }
                }
            }
        }
    }

    /// <summary>The half's card has a use for the element, the line before it shows the element used up, and the half did not use it.</summary>
    private static bool CouldHaveUsed(RulesDatabase rules, RecordedHalf half, ImmutableDictionary<string, string>? elements, string element)
    {
        if (elements is null || StateOf(elements, element) is not Inert || half.ElementsUsed.Contains(element, StringComparer.OrdinalIgnoreCase))
            return false;
        if (!rules.AbilityCards.TryGetValue(half.CardId, out var card))
            return false;
        var nothingToUse = elements.Values.All(state => state == Inert);
        return new[] { card.Top, card.Bottom }
            .SelectMany(side => side.Consumes)
            .SelectMany(consume => consume.Elements)
            .Any(named => named.Equals(element, StringComparison.OrdinalIgnoreCase) || (named == AnyElement && nothingToUse));
    }

    private static ImmutableDictionary<string, string>? ElementsAt(RecordedHalf half) =>
        half.BeforeLine is { } line ? LiveState.ElementsOf(line) : null;

    private static string? StateOf(ImmutableDictionary<string, string> elements, string element) =>
        elements.FirstOrDefault(pair => pair.Key.Equals(element, StringComparison.OrdinalIgnoreCase)).Value;
}
