using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Advisor.Bonuses;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Live;

/// <summary>How a half of a play is written out for the player, whether on the tile or in <c>GhCoach.Host advise</c>.</summary>
public static class PlayText
{
    private const double LeastRedirect = 0.1;
    private const double SurelyDead = 1 - 1e-9;
    private const int RedirectsShown = 2;

    /// <summary>"Strike + Step, lead Strike (initiative 30)": a card choice, and which of its cards to lead (docs/phase-3-plan.md §3i, item 14).</summary>
    public static string PairTitle(RulesDatabase rules, CardPair pair)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(pair);
        return $"{CardNames.Of(rules, pair.First)} + {CardNames.Of(rules, pair.Second)}, lead {CardNames.Of(rules, pair.Lead)} (initiative {pair.Initiative})";
    }

    /// <summary>"Open the door at (8,3): …": the door the turn opens with the whole party at it, and what follows (§3s).</summary>
    public static IEnumerable<string> DoorLines(TurnOption turn)
    {
        ArgumentNullException.ThrowIfNull(turn);
        if (turn.Opens is not { } door)
            return [];
        return [string.Create(CultureInfo.InvariantCulture, $"Open the door at ({door.X},{door.Y}): new monsters act this round, those faster than you right after your turn.")];
    }

    /// <summary>"Long rest", or "Short rest, then " and the pair it opens (docs/phase-3-completion-plan.md §3r).</summary>
    public static string RestTitle(RulesDatabase rules, RestOption rest)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(rest);
        return rest.Pair is { } pair ? $"Short rest, then {PairTitle(rules, pair)}" : "Long rest";
    }

    /// <summary>
    /// What a rest does besides the play: "Long rest: every monster acts first; heals 2, refreshes Tower Shield, loses Patch Fur (least
    /// useful now)." and "Short rest first: 1 in 6 that Echoing Aria is the card lost (take 1 damage to redraw)."
    /// </summary>
    public static string RestLine(RulesDatabase rules, RestOption rest)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(rest);
        if (rest.Kind == RestKind.Short)
        {
            var card = rest.AtRisk.Length == 1 ? CardNames.Of(rules, rest.AtRisk[0]) : "one of them";
            var shared = Shared(rest.AtRisk.Length, rest.DiscardSize);
            return string.Create(CultureInfo.InvariantCulture, $"Short rest first: {rest.AtRisk.Length / shared} in {rest.DiscardSize / shared} that {card} is the card lost (take 1 damage to redraw).");
        }

        var does = new List<string>();
        if (rest.Heals > 0)
            does.Add(string.Create(CultureInfo.InvariantCulture, $"heals {rest.Heals:0.#}"));
        if (rest.CuresPoison)
            does.Add("cures Poison");
        if (rest.CuresWound)
            does.Add("takes off the Wound");
        if (!rest.Refreshes.IsEmpty)
            does.Add($"refreshes {string.Join(" and ", rest.Refreshes)}");
        if (rest.Loses is { } lost)
            does.Add($"loses {CardNames.Of(rules, lost)} (least useful now)");
        return $"Long rest: every monster acts first; {string.Join(", ", does)}.";
    }

    /// <summary>The greatest number that divides both, for a chance to be said in its smallest terms.</summary>
    private static int Shared(int first, int second) => second == 0 ? Math.Max(1, first) : Shared(second, first % second);

    /// <summary>
    /// "If the Hounds act after you (25% of the time): …": the turn on the likeliest of a card choice's other boards whose halves read
    /// differently from the likeliest board's, with the decks whose side differs there and that board's chance (docs/phase-3-plan.md §3l,
    /// L6). Null when every board's halves read the same.
    /// </summary>
    /// <param name="cases">The cases of the pair's lead, likeliest first.</param>
    public static string? OtherBoardLine(RulesDatabase rules, IEnumerable<AbilityCard> cards, ImmutableArray<PairCase> cases)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(cards);
        if (cases.Length < 2)
            return null;

        var likeliest = HalvesRead(rules, cards, cases[0].Turn);
        var other = cases.Skip(1)
            .Select(one => (Case: one, Halves: HalvesRead(rules, cards, one.Turn)))
            .FirstOrDefault(entry => entry.Halves != likeliest);
        return other.Case is null
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"If {Sides(rules, other.Case.Splits.Except(cases[0].Splits))} ({other.Case.Weight * 100:0}% of the time): {other.Halves}");
    }

    /// <summary>"the Hounds act after you and the Archers act before you": when each split deck's monsters act on one board.</summary>
    public static string Sides(RulesDatabase rules, IEnumerable<DeckSide> sides)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(sides);
        return string.Join(" and ", sides.Select(side => $"the {PlayWhy.Plural(ActorNames.OfMonster(rules, side.Deck))} act {(side.First ? "before" : "after")} you"));
    }

    /// <summary>
    /// Every board a card choice's lead is weighed on, for <c>advise --select</c> (§3l, L6): its chance, when each split deck acts on it, what
    /// its turn scores and its halves, each commanded summon under its half. Empty for one board, whose turn is the pair's own.
    /// </summary>
    public static IEnumerable<string> BoardLines(RulesDatabase rules, IEnumerable<AbilityCard> cards, ImmutableArray<PairCase> cases)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(cards);
        return cases.Length < 2
            ? []
            : cases.SelectMany((one, index) => one.Turn.Halves
                .SelectMany(half => CommandedLines(rules, half).Select(line => $"        {line}").Prepend($"    {HalfLine(rules, cards, half)}"))
                .Concat(ItemLines(one.Turn).Select(line => $"    {line}"))
                .Prepend(string.Create(
                    CultureInfo.InvariantCulture,
                    $"board {index + 1} of {cases.Length}, {one.Weight * 100:0}% ({Sides(rules, one.Splits)}): scores {one.Turn.Score:+0.0;-0.0;0.0}")));
    }

    private static string HalvesRead(RulesDatabase rules, IEnumerable<AbilityCard> cards, TurnOption turn) =>
        string.Join("; ", turn.Halves.SelectMany(half => CommandedLines(rules, half).Prepend(HalfLine(rules, cards, half))).Concat(ItemLines(turn)));

    /// <summary>"then use Amulet of Life: heal 1 on yourself": the items with abilities of their own used after the halves (§3p).</summary>
    public static IEnumerable<string> ItemLines(TurnOption turn)
    {
        ArgumentNullException.ThrowIfNull(turn);
        return turn.AfterItems.Select(use => $"then use {use.Name}: {use.What}");
    }

    /// <summary>"Strike top (default) [card lost]" without the steps: which card and half it is.</summary>
    public static string HalfName(RulesDatabase rules, IEnumerable<AbilityCard> cards, TurnHalf half)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(half);

        // A half an item adds (§3p: Ring of Haste) is of a card in hand, which is not one of the turn's two.
        var card = cards.FirstOrDefault(candidate => candidate.Id == half.CardId) ?? rules.AbilityCards[half.CardId];
        var slot = half.Slot.ToString().ToLowerInvariant();
        var name = $"{CardNames.Of(rules, card)} {(half.IsDefault ? $"{slot} (default)" : slot)}";
        return half.Item is { } item ? $"{item}: {name}" : name;
    }

    /// <summary>"Strike top [card lost]: Move 2, then Attack 3 on the ooze; consumes Air: +1 attack, Pierce 1".</summary>
    public static string HalfLine(RulesDatabase rules, IEnumerable<AbilityCard> cards, TurnHalf half) =>
        $"{HalfName(rules, cards, half)}{(half.Loses ? " [card lost]" : "")}: {string.Join(", then ", StepsOf(rules, half))}{Consuming(half)}";

    private static string Consuming(TurnHalf half) =>
        half.Value.Consumed is { } used ? $"; consumes {string.Join(" and ", used.Elements)}: {string.Join(", ", used.Changes)}" : "";

    /// <summary>"Infuses Earth, worth 1.0 to the Beast Tyrant next round." What a turn's elements mean to your other characters (§3o, E6).</summary>
    public static IEnumerable<string> ElementLines(RulesDatabase rules, ImmutableArray<ElementNote> notes)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return notes.Select(note =>
        {
            var who = ActorNames.OfCharacter(rules, note.ClassId);
            var when = note.NextRound ? "next round" : "this round";
            return note.Kind switch
            {
                ElementNoteKind.Infused => $"Infuses {note.Element}, worth {Shown.Text(note.Health)} to the {who} {when}.",
                ElementNoteKind.Taken => $"Takes {note.Element} from the {who}, worth {Shown.Text(note.Health)} {when}.",
                _ => $"Leaves {note.Element} for the {who}.",
            };
        });
    }

    /// <summary>"The Shadow Wolf is worth 4.2 over the next rounds." What the summons a turn places come to after it (§3q).</summary>
    public static IEnumerable<string> SummonLines(RulesDatabase rules, ImmutableArray<SummonNote> notes)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return notes
            .Where(note => Shown.Of(note.Worth) > 0)
            .Select(note => $"The {ActorNames.OfSummon(rules, note.SummonClassId)} is worth {Shown.Text(note.Worth)} over the next rounds.");
    }

    /// <summary>
    /// "Blood Hunger: the Bear heals about 2 a round for 2 rounds (+4)." What the persistent bonuses a turn leaves on the board are worth
    /// over the rounds after it (docs/phase-4-plan.md §4g); a bonus that costs more than it gives says so with a minus.
    /// </summary>
    public static IEnumerable<string> BonusLines(RulesDatabase rules, ImmutableArray<BonusNote> notes)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return notes
            .Where(note => Shown.Of(Math.Abs(note.Worth)) > 0)
            .Select(note =>
            {
                var card = rules.AbilityCards.TryGetValue(note.Bonus.CardId, out var found) ? CardNames.Of(rules, found) : note.Bonus.Name;
                var who = note.Bonus.Covers.HasFlag(BonusCover.Summons) ? $"the {ActorNames.OfSummon(rules, note.ClassId)}" : "you";
                var each = Shown.Text(Math.Abs(note.PerRound));
                var doing = note.Effect switch
                {
                    "Heal" => $"{who} {(who == "you" ? "heal" : "heals")} about {each} a round",
                    "Attack" => $"{who} {(who == "you" ? "attack" : "attacks")} for about {each} a round",
                    "Poison" => note.PerRound >= 0 ? $"poison on the figures next to you is worth about {each} a round" : $"poison on the figures next to you costs about {each} a round",
                    _ => $"adds about {each} damage a round",
                };
                var rounds = Math.Max(1, (int)Math.Round(note.Rounds));
                return $"{card}: {doing} for {rounds} {(rounds == 1 ? "round" : "rounds")} ({(note.Worth > 0 ? "+" : "-")}{Shown.Text(Math.Abs(note.Worth))}).";
            });
    }

    /// <summary>"Bless on the Beast Tyrant: +2.1 on its next attack." What a turn's cards on your own side are worth (§3q).</summary>
    public static IEnumerable<string> AllyLines(RulesDatabase rules, ImmutableArray<AllyNote> notes)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return notes
            .Where(note => Shown.Of(Math.Abs(note.Worth)) > 0)
            .Select(note => $"{note.Condition} on the {Named(rules, note.ClassId, note.Role)}: {(note.Worth > 0 ? "+" : "-")}{Shown.Text(Math.Abs(note.Worth))} on its next attack.");
    }

    /// <summary>"elements: Air strong, Earth waning"; null when none is there.</summary>
    public static string? ElementsLine(ElementBoard elements)
    {
        var there = elements.Available().Select(element => $"{element} {elements.Of(element).ToString().ToLowerInvariant()}").ToList();
        return there.Count == 0 ? null : $"elements: {string.Join(", ", there)}";
    }

    /// <summary>The steps of the half in words, with the song a sung one takes the place of named: it is on another card, so the half cannot say it alone.</summary>
    private static IEnumerable<string> StepsOf(RulesDatabase rules, TurnHalf half) =>
        half.Steps.Select((text, index) =>
            index < half.Play.Steps.Length
            && half.Play.Steps[index] is SongStep { Sung: not null, Replaces: > 0 } sung
            && rules.AbilityCards.TryGetValue(sung.Replaces, out var replaced)
                ? $"{text}, replacing {CardNames.Of(rules, replaced)}"
                : text);

    /// <summary>"Your Bear acts first: moves to (4,6) and attacks the Hound at (4,5)." What a summon of yours does before your first half.</summary>
    public static string OpeningLine(RulesDatabase rules, CommandedPlay opening)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(opening);
        var said = opening.Steps.Aggregate((line, step) => $"{line}{(step.StartsWith("then ", StringComparison.Ordinal) ? ", " : " and ")}{step}");
        return $"Your {ActorNames.OfSummon(rules, opening.SummonClassId)} acts first: {said}.";
    }

    /// <summary>
    /// What the deaths among your figures will make the later monsters do, as <see cref="RedirectLine"/> writes each: the likeliest first,
    /// two at most, and none less likely than one time in ten.
    /// </summary>
    public static IEnumerable<string> RedirectLines(RulesDatabase rules, ImmutableArray<MonsterRedirect> redirects)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return redirects
            .Where(redirect => redirect.Chance >= LeastRedirect)
            .OrderByDescending(redirect => redirect.Chance)
            .ThenBy(redirect => redirect.Monster, StringComparer.Ordinal)
            .DistinctBy(redirect => (redirect.MonsterClass, redirect.DeadClass, redirect.TargetClass))
            .Take(RedirectsShown)
            .Select(redirect => RedirectLine(rules, redirect));
    }

    /// <summary>"The Hound Elite then goes for the Soothsinger if the Bear is dead (35%)." (docs/phase-3-completion-plan.md §3n, N6).</summary>
    public static string RedirectLine(RulesDatabase rules, MonsterRedirect redirect)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(redirect);
        var goes = $"The {ActorNames.OfMonster(rules, redirect.MonsterClass)} then goes for the {Named(rules, redirect.TargetClass, redirect.TargetRole)}";
        var dead = Named(rules, redirect.DeadClass, redirect.DeadRole);
        return redirect.Chance >= SurelyDead
            ? $"{goes} once the {dead} is dead."
            : string.Create(CultureInfo.InvariantCulture, $"{goes} if the {dead} is dead ({redirect.Chance * 100:0}%).");
    }

    private static string Named(RulesDatabase rules, string classId, FigureRole role) => role switch
    {
        FigureRole.Player => ActorNames.OfCharacter(rules, classId),
        FigureRole.HeroSummon => ActorNames.OfSummon(rules, classId),
        _ => ActorNames.OfMonster(rules, classId),
    };

    /// <summary>What each summon or ally the half commands does, one line each.</summary>
    public static IEnumerable<string> CommandedLines(RulesDatabase rules, TurnHalf half)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(half);
        return half.Commanded.Select(summon => $"{Named(rules, summon.SummonClassId, summon.Role)} at {summon.From}: {string.Join(", then ", summon.Steps)}");
    }
}
