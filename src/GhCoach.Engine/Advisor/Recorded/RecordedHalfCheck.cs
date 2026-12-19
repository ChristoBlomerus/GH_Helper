using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Advisor.Recorded;

public enum HalfOutcome
{
    /// <summary>One of the legal plays ends where the figure ended and attacks whom it attacked.</summary>
    Agree,

    /// <summary>None does: the rules the plays follow are missing something the game allowed.</summary>
    Disagree,

    /// <summary>The half can't be checked yet; the detail says why.</summary>
    Skipped,
}

/// <param name="Detail">Which half agreed, what the plays missed, or why it was skipped.</param>
public sealed record HalfResult(RecordedHalf Half, HalfOutcome Outcome, string Detail);

public sealed record HalfReport(ImmutableArray<HalfResult> Results)
{
    public int Count(HalfOutcome outcome) => Results.Count(result => result.Outcome == outcome);
}

/// <summary>
/// The golden test of P3-M3 (docs/phase-3-plan.md): for each half the journal recorded, the play the player made must be among the legal
/// plays listed for the board before it. Each figure that acted is checked from its own tile: the character, and each summon it commanded,
/// at the summon's stats. A figure's play matches when it ends on the hex the figure ended on, its attacks hit exactly the monsters that
/// figure damaged, and its heals include everyone it healed. An area attack is compared by whom its pattern can be placed over (turned, not
/// mirrored); an attack the plays don't choose targets for (along a line or a path) is not compared.
/// </summary>
public static class RecordedHalfCheck
{
    private const string DefaultMove = "GUI_DEFAULT_MOVE";
    private const string DefaultAttack = "GUI_DEFAULT_ATTACK";
    private const string PlaySong = "PlaySong";

    /// <summary>Conditions and pushes the game starts as abilities of their own while the export writes them inside the attack they ride on.</summary>
    private static readonly HashSet<string> Riders = new(StringComparer.Ordinal)
    {
        "Poison", "Wound", "Stun", "Immobilize", "Disarm", "Muddle", "Curse", "Bless", "Strengthen", "Invisible", "Regenerate", "Ward",
        "Brittle", "Bane", "Impair", "Push", "Pull",
    };

    public static HalfReport Run(IReadOnlyList<JournalEvent> entries, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return new HalfReport([.. RecordedHalfExtractor.Extract(entries).Select(half => Check(half, rules))]);
    }

    public static HalfResult Check(RecordedHalf half, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(half);
        ArgumentNullException.ThrowIfNull(rules);
        HalfResult Skip(string why) => new(half, HalfOutcome.Skipped, why);

        if (half.Map is null)
            return Skip("no map line before the half");
        if (half.MapChanged)
            return Skip("the board changed during the half (a door opened or an obstacle went)");
        if (half.ItemsUsed > 0)
            return Skip("an item was used, whose effect the card doesn't show");

        var sides = Sides(half, rules);
        if (sides.Count == 0)
            return Skip($"card {half.CardId} is not in the rules");
        var fitting = Fitting(half, sides);
        if (fitting.Count == 0)
        {
            var printed = string.Join("; ", sides.Select(side => $"{side.Label}: {string.Join(", ", side.Types)}"));
            return Skip($"neither half of card {half.CardId} starts {string.Join(", ", half.TypesOf(half.Actor))} ({printed})");
        }

        // A half that fits several sides agrees when one of them does; else the first disagreement says what the plays missed.
        var results = fitting.Select(side => CheckSide(half, side, rules, half.Map)).ToList();
        var disagreement = results.FirstOrDefault(r => r.Outcome == HalfOutcome.Disagree, results[0]);
        var (outcome, detail) = results.FirstOrDefault(r => r.Outcome == HalfOutcome.Agree, disagreement);
        return new HalfResult(half, outcome, detail);
    }

    private sealed record Recorded(int EndHex, ImmutableArray<int> Victims, ImmutableArray<int> Healed);

    /// <summary>One half the player may have played: the abilities the character itself plays, in order (a command whole), and their types.</summary>
    private sealed record Side(string Label, ImmutableArray<CardEffect> Effects, HalfSlot Slot)
    {
        public ImmutableArray<string> Types { get; } = [.. Effects.Select(effect => effect.Type)];
    }

    /// <summary>The default action the game marked, else both halves of the card.</summary>
    private static List<Side> Sides(RecordedHalf half, RulesDatabase rules)
    {
        if (half.DefaultAbility == DefaultMove)
            return [new Side("default move", LegalPlays.DefaultBottom, HalfSlot.Bottom)];
        if (half.DefaultAbility == DefaultAttack)
            return [new Side("default attack", LegalPlays.DefaultTop, HalfSlot.Top)];
        if (!rules.AbilityCards.TryGetValue(half.CardId, out var card))
            return [];
        List<Side> printed =
        [
            new Side($"card {card.Id} top", [.. LegalPlays.PlayedBy(CardEffects.Of(card.Top))], HalfSlot.Top),
            new Side($"card {card.Id} bottom", [.. LegalPlays.PlayedBy(CardEffects.Of(card.Bottom))], HalfSlot.Bottom),
        ];
        if (half.ElementsUsed.IsEmpty)
            return printed;

        // A half that used elements is one of the card's with a consume that takes those; with none that does, it is checked as printed.
        var used = Consuming(half, card.Top, printed[0]).Concat(Consuming(half, card.Bottom, printed[1])).ToList();
        return used.Count > 0 ? used : printed;
    }

    /// <summary>The side with each use of its consumes that takes exactly the elements the half used.</summary>
    private static IEnumerable<Side> Consuming(RecordedHalf half, CardHalf card, Side side) =>
        ElementPlays.Uses(half.Before.Elements, CardEffects.Of(card), card.Consumes)
            .Where(use => use.Elements.Order(StringComparer.Ordinal).SequenceEqual(half.ElementsUsed.Order(StringComparer.Ordinal)))
            .Select(use => new Side($"{side.Label}, using {string.Join(" and ", use.Elements)}", [.. LegalPlays.PlayedBy(use.Effects)], side.Slot));

    /// <summary>
    /// The slot of its card a half was played in, which is what says what the half after it can be: a turn is the top of one card and the
    /// bottom of the other. A default action is told by the game's marker, any other half by the abilities the game started, which fit
    /// one half of the card. Null when the card is not in the rules, when they fit neither half, or when they fit both (two halves that
    /// start the same abilities, such as a command on each).
    /// </summary>
    public static HalfSlot? SlotPlayed(RecordedHalf half, RulesDatabase rules)
    {
        ArgumentNullException.ThrowIfNull(half);
        ArgumentNullException.ThrowIfNull(rules);

        if (half.DefaultAbility == DefaultMove)
            return HalfSlot.Bottom;
        if (half.DefaultAbility == DefaultAttack)
            return HalfSlot.Top;
        if (SongSlot(half, rules) is { } song)
            return song;
        var fitting = Fitting(half, Sides(half, rules));
        var slots = fitting.Select(side => side.Slot).Distinct().ToList();
        if (slots.Count > 1)
            slots = BestFittingSummons(half, fitting, rules).Select(side => side.Slot).Distinct().ToList();
        return slots.Count == 1 ? slots[0] : null;
    }

    /// <summary>
    /// The slot of the song a half played, when it started one: the game starts a song as a PlaySong while the export prints it as the
    /// ability it gives (a shield, a retaliate), but names it so (<c>TPlaySong</c>), and a card has the song on one half only.
    /// </summary>
    private static HalfSlot? SongSlot(RecordedHalf half, RulesDatabase rules)
    {
        if (!half.TypesOf(half.Actor).Contains(PlaySong) || !rules.AbilityCards.TryGetValue(half.CardId, out var card))
            return null;
        bool IsSong(CardEffect effect) => effect.Name.Contains(PlaySong, StringComparison.Ordinal);
        var (top, bottom) = (CardEffects.Of(card.Top).Any(IsSong), CardEffects.Of(card.Bottom).Any(IsSong));
        return top == bottom ? null : top ? HalfSlot.Top : HalfSlot.Bottom;
    }

    /// <summary>Of the halves the character's own abilities fit, those that the summons it commanded fit best: what a command starts is the summon's, so it tells two commands apart.</summary>
    private static List<Side> BestFittingSummons(RecordedHalf half, List<Side> sides, RulesDatabase rules)
    {
        var ranked = sides.Select(side => (Side: side, Fit: SummonsFit(half, side, rules))).ToList();
        var best = ranked.Max(pair => pair.Fit);
        return [.. ranked.Where(pair => pair.Fit == best).Select(pair => pair.Side)];
    }

    /// <summary>
    /// How well the abilities the summons started fit what the side commands them to play: 2 when exactly, 1 when in order (the game starts
    /// a part the export does not print), 0 when not, when nothing was commanded, or when a summon is not the character's (not known).
    /// </summary>
    private static int SummonsFit(RecordedHalf half, Side side, RulesDatabase rules)
    {
        var summons = half.Actors.Skip(1).ToList();
        if (summons.Count == 0 || side.Effects.FirstOrDefault(effect => effect.Type == Command.Type) is not { } command)
            return 0;

        var worst = 2;
        foreach (var summon in summons)
        {
            if (!rules.Summons.TryGetValue(summon, out var stats))
                return 0;
            var printed = Command.For(command, stats).Select(effect => effect.Type).ToImmutableArray();
            var comparable = half.TypesOf(summon).Where(type => printed.Contains(type) || !Riders.Contains(type)).ToImmutableArray();
            var fit = printed.SequenceEqual(comparable) ? 2 : IsInOrder(comparable, printed) ? 1 : 0;
            worst = Math.Min(worst, fit);
        }
        return worst;
    }

    /// <summary>
    /// The halves the character's ability events fit, with the game's own move amounts: those whose abilities are exactly the ones the game
    /// started, else those whose abilities include them in order (an ability the game never started, such as one that needs an element).
    /// A condition the game started on its own is left out when the half does not print it as an ability.
    /// </summary>
    private static List<Side> Fitting(RecordedHalf half, List<Side> sides)
    {
        var started = half.TypesOf(half.Actor);
        ImmutableArray<string> Comparable(Side side) => [.. started.Where(type => side.Types.Contains(type) || !Riders.Contains(type))];

        var exact = sides.Where(side => side.Types.SequenceEqual(Comparable(side))).ToList();
        var fitting = exact.Count > 0 ? exact : sides.Where(side => IsInOrder(Comparable(side), side.Types)).ToList();
        return [.. fitting.Select(side => WithGameMoves(side, MovesOf(half, half.Actor)))];
    }

    private static ImmutableArray<int?> MovesOf(RecordedHalf half, string actor) =>
        [.. half.Abilities.Where(a => a.Actor == actor && a.Type == "Move").Select(a => a.Strength)];

    /// <summary>
    /// Each move at the amount the game used: the printed number does not have the bonuses of songs, elements or active cards, which the turn
    /// search adds (P3-M4). Here the rules of movement are what is tested, so the game's own number is taken, as the monster check does.
    /// </summary>
    private static Side WithGameMoves(Side side, ImmutableArray<int?> strengths)
    {
        var moves = side.Effects.Count(effect => effect.Type == "Move");
        if (moves == 0 || moves != strengths.Length || strengths.Any(s => s is null))
            return side;

        var next = 0;
        var changed = new List<string>();
        var effects = side.Effects.Select(effect =>
        {
            if (effect.Type != "Move")
                return effect;
            var amount = strengths[next++]!.Value;
            if (amount == effect.Amount)
                return effect;
            changed.Add($"move {amount}, printed {effect.Amount}");
            return effect with { Amount = amount };
        }).ToImmutableArray();
        return changed.Count == 0 ? side : new Side($"{side.Label} (the game's {string.Join(", ", changed)})", effects, side.Slot);
    }

    /// <summary>
    /// The character's own play, then the play of each summon it commanded. The figures act one after another, so each is checked on the
    /// board the ones before it left: a hex the first summon moves off is free for the second to end on.
    /// </summary>
    private static (HalfOutcome Outcome, string Detail) CheckSide(RecordedHalf half, Side side, RulesDatabase rules, BoardMap map)
    {
        var own = CheckFigure(half, half.Before, half.Actor, side.Effects, map, side.Label);
        if (own.Outcome != HalfOutcome.Agree)
            return own;

        var board = Moved(half.Before, half.After, half.Actor);
        var summons = half.Actors.Skip(1).ToList();
        foreach (var summon in summons)
        {
            if (side.Effects.FirstOrDefault(effect => effect.Type == Command.Type) is not { } command)
                return (HalfOutcome.Skipped, $"{summon} acted, but {side.Label} commands no summon");
            if (!rules.Summons.TryGetValue(summon, out var stats))
                return (HalfOutcome.Skipped, $"{summon} acted on {half.Actor}'s card without being its summon (an ally given an action), which is not checked yet");
            var played = WithGameMoves(new Side($"{side.Label}, {summon}", Command.For(command, stats), side.Slot), MovesOf(half, summon));
            var result = CheckFigure(half, board, summon, played.Effects, map, played.Label);
            if (result.Outcome != HalfOutcome.Agree)
                return result;
            board = Moved(board, half.After, summon);
        }
        return (HalfOutcome.Agree, summons.Count == 0 ? side.Label : $"{side.Label}, commanding {string.Join(" and ", summons)}");
    }

    /// <summary>The board with the figure on the hex it ended the half on; as it is when the figure is not alone of its class on both lines.</summary>
    private static LiveBoard Moved(LiveBoard board, LiveBoard after, string classId)
    {
        var at = UniqueIndex(board, classId);
        var landed = UniqueIndex(after, classId);
        if (at < 0 || landed < 0)
            return board;
        var figure = board.Figures[at] with { X = after.Figures[landed].X, Y = after.Figures[landed].Y };
        return board with { Figures = board.Figures.SetItem(at, figure) };
    }

    /// <param name="board">The board the figure plays on: the one before the half, with the figures that acted before it already where they ended.</param>
    private static (HalfOutcome Outcome, string Detail) CheckFigure(RecordedHalf half, LiveBoard board, string figure, ImmutableArray<CardEffect> effects, BoardMap map, string label)
    {
        var actor = UniqueIndex(board, figure);
        var landed = UniqueIndex(half.After, figure);
        if (actor < 0 || landed < 0)
            return (HalfOutcome.Skipped, $"{figure} is not alone of its class in the live lines");
        var victims = half.Victims.Where(v => v.Attacker == figure).Select(victim => IndexOfVictim(board, victim)).ToImmutableArray();
        if (victims.Contains(-1))
            return (HalfOutcome.Skipped, "a monster it hit can't be told apart in the live line before the half");
        var healed = half.Healed.Where(h => h.Healer == figure).Select(h => UniqueIndex(board, h.ClassId)).ToImmutableArray();
        if (healed.Contains(-1))
            return (HalfOutcome.Skipped, "a figure it healed is not alone of its class in the live line");

        var state = TurnState.For(map, board, actor);
        var end = state.Board.HexOf(half.After.Figures[landed].X, half.After.Figures[landed].Y);
        var recorded = new Recorded(end, [.. victims.Order()], healed);
        var plays = LegalPlays.Of(state, effects);
        return plays.Any(play => Matches(play, recorded))
            ? (HalfOutcome.Agree, label)
            : (HalfOutcome.Disagree, Explain(state, label, plays, recorded));
    }

    private static bool IsInOrder(ImmutableArray<string> started, ImmutableArray<string> printed)
    {
        var at = 0;
        foreach (var type in started)
        {
            while (at < printed.Length && printed[at] != type)
                at++;
            if (at == printed.Length)
                return false;
            at++;
        }
        return true;
    }

    private static bool Matches(Play play, Recorded recorded)
    {
        if (play.EndHex != recorded.EndHex)
            return false;
        var attacks = play.Steps.Where(step => step.Type == "Attack").ToList();
        var comparesAttacks = attacks.Count > 0 && attacks.All(step => step is TargetStep);
        if (comparesAttacks && !TargetsOf(play, "Attack").SequenceEqual(recorded.Victims))
            return false;
        return recorded.Healed.All(TargetsOf(play, "Heal").Contains);
    }

    private static ImmutableArray<int> TargetsOf(Play play, string type) =>
        [.. play.Steps.OfType<TargetStep>().Where(step => step.Type == type).SelectMany(step => step.Targets).Distinct().Order()];

    private static string Explain(TurnState state, string label, ImmutableArray<Play> plays, Recorded recorded)
    {
        var start = state.Board.TileOf(state.ActorHex);
        var end = state.Board.TileOf(recorded.EndHex);
        var fromThere = plays.Where(play => play.EndHex == recorded.EndHex).ToList();
        if (fromThere.Count == 0)
        {
            return $"{label}: ends on {end} from {start}, which none of its {plays.Length} plays reaches "
                + $"(they end on {plays.Select(p => p.EndHex).Distinct().Count()} hexes)";
        }
        var hit = fromThere.Select(play => string.Join("+", TargetsOf(play, "Attack").Select(f => Name(state, f)))).Distinct();
        return $"{label}: ends on {end} from {start}, but no play from there attacks "
            + $"[{string.Join("+", recorded.Victims.Select(f => Name(state, f)))}] or heals [{string.Join("+", recorded.Healed.Select(f => Name(state, f)))}]; "
            + $"from there they attack {string.Join(" | ", hit.Select(h => h.Length == 0 ? "nobody" : h))}";
    }

    private static string Name(TurnState state, int figure)
    {
        var f = state.Live.Figures[figure];
        return $"{f.ClassId}({f.X},{f.Y})";
    }

    private static int UniqueIndex(LiveBoard board, string classId)
    {
        var found = -1;
        for (var i = 0; i < board.Figures.Length; i++)
        {
            if (board.Figures[i].ClassId != classId || board.Figures[i].Role == FigureRole.Monster)
                continue;
            if (found >= 0)
                return -1;
            found = i;
        }
        return found;
    }

    /// <summary>The monster with the victim's game id; without ids, the only monster of its class, or the only one of its class at its health.</summary>
    private static int IndexOfVictim(LiveBoard board, RecordedVictim victim)
    {
        var monsters = board.Figures.Select((figure, index) => (Figure: figure, Index: index)).Where(pair => pair.Figure.Role == FigureRole.Monster).ToList();
        if (victim.Guid.Length > 0 && monsters.Where(m => m.Figure.Guid == victim.Guid).ToList() is { Count: 1 } named)
            return named[0].Index;

        var ofClass = monsters.Where(m => m.Figure.ClassId == victim.ClassId).ToList();
        if (ofClass.Count == 1)
            return ofClass[0].Index;
        return ofClass.Where(m => m.Figure.Health == victim.HealthBefore).ToList() is { Count: 1 } atHealth ? atHealth[0].Index : -1;
    }
}
