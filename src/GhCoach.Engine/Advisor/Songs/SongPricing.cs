using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Conditions;
using GhCoach.Engine.Advisor.Summons;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi.Agreement;

namespace GhCoach.Engine.Advisor.Songs;

/// <summary>What the monsters are expected to do to one party class.</summary>
/// <param name="ClassId">The class.</param>
/// <param name="Taken">The damage its figures are expected to take: a summon takes no more than the health it has left (docs/phase-3-plan.md §3j, A5).</param>
/// <param name="Forecast">The damage the monsters have for it after shields, whatever health the class's summons have left.</param>
internal readonly record struct ClassDamage(string ClassId, double Taken, double Forecast);

/// <summary>
/// What the songs on a board are worth against what the monsters are still expected to do (docs/phase-3-plan.md §3g, "How each kind is
/// priced"): the damage the party takes, the damage a retaliate deals, the health a heal gives. Each is worked out for a set of songs on a
/// board, so the worth of singing is the difference between the sets before and after, and the song a new one replaces is taken off.
/// </summary>
internal static class SongPricing
{
    /// <summary>How much below all of its attacks a summon must live through to count as dying before they have all come.</summary>
    private const double AllOfThem = 1e-9;

    /// <summary>
    /// The damage the party is still expected to take: for each class, its damage (times the share the enemies' disadvantage leaves) less the
    /// shield per attack, which is the songs' and the turn's cards' together, over the attacks made on it, and never below nothing. A figure
    /// cured of Poison since the forecast was made takes 1 less from each attack on it, and one poisoned since then takes 1 more
    /// (docs/phase-3-plan.md §3h). A summon takes no more than the health it has left (§3j, A5), and the attacks that come after it dies
    /// go to whoever the monsters would attack without it (§3k).
    /// </summary>
    /// <param name="cardShields">The shield the turn's cards give each class, by class id.</param>
    /// <param name="nextRound">
    /// Priced for the round after this one: the muddled share is the one next round's reply gives (<see cref="RoundAhead.Ratios"/>), and what
    /// retaliate has done to a summon this turn is not weighed.
    /// </param>
    /// <param name="cured">The party figures cured of the Poison the forecast counted on them, one class id for each; those the heal songs cure when null.</param>
    /// <param name="poisoned">The party figures poisoned since the forecast was made, one class id for each; none when null.</param>
    /// <param name="summonsOn">The board whose health says what each summon has left to take; the state's live board when null.</param>
    public static double Taken(
        Coming coming,
        SongBoard songs,
        TurnState state,
        ImmutableDictionary<string, double> cardShields,
        bool nextRound = false,
        IReadOnlyList<string>? cured = null,
        IReadOnlyList<string>? poisoned = null,
        LiveBoard? summonsOn = null) =>
        TakenByClass(coming, songs, state, cardShields, nextRound, cured, poisoned, summonsOn).Sum(damage => damage.Taken);

    /// <summary>What <see cref="Taken"/> adds up, class by class, with what the monsters have for each class before a summon's health stops it.</summary>
    public static IEnumerable<ClassDamage> TakenByClass(
        Coming coming,
        SongBoard songs,
        TurnState state,
        ImmutableDictionary<string, double> cardShields,
        bool nextRound = false,
        IReadOnlyList<string>? cured = null,
        IReadOnlyList<string>? poisoned = null,
        LiveBoard? summonsOn = null)
    {
        var reductions = ReductionsOf(songs, state, cardShields, nextRound, cured, poisoned);
        var summonBoard = summonsOn ?? state.Live;
        var worn = nextRound ? null : state;
        var doomed = Doomed(coming, reductions, summonBoard, worn);
        var landed = LaterAttacks.Landed(coming, doomed);
        // Passing the attacks on can bring damage to a class the monsters had none for.
        var classes = ReferenceEquals(landed, coming) ? coming.Damage.Keys : coming.Damage.Keys.Union(landed.Damage.Keys);
        return classes.Select(classId =>
        {
            var summons = SummonsOf(summonBoard, classId);
            if (summons == 0)
            {
                var left = reductions.Left(landed, classId);
                return new ClassDamage(classId, left, left);
            }

            // A summon that dies takes from what the monsters had for it before anything was passed on; one that lives takes the attacks
            // passed on to it too. Neither takes more than the health it has left, and nothing is passed on a second time. Summons of one
            // class share its figures, so when one of them dies they all count from before.
            var forThem = reductions.Left(doomed.Any(summon => summon.ClassId == classId) ? coming : landed, classId);
            return new ClassDamage(classId, TakenBySummons(summonBoard, classId, forThem / summons, worn), forThem);
        });
    }

    /// <summary>
    /// The forecast as it lands with these songs and shields, which is what a retaliate and a curse answer: the attacks that come after a
    /// summon's death are passed on (docs/phase-3-plan.md §3k). The parameters are those of <see cref="Taken"/>, whose damage it goes with.
    /// </summary>
    public static Coming Landed(
        Coming coming,
        SongBoard songs,
        TurnState state,
        ImmutableDictionary<string, double> cardShields,
        bool nextRound = false,
        IReadOnlyList<string>? cured = null,
        IReadOnlyList<string>? poisoned = null,
        LiveBoard? summonsOn = null) =>
        LaterAttacks.Landed(
            coming,
            Doomed(coming, ReductionsOf(songs, state, cardShields, nextRound, cured, poisoned), summonsOn ?? state.Live, nextRound ? null : state));

    /// <summary><see cref="Retaliated"/> against the forecast as it lands (<see cref="Landed"/>), which is made only when a retaliate song is up.</summary>
    public static double RetaliatedAsItLands(
        Coming coming,
        SongBoard songs,
        TurnState state,
        ImmutableDictionary<string, double> cardShields,
        bool nextRound = false,
        IReadOnlyList<string>? cured = null,
        IReadOnlyList<string>? poisoned = null,
        LiveBoard? summonsOn = null) =>
        songs.Up.Any(song => song.Song.Kind == SongKind.Retaliate)
            ? Retaliated(Landed(coming, songs, state, cardShields, nextRound, cured, poisoned, summonsOn), songs, state)
            : 0;

    /// <summary>What comes off the damage on each class, by class id: the shield per attack, Poison's 1 included, and the share the enemies' disadvantage leaves.</summary>
    private sealed record Reductions(
        Dictionary<string, double> Shields,
        ImmutableDictionary<string, double> CardShields,
        ImmutableDictionary<string, double> Unpoisoned,
        ImmutableDictionary<string, double> NewlyPoisoned,
        ImmutableDictionary<string, double> Ratios)
    {
        /// <summary>The damage of <paramref name="coming"/> on the class that gets through.</summary>
        public double Left(Coming coming, string classId)
        {
            var off = Shields.GetValueOrDefault(classId) + CardShields.GetValueOrDefault(classId)
                + Unpoisoned.GetValueOrDefault(classId) - NewlyPoisoned.GetValueOrDefault(classId);
            var ratio = Ratios.GetValueOrDefault(classId, 1.0);
            return Math.Max(0, ratio * coming.Damage.GetValueOrDefault(classId) - off * coming.AttacksOn(classId));
        }
    }

    private static Reductions ReductionsOf(
        SongBoard songs,
        TurnState state,
        ImmutableDictionary<string, double> cardShields,
        bool nextRound,
        IReadOnlyList<string>? cured,
        IReadOnlyList<string>? poisoned) =>
        new(
            ShieldsOf(songs, state.Live),
            cardShields,
            ShareOfClass(cured ?? CuredBySongs(songs, state, state.Live, nextRound), state.Live),
            ShareOfClass(poisoned ?? [], state.Live),
            songs.Up.Any(song => song.Song.Kind == SongKind.Disadvantage)
                ? nextRound ? state.Ahead.Ratios : songs.Ratios
                : ImmutableDictionary<string, double>.Empty);

    /// <summary>
    /// The summons the monsters' attacks take out before they have all come, judged after the shields (docs/phase-3-plan.md §3k, decision 3):
    /// each of a class has its share of the damage and the attacks, and lives through them for as long as its health left lasts.
    /// </summary>
    /// <param name="board">The board whose health says what each summon has left.</param>
    /// <param name="worn">The state whose retaliates have worn the summons; none have when null.</param>
    private static List<DoomedSummon> Doomed(Coming coming, Reductions reductions, LiveBoard board, TurnState? worn)
    {
        var doomed = new List<DoomedSummon>();
        for (var index = 0; index < board.Figures.Length; index++)
        {
            var figure = board.Figures[index];
            if (figure.Role != FigureRole.HeroSummon)
                continue;

            var summons = SummonsOf(board, figure.ClassId);
            var damage = reductions.Left(coming, figure.ClassId) / summons;
            var attacks = coming.AttacksOn(figure.ClassId) / summons;
            var lives = (worn?.WearOf(index) ?? SummonWear.Unhurt).LivingShare(damage, attacks, figure.Health);
            if (lives < 1 - AllOfThem)
                doomed.Add(new DoomedSummon(index, figure.ClassId, summons, lives));
        }
        return doomed;
    }

    // These two loop over the board rather than build anything: damage still to take is worked out for most plays weighed.
    private static int SummonsOf(LiveBoard board, string classId)
    {
        var count = 0;
        foreach (var figure in board.Figures)
        {
            if (IsSummonOf(figure, classId))
                count++;
        }
        return count;
    }

    /// <summary>
    /// What the summons of a class take together with <paramref name="each"/> coming at each of them: no more than the health each has left.
    /// The forecast tells summons apart by class alone, so each of two of one class has half of what comes to the class.
    /// </summary>
    /// <param name="worn">The state whose retaliates have worn the summons; none have when null.</param>
    private static double TakenBySummons(LiveBoard board, string classId, double each, TurnState? worn)
    {
        var taken = 0.0;
        for (var index = 0; index < board.Figures.Length; index++)
        {
            if (IsSummonOf(board.Figures[index], classId))
                taken += (worn?.WearOf(index) ?? SummonWear.Unhurt).Takes(each, board.Figures[index].Health);
        }
        return taken;
    }

    private static bool IsSummonOf(BoardFigure figure, string classId) => figure.Role == FigureRole.HeroSummon && figure.ClassId == classId;

    /// <summary>
    /// For each class, how much of it <paramref name="figures"/> is: the forecast counts attacks by class, so of two summons of one class a
    /// cure of one takes Poison's 1 off half the attacks on the class.
    /// </summary>
    private static ImmutableDictionary<string, double> ShareOfClass(IReadOnlyList<string> figures, LiveBoard board) =>
        figures.Count == 0
            ? ImmutableDictionary<string, double>.Empty
            : figures.GroupBy(classId => classId).ToImmutableDictionary(
                group => group.Key,
                group => (double)group.Count() / Math.Max(1, board.Figures.Count(figure => SituationBuilder.IsTarget(figure) && figure.ClassId == group.Key)));

    /// <summary>
    /// The damage the retaliate songs deal: for each monster, each attack it makes on a class the song covers from within the song's range,
    /// times the song's amount, never more than the monster has left, and counted for the chance the monster is there.
    /// </summary>
    public static double Retaliated(Coming coming, SongBoard songs, TurnState state)
    {
        var answers = songs.Up
            .Where(song => song.Song.Kind == SongKind.Retaliate)
            .Select(song => (song.Song, Classes: CoveredClasses(song, state.Live)))
            .ToList();
        if (answers.Count == 0)
            return 0;

        return coming.Monsters.Sum(monster =>
        {
            var dealt = answers.Sum(answer => answer.Song.Amount * monster.Attacks
                .Where(byClass => answer.Classes.Contains(byClass.Key))
                .Sum(byClass => byClass.Value.Where(attacks => attacks.Key <= answer.Song.Range).Sum(attacks => attacks.Value)));
            return monster.Alive * (monster.Health > 0 ? Math.Min(dealt, monster.Health) : dealt);
        });
    }

    /// <summary>
    /// What the songs up add to the allies' attacks and curse (§3q): an attack bonus on each attack of each figure it covers (one a turn for
    /// Power Ballad), a Wound on an enemy for each such attack, none twice, and Nightmare Serenade's curse next round. This round counts the
    /// figures with a turn still to come, next round every one; which enemy an ally will attack is not known, so the Wounds go on those with
    /// the most health.
    /// </summary>
    /// <param name="coming">What the monsters are expected to do in the round counted, for what a curse keeps off.</param>
    public static double Aided(Coming coming, SongBoard songs, TurnState state, bool nextRound)
    {
        var aided = songs.Up.Where(up => up.Song.Kind is SongKind.AttackBonus or SongKind.Wounding or SongKind.Cursing).ToList();
        if (aided.Count == 0)
            return 0;

        var selecting = state.Live.Phase == ScenarioSegmenter.CardSelection;
        var figures = state.Live.Figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Where(pair => SituationBuilder.IsTarget(pair.Figure))
            .ToList();
        var toCome = figures.Where(pair => pair.Index != state.ActorIndex && TurnToCome(pair.Figure, state, songs, selecting)).Select(pair => pair.Figure).ToList();
        var counted = nextRound ? [.. figures.Select(pair => pair.Figure)] : toCome;

        var worth = 0.0;
        foreach (var up in aided)
        {
            worth += up.Song.Kind switch
            {
                SongKind.AttackBonus => counted.Where(figure => Covers(up, figure))
                    .Sum(figure => up.Song.Amount * (up.Song.OncePerTurn ? Math.Min(1, state.AttackOf(figure).PerTurn) : state.AttackOf(figure).PerTurn)),
                SongKind.Wounding => Wounded(state, AttacksBy(state, up, toCome), nextRound ? AttacksBy(state, up, counted) : 0),
                _ => nextRound ? ConditionPricing.CurseValue(coming, state.ConditionRules) : 0,
            };
        }
        return worth;
    }

    private static int AttacksBy(TurnState state, BoardSong up, IEnumerable<BoardFigure> figures) =>
        (int)figures.Where(figure => Covers(up, figure)).Sum(figure => state.AttackOf(figure).PerTurn);

    /// <summary>
    /// What Wounds from <paramref name="now"/> attacks this round take, or, with <paramref name="later"/> attacks next round, what those add:
    /// only enemies not wounded already count, and one wounded this round is not wounded again.
    /// </summary>
    private static double Wounded(TurnState state, int now, int later)
    {
        var open = state.Live.Figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Where(pair => state.SideOf(pair.Index) == Side.Foe
                && !state.HasCondition(pair.Index, CardConditions.Wound)
                && !state.ConditionRules.IsImmune(pair.Figure, CardConditions.Wound))
            .Select(pair => (1 - state.TakenBefore(pair.Index))
                * (pair.Figure.Health > 0 ? Math.Min(pair.Figure.Health, Wounds.TicksPriced(false)) : Wounds.TicksPriced(false)))
            .OrderDescending()
            .ToList();
        return later == 0 ? open.Take(now).Sum() : open.Skip(now).Take(later).Sum();
    }

    /// <summary>
    /// The health the heal songs give at the start of the turns still to come:each figure they cover heals what the songs give together,
    /// never more than it is missing. A character has a turn to come when she has cards left to play (every character does while the cards
    /// are chosen), and a summon takes its turn with its owner. The one who is acting is not counted: a song she sings now has no turn of
    /// hers to start this round. This round, the first heal on a poisoned figure only cures it; which of two songs heals first is not
    /// known, so the larger is taken to be spent. Next round the figure is taken to be cured.
    /// </summary>
    /// <param name="nextRound">Priced for the round after this one, when every figure the songs cover has a turn to start, the one acting included.</param>
    public static double Healed(SongBoard songs, TurnState state, bool nextRound = false)
    {
        var heals = HealSongs(songs);
        return heals.Count == 0
            ? 0
            : Reached(heals, songs, state, state.Live, nextRound).Sum(figure =>
            {
                var amounts = heals.Where(heal => Covers(heal, figure)).Select(heal => heal.Song.Amount).ToList();
                var spentCuring = !nextRound && figure.IsPoisoned ? amounts.Max() : 0;
                return Missing(figure, amounts.Sum() - spentCuring);
            });
    }

    /// <summary>
    /// The party figures a heal song takes Poison off before the monsters come to them again, one class id for each: this round those with a
    /// turn still to start, next round every one it covers. Whether the figure's turn or the attack on it comes first is not weighed.
    /// </summary>
    /// <param name="board">The board the figures are judged on: the state's, or one the same figures stand on after or before the plays.</param>
    public static IReadOnlyList<string> CuredBySongs(SongBoard songs, TurnState state, LiveBoard board, bool nextRound = false)
    {
        var heals = HealSongs(songs);
        return heals.Count == 0
            ? []
            : [.. Reached(heals, songs, state, board, nextRound).Where(figure => figure.IsPoisoned).Select(figure => figure.ClassId)];
    }

    /// <summary>
    /// The damage the Wounds on the party are still to do as next round is weighed (docs/phase-3-plan.md §3h, Step 3, and §3i, item 15): 1
    /// at the start of each wounded figure's turn still to come this round, the acting figure's own having started already, and 1 at each
    /// turn from next round for as long as it keeps the Wound (<see cref="TurnState.RoundsKept"/>), none of them when a heal song up will have
    /// cured it. Which comes first at the start of a turn, a song's heal or the Wound, is not weighed.
    /// </summary>
    /// <param name="board">The board the figures are judged on: the state's, or one the same figures stand on after or before the plays.</param>
    public static double WoundTicks(SongBoard songs, TurnState state, LiveBoard board)
    {
        var heals = HealSongs(songs);
        var selecting = board.Phase == ScenarioSegmenter.CardSelection;
        // The acting figure is told apart by what it is, not where: the board may be one from before its move, with figures since removed.
        var actor = state.Actor;
        return board.Figures
            .Where(figure => SituationBuilder.IsTarget(figure) && figure.Has(CardConditions.Wound))
            .Sum(figure =>
                (!(figure.Role == actor.Role && figure.ClassId == actor.ClassId) && TurnToCome(figure, state, songs, selecting) ? 1.0 : 0.0)
                + (heals.Any(heal => Covers(heal, figure)) ? 0 : state.RoundsKept(figure)));
    }

    /// <summary>
    /// What Poison on the party adds from the round after next, over what next round's forecast has: 1 for each attack on the figure's class
    /// each round, for as long as it keeps the Poison (<see cref="TurnState.RoundsKept"/>); a heal song up cures it. A figure that rests this
    /// round keeps it for no round, so the 1 next round's forecast has for it comes off.
    /// </summary>
    /// <param name="coming">What the monsters are expected to do next round, which says how often each class is attacked.</param>
    /// <param name="board">The board the figures are judged on, as for <see cref="WoundTicks"/>.</param>
    public static double PoisonLater(Coming coming, SongBoard songs, TurnState state, LiveBoard board)
    {
        var heals = HealSongs(songs);
        var later = 0.0;
        foreach (var figure in board.Figures)
        {
            if (!SituationBuilder.IsTarget(figure) || !figure.IsPoisoned || heals.Any(heal => Covers(heal, figure)))
                continue;
            // The forecast counts attacks by class, so each of two summons of one class takes half of them.
            var ofClass = board.Figures.Count(other => SituationBuilder.IsTarget(other) && other.ClassId == figure.ClassId);
            later += (state.RoundsKept(figure) - 1) * coming.AttacksOn(figure.ClassId) / ofClass;
        }
        return later;
    }

    private static List<BoardSong> HealSongs(SongBoard songs) => [.. songs.Up.Where(song => song.Song.Kind == SongKind.Heal)];

    /// <summary>The party figures a heal song reaches: those it covers that have a turn still to start, and every one it covers next round.</summary>
    private static IEnumerable<BoardFigure> Reached(List<BoardSong> heals, SongBoard songs, TurnState state, LiveBoard board, bool nextRound)
    {
        var selecting = board.Phase == ScenarioSegmenter.CardSelection;
        return board.Figures
            .Select((figure, index) => (Figure: figure, Index: index))
            .Where(pair => SituationBuilder.IsTarget(pair.Figure)
                && (nextRound || (pair.Index != state.ActorIndex && TurnToCome(pair.Figure, state, songs, selecting)))
                && heals.Any(heal => Covers(heal, pair.Figure)))
            .Select(pair => pair.Figure);
    }

    /// <summary>
    /// How much less each party class takes with every enemy muddled, which is what a disadvantage song does: the damage the monsters are
    /// expected to do with them muddled, over the damage without, by class id, never above 1. It is one more forecast of the board as it
    /// stands, so it is made only when a disadvantage song is priced (<see cref="SongBoard.Ratios"/>).
    /// </summary>
    public static ImmutableDictionary<string, double> MuddledRatios(Func<LiveBoard, MonsterReply> reply, LiveBoard board)
    {
        ArgumentNullException.ThrowIfNull(reply);
        ArgumentNullException.ThrowIfNull(board);
        return MuddledRatios(reply(board), reply, board);
    }

    /// <summary><see cref="MuddledRatios(Func{LiveBoard, MonsterReply}, LiveBoard)"/> when the reply for the board as it stands has been made already, so that only the muddled one is.</summary>
    public static ImmutableDictionary<string, double> MuddledRatios(MonsterReply plainReply, Func<LiveBoard, MonsterReply> reply, LiveBoard board)
    {
        ArgumentNullException.ThrowIfNull(plainReply);
        ArgumentNullException.ThrowIfNull(reply);
        ArgumentNullException.ThrowIfNull(board);

        var plain = plainReply.ToParty;
        var muddled = reply(board with { Figures = [.. board.Figures.Select(Muddled)] }).ToParty;
        return plain
            .Where(pair => pair.Value > 0)
            .ToImmutableDictionary(pair => pair.Key, pair => Math.Clamp(muddled.GetValueOrDefault(pair.Key) / pair.Value, 0.0, 1.0));
    }

    private static BoardFigure Muddled(BoardFigure figure) =>
        figure.Role == FigureRole.Monster && (figure.Faction is "enemy" or "enemy2") && !figure.Has("Muddle")
            ? figure with { Conditions = figure.Conditions.Add("Muddle") }
            : figure;

    /// <summary>Whether a party figure has a turn still to start this round; every one has while the cards are being chosen.</summary>
    internal static bool TurnToCome(BoardFigure figure, TurnState state, SongBoard songs, bool selecting)
    {
        if (selecting)
            return true;
        return figure.Role switch
        {
            FigureRole.Player => !figure.CardsPlayed.IsDefaultOrEmpty,
            FigureRole.HeroSummon => songs.SummonOwners.TryGetValue(figure.ClassId, out var owner)
                && owner != state.Actor.ClassId
                && state.Live.Figures.Any(other => other.Role == FigureRole.Player && other.ClassId == owner && !other.CardsPlayed.IsDefaultOrEmpty),
            _ => false,
        };
    }

    /// <summary>The health a heal of <paramref name="amount"/> restores: what was missing, or all of it when the most health the figure can have isn't known.</summary>
    private static int Missing(BoardFigure figure, int amount) =>
        figure.MaxHealth > 0 ? Math.Clamp(figure.MaxHealth - figure.Health, 0, amount) : amount;

    private static Dictionary<string, double> ShieldsOf(SongBoard songs, LiveBoard board)
    {
        var shields = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var song in songs.Up.Where(song => song.Song.Kind == SongKind.Shield))
        {
            foreach (var classId in CoveredClasses(song, board))
                shields[classId] = shields.GetValueOrDefault(classId) + song.Song.Amount;
        }
        return shields;
    }

    /// <summary>The classes of the party figures the song covers, judged from the one who sang it: her allies are everyone on her side but her.</summary>
    private static HashSet<string> CoveredClasses(BoardSong song, LiveBoard board) =>
        [.. board.Figures.Where(figure => SituationBuilder.IsTarget(figure) && Covers(song, figure)).Select(figure => figure.ClassId)];

    private static bool Covers(BoardSong song, BoardFigure figure)
    {
        var isSinger = figure.Role == FigureRole.Player && figure.ClassId == song.Singer;
        return song.Song.Covers.HasFlag(isSinger ? SongCover.Self : SongCover.Allies);
    }
}
