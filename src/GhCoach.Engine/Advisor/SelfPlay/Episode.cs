using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.Playout;
using GhCoach.Engine.Advisor.Rests;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Advisor.SelfPlay;

/// <summary>How one episode came out.</summary>
/// <param name="Rounds">Rounds played.</param>
/// <param name="Health">The health the characters still in it have left, in all.</param>
/// <param name="Cards">The cards they have left in hand and discard, in all.</param>
/// <param name="Exhausted">The characters exhausted.</param>
public sealed record EpisodeResult(bool Won, int Rounds, int Health, int Cards, int Exhausted, TimeSpan Time);

/// <summary>
/// A room played from its start to its end by one player (docs/phase-3-party-plan.md §3x, decisions 1 to 3). Doors stay shut: it is won when
/// every enemy on the board is dead, and lost when every character is exhausted or after <see cref="MostRounds"/> rounds. Each round the
/// player chooses, the monsters draw from decks shuffled by the seed, and the round is played forward figure by figure (§3u) with its dice.
/// The same seed gives every player the same decks.
/// </summary>
internal sealed class Episode
{
    public const int MostRounds = 15;

    private const int CardsInATurn = 2;
    private const string Choosing = "SelectAbilityCardsOrLongRest";
    private const string Acting = "ActionSelection";
    private const string DrawEventType = "SEventSelfPlayDraw";

    /// <summary>The conditions on a character or a summon that are gone by the next round, its turn having come.</summary>
    private static readonly ImmutableHashSet<string> OffNextRound =
        ImmutableHashSet.Create(StringComparer.OrdinalIgnoreCase, "Stun", "Disarm", "Immobilize", "Muddle", "Strengthen", "Invisible");

    private readonly RulesDatabase _rules;
    private readonly BoardMap _map;
    private readonly int _seed;
    private readonly int _firstRound;
    private readonly CardPiles _piles;
    private readonly MonsterPiles _monsters;
    private readonly ImmutableArray<string> _party;
    private readonly Dictionary<string, LivePlayer> _players;
    private readonly List<JournalEvent> _before;
    private LiveBoard _board;
    private int _round;

    public Episode(RoomStart room, RulesDatabase rules, int seed)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
        _map = room.Map;
        _seed = seed;
        _firstRound = _round = room.Round;
        _before = [.. room.Before];
        _piles = new CardPiles(rules);

        // At round 1 the companion summon is placed once the cards are chosen, so it is on the board for every round of the episode.
        var (board, _) = Companions.At(room.Map, room.Board, room.Round, rules);
        _board = AsFound(board, _round);
        _party = [.. room.Players.Select(player => player.ClassId)];
        _players = room.Players.ToDictionary(
            player => player.ClassId,
            player => CardPiles.With(player, round: []) with { LongResting = false, ShortRested = false },
            StringComparer.Ordinal);
        _monsters = new MonsterPiles(rules, MonsterDraws.From(rules, MonsterDeckTracker.From(rules, _before, _round), _board), _board, seed);
    }

    public int RoundsPlayed => _round - _firstRound;

    public bool Won => !_board.Figures.Any(RoomStart.IsEnemy);

    public bool Over => Won || !_board.Figures.Any(figure => figure.Role == FigureRole.Player) || RoundsPlayed >= MostRounds;

    /// <summary>What a player sees at the card choice of the round to come.</summary>
    public PartyAsk View => new(_map, _board, _round, _rules, [.. _party.Select(classId => _players[classId])], [.. _before]);

    /// <summary>Plays the room to its end.</summary>
    public EpisodeResult Play(ISelfPlayer player, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(player);
        var clock = Stopwatch.StartNew();
        while (!Over)
        {
            cancel.ThrowIfCancellationRequested();
            PlayRound(player);
        }
        var left = _party.Where(OnBoard).Select(classId => _players[classId]).ToList();
        return new EpisodeResult(
            Won, RoundsPlayed, left.Sum(one => one.Health), left.Sum(one => one.HandCount + one.DiscardCount), _party.Length - left.Count, clock.Elapsed);
    }

    /// <summary>Plays one round: the card choice, the monsters' draws, and every figure's turn.</summary>
    public void PlayRound(ISelfPlayer player)
    {
        ExhaustTheSpent();
        if (Over)
            return;

        var picks = Chosen(player);
        var cards = _monsters.Draw(_board);
        var choices = new Dictionary<string, RoundChoice>(StringComparer.Ordinal);
        foreach (var classId in _party.Where(OnBoard))
            choices[classId] = Choose(classId, picks);

        var playout = new RoundPlayout(
            new PlayoutRound(_map, _board with { Phase = Acting }, _rules, [.. _party.Select(classId => _players[classId])], [.. _before])
            {
                World = new WorldRules(Negate),
            },
            player.TurnBudget,
            player.Turns);
        var result = playout.Play(choices, cards, dice: new Random(Seeds.Of(_seed, "dice", _round)));

        Settle(picks, choices, result);
        _board = AsFound(Conditioned(result), _round + 1);
        _monsters.EndRound();
        _before.AddRange(cards.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => Drawn(pair.Key, pair.Value, _round)));
        _round++;
    }

    private bool OnBoard(string classId) => _board.Figures.Any(figure => figure.Role == FigureRole.Player && figure.ClassId == classId);

    /// <summary>A character with fewer than two cards in hand and too few discarded to rest is exhausted at the card choice.</summary>
    private void ExhaustTheSpent()
    {
        foreach (var classId in _party.Where(OnBoard).ToList())
        {
            if (_players[classId] is { HandCount: < CardsInATurn, DiscardCount: < RestRanking.DiscardToRest })
                Remove(classId);
        }
    }

    private void Remove(string classId)
    {
        var owners = CommandRules.From(_rules).Owners;
        _board = _board with
        {
            Figures = _board.Figures.RemoveAll(figure =>
                (figure.Role == FigureRole.Player && figure.ClassId == classId)
                || (figure.Role == FigureRole.HeroSummon && owners.GetValueOrDefault(figure.ClassId) == classId)),
        };
    }

    /// <summary>What the player chooses, once any short rests it takes first are done.</summary>
    private ImmutableDictionary<string, CharacterPick> Chosen(ISelfPlayer player)
    {
        var picks = player.Choose(View);
        // Each pass rests characters that had not rested, so there are no more passes than characters.
        for (var pass = 0; pass < _party.Length; pass++)
        {
            var resting = picks
                .Where(pick => pick.Value.ShortRests && OnBoard(pick.Key) && RestRanking.CanShortRest(_players[pick.Key]))
                .OrderBy(pick => pick.Key, StringComparer.Ordinal)
                .ToList();
            if (resting.Count == 0)
                break;
            foreach (var (classId, pick) in resting)
                ShortRest(classId, pick);
            picks = player.Choose(View);
        }
        return picks;
    }

    private void ShortRest(string classId, CharacterPick pick)
    {
        int[] meant = [pick.Lead?.Id ?? 0, pick.Other?.Id ?? 0];
        _players[classId] = CardPiles.ShortRested(_players[classId], meant, new Random(Seeds.Of(_seed, "rest " + classId, _round)));
        // The redraw's damage.
        _board = _board with
        {
            Figures = [.. _board.Figures.Select(figure => figure.Role == FigureRole.Player && figure.ClassId == classId
                ? figure with { Health = _players[classId].Health }
                : figure)],
        };
    }

    /// <summary>What the character does in the round; its two cards leave its hand.</summary>
    private RoundChoice Choose(string classId, ImmutableDictionary<string, CharacterPick> picks)
    {
        var player = _players[classId];
        if (!picks.TryGetValue(classId, out var pick))
            throw new InvalidOperationException($"No choice was made for {classId}.");
        if (pick.Lead is not { } lead || pick.Other is not { } other)
        {
            if (player.DiscardCount < RestRanking.DiscardToRest)
                throw new InvalidOperationException($"{classId} cannot long rest with {player.DiscardCount} cards discarded.");
            return RoundChoice.LongRest;
        }
        if (lead.Id == other.Id || !player.HandCards.Contains(lead.Id) || !player.HandCards.Contains(other.Id))
            throw new InvalidOperationException($"{classId} does not hold cards {lead.Id} and {other.Id}.");

        _players[classId] = CardPiles.With(player, hand: player.HandCards.Remove(lead.Id).Remove(other.Id), round: [lead.Id, other.Id]);
        return new RoundChoice(lead, other);
    }

    private bool Negate(string classId)
    {
        if (!_players.TryGetValue(classId, out var player) || _piles.Negated(player) is not { } paid)
            return false;
        _players[classId] = paid;
        return true;
    }

    /// <summary>Puts each character's cards where the round left them.</summary>
    private void Settle(ImmutableDictionary<string, CharacterPick> picks, Dictionary<string, RoundChoice> choices, PlayoutResult result)
    {
        foreach (var (classId, choice) in choices)
        {
            var figure = result.End.Figures.FirstOrDefault(one => one.Role == FigureRole.Player && one.ClassId == classId);
            if (figure is null)
                continue;
            var player = CardPiles.With(_players[classId], health: figure.Health);
            _players[classId] = (choice.Rests
                ? _piles.LongRested(player, picks[classId].Loses)
                : _piles.Played(player, result.Chosen.GetValueOrDefault(classId), [.. result.Songs.Where(song => song.Singer == classId)]))
                with
            { ShortRested = false };
        }
    }

    /// <summary>The round's end board with the conditions its plays put on monsters written on them.</summary>
    private static LiveBoard Conditioned(PlayoutResult result) =>
        result.End with
        {
            Figures =
            [
                .. result.End.Figures.Select(figure => figure.Role == FigureRole.Monster && result.Applied.TryGetValue(MonsterReply.KeyOf(figure), out var put) && !put.IsEmpty
                    ? figure with { Conditions = [.. figure.Conditions.Union(put, StringComparer.OrdinalIgnoreCase)] }
                    : figure),
            ],
        };

    /// <summary>
    /// A board as the next card choice finds it, read as a live line would be: nothing chosen or drawn, every figure named by where it
    /// stands, and what a turn takes off the party's figures gone.
    /// </summary>
    private static LiveBoard AsFound(LiveBoard board, int round) =>
        board with
        {
            Round = round,
            Phase = Choosing,
            Figures =
            [
                .. board.Figures.Select(figure => figure with
                {
                    Id = $"{figure.ClassId}@{figure.X},{figure.Y}",
                    CardsPlayed = [],
                    LongResting = false,
                    Card = null,
                    Shield = 0,
                    Conditions = figure.Role == FigureRole.Monster
                        ? figure.Conditions
                        : [.. figure.Conditions.Where(condition => !OffNextRound.Contains(condition))],
                }),
            ],
        };

    /// <summary>The event a drawn monster card leaves, which is what the decks are rebuilt from.</summary>
    private static JournalEvent Drawn(string classId, int card, int round)
    {
        using var data = JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["$type"] = DrawEventType,
            ["CardType"] = "MonsterAbility",
            ["ActorClassID"] = classId,
            ["CardID"] = card,
            ["Round"] = round,
        }));
        return new JournalEvent(JournalKind.Event, DrawEventType, null, round, data.RootElement.Clone());
    }
}
