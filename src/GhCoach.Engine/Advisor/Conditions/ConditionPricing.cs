using GhCoach.Engine.Advisor.Songs;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Advisor.Conditions;

/// <summary>
/// What the Poison, the Wounds and the curses a turn puts on monsters are worth beyond what they do at once (docs/phase-3-plan.md §3h,
/// Steps 1 and 3): Poison for the hits that are still to come on the monster, a Wound for the turns of the monster it ticks at, up to
/// <see cref="Horizon.Cap"/> rounds from the next one (§3i, item 15), the two never more than the health it has left, and a curse for its
/// share of the attacks its modifier deck makes over this round and the next. All count
/// for the chance the monster survives the turn. Poison on the player's own side is not here: it goes on the board, so the forecast and
/// <see cref="SongPricing.Taken"/> weigh it. What a Wound does to a monster it kills before it acts is in <see cref="Wounds"/>.
/// </summary>
internal static class ConditionPricing
{
    /// <summary>What Poison on a monster is expected to add before the round ends, while another figure of the party still has a turn.</summary>
    private const double PoisonThisRound = 0.5;

    /// <summary>What Poison on a monster is expected to add in the round after this one.</summary>
    private const double PoisonNextRound = 1.0;

    /// <summary>The one attack modifier deck every monster draws from but a boss, which has its own.</summary>
    internal const string SharedDeck = "";

    /// <summary>The curse cards the game has for the monsters' deck.</summary>
    private const int MostCurses = 10;

    /// <param name="ThisRound">The damage the curses keep off the party before the round ends.</param>
    /// <param name="Later">What the Poison and the curses do that next round's forecast does not show; nothing but 0 when next round is not priced.</param>
    internal readonly record struct TurnWorth(double ThisRound, double Later);

    /// <summary>A monster a condition is on: the chance it survives the turn, and the health it has left (0 when the line does not say).</summary>
    private readonly record struct Marked(string ClassId, double Alive, int Health);

    /// <summary>What the conditions the turn put on monsters are worth, on the state it ends on.</summary>
    /// <param name="coming">What the monsters are still expected to do this round after the turn.</param>
    public static TurnWorth OfTurn(TurnState end, Coming coming)
    {
        if (end.Applied.IsEmpty)
            return default;

        var next = end.Ahead.NextAfter(end);
        var (curseNow, curseNext) = CurseWorth([.. Cursed(end)], end.ConditionRules, coming, next);
        if (next is null)
            return new TurnWorth(curseNow, 0);

        var hits = HitsToCome(end);
        var taken = end.Applied.Sum(pair => Find(end, pair.Key) is { } monster ? TakenLater(monster, pair.Value, hits, end.Acted.Contains(pair.Key)) : 0.0);
        return new TurnWorth(curseNow, taken + curseNext);
    }

    /// <summary>
    /// What the conditions one play puts on monsters add, for a half to be chosen by. Only the play's own count: what an earlier half put on a
    /// monster is not taken away for killing it, since a half is not credited with what its kill does next round either.
    /// </summary>
    /// <param name="state">The state the play is made from.</param>
    /// <param name="coming">What is coming this round on that state's board; needed only for a curse.</param>
    public static double OfPlay(TurnState state, PlayValue value, Coming? coming)
    {
        var puts = value.Inflicted.Where(put => !put.OnParty).ToList();
        if (puts.Count == 0)
            return 0;

        var worth = 0.0;
        if (state.Ahead.IsPriced)
        {
            var hits = HitsToCome(state);
            worth += puts.GroupBy(put => put.Figure).Sum(on => TakenLater(
                After(state, value, on.Key),
                [.. on.Select(put => put.Condition)],
                hits,
                state.Acted.Contains(MonsterReply.KeyOf(state.Live.Figures[on.Key]))));
        }

        var curses = puts.Where(put => put.Condition == CardConditions.Curse).Select(put => After(state, value, put.Figure)).ToList();
        if (curses.Count == 0 || coming is null)
            return worth;

        var next = state.Ahead.NextAfter(state);
        List<(string Deck, double Curses)> held = [.. Cursed(state)];
        List<(string Deck, double Curses)> all = [.. held, .. curses.Select(monster => (DeckOf(monster.ClassId, state.ConditionRules), monster.Alive))];
        var (nowBefore, nextBefore) = CurseWorth(held, state.ConditionRules, coming, next);
        var (nowAfter, nextAfter) = CurseWorth(all, state.ConditionRules, coming, next);
        return worth + (nowAfter - nowBefore) + (nextAfter - nextBefore);
    }

    /// <summary>
    /// What one Poison on the monster at this place is worth beyond what it does at once (§3h, Step 1): the hits still to come on it, for the
    /// chance it is still there, no more than the health it has. 0 when it is immune or poisoned already, or when next round is not priced.
    /// What a persistent bonus that poisons the figures around its caster is worth is made of these (docs/phase-4-plan.md §4g).
    /// </summary>
    internal static double PoisonWorth(TurnState state, int figure)
    {
        if (!state.Ahead.IsPriced)
            return 0;

        var monster = state.Live.Figures[figure];
        if (state.ConditionRules.IsImmune(monster, CardConditions.Poison) || state.HasCondition(figure, CardConditions.Poison))
            return 0;

        var key = MonsterReply.KeyOf(monster);
        var marked = new Marked(monster.ClassId, 1 - (state.Casualties.GetValueOrDefault(key)?.Chance ?? 0), monster.Health);
        return TakenLater(marked, [CardConditions.Poison], HitsToCome(state), state.Acted.Contains(key));
    }

    /// <summary>The damage a curse in the monsters' shared deck keeps off the party in the round <paramref name="coming"/> is of.</summary>
    internal static double CurseValue(Coming coming, ConditionRules rules) => CurseWorth([(SharedDeck, 1)], rules, coming, null).ThisRound;

    /// <summary>What Poison put on a monster now is expected to add to the damage it takes later.</summary>
    private static double HitsToCome(TurnState state) => PoisonNextRound + (SomeoneElseToAct(state) ? PoisonThisRound : 0);

    /// <summary>What the Poison and the Wound among <paramref name="conditions"/> are expected to take from the monster later.</summary>
    /// <param name="poisonHits">What Poison put on a monster now adds to the hits still to come.</param>
    private static double TakenLater(Marked monster, IReadOnlyCollection<string> conditions, double poisonHits, bool acted)
    {
        var later = (conditions.Contains(CardConditions.Poison) ? poisonHits : 0.0)
            + (conditions.Contains(CardConditions.Wound) ? Wounds.TicksPriced(acted) : 0);
        return monster.Alive * (monster.Health > 0 ? Math.Min(monster.Health, later) : later);
    }

    /// <summary>
    /// Whether another figure of the party has a turn left this round, as a heal song counts it. The acting character's own summons have had
    /// theirs: a summon acts just before the one who summoned it.
    /// </summary>
    private static bool SomeoneElseToAct(TurnState state)
    {
        var selecting = state.Live.Phase == ScenarioSegmenter.CardSelection;
        var actor = state.Actor.ClassId;
        return state.Live.Figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Any(pair => pair.Index != state.ActorIndex
                && SituationBuilder.IsTarget(pair.Figure)
                && !(pair.Figure.Role == FigureRole.HeroSummon && state.Songs.SummonOwners.TryGetValue(pair.Figure.ClassId, out var owner) && owner == actor)
                && SongPricing.TurnToCome(pair.Figure, state, state.Songs, selecting));
    }

    /// <summary>The monster as the plays so far leave it; null when they surely killed it.</summary>
    private static Marked? Find(TurnState state, string key)
    {
        var standing = state.Live.Figures.FirstOrDefault(figure => figure.Role == FigureRole.Monster && MonsterReply.KeyOf(figure) == key);
        var casualty = state.Casualties.GetValueOrDefault(key);
        return (standing ?? casualty?.Standing) is { } monster
            ? new Marked(monster.ClassId, 1 - (casualty?.Chance ?? 0), monster.Health)
            : null;
    }

    /// <summary>The monster as a play not yet made would leave it, by what the play's attacks do to it.</summary>
    private static Marked After(TurnState state, PlayValue value, int figure)
    {
        var target = state.Live.Figures[figure];
        var hits = value.Hits.Where(hit => hit.Figure == figure).ToList();
        var casualty = state.Casualties.GetValueOrDefault(MonsterReply.KeyOf(target));
        // Its hits are already counted for the chance summons' turns before yours left it there.
        var takenBefore = casualty?.TakenBefore ?? 0;
        var killed = hits.Aggregate(casualty?.Chance ?? 0, (chance, hit) => Math.Max(chance, takenBefore + hit.KillChance));
        // With nothing left there to hit, the hits counted nothing.
        var taken = takenBefore >= 1 ? 0 : (int)Math.Round(hits.Sum(hit => hit.Damage) / (1 - takenBefore), MidpointRounding.AwayFromZero);
        return new Marked(target.ClassId, 1 - killed, target.Health > 0 ? Math.Max(1, target.Health - taken) : 0);
    }

    /// <summary>The curses the plays so far put in each deck, each counted for the chance the monster it was put on survived.</summary>
    private static IEnumerable<(string Deck, double Curses)> Cursed(TurnState state)
    {
        foreach (var (key, conditions) in state.Applied)
        {
            var count = conditions.Count(condition => condition == CardConditions.Curse);
            if (count > 0 && Find(state, key) is { } monster)
                yield return (DeckOf(monster.ClassId, state.ConditionRules), count * monster.Alive);
        }
    }

    private static string DeckOf(string classId, ConditionRules rules) => rules.IsBoss(classId) ? classId : SharedDeck;

    /// <summary>
    /// The damage the curses keep off the party this round and next. A curse is a miss among the cards of its deck, so each attack drawn from
    /// it turns one up as often as the curses are among the cards; with more attacks to come than cards, each curse meets one of them. A deck
    /// takes no more curses than the game has cards for (<c>CMonsterClass.cs:889</c>).
    /// </summary>
    internal static (double ThisRound, double NextRound) CurseWorth(List<(string Deck, double Curses)> cursed, ConditionRules rules, Coming coming, Coming? next)
    {
        double thisRound = 0, nextRound = 0;
        foreach (var deck in cursed.GroupBy(pair => pair.Deck, pair => pair.Curses))
        {
            var curses = Math.Min(deck.Sum(), MostCurses);
            var now = DrawnFrom(deck.Key, coming, rules);
            var then = next is null ? (Damage: 0.0, Attacks: 0.0) : DrawnFrom(deck.Key, next, rules);
            var share = curses / Math.Max(rules.MonsterDeckSize + curses, now.Attacks + then.Attacks);
            thisRound += share * now.Damage;
            nextRound += share * then.Damage;
        }
        return (thisRound, nextRound);
    }

    /// <summary>The damage and the attacks the monsters that draw from a deck are expected to make.</summary>
    private static (double Damage, double Attacks) DrawnFrom(string deck, Coming coming, ConditionRules rules)
    {
        // A forecast that does not say which monster does what has every attack drawn from the shared deck.
        if (coming.Monsters.IsEmpty)
        {
            return deck == SharedDeck
                ? (coming.Damage.Values.Sum(), coming.Damage.Where(pair => pair.Value > 0).Sum(pair => coming.AttacksOn(pair.Key)))
                : (0, 0);
        }

        var drawing = coming.Monsters.Where(monster => DeckOf(monster.ClassId, rules) == deck).ToList();
        return (
            drawing.Sum(monster => monster.Alive * monster.Damage),
            drawing.Sum(monster => monster.Alive * monster.Attacks.Values.Sum(byRange => byRange.Values.Sum())));
    }
}
