using System.Collections.Concurrent;
using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Advisor.Playout;

/// <summary>
/// A round played figure by figure in the game's order (<see cref="TurnOrder"/>), each on the board the ones before it leave
/// (docs/phase-3-party-plan.md §3u). A character's turn is the one <see cref="TurnSearch"/> picks for its two cards, its summons just before
/// it; the monsters of one deck play their card through the ordered forecast. Expected damage moves the board, unless dice are given: then the
/// kills and the monsters' draws are rolled. It is safe to play from several threads.
/// </summary>
/// <remarks>
/// Not carried from one turn to the next: a retaliate of yours takes no health off a monster on the board (it counts in the value), and a
/// monster's conditions on your figures are not put on them, since the forecast does not model them.
/// </remarks>
internal sealed class RoundPlayout
{
    /// <summary>The card of a class that has acted and drew none the playout knows of, which keeps it out of the forecast.</summary>
    private const int NoCard = -1;

    private const int LongRestHeal = 2;
    private const string Sleep = "Sleep";

    /// <summary>The conditions that stop or hinder a monster for the next turn it has, and go when that turn ends.</summary>
    private static readonly ImmutableHashSet<string> EndingWithATurn =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "Stun", "Disarm", "Immobilize", "Muddle");

    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty.WithComparers(StringComparer.Ordinal);

    private readonly PlayoutRound _round;
    private readonly TimeSpan _budget;
    private readonly BoardMap _map;
    private readonly CommandRules _commands;
    private readonly MonsterDeckTracker _decks;
    private readonly Func<LiveBoard, MonsterReply> _nextReply;
    private readonly TurnSearcher _search;

    /// <summary>The monsters' reply for each set of classes that have had their turn: every playout of one round asks the same ones again.</summary>
    private readonly ConcurrentDictionary<string, Lazy<Func<LiveBoard, MonsterReply>>> _replies = new(StringComparer.Ordinal);

    /// <param name="turnBudget">The time one character's turn may take to search.</param>
    /// <param name="search">Finds a character's turns; <see cref="TurnSearch"/>'s when left out.</param>
    public RoundPlayout(PlayoutRound round, TimeSpan turnBudget, TurnSearcher? search = null)
    {
        ArgumentNullException.ThrowIfNull(round);
        _round = round;
        _budget = turnBudget;
        _search = search
            ?? ((start, first, second, deck, reply, budget, commands) => TurnSearch.RankWithin(start, first, second, deck, reply, budget, commands));
        _commands = CommandRules.From(round.Rules);
        _decks = MonsterDeckTracker.From(round.Rules, round.Before, round.Round);
        _map = PlacedTraps.Complete(round.Map, round.Before, round.Rules);
        _nextReply = TurnAdvisor.RoundReply(round.Rules, _map, round.Before, round.Round);
    }

    /// <summary>The monsters' decks as the round finds them, which a card choice's draws come from.</summary>
    public MonsterDraws Draws() => MonsterDraws.From(_round.Rules, _decks, _round.Board);

    /// <param name="choices">What each character does, by class id; one with none (an ally's, in co-op) acts at 99 with no ability.</param>
    /// <param name="cards">The card each monster class plays, by class id; a class with none does not act.</param>
    /// <param name="pick">Which of a character's ranked turns it takes; the best when left out, or when it says none.</param>
    /// <param name="dice">Rolls the kills and the monsters' draws; expected damage moves the board when left out.</param>
    /// <param name="from">Picks the round up at this character's turn instead of at its start; the board is the one that turn finds.</param>
    public PlayoutResult Play(
        IReadOnlyDictionary<string, RoundChoice> choices,
        IReadOnlyDictionary<string, int> cards,
        Func<string, RankedTurns, TurnOption?>? pick = null,
        Random? dice = null,
        PlayoutStart? from = null)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(cards);

        var board = SetUp(choices, cards, from);
        var carry = new Carried(board, SongBoard.From(_round.Rules, _round.Players, _commands.Owners, () => SongPricing.MuddledRatios(_nextReply, board)));
        var turns = ImmutableArray.CreateBuilder<PlayoutTurn>();
        var chosen = ImmutableDictionary.CreateBuilder<string, TurnOption>(StringComparer.Ordinal);

        var waiting = from is not null;
        foreach (var group in Groups(board, choices, cards, from))
        {
            var first = group[0];
            if (waiting && (first.Role != FigureRole.Player || first.ClassId != from!.ClassId))
            {
                if (first.Role == FigureRole.Monster)
                    HasActed(carry, group, cards);
                continue;
            }
            if (waiting)
            {
                waiting = false;
                turns.Add(new PlayoutTurn(first.ClassId, first.Role, carry.Board));
                if (Apply(carry, from!.Turn, carry.Casualties, dice))
                    chosen[first.ClassId] = from.Turn;
                continue;
            }
            if (first.Role == FigureRole.Monster)
            {
                turns.Add(new PlayoutTurn(first.ClassId, first.Role, carry.Board));
                Monsters(carry, DeckOf(first.ClassId), group, cards, dice);
            }
            else if (first.Role == FigureRole.HeroSummon)
            {
                // It acts just before its owner, within the owner's turn.
                turns.Add(new PlayoutTurn(first.ClassId, first.Role, carry.Board));
            }
            else
            {
                turns.Add(new PlayoutTurn(first.ClassId, first.Role, carry.Board));
                if (Character(carry, first, choices.GetValueOrDefault(first.ClassId), pick, dice) is { } turn)
                    chosen[first.ClassId] = turn;
            }
        }

        NextRound(carry);
        return new PlayoutResult(carry.Value, turns.ToImmutable(), carry.Board)
        {
            Taken = carry.Taken.ToImmutableDictionary(StringComparer.Ordinal),
            Chosen = chosen.ToImmutable(),
            Applied = carry.Applied,
            Songs = carry.Songs.Up,
        };
    }

    /// <summary>The board with what each character chose and each monster drew on it.</summary>
    private LiveBoard SetUp(IReadOnlyDictionary<string, RoundChoice> choices, IReadOnlyDictionary<string, int> cards, PlayoutStart? from) =>
        _round.Board with
        {
            Figures =
            [
                .. _round.Board.Figures.Select(figure => figure.Role switch
                {
                    FigureRole.Player when figure.ClassId != from?.ClassId && choices.TryGetValue(figure.ClassId, out var choice) => figure with
                    {
                        CardsPlayed = choice.Rests ? [] : [choice.Lead!.Id, choice.Other!.Id],
                        LongResting = choice.Rests,
                    },
                    // Picked up mid-round, a figure with no choice keeps what the board shows: it has had its turn.
                    FigureRole.Player => from is null ? figure with { CardsPlayed = [], LongResting = false } : figure,
                    FigureRole.Monster => figure with { Card = cards.TryGetValue(figure.ClassId, out var card) ? card : null },
                    _ => figure,
                }),
            ],
        };

    /// <summary>The turns in order; the monsters of one deck that follow one another are one group, since nothing comes between them.</summary>
    private ImmutableArray<ImmutableArray<BoardFigure>> Groups(
        LiveBoard board,
        IReadOnlyDictionary<string, RoundChoice> choices,
        IReadOnlyDictionary<string, int> cards,
        PlayoutStart? from)
    {
        var rules = _round.Rules;
        var order = TurnOrder.Of(
            board,
            figure => figure.Role == FigureRole.Player
                ? figure.ClassId == from?.ClassId ? from.Initiative
                    : choices.TryGetValue(figure.ClassId, out var choice) ? choice.Initiative : RestOption.LongRestInitiative
                : cards.TryGetValue(figure.ClassId, out var card) && rules.MonsterCards.TryGetValue(card, out var drawn) ? drawn.Initiative : null,
            figure => choices.TryGetValue(figure.ClassId, out var choice) && choice.Other is { } other ? other.Initiative : RestOption.LongRestInitiative,
            figure => _commands.Owners.GetValueOrDefault(figure.ClassId));

        var groups = ImmutableArray.CreateBuilder<ImmutableArray<BoardFigure>>();
        var group = new List<BoardFigure>();
        foreach (var figure in order.Select(index => board.Figures[index]))
        {
            if (group.Count > 0 && !(figure.Role == FigureRole.Monster && group[0].Role == FigureRole.Monster && DeckOf(figure.ClassId) == DeckOf(group[0].ClassId)))
            {
                groups.Add([.. group]);
                group.Clear();
            }
            group.Add(figure);
        }
        if (group.Count > 0)
            groups.Add([.. group]);
        return groups.ToImmutable();
    }

    private string DeckOf(string classId) =>
        _round.Rules.Monsters.TryGetValue(classId, out var monster) ? monster.NonEliteVariantId ?? monster.Id : classId;

    private Func<LiveBoard, MonsterReply> ReplyWith(IReadOnlyDictionary<string, int> drawn) =>
        _replies.GetOrAdd(
            string.Join(',', drawn.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}:{pair.Value}")),
            _ => new Lazy<Func<LiveBoard, MonsterReply>>(() => TurnAdvisor.ReplyFrom(_round.Rules, _map, _decks.WithDrawn(drawn)))).Value;

    /// <summary>The turn question of the character at <paramref name="index"/> on the board carried, with what the turns before it left.</summary>
    private TurnState State(
        Carried carry,
        int index,
        Func<LiveBoard, MonsterReply> reply,
        int? initiative,
        StaminaPrice? stamina = null,
        Func<LiveBoard, MonsterReply>? nextRound = null)
    {
        var state = TurnState.For(_map, carry.Board, index);
        state = TurnAdvisor.WithLasting(
            state, _round.Rules, _round.Players, _commands, reply, nextRound, _round.Before, _round.Round, stamina: stamina, initiative: initiative);
        return state
            .WithSongs(carry.Songs)
            .WithGuards(carry.Guards)
            .WithCasualties(carry.Casualties)
            .WithApplied(carry.Applied)
            .WithOpeningShields(carry.Shields)
            .WithActed(carry.Acted);
    }

    private TurnOption? Character(
        Carried carry,
        BoardFigure who,
        RoundChoice? choice,
        Func<string, RankedTurns, TurnOption?>? pick,
        Random? dice)
    {
        var index = IndexOf(carry.Board, who.Id);
        // A Wound takes 1 health at the start of its turn; the forecast of an estimate leaves that out.
        if (index >= 0 && _round.World is not null && carry.Board.Figures[index].Has(CardConditions.Wound))
        {
            Hurt(carry, carry.Board.Figures[index], 1);
            index = IndexOf(carry.Board, who.Id);
        }
        if (index < 0 || choice is null)
            return null;

        var reply = ReplyWith(carry.Drawn);
        if (choice.Rests)
        {
            var resting = State(carry, index, reply, initiative: null);
            var heal = PlayValues.Healed(resting, [resting.ActorIndex], LongRestHeal);
            var rested = HypotheticalBoard.Next(resting, heal);
            carry.Value += heal.Heals.Sum(gain => gain.Amount * gain.Share);
            Take(carry, rested, rested.OpeningShields);
            return null;
        }

        var deck = TurnAdvisor.DeckOf(_round.Rules, _round.Players, who.ClassId);
        var stamina = choice.Stamina
            ?? (_round.Players.FirstOrDefault(player => player.ClassId == who.ClassId) is { } mine
                ? ScenarioPace.For(_round.Rules, _round.Before, mine, _round.Round, _round.Choosing)
                : StaminaPrice.Free);
        // A round that is only estimated counts the next one apart, for the whole party at once; a played one is chosen as turn advice chooses.
        var start = State(carry, index, reply, choice.Initiative, stamina, _round.World is null ? null : _nextReply);
        start = OpeningSummons.Play(start, OpeningSummons.BeforeChoice(start, _commands), _commands, deck, new GreedyTurn.ExposureCache(reply));
        var ranked = _search(start, choice.Lead!, choice.Other!, deck, reply, _budget, _commands);

        var best = pick?.Invoke(who.ClassId, ranked) ?? ranked.Options.FirstOrDefault();
        if (best is null || !Apply(carry, best, start.Casualties, dice))
            return null;
        if (_round.World is not null)
            Follow(carry, who, best, dice);
        return best;
    }

    /// <summary>What a turn does in a played round beyond what it leaves in an estimate: its summons arrive, and the retaliates it drew hurt.</summary>
    private void Follow(Carried carry, BoardFigure who, TurnOption turn, Random? dice)
    {
        foreach (var summon in turn.Halves.SelectMany(half => half.Value.Summoned))
            Place(carry, summon, who.Id);

        var retaliate = turn.Halves.Sum(half => half.Value.RetaliateTaken);
        var index = IndexOf(carry.Board, who.Id);
        if (retaliate > 0 && index >= 0)
            Hurt(carry, carry.Board.Figures[index], dice is null ? retaliate : Rounded(retaliate, dice));
    }

    /// <summary>Puts a summon on the board where it was placed, or beside its owner when the owner has moved onto that hex since.</summary>
    private void Place(Carried carry, BoardFigure summon, string ownerId)
    {
        var board = carry.Board;
        var (x, y) = (summon.X, summon.Y);
        if (board.Figures.Any(other => other.X == x && other.Y == y))
        {
            var index = IndexOf(board, ownerId);
            var grid = BoardGrid.From(_map, board.Figures.Select(figure => (figure.X, figure.Y)));
            if (index < 0 || Companions.FreeHexBeside(grid, grid.ToHexGrid(), board, board.Figures[index]) is not { } hex)
                return;
            (x, y) = grid.TileOf(hex);
        }

        var party = board.Figures.TakeWhile(figure => figure.Role != FigureRole.Monster).Count();
        // Its own id: a summon that has since moved away from this hex may carry the one the hex would give.
        var placed = summon with { X = x, Y = y, Id = $"{summon.ClassId}@{x},{y}~{_round.Round}" };
        carry.Board = board with { Figures = board.Figures.Insert(party, placed) };
    }

    /// <summary>Carries what a turn leaves into the turns after it and counts what it is worth; false for one that does not say what it leaves.</summary>
    /// <param name="before">The kills the turns before may have made, which this turn's are rolled on top of.</param>
    private bool Apply(Carried carry, TurnOption turn, ImmutableDictionary<string, Casualty> before, Random? dice)
    {
        if (turn.End is not { } left)
            return false;

        // The turn's own prices: it, weighed with nothing coming, since the monsters' turns take their damage off as they come.
        var (end, shields) = left;
        carry.Value += GreedyTurn.Finish(turn.Halves, end.WithAhead(RoundAhead.None), shields, new GreedyTurn.ExposureCache(Nothing), _commands).Score;
        Take(carry, end, shields);
        if (dice is not null)
            RollKills(carry, before, dice);
        return true;
    }

    private static MonsterReply Nothing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>Keeps what a character's turn leaves for the turns after it.</summary>
    private static void Take(Carried carry, TurnState end, ImmutableDictionary<string, double> shields)
    {
        var before = carry.Board;
        carry.Board = end.Live with { Elements = end.Live.Elements.EndTurn() };
        foreach (var figure in carry.Board.Figures.Where(figure => figure.Role != FigureRole.Monster))
        {
            // What the turn healed or cost a figure comes on top of what the monsters have taken off it so far.
            var was = before.Figures.FirstOrDefault(other => other.Id == figure.Id);
            if (was is not null && carry.Health.TryGetValue(figure.Id, out var health))
                carry.Health[figure.Id] = health + figure.Health - was.Health;
        }
        carry.Casualties = end.Casualties;
        carry.Songs = end.Songs;
        carry.Guards = end.Guards;
        carry.Applied = end.Applied;
        carry.Shields = shields;
    }

    /// <summary>The turn of the monsters of one deck: what they take off the party, where they go, and the elements they use and make.</summary>
    private void Monsters(Carried carry, string deck, ImmutableArray<BoardFigure> group, IReadOnlyDictionary<string, int> cards, Random? dice)
    {
        var dying = Wounds.DieBeforeActing(carry.Board, carry.Applied, carry.Acted);
        if (!dying.IsEmpty)
        {
            carry.Board = carry.Board with { Figures = [.. carry.Board.Figures.Where(figure => !dying.Contains(MonsterReply.KeyOf(figure)) || DeckOf(figure.ClassId) != deck)] };
        }
        if (_round.World is not null)
            Bleed(carry, group);

        var ids = group.Select(figure => figure.Id).ToImmutableHashSet(StringComparer.Ordinal);
        var members = carry.Board.Figures.Where(figure => ids.Contains(figure.Id)).ToImmutableArray();
        var mayBeThere = carry.Casualties.Values.Any(casualty => casualty.OffBoard && ids.Contains(casualty.Standing.Id));
        var host = Enumerable.Range(0, carry.Board.Figures.Length).FirstOrDefault(index => carry.Board.Figures[index].Role == FigureRole.Player, -1);
        if ((members.Length > 0 || mayBeThere) && host >= 0)
        {
            // Every other class counts as drawn, so the forecast plays these monsters alone, on the board as the turns before left it.
            var others = carry.Board.Figures.Concat(carry.Casualties.Values.Select(casualty => casualty.Standing))
                .Where(figure => figure.Role == FigureRole.Monster && DeckOf(figure.ClassId) != deck)
                .Select(figure => figure.ClassId)
                .Distinct(StringComparer.Ordinal)
                .ToDictionary(classId => classId, classId => cards.GetValueOrDefault(classId, NoCard), StringComparer.Ordinal);
            var reply = ReplyWith(others);
            var state = State(carry, host, reply, initiative: null);
            var coming = new GreedyTurn.ExposureCache(reply).ComingAfter(state);
            var taken = SongPricing.TakenByClass(coming, state.Songs, state, carry.Shields).ToList();
            var guards = RoundGuards.Worth(coming, state, state.Guards, carry.Shields);
            var forecast = reply(state.LiveWithCasualties());

            Strike(carry, taken, guards.Prevented, forecast, members, dice);
            carry.Value += guards.Dealt;
            Move(carry, forecast, members, dice);
            UseElements(carry, members, cards);
        }

        HasActed(carry, group, cards);
        // What stops or hinders one of them was for this turn.
        foreach (var key in group.Select(MonsterReply.KeyOf))
        {
            if (carry.Applied.TryGetValue(key, out var put))
                carry.Applied = carry.Applied.SetItem(key, [.. put.Where(condition => !EndingWithATurn.Contains(condition))]);
        }
        if (_round.World is not null)
            ShakeOff(carry, group);
    }

    /// <summary>The 1 health a Wound takes at the start of a monster's turn; one with no more than that has already gone.</summary>
    private static void Bleed(Carried carry, ImmutableArray<BoardFigure> group)
    {
        foreach (var member in group)
        {
            var index = IndexOf(carry.Board, member.Id);
            if (index < 0)
                continue;
            var monster = carry.Board.Figures[index];
            var wounded = monster.Has(CardConditions.Wound)
                || (carry.Applied.TryGetValue(MonsterReply.KeyOf(monster), out var put) && put.Contains(CardConditions.Wound, StringComparer.OrdinalIgnoreCase));
            if (wounded && monster.Health > 1)
                carry.Board = carry.Board with { Figures = carry.Board.Figures.SetItem(index, monster with { Health = monster.Health - 1 }) };
        }
    }

    /// <summary>Takes what goes with a monster's turn off the monsters on the board that have had it.</summary>
    private static void ShakeOff(Carried carry, ImmutableArray<BoardFigure> group)
    {
        foreach (var member in group)
        {
            var index = IndexOf(carry.Board, member.Id);
            if (index < 0)
                continue;
            var monster = carry.Board.Figures[index];
            if (monster.Conditions.Any(MonsterTiming.OffAfterItsTurn.Contains))
            {
                var left = monster with { Conditions = [.. monster.Conditions.Where(condition => !MonsterTiming.OffAfterItsTurn.Contains(condition))] };
                carry.Board = carry.Board with { Figures = carry.Board.Figures.SetItem(index, left) };
            }
        }
    }

    /// <summary>Counts a deck's card as drawn and its monsters as having had their turn.</summary>
    private static void HasActed(Carried carry, ImmutableArray<BoardFigure> group, IReadOnlyDictionary<string, int> cards)
    {
        foreach (var figure in group)
        {
            carry.Drawn[figure.ClassId] = cards.GetValueOrDefault(figure.ClassId, NoCard);
            carry.Acted = carry.Acted.Add(MonsterReply.KeyOf(figure));
        }
    }

    /// <summary>Takes what the monsters do off the party's health: their expected damage, or a draw of each attack when dice are given.</summary>
    private void Strike(Carried carry, List<ClassDamage> taken, double prevented, MonsterReply forecast, ImmutableArray<BoardFigure> members, Random? dice)
    {
        var total = taken.Sum(damage => damage.Taken);
        var kept = total > 0 ? Math.Max(0, total - prevented) / total : 0;
        foreach (var damage in taken)
        {
            var expected = damage.Taken * kept;
            if (dice is null)
                Land(carry, damage.ClassId, expected);
            else
                foreach (var hit in Drawn(carry, damage.ClassId, expected, forecast, members, dice))
                    Land(carry, damage.ClassId, hit);
        }
    }

    /// <summary>Takes a hit off the figures of a class of yours, shared among them when there is more than one.</summary>
    private void Land(Carried carry, string classId, double hit)
    {
        if (hit <= 0)
            return;
        var struck = carry.Board.Figures.Where(figure => figure.ClassId == classId && figure.Role != FigureRole.Monster).ToList();
        if (struck.Count == 0)
            return;
        carry.Value -= hit;
        carry.Taken[classId] = carry.Taken.GetValueOrDefault(classId) + hit;
        foreach (var figure in struck)
            Hurt(carry, figure, hit / struck.Count);
    }

    /// <summary>
    /// Takes <paramref name="damage"/> off a figure of yours. A summon with nothing left goes. A character stays on 1 at the least in an
    /// estimate; in a played round it loses a card instead of the attack, or is exhausted.
    /// </summary>
    private void Hurt(Carried carry, BoardFigure figure, double damage)
    {
        var index = IndexOf(carry.Board, figure.Id);
        if (figure.Health <= 0 || index < 0)
            return;
        var health = carry.Health.GetValueOrDefault(figure.Id, figure.Health) - damage;
        if (health < 0.5 && figure.Role == FigureRole.Player && _round.World is { } world)
        {
            if (!world.Negate(figure.ClassId))
                Exhaust(carry, figure.ClassId);
            return;
        }
        carry.Health[figure.Id] = health;
        if (figure.Role == FigureRole.HeroSummon && health < 0.5)
        {
            carry.Board = carry.Board with { Figures = carry.Board.Figures.RemoveAt(index) };
            return;
        }
        var shown = Math.Max(1, (int)Math.Round(health, MidpointRounding.AwayFromZero));
        carry.Board = carry.Board with { Figures = carry.Board.Figures.SetItem(index, carry.Board.Figures[index] with { Health = shown }) };
    }

    /// <summary>A character out of the scenario leaves the board, its summons with it.</summary>
    private void Exhaust(Carried carry, string classId) =>
        carry.Board = carry.Board with
        {
            Figures = carry.Board.Figures.RemoveAll(figure =>
                (figure.Role == FigureRole.Player && figure.ClassId == classId)
                || (figure.Role == FigureRole.HeroSummon && _commands.Owners.GetValueOrDefault(figure.ClassId) == classId)),
        };

    /// <summary>
    /// A draw of each attack the monsters are expected to make on a class, each made with the chance the forecast gives it: the class takes
    /// what they deal, less the share that shields and songs keep off it. An estimate takes it as one sum, a played round attack by attack,
    /// since each may be met with a card of its own.
    /// </summary>
    private ImmutableArray<double> Drawn(Carried carry, string classId, double expected, MonsterReply forecast, ImmutableArray<BoardFigure> members, Random dice)
    {
        var groups = ThreatForecaster.MonsterModifierGroups(_round.Rules);
        var rolled = new List<double>();
        var raw = 0.0;
        foreach (var monster in members)
        {
            var key = MonsterReply.KeyOf(monster);
            if (forecast.Attacks?.GetValueOrDefault(key)?.GetValueOrDefault(classId) is not { } attacks
                || forecast.ByMonster?.GetValueOrDefault(key)?.GetValueOrDefault(classId) is not { } share)
                continue;

            var count = attacks.Values.Sum();
            raw += share;
            if (count <= 0 || monster.Card is not { } card
                || MonsterActionBuilder.AttackStrength(_round.Rules, monster, card) is not { } strength)
            {
                rolled.Add(share);
                continue;
            }

            // A count of two and a half is two attacks, and a third half the time.
            var times = (int)count + (dice.NextDouble() < count - (int)count ? 1 : 0);
            for (var attack = 0; attack < times; attack++)
                rolled.Add(groups.IsEmpty ? strength : Draw(ModifierDeckOdds.Attack(groups, strength, monster.Advantage).Probabilities, dice));
        }
        if (raw <= 0)
            return [Rounded(expected, dice)];
        return _round.World is null
            ? [Rounded(rolled.Sum() * expected / raw, dice)]
            : [.. rolled.Select(one => Rounded(one * expected / raw, dice))];
    }

    private static int Draw(IReadOnlyDictionary<int, double> distribution, Random dice)
    {
        var roll = dice.NextDouble();
        var sum = 0.0;
        foreach (var (value, chance) in distribution.OrderBy(pair => pair.Key))
        {
            sum += chance;
            if (roll < sum)
                return value;
        }
        return distribution.Keys.Max();
    }

    /// <summary>The whole number below or above, so that over many draws it comes to <paramref name="value"/>.</summary>
    private static double Rounded(double value, Random dice) =>
        Math.Floor(value) + (dice.NextDouble() < value - Math.Floor(value) ? 1 : 0);

    /// <summary>Moves each monster to where its card takes it: the likeliest hex that is free, or a drawn one when dice are given.</summary>
    private static void Move(Carried carry, MonsterReply forecast, ImmutableArray<BoardFigure> members, Random? dice)
    {
        foreach (var member in members)
        {
            var index = IndexOf(carry.Board, member.Id);
            var key = MonsterReply.KeyOf(member);
            if (index < 0 || Stopped(carry, carry.Board.Figures[index])
                || forecast.Cards?.GetValueOrDefault(key) is not { Parts.IsEmpty: false } byCard)
                continue;

            var monster = carry.Board.Figures[index];
            var ends = byCard.Parts[0].Ends
                .OrderByDescending(end => Math.Round(end.Share, 9))
                .ThenBy(end => end.Y)
                .ThenBy(end => end.X)
                .ToList();
            if (ends.Count == 0)
                continue;
            if (dice is not null)
            {
                var roll = dice.NextDouble() * ends.Sum(end => end.Share);
                var sum = 0.0;
                var drawn = ends.FirstOrDefault(end => (sum += end.Share) > roll) ?? ends[^1];
                ends = [drawn, .. ends];
            }

            var free = ends.FirstOrDefault(end => !carry.Board.Figures.Any(other => other.Id != monster.Id && other.X == end.X && other.Y == end.Y));
            if (free is not null)
                carry.Board = carry.Board with { Figures = carry.Board.Figures.SetItem(index, monster with { X = free.X, Y = free.Y }) };
        }
    }

    /// <summary>Whether the monster can't move on the turn it has: stunned, asleep or immobilized, on the board or by the turns before.</summary>
    private static bool Stopped(Carried carry, BoardFigure monster) =>
        new[] { "Stun", Sleep, "Immobilize" }.Any(condition =>
            monster.Has(condition)
            || (carry.Applied.TryGetValue(MonsterReply.KeyOf(monster), out var put) && put.Contains(condition, StringComparer.OrdinalIgnoreCase)));

    /// <summary>The elements the monsters' card takes and makes, when one of them can act.</summary>
    private void UseElements(Carried carry, ImmutableArray<BoardFigure> members, IReadOnlyDictionary<string, int> cards)
    {
        var acting = members.FirstOrDefault(monster => !monster.Has("Stun") && !monster.Has(Sleep));
        if (acting is null || !cards.TryGetValue(acting.ClassId, out var card) || !_round.Rules.MonsterCards.TryGetValue(card, out var drawn))
            return;
        var (_, left) = MonsterBonus.Take(drawn, carry.Board.Elements);
        carry.Board = carry.Board with { Elements = drawn.Infusions.Aggregate(left, (elements, element) => elements.Infuse(element)).EndTurn() };
    }

    /// <summary>Rolls whether each monster the turn may have killed is dead, so that the turns after see one board.</summary>
    private static void RollKills(Carried carry, ImmutableDictionary<string, Casualty> before, Random dice)
    {
        foreach (var (key, casualty) in carry.Casualties.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var was = before.TryGetValue(key, out var old) ? old.Chance : 0.0;
            var dies = was < 1 - 1e-9 && dice.NextDouble() < (casualty.Chance - was) / (1 - was);
            var index = IndexOf(carry.Board, casualty.Standing.Id);
            if (dies && index >= 0)
                carry.Board = carry.Board with { Figures = carry.Board.Figures.RemoveAt(index) };
            else if (!dies && index < 0)
                carry.Board = carry.Board with { Figures = carry.Board.Figures.Add(casualty.Standing) };
        }
        carry.Casualties = carry.Casualties.Clear();
    }

    /// <summary>What the monsters left alive are expected to do next round, with the songs left up taking their part off.</summary>
    private void NextRound(Carried carry)
    {
        carry.Board = carry.Board with { Elements = carry.Board.Elements.EndRound() };
        var host = Enumerable.Range(0, carry.Board.Figures.Length).FirstOrDefault(index => carry.Board.Figures[index].Role == FigureRole.Player, -1);
        if (host < 0 || !carry.Board.Figures.Any(figure => figure.Role == FigureRole.Monster))
            return;

        var state = State(carry, host, _nextReply, initiative: null)
            .WithActed(ImmutableHashSet<string>.Empty)
            .WithOpeningShields(NoShields)
            .WithGuards([]);
        var coming = new GreedyTurn.ExposureCache(_nextReply).ComingAfter(state);
        carry.Value -= SongPricing.Taken(coming, carry.Songs, state, NoShields, nextRound: true);
    }

    private static int IndexOf(LiveBoard board, string id)
    {
        for (var index = 0; index < board.Figures.Length; index++)
        {
            if (board.Figures[index].Id == id)
                return index;
        }
        return -1;
    }

    /// <summary>What one playout carries from turn to turn; each playout has its own.</summary>
    private sealed class Carried(LiveBoard board, SongBoard songs)
    {
        public LiveBoard Board { get; set; } = board;

        public SongBoard Songs { get; set; } = songs;

        public ImmutableDictionary<string, Casualty> Casualties { get; set; } = ImmutableDictionary<string, Casualty>.Empty.WithComparers(StringComparer.Ordinal);

        public ImmutableArray<RoundGuard> Guards { get; set; } = [];

        public ImmutableDictionary<string, ImmutableArray<string>> Applied { get; set; } =
            ImmutableDictionary<string, ImmutableArray<string>>.Empty.WithComparers(StringComparer.Ordinal);

        public ImmutableDictionary<string, double> Shields { get; set; } = NoShields;

        public ImmutableHashSet<string> Acted { get; set; } = ImmutableHashSet<string>.Empty.WithComparer(StringComparer.Ordinal);

        /// <summary>The card of each class that has had its turn.</summary>
        public Dictionary<string, int> Drawn { get; } = new(StringComparer.Ordinal);

        /// <summary>The fraction of health each of your figures has left, by id, once something has taken some of it.</summary>
        public Dictionary<string, double> Health { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, double> Taken { get; } = new(StringComparer.Ordinal);

        public double Value { get; set; }
    }
}
