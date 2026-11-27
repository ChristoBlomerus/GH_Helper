using System.Collections.Immutable;
using System.Globalization;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Advisor.Summons;

/// <summary>
/// Your summons' turns, which come before yours (docs/phase-3-plan.md §3j, A6). Each that has a turn to come is played by the monsters' AI with
/// the sides swapped, in the order the game plays them, which is the order the live line lists them, each on the board the ones before it
/// leave. Your cards are then weighed on the board they leave, and the turn's figures include what they did.
/// </summary>
internal static class OpeningSummons
{
    private const string SelectionPhase = "SelectAbilityCardsOrLongRest";
    private const string AbilityStart = "AbilityStart";

    /// <summary>A target's condition goes on when the plays of the AI that attack it are likelier than not.</summary>
    private const double LikelierThanNot = 0.5;

    /// <summary>Your summons with a turn to come while the cards are chosen: every one of them.</summary>
    public static ImmutableArray<int> BeforeChoice(TurnState state, CommandRules commands)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(commands);
        return [.. Of(state, commands, state.Actor.ClassId)];
    }

    /// <summary>
    /// Your summons with a turn still to come in your turn: none of them once you have started an ability this round, and otherwise each that
    /// was not made this round and has not started one itself. One made this round is one the card choice did not show, except the companion in
    /// the first round, which is on the board from the start of it.
    /// </summary>
    /// <param name="before">The journal's lines before the moment advised.</param>
    public static ImmutableArray<int> BeforeTurn(TurnState state, CommandRules commands, IReadOnlyList<JournalEvent> before, int round)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Waiting(state, commands, state.Actor.ClassId, before, round);
    }

    /// <summary>A character's summons with a turn still to come in this round's turns, as <see cref="BeforeTurn"/> finds yours.</summary>
    internal static ImmutableArray<int> Waiting(TurnState state, CommandRules commands, string owner, IReadOnlyList<JournalEvent> before, int round)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(before);

        var started = StartedAnAbility(before, round);
        if (started.Contains(owner))
            return [];

        var shown = ShownAtChoice(before, round);
        if (shown is not null && round == 1 && commands.Companions.TryGetValue(owner, out var companion))
            shown[companion] = Math.Max(1, shown.GetValueOrDefault(companion));

        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var waiting = ImmutableArray.CreateBuilder<int>();
        foreach (var index in Of(state, commands, owner))
        {
            // Two of one class are told apart by their order: the ones made later are listed after.
            var classId = state.Live.Figures[index].ClassId;
            seen[classId] = seen.GetValueOrDefault(classId) + 1;
            if (!started.Contains(classId) && (shown is null || seen[classId] <= shown.GetValueOrDefault(classId)))
                waiting.Add(index);
        }
        return waiting.ToImmutable();
    }

    /// <summary>The state after the turns of the summons at <paramref name="summons"/>, still the acting character's turn.</summary>
    public static TurnState Play(TurnState state, ImmutableArray<int> summons, CommandRules commands, ImmutableArray<DeckGroup> deck, GreedyTurn.ExposureCache exposure)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(exposure);

        // The live line lists the players, then the summons, then the monsters, and only a monster leaves the board, so each keeps its place.
        var character = state.ActorIndex;
        var current = state;
        foreach (var index in summons)
            current = TurnOf(current.WithLive(current.Live, index), commands, deck, exposure);
        return current.WithLive(current.Live, character);
    }

    /// <summary>
    /// What the AI's plays of a summon's move and attack come to: each of them counts the same, so each target counts for its share of them, and
    /// the summon ends where most of them leave it (the lowest hex when they are split).
    /// </summary>
    /// <param name="summonState">The board with the summon acting.</param>
    public static PlayValue Weigh(TurnState summonState, ImmutableArray<SummonOption> options, CardEffect? attack, ImmutableArray<DeckGroup> deck)
    {
        var summon = summonState.ActorIndex;
        var end = options
            .SelectMany(option => option.Ends.Distinct())
            .GroupBy(hex => hex)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .Select(group => (int?)group.Key)
            .FirstOrDefault() ?? summonState.ActorHex;
        if (options.IsEmpty)
            return new PlayValue([], [], [], end, []) { Attacker = summon };

        var share = 1.0 / options.Length;
        var played = options.Select(option => Attacking(summonState, option, attack, deck)).ToList();
        var hits = played
            .SelectMany(value => value.Hits)
            .GroupBy(hit => hit.Figure)
            .OrderBy(group => group.Key)
            .Select(group => new AttackHit(group.Key, group.Sum(hit => hit.Damage) * share, group.Sum(hit => hit.KillChance) * share)
            {
                RetaliateTaken = group.Sum(hit => hit.RetaliateTaken) * share,
            })
            .ToImmutableArray();

        double AttackedBy(int target) => options.Count(option => option.Targets.Contains(target)) * share;

        return new PlayValue(hits, [], [], end, [])
        {
            Attacker = summon,
            RetaliateTaken = played.Sum(value => value.RetaliateTaken) * share,
            Wear = played.Any(value => value.Wear is not null)
                ? SummonWear.Mixed(played.Select(value => (value.Wear ?? summonState.WearOf(summon), share)))
                : null,
            Inflicted = [.. played.SelectMany(value => value.Inflicted).Distinct().Where(put => AttackedBy(put.Figure) > LikelierThanNot)],
        };
    }

    private static PlayValue Attacking(TurnState summonState, SummonOption option, CardEffect? attack, ImmutableArray<DeckGroup> deck)
    {
        if (attack is null || option.AttackFrom < 0 || option.Targets.IsEmpty)
            return new PlayValue([], [], [], summonState.ActorHex, []) { Attacker = summonState.ActorIndex };

        var step = new TargetStep(attack.Type, attack.Amount, option.Targets) { Inflicts = CardConditions.RidersOf(attack) };
        return PlayValues.Of(summonState.MovedTo(option.AttackFrom), [attack], new Play([step], option.AttackFrom), deck);
    }

    private static IEnumerable<int> Of(TurnState state, CommandRules commands, string character) =>
        Enumerable.Range(0, state.Live.Figures.Length)
            .Where(index => state.Live.Figures[index] is { Role: FigureRole.HeroSummon } summon
                && commands.Summons.ContainsKey(summon.ClassId)
                && commands.Owners.TryGetValue(summon.ClassId, out var owner)
                && owner == character);

    /// <summary>
    /// The characters and summons that have started an ability this round. Only the round's own events at the end of the journal are read: a
    /// whole journal can hold more than one scenario, and an earlier one's round of the same number is not this one.
    /// </summary>
    private static HashSet<string> StartedAnAbility(IReadOnlyList<JournalEvent> before, int round) =>
    [
        .. before
            .Where(entry => entry.Kind == JournalKind.Event && entry.Round >= 1)
            .Reverse()
            .TakeWhile(entry => entry.Round == round)
            .Where(entry => entry.Str("AbilitySubType") == AbilityStart && entry.Str("ActorType") is "Player" or "HeroSummon")
            .Select(entry => entry.Str("ActorClassID"))
            .OfType<string>(),
    ];

    /// <summary>How many summons of each class this round's card choice showed; null when the journal has no line of it.</summary>
    private static Dictionary<string, int>? ShownAtChoice(IReadOnlyList<JournalEvent> before, int round)
    {
        var atChoice = before.LastOrDefault(entry => entry.Kind == JournalKind.Live && entry.Phase == SelectionPhase && entry.Round == round);
        return atChoice is null
            ? null
            : LiveBoard.From(atChoice).Figures
                .Where(figure => figure.Role == FigureRole.HeroSummon)
                .GroupBy(figure => figure.ClassId)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
    }

    /// <summary>One summon's turn, as the game gives it: a Wound first, then nothing when it is stunned or asleep, its move and attack, then its special abilities.</summary>
    internal static TurnState TurnOf(TurnState summonState, CommandRules commands, ImmutableArray<DeckGroup> deck, GreedyTurn.ExposureCache exposure)
    {
        var index = summonState.ActorIndex;
        var summon = summonState.Actor;
        var from = TileText(summonState, summonState.ActorHex);

        if (summon.Has("Wound") && summon.Health > 0)
        {
            if (summon.Health == 1)
            {
                var dies = new CommandedPlay(summon.ClassId, from, new Play([], summonState.ActorHex), new PlayValue([], [], [], summonState.ActorHex, []) { Attacker = index }, ["dies of its Wound before it acts"]);
                return summonState.WithWear(index, SummonWear.Gone).WithOpening(dies, summonState.OpeningShields);
            }
            var hurt = summonState.Live with { Figures = summonState.Live.Figures.SetItem(index, summon with { Health = summon.Health - 1 }) };
            summonState = summonState.WithLive(hurt, index);
        }
        if (summon.Has("Stun") || summon.Has("Sleep"))
            return summonState;

        var turn = SummonTurn.Of(commands.Summons[summon.ClassId]);
        // A song on the board lets it move and reach further. The AI is given what the songs leave; the pricing takes the printed attack
        // and adds the songs itself, as for every play.
        var bonus = summonState.Songs.BonusFor(summon.ClassId);
        var move = summon.Has("Immobilize") || turn.Move == 0 ? 0 : turn.Move + bonus.Move;
        var reaching = turn.Attack is { } printed ? LegalPlays.Boosted(printed, bonus) : null;
        var options = SummonAi.Options(summonState, move, turn.Flying, reaching, summonState.Initiative, OwnerOf(summonState, commands));
        if (summon.Has("Disarm"))
            options = [.. options.Select(option => option with { Targets = [] })];
        var value = Weigh(summonState, options, turn.Attack, deck) with
        {
            Unpriced = [.. turn.NotCounted.Select(left => $"{summonState.NameOf(index)}'s {left}")],
        };
        var steps = StepsOf(summonState, value, returns: options.Any(option => option.Returns));
        var after = HypotheticalBoard.NextBeforeYours(summonState, value);
        var shields = summonState.OpeningShields;

        if (!turn.Specials.IsEmpty)
        {
            var (play, special) = GreedyTurn.BestPlay(after, turn.Specials, deck, exposure, shields, hurry: () => true);
            steps = [.. steps, .. GreedyTurn.Describe(after, play, special).Select(step => $"then {step}")];
            shields = GreedyTurn.Shielded(shields, after, special);
            after = HypotheticalBoard.NextBeforeYours(after, special);
            value = Together(value, special);
        }
        var opening = new CommandedPlay(summon.ClassId, from, new Play([], value.EndHex), value, steps);
        return after.WithOpening(opening, shields);
    }

    /// <summary>The move and attack with the special abilities that follow them, as one play of the summon's.</summary>
    private static PlayValue Together(PlayValue turn, PlayValue specials) => turn with
    {
        Hits = turn.Hits.AddRange(specials.Hits),
        Heals = turn.Heals.AddRange(specials.Heals),
        Shields = turn.Shields.AddRange(specials.Shields),
        Unpriced = [.. turn.Unpriced.Union(specials.Unpriced)],
        RetaliateTaken = turn.RetaliateTaken + specials.RetaliateTaken,
        Cleansed = [.. turn.Cleansed.Union(specials.Cleansed)],
        Inflicted = turn.Inflicted.AddRange(specials.Inflicted),
        Wear = specials.Wear ?? turn.Wear,
    };

    /// <summary>The place among the figures of the character whose summon is acting; null when they are not on the board.</summary>
    private static int? OwnerOf(TurnState summonState, CommandRules commands)
    {
        if (!commands.Owners.TryGetValue(summonState.Actor.ClassId, out var owner))
            return null;
        for (var index = 0; index < summonState.Live.Figures.Length; index++)
        {
            if (summonState.Live.Figures[index] is { Role: FigureRole.Player } player && player.ClassId == owner)
                return index;
        }
        return null;
    }

    /// <summary>What the summon does, in words that follow "Your Bear acts first:".</summary>
    private static ImmutableArray<string> StepsOf(TurnState summonState, PlayValue value, bool returns)
    {
        var steps = ImmutableArray.CreateBuilder<string>();
        if (value.EndHex != summonState.ActorHex)
        {
            var to = TileText(summonState, value.EndHex);
            // The game asks before it moves a summon back, so the player is told how to refuse.
            steps.Add(returns ? $"has nothing to attack, so it comes back to you at {to} (skip its move to keep it where it is)" : $"moves to {to}");
        }
        if (!value.Hits.IsEmpty)
        {
            var targets = value.Hits.Select(hit => $"the {summonState.NameOf(hit.Figure)} at {TileText(summonState, summonState.HexOf(hit.Figure))}{KillText(hit.KillChance)}");
            steps.Add($"attacks {string.Join(", or ", targets)}");
        }
        if (Shown.Of(value.RetaliateTaken) > 0)
            steps.Add($"takes {Shown.Text(Shown.Of(value.RetaliateTaken))} from retaliate");
        if (steps.Count == 0)
            steps.Add("stays where it is");
        return steps.ToImmutable();
    }

    private static string KillText(double chance)
    {
        var percent = Shown.Percent(chance);
        return percent switch
        {
            <= 0 => "",
            >= 100 => ", killing it",
            _ => $", killing it {percent.ToString(CultureInfo.InvariantCulture)}% of the time",
        };
    }

    private static string TileText(TurnState state, int hex)
    {
        var (x, y) = state.Board.TileOf(hex);
        return string.Create(CultureInfo.InvariantCulture, $"({x},{y})");
    }
}
