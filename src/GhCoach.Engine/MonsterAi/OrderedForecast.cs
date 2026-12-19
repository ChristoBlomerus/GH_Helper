using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;
using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.MonsterAi;

/// <summary>
/// The monsters still to act, played in the game's order (<see cref="TurnOrder"/>), each on the board the ones before it leave
/// (docs/phase-3-completion-plan.md §3n). It needs the card of each of them to be known (<see cref="Applies"/>).
/// <para>One board is carried. A monster moves to its likeliest end tile, the lowest hex of equally likely ones. A figure on your side that
/// is not a character leaves that board once it is more likely dead than not, by the draws of every attack on it so far. A later monster
/// that attacks one that may be dead, with it there or without, is solved both ways, each counted for its chance.</para>
/// </summary>
/// <remarks>
/// Not modelled, besides what <see cref="ThreatForecaster"/> leaves out: a trap a monster springs on its way is still there for the next,
/// and when two such figures may both be dead each is weighed in turn rather than the four cases together.
/// </remarks>
public static class OrderedForecast
{
    private const double MoreLikelyThanNot = 0.5;
    private const double Never = 1e-9;

    /// <summary>Whether a monster has yet to act and each kind that has shows its card.</summary>
    public static bool Applies(RulesDatabase rules, LiveBoard board, MonsterDeckTracker decks)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(decks);

        var any = false;
        foreach (var (_, monsters, _) in ThreatForecaster.ActingDecks(rules, board, decks, null))
        {
            if (!monsters.Any(monster => decks.CardOf(board.Figures[monster], board.Round) is { } card && rules.MonsterCards.ContainsKey(card)))
                return false;
            any = true;
        }
        return any;
    }

    /// <param name="prepared">As <see cref="ThreatForecaster.Forecast"/>.</param>
    /// <param name="only">The monsters to report, by their places among the figures; all of them when left out. Those that act before them still do.</param>
    /// <exception cref="ArgumentException">The order does not apply to the board (<see cref="Applies"/>).</exception>
    public static ThreatForecast Forecast(RulesDatabase rules, BoardMap map, LiveBoard board, MonsterDeckTracker decks, MonsterRules ai, PreparedBoard? prepared = null, IReadOnlySet<int>? only = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(ai);
        if (!Applies(rules, board, decks))
            throw new ArgumentException("Not every monster still to act shows its card.", nameof(board));

        var cards = ThreatForecaster.ActingDecks(rules, board, decks, null)
            .SelectMany(deck => deck.Monsters.Select(monster => (Monster: monster, deck.Deck, Card: deck.Cards[0])))
            .ToDictionary(entry => entry.Monster, entry => (entry.Deck, entry.Card));
        prepared = prepared is { } hint && hint.Fits(board) ? hint : SituationBuilder.Prepare(map, board);
        var attacks = new ThreatForecaster.AttackTable(ThreatForecaster.MonsterModifierGroups(rules));
        var carried = new Carried(rules, prepared, board, ai, attacks);
        var tally = new Tally(board, attacks);
        var wanted = only is null ? cards.Count : only.Count(cards.ContainsKey);

        foreach (var monster in Order(rules, board, cards))
        {
            if (wanted == 0)
                break;
            var (deck, card) = cards[monster];
            var redirects = new List<Redirect>();
            var plan = carried.Play(monster, deck, card, redirects);
            if (only?.Contains(monster) != false)
            {
                tally.Add(monster, deck, card, rules.MonsterCards[card].Initiative, plan, redirects);
                wanted--;
            }
        }
        return tally.Forecast();
    }

    private static ImmutableArray<int> Order(RulesDatabase rules, LiveBoard board, Dictionary<int, (string Deck, int Card)> cards)
    {
        var initiatives = new Dictionary<BoardFigure, int>(ReferenceEqualityComparer.Instance);
        foreach (var (monster, (_, card)) in cards)
            initiatives[board.Figures[monster]] = rules.MonsterCards[card].Initiative;
        // Characters and summons are left out: the forecast does not play their turns.
        return TurnOrder.Of(board, figure => initiatives.TryGetValue(figure, out var initiative) ? initiative : null, _ => 0, _ => null);
    }

    /// <summary>The board carried from one monster's turn to the next, and the damage drawn so far against each figure that can leave it.</summary>
    private sealed class Carried(RulesDatabase rules, PreparedBoard prepared, LiveBoard board, MonsterRules ai, ThreatForecaster.AttackTable attacks)
    {
        private readonly Dictionary<int, Pmf> _drawn = [];
        private ImmutableArray<BoardFigure> _figures = board.Figures;

        // The elements as each kind finds them in its turn (§3o): what the party's turn infused has landed, then what each monster uses and infuses.
        private ElementBoard _elements = board.Elements.EndTurn();
        private readonly Dictionary<string, MonsterBonus> _bonuses = new(StringComparer.Ordinal);
        private MonsterBonus _bonus;

        /// <summary>
        /// The monster's turn: what it does with its card, the damage drawn against those that can leave the board, and its move. Null when
        /// the card is not modelled, and then it stays where it is. Where a death changes whom it goes for, that goes into
        /// <paramref name="redirects"/>.
        /// </summary>
        public ThreatForecaster.Hits? Play(int monster, string deck, int card, List<Redirect> redirects)
        {
            // A stunned or sleeping monster does nothing, so it neither uses nor infuses; the next of its kind may.
            var acts = !_figures[monster].Has("Stun") && !_figures[monster].Has("Sleep");
            _bonus = acts ? BonusOf(deck, card) : default;
            var plan = Played(monster, card, redirects);
            if (acts && rules.MonsterCards.TryGetValue(card, out var played))
                _elements = played.Infusions.Aggregate(_elements, (now, element) => now.Infuse(element)).EndTurn();
            return plan;
        }

        /// <summary>A kind uses its card's elements once, at the first of its monsters to act, and every one of them gets the same.</summary>
        private MonsterBonus BonusOf(string deck, int card)
        {
            if (_bonuses.TryGetValue(deck, out var taken))
                return taken;
            if (!rules.MonsterCards.TryGetValue(card, out var drawn))
                return default;
            var (bonus, left) = MonsterBonus.Take(drawn, _elements);
            _elements = left;
            _bonuses[deck] = bonus;
            return bonus;
        }

        private ThreatForecaster.Hits? Played(int monster, int card, List<Redirect> redirects)
        {
            var gone = _drawn.Keys.Where(figure => ChanceDead(figure) > MoreLikelyThanNot).ToHashSet();
            if (Solve(monster, card, gone) is not { } plan)
                return null;

            NoteSurelyDead(monster, card, gone, plan, redirects);
            // For a figure that may be dead, the chance it is attacked when it is there.
            var whenThere = new Dictionary<int, double>();
            foreach (var figure in _drawn.Keys.Where(MayBeDead).Order().ToList())
            {
                var wasGone = gone.Contains(figure);
                var other = new HashSet<int>(gone);
                if (!other.Remove(figure))
                    other.Add(figure);
                if (Solve(monster, card, other) is not { } turned || (!plan.Chances.ContainsKey(figure) && !turned.Chances.ContainsKey(figure)))
                    continue;

                var (there, away) = wasGone ? (turned, plan) : (plan, turned);
                whenThere[figure] = there.Chances.GetValueOrDefault(figure);
                var dead = ChanceDead(figure);
                Note(monster, figure, there, away, dead, redirects);
                plan = Mix(plan, turned, wasGone ? 1 - dead : dead);
            }

            // It moves before it attacks, so where it may end rests on who may be alive before its blow.
            Move(monster, plan.Ends);
            Draw(plan, whenThere);
            return plan;
        }

        /// <summary>For a figure surely dead by now, the monster is solved with it back, only to say whether it would have gone for it.</summary>
        private void NoteSurelyDead(int monster, int card, HashSet<int> gone, ThreatForecaster.Hits plan, List<Redirect> redirects)
        {
            foreach (var figure in gone.Where(figure => !MayBeDead(figure)).Order())
            {
                var (x, y) = (_figures[figure].X, _figures[figure].Y);
                if (_figures.Where((other, index) => index != figure && other.X == x && other.Y == y).Any())
                    continue; // a monster has since moved onto its hex

                if (Solve(monster, card, [.. gone.Where(other => other != figure)]) is { } there)
                    Note(monster, figure, there, plan, 1.0, redirects);
            }
        }

        /// <summary>Notes that the monster goes for someone else without the figure, when with it there it would attack it.</summary>
        private static void Note(int monster, int figure, ThreatForecaster.Hits there, ThreatForecaster.Hits away, double chance, List<Redirect> redirects)
        {
            if (there.Chances.GetValueOrDefault(figure) <= Never)
                return;

            var instead = away.Chances
                .Where(pair => pair.Key != figure)
                .Select(pair => (Target: pair.Key, More: pair.Value - there.Chances.GetValueOrDefault(pair.Key)))
                .Where(pair => pair.More > Never)
                .OrderByDescending(pair => pair.More)
                .ThenBy(pair => pair.Target)
                .ToList();
            if (instead.Count > 0)
                redirects.Add(new Redirect(monster, figure, instead[0].Target, chance));
        }

        private double ChanceDead(int figure) =>
            board.Figures[figure].Health > 0 && _drawn.TryGetValue(figure, out var damage) ? damage.ProbabilityAtLeast(board.Figures[figure].Health) : 0.0;

        private bool MayBeDead(int figure) => ChanceDead(figure) is > Never and < 1 - Never;

        /// <summary>The card solved on the carried board with <paramref name="without"/> off it, telling the figures by their places on the whole one.</summary>
        private ThreatForecaster.Hits? Solve(int monster, int card, HashSet<int> without)
        {
            var kept = Enumerable.Range(0, _figures.Length).Where(index => !without.Contains(index)).ToList();
            var shown = board with { Figures = [.. kept.Select(index => _figures[index])] };
            if (ThreatForecaster.HitsBy(rules, prepared, shown, kept.IndexOf(monster), card, ai, ends: true, _bonus) is not { } hits)
                return null;
            return hits with
            {
                Chances = hits.Chances.ToDictionary(pair => kept[pair.Key], pair => pair.Value),
                Reach = hits.Reach.ToDictionary(pair => (kept[pair.Key.Target], pair.Key.Distance), pair => pair.Value),
            };
        }

        private void Draw(ThreatForecaster.Hits plan, Dictionary<int, double> whenThere)
        {
            foreach (var (target, chance) in plan.Chances)
            {
                var figure = board.Figures[target];
                if (figure.Role == FigureRole.Player)
                    continue; // a character loses a card rather than fall to a blow, so it stays whatever it takes

                var damage = Less(attacks.Of(figure.AttackValueAgainst(plan.Strength), plan.Advantage), figure.Shield);
                _drawn[target] = _drawn.GetValueOrDefault(target, Pmf.Zero).Convolve(Pmf.Attack(whenThere.GetValueOrDefault(target, chance), damage));
            }
        }

        /// <summary>What each draw does through a shield.</summary>
        private static IReadOnlyDictionary<int, double> Less(IReadOnlyDictionary<int, double> damage, int shield) =>
            shield <= 0
                ? damage
                : damage.GroupBy(pair => Math.Max(0, pair.Key - shield)).ToDictionary(group => group.Key, group => group.Sum(pair => pair.Value));

        private void Move(int monster, ImmutableArray<EndTile> ends)
        {
            var standing = _figures[monster];
            var (x, y) = ends
                .OrderByDescending(end => Math.Round(end.Share, 9))
                .ThenBy(end => end.Y)
                .ThenBy(end => end.X)
                .Select(end => (end.X, end.Y))
                .FirstOrDefault(tile => !IsTaken(tile, monster), (standing.X, standing.Y));
            _figures = _figures.SetItem(monster, standing with { X = x, Y = y });
        }

        /// <summary>Whether another figure may be standing there: one that may yet be alive holds its hex though it has left the board.</summary>
        private bool IsTaken((int X, int Y) tile, int mover) =>
            Enumerable.Range(0, _figures.Length).Any(index =>
                index != mover && _figures[index].X == tile.X && _figures[index].Y == tile.Y && ChanceDead(index) < 1 - Never);

        /// <summary>The plan <paramref name="plan"/>, and for the share <paramref name="share"/> the plan <paramref name="other"/>.</summary>
        private static ThreatForecaster.Hits Mix(ThreatForecaster.Hits plan, ThreatForecaster.Hits other, double share) =>
            plan with
            {
                Chances = Blend(plan.Chances, other.Chances, share),
                Reach = Blend(plan.Reach, other.Reach, share),
                Ends =
                [
                    .. plan.Ends.Select(end => end with { Share = end.Share * (1 - share) })
                        .Concat(other.Ends.Select(end => end with { Share = end.Share * share }))
                        .GroupBy(end => (end.X, end.Y))
                        .OrderBy(tile => tile.Key.Y)
                        .ThenBy(tile => tile.Key.X)
                        .Select(tile => new EndTile(tile.Key.X, tile.Key.Y, tile.Sum(end => end.Share))),
                ],
            };

        private static Dictionary<TKey, double> Blend<TKey>(Dictionary<TKey, double> plan, Dictionary<TKey, double> other, double share)
            where TKey : notnull =>
            plan.Keys.Union(other.Keys).ToDictionary(key => key, key => ((1 - share) * plan.GetValueOrDefault(key)) + (share * other.GetValueOrDefault(key)));
    }

    /// <summary>What the monsters reported do, added up as <see cref="ThreatForecaster"/> adds it, each with the one card it holds.</summary>
    private sealed class Tally(LiveBoard board, ThreatForecaster.AttackTable attacks)
    {
        private readonly Dictionary<(string Deck, int Target), Pmf> _damage = [];
        private readonly Dictionary<(int Monster, int Target), double> _shares = [];
        private readonly Dictionary<(int Monster, int Target, int Distance), double> _reach = [];
        private readonly SortedDictionary<int, MonsterByCard> _byCard = [];
        private readonly List<Redirect> _redirects = [];
        private int _modelled;

        public void Add(int monster, string deck, int card, int initiative, ThreatForecaster.Hits? plan, IEnumerable<Redirect> redirects)
        {
            _redirects.AddRange(redirects);
            var expected = new Dictionary<string, double>(StringComparer.Ordinal);
            if (plan is not null)
            {
                _modelled++;
                foreach (var (target, chance) in plan.Chances)
                {
                    var attack = Pmf.Attack(chance, attacks.Of(board.Figures[target].AttackValueAgainst(plan.Strength), plan.Advantage));
                    _damage[(deck, target)] = _damage.GetValueOrDefault((deck, target), Pmf.Zero).Convolve(attack);
                    _shares[(monster, target)] = attack.Expected;
                    var classId = board.Figures[target].ClassId;
                    expected[classId] = expected.GetValueOrDefault(classId) + attack.Expected;
                }
                foreach (var ((target, distance), count) in plan.Reach)
                    _reach[(monster, target, distance)] = count;
            }
            var part = new CardPart(card, initiative, expected.ToImmutableDictionary(StringComparer.Ordinal))
            {
                Attacks = plan is null
                    ? ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty
                    : ThreatForecaster.AttacksOf(board, plan.Reach.Select(pair => (pair.Key.Target, pair.Key.Distance, pair.Value))),
                Ends = plan?.Ends ?? ThreatForecaster.Stay(board.Figures[monster]),
            };
            _byCard[monster] = new MonsterByCard(monster, deck, [part]);
        }

        public ThreatForecast Forecast()
        {
            var threats = board.Figures
                .Select((figure, index) => (Figure: figure, Index: index))
                .Where(entry => SituationBuilder.IsTarget(entry.Figure))
                .Select(entry => ThreatForecaster.ThreatTo(
                    entry.Figure,
                    [.. _damage.Where(pair => pair.Key.Target == entry.Index).Select(pair => (pair.Key.Deck, pair.Value))]));
            return new ThreatForecast([.. threats], _byCard.Count, _byCard.Count == 0 ? 1.0 : (double)_modelled / _byCard.Count)
            {
                Monsters = ThreatForecaster.MonsterShares(board, _shares, _reach),
                ByCard = [.. _byCard.Values],
                Redirects = [.. _redirects],
            };
        }
    }
}
