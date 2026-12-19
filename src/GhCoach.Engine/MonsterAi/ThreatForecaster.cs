using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// Forecasts the damage the monsters still to act this round will do to each character (P2-M4). For every monster that has not acted it
/// runs the monster-AI port on each card its deck may still draw, takes the chance the monster's attack lands on a character from the plays
/// the solver allows (equal weight to each, as the game's tie-break is not known), and weights the damage by the monster attack modifier
/// deck. Cards are equally likely, unless the board shows the one drawn, and all the monsters of a kind play the same card. An attack on a
/// poisoned figure is 1 stronger.
/// </summary>
/// <remarks>
/// Not modelled: shields and retaliate on the target (the live line has none), the order of play (players act first and may move or kill),
/// the modifier cards already drawn (the whole deck is used), and cards with a second attack, a summon or the like (counted in
/// <see cref="ThreatForecast.ModelledShare"/>). A player who has already acted this round shows no cards, so the solver ranks them last.
/// </remarks>
public static class ThreatForecaster
{
    private const string EnemyFaction = "enemy";

    /// <param name="prepared">
    /// The board of <paramref name="map"/>, when the caller forecasts many boards of it (the advisor's, one for each way a turn may end) and
    /// would have what the solver works out about it kept from one forecast to the next. Made here when left out, or when it does not reach
    /// every figure of <paramref name="board"/>. Not for use from several threads at once.
    /// </param>
    /// <param name="only">
    /// The monsters to forecast, by their positions among the board's figures; every monster yet to act when left out. The rest still stand
    /// where they are. Each monster is solved against the board as it stands, so a monster's share is the same either way.
    /// </param>
    /// <param name="ends">
    /// Also says where each monster ends its turn with each card (<see cref="CardPart.Ends"/>). It takes the solver for the cards that only
    /// move as well, so it is asked for only where it is used.
    /// </param>
    public static ThreatForecast Forecast(RulesDatabase rules, BoardMap map, LiveBoard board, MonsterDeckTracker decks, MonsterRules ai, PreparedBoard? prepared = null, IReadOnlySet<int>? only = null, bool ends = false)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(decks);
        ArgumentNullException.ThrowIfNull(ai);

        var targets = board.Figures.Select((figure, index) => (Figure: figure, Index: index)).Where(pair => SituationBuilder.IsTarget(pair.Figure)).ToList();
        var attacks = new AttackTable(MonsterModifierGroups(rules));
        var parts = targets.ToDictionary(target => target.Index, _ => new List<(string Deck, Pmf Damage)>());
        var shares = new Dictionary<(int Monster, int Target), double>();
        var reach = new Dictionary<(int Monster, int Target, int Distance), double>();
        var byCard = new SortedDictionary<int, (string Deck, List<CardPart> Parts)>();
        // One board for every monster and card: they share what the solver works out about it. A board that was prepared but does not reach where a figure stands is only a hint, so it is not used.
        prepared = prepared is { } hint && hint.Fits(board) ? hint : SituationBuilder.Prepare(map, board);
        int acting = 0, cases = 0, modelled = 0;

        // The elements as the monsters find them: what the party's turn infused has landed by then. Out of order, each kind reads the same (§3o).
        var elements = board.Elements.EndTurn();

        foreach (var (deckKey, monsters, cards) in ActingDecks(rules, board, decks, only))
        {
            acting += monsters.Count;
            var perCard = new List<Dictionary<int, Pmf>>();
            foreach (var card in cards)
            {
                var damage = new Dictionary<int, Pmf>();
                var known = rules.MonsterCards.TryGetValue(card, out var drawn);
                var initiative = known ? drawn!.Initiative : FigureInitiative.Last;
                var bonus = known ? MonsterBonus.Take(drawn!, elements).Bonus : default;
                foreach (var monster in monsters)
                {
                    cases++;
                    if (!byCard.TryGetValue(monster, out var held))
                        byCard[monster] = held = (deckKey, []);
                    var own = held.Parts;
                    if (HitsBy(rules, prepared, board, monster, card, ai, ends, bonus) is not { } hits)
                    {
                        // A card that is not modelled does nothing here, and leaves the monster where it stands.
                        own.Add(new CardPart(card, initiative, ImmutableDictionary<string, double>.Empty) { Ends = ends ? Stay(board.Figures[monster]) : [] });
                        continue;
                    }
                    modelled++;
                    var expected = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (var (target, chance) in hits.Chances)
                    {
                        var attack = Pmf.Attack(chance, attacks.Of(board.Figures[target].AttackValueAgainst(hits.Strength), hits.Advantage));
                        damage[target] = damage.GetValueOrDefault(target, Pmf.Zero).Convolve(attack);
                        shares[(monster, target)] = shares.GetValueOrDefault((monster, target)) + attack.Expected / cards.Length; // the cards are equally likely
                        var classId = board.Figures[target].ClassId;
                        expected[classId] = expected.GetValueOrDefault(classId) + attack.Expected;
                    }
                    AddReach(reach, monster, hits, cards.Length);
                    own.Add(new CardPart(card, initiative, expected.ToImmutableDictionary(StringComparer.Ordinal))
                    {
                        Attacks = AttacksOf(board, hits.Reach.Select(pair => (pair.Key.Target, pair.Key.Distance, pair.Value))),
                        Ends = hits.Ends,
                    });
                }
                perCard.Add(damage);
            }
            foreach (var (_, index) in targets)
                parts[index].Add((deckKey, Pmf.Uniform([.. perCard.Select(damage => damage.GetValueOrDefault(index, Pmf.Zero))])));
        }

        var threats = targets.Select(target => ThreatTo(target.Figure, parts[target.Index]));
        return new ThreatForecast([.. threats], acting, cases == 0 ? 1.0 : (double)modelled / cases)
        {
            Monsters = MonsterShares(board, shares, reach),
            ByCard = [.. byCard.Select(pair => new MonsterByCard(pair.Key, pair.Value.Deck, [.. pair.Value.Parts]))],
        };
    }

    /// <summary>What a card's attack adds to how many attacks the monster makes on each target and from how far, each card being one of <paramref name="cardCount"/> equally likely ones.</summary>
    private static void AddReach(Dictionary<(int Monster, int Target, int Distance), double> reach, int monster, Hits hits, int cardCount)
    {
        foreach (var ((target, distance), count) in hits.Reach)
            reach[(monster, target, distance)] = reach.GetValueOrDefault((monster, target, distance)) + count / cardCount;
    }

    /// <summary>What each monster that reaches someone is expected to do on its own, by the class of whom it hits.</summary>
    internal static ImmutableArray<MonsterShare> MonsterShares(
        LiveBoard board,
        Dictionary<(int Monster, int Target), double> shares,
        Dictionary<(int Monster, int Target, int Distance), double> reach)
    {
        var reachOf = reach.ToLookup(pair => pair.Key.Monster);
        return
        [
            .. shares
                .GroupBy(pair => pair.Key.Monster)
                .OrderBy(group => group.Key)
                .Select(group => new MonsterShare(
                    group.Key,
                    board.Figures[group.Key].ClassId,
                    board.Figures[group.Key].X,
                    board.Figures[group.Key].Y,
                    group.GroupBy(pair => board.Figures[pair.Key.Target].ClassId).ToImmutableDictionary(byClass => byClass.Key, byClass => byClass.Sum(pair => pair.Value)))
                {
                    Attacks = AttacksOf(board, reachOf[group.Key].Select(pair => (pair.Key.Target, pair.Key.Distance, pair.Value))),
                }),
        ];
    }

    /// <summary>One monster's expected attacks by the class attacked and the distance they are made from.</summary>
    internal static ImmutableDictionary<string, ImmutableDictionary<int, double>> AttacksOf(LiveBoard board, IEnumerable<(int Target, int Distance, double Count)> reach) =>
        reach
            .GroupBy(attack => board.Figures[attack.Target].ClassId)
            .ToImmutableDictionary(
                byClass => byClass.Key,
                byClass => byClass.GroupBy(attack => attack.Distance).ToImmutableDictionary(byDistance => byDistance.Key, byDistance => byDistance.Sum(attack => attack.Count)));

    internal static TargetThreat ThreatTo(BoardFigure figure, List<(string Deck, Pmf Damage)> parts)
    {
        var total = parts.Aggregate(Pmf.Zero, (sum, part) => sum.Convolve(part.Damage));
        var sources = parts
            .Select(part => new ThreatSource(part.Deck, part.Damage.Expected))
            .Where(source => source.Expected > 0)
            .OrderByDescending(source => source.Expected)
            .ThenBy(source => source.MonsterClassId, StringComparer.Ordinal);
        return new TargetThreat(
            figure.ClassId,
            figure.Role,
            figure.Health,
            total.Expected,
            1.0 - total.ProbabilityOf(0),
            figure.Health > 0 ? total.ProbabilityAtLeast(figure.Health) : 0.0,
            [.. sources]);
    }

    /// <summary>
    /// The monsters that have yet to act, by deck: their positions in the board's figures and the cards their deck may draw, or the one card
    /// when the board shows it face up (§3n).
    /// </summary>
    internal static IEnumerable<(string Deck, List<int> Monsters, ImmutableArray<int> Cards)> ActingDecks(RulesDatabase rules, LiveBoard board, MonsterDeckTracker decks, IReadOnlySet<int>? only)
    {
        var acting = new Dictionary<string, (List<int> Monsters, ImmutableArray<int> Cards)>(StringComparer.Ordinal);
        for (var index = 0; index < board.Figures.Length; index++)
        {
            var figure = board.Figures[index];
            if (only?.Contains(index) == false || figure.Role != FigureRole.Monster || figure.Faction != EnemyFaction
                || decks.StateOf(figure.ClassId) is not { DrawnThisRound: null, Remaining.IsEmpty: false } state
                || !rules.Monsters.TryGetValue(figure.ClassId, out var monster))
                continue;

            var key = monster.NonEliteVariantId ?? monster.Id;
            if (!acting.TryGetValue(key, out var group))
                acting[key] = group = ([], state.Remaining);
            group.Monsters.Add(index);
            // A card the rules do not know says less than the deck does, so it is passed over.
            if (decks.CardOf(figure, board.Round) is { } shown && rules.MonsterCards.ContainsKey(shown))
                acting[key] = (group.Monsters, [shown]);
        }
        return acting.Select(pair => (pair.Key, pair.Value.Monsters, pair.Value.Cards));
    }

    internal sealed record Hits(Dictionary<int, double> Chances, int Strength, AttackAdvantage Advantage)
    {
        /// <summary>The same chances split by how many hexes away the monster makes the attack from (counted as range is): the target, then the distance.</summary>
        public Dictionary<(int Target, int Distance), double> Reach { get; init; } = [];

        /// <summary>Where the monster ends its turn; empty unless the ends are asked for.</summary>
        public ImmutableArray<EndTile> Ends { get; init; } = [];
    }

    internal static ImmutableArray<EndTile> Stay(BoardFigure monster) => [new EndTile(monster.X, monster.Y, 1.0)];

    /// <summary>Where the plays leave the monster: each play counts the same, and its destinations share it.</summary>
    private static ImmutableArray<EndTile> EndsOf(BuiltSituation built, IReadOnlyList<MonsterMove> plays, BoardFigure monster)
    {
        if (plays.Count == 0)
            return Stay(monster);

        var shares = new SortedDictionary<int, double>();
        foreach (var play in plays)
        {
            IReadOnlyList<int> destinations = play.Destinations.Count > 0 ? play.Destinations : [built.ActorHex];
            foreach (var hex in destinations)
                shares[hex] = shares.GetValueOrDefault(hex) + 1.0 / plays.Count / destinations.Count;
        }
        return
        [
            .. shares.Select(pair =>
            {
                var (x, y) = built.TileOf(pair.Key);
                return new EndTile(x, y, pair.Value);
            }),
        ];
    }

    /// <summary>
    /// The chance, for each target (by position on the board), that the monster's attack lands on it when it plays the card, and how far from
    /// it the monster is then; null when the card cannot be modelled. A monster with no attack, or no one in reach, has no chances. With
    /// <paramref name="ends"/>, also where it ends its turn: a card that only moves is solved for that.
    /// </summary>
    internal static Hits? HitsBy(RulesDatabase rules, PreparedBoard prepared, LiveBoard board, int monsterIndex, int card, MonsterRules ai, bool ends, MonsterBonus bonus = default)
    {
        var monster = board.Figures[monsterIndex];
        var action = MonsterActionBuilder.Build(rules, monster, card, null, bonus);
        if (action.Action is not { } toPlay)
            return null;

        var chances = new Dictionary<int, double>();
        var strength = MonsterActionBuilder.AttackStrength(rules, monster, card, bonus);
        var attacks = strength is not null && toPlay.HasAttack;
        if (!attacks && !(ends && toPlay.Move > 0))
            return new Hits(chances, 0, AttackAdvantage.None) { Ends = ends ? Stay(monster) : [] };

        var built = SituationBuilder.Build(prepared, board, monsterIndex, toPlay, ai, other => FigureInitiative.Of(rules, board.Figures, other));
        var plays = MonsterSolver.Solve(built.Situation);
        var endTiles = ends ? EndsOf(built, plays, monster) : [];
        if (!attacks)
            return new Hits(chances, 0, AttackAdvantage.None) { Ends = endTiles };

        var targetAt = new Dictionary<int, int>();
        for (var index = 0; index < board.Figures.Length; index++)
        {
            if (SituationBuilder.IsTarget(board.Figures[index]))
                targetAt.TryAdd(built.HexOf(board.Figures[index].X, board.Figures[index].Y), index);
        }

        var reach = new Dictionary<(int Target, int Distance), double>();
        var grid = prepared.Shared.Grid;
        foreach (var play in plays)
        {
            foreach (var hex in play.Targets.Where(targetAt.ContainsKey))
            {
                var weight = 1.0 / plays.Count;
                var target = targetAt[hex];
                chances[target] = chances.GetValueOrDefault(target) + weight;
                var from = (target, grid.ProximityDistances(play.AttackLocation)[hex]);
                reach[from] = reach.GetValueOrDefault(from) + weight;
            }
        }
        return new Hits(chances, strength!.Value, monster.Advantage) { Reach = reach, Ends = endTiles };
    }

    /// <summary>The cards in the monster attack modifier deck as it starts; 0 when the rules have none.</summary>
    internal static int MonsterDeckSize(RulesDatabase rules) => MonsterModifierGroups(rules).Sum(group => group.Count);

    /// <summary>The monster attack modifier deck as odds groups; empty when the rules have none (an attack then does exactly its value).</summary>
    internal static ImmutableArray<DeckGroup> MonsterModifierGroups(RulesDatabase rules)
    {
        var deck = rules.ModifierDecks.Values.FirstOrDefault(d => d.IsMonsterDeck && !d.IsReducedRandomness)
            ?? rules.ModifierDecks.Values.FirstOrDefault(d => d.IsMonsterDeck);
        if (deck is null)
            return [];
        return [.. deck.Cards.Where(entry => entry.Count > 0 && rules.Modifiers.ContainsKey(entry.CardName))
            .Select(entry => new DeckGroup(ModifierCardKind.From(rules.Modifiers[entry.CardName]), entry.Count))];
    }

    /// <summary>Attack damage distributions by (attack value, advantage), worked out once each.</summary>
    internal sealed class AttackTable(ImmutableArray<DeckGroup> deck)
    {
        private readonly Dictionary<(int Strength, AttackAdvantage Advantage), IReadOnlyDictionary<int, double>> _cache = [];

        public IReadOnlyDictionary<int, double> Of(int strength, AttackAdvantage advantage)
        {
            if (_cache.TryGetValue((strength, advantage), out var known))
                return known;
            IReadOnlyDictionary<int, double> distribution = deck.IsEmpty
                ? new Dictionary<int, double> { [strength] = 1.0 }
                : ModifierDeckOdds.Attack(deck, strength, advantage).Probabilities;
            _cache[(strength, advantage)] = distribution;
            return distribution;
        }
    }
}
