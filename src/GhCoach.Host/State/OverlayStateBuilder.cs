using System.Collections.Immutable;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;

namespace GhCoach.Host.State;

/// <summary>
/// Turns one scenario segment (and the rules data, if it has loaded) into the tiles the overlay shows (docs/phase-1-plan.md §4.2).
/// Pure: it recomputes everything from the whole segment each time, so live following and replay of the same journal give the same
/// result by construction.
/// </summary>
public static class OverlayStateBuilder
{
    private const string PlayerType = "Player";
    private const string SummonType = "HeroSummon";
    private const string StrongColumn = "Strong";
    private const string WaningColumn = "Waning";
    private const int RatioDigits = 4;
    private const int OddsDigits = 3;
    private const int LuckDigits = 2;

    /// <summary>The base attacks the Deck tile's table covers.</summary>
    private static readonly ImmutableArray<int> BaseAttacks = [1, 2, 3, 4, 5, 6];

    /// <param name="rules">The rules data, or null while it isn't available; names fall back to class IDs and the Deck tile says why it is empty.</param>
    /// <param name="rulesState">Why <paramref name="rules"/> is null, for the Deck tile.</param>
    /// <param name="review">The moments of the scenario judged so far (docs/phase-4-plan.md §4f); none when the caller has no review to show.</param>
    /// <param name="records">The campaign's records and which attempt this scenario is (docs/phase-4-review-plan.md §4l); null when records are off.</param>
    /// <param name="team">The turns judged for the team so far (docs/phase-4-play-plan.md §4p); none when the caller has none to show.</param>
    public static OverlayState Build(ScenarioSegment segment, RulesDatabase? rules, RulesState rulesState, ReviewSnapshot? review = null, RecordsInput? records = null, TeamSnapshot? team = null)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var (live, party, report, conditions) = Analyse(segment, rules);
        var luck = rules is null ? ImmutableDictionary<ActorKey, LuckResult>.Empty : LuckIndex.From(segment.ModifierDraws, rules.Modifiers);
        var context = new Context(segment, live, report, rules, rulesState, party.Rows, luck, conditions, team);

        var scenario = new ScenarioInfo(segment.Index, segment.Round, segment.Phase, segment.ResumedAtRound, segment.Finished, live?.Sharing);
        var tiles = new TileSet(Board(live), Damage(context), Support(context), Pace(context), Deck(context), Threat(context), Win(context), Cards(context), ReviewTileBuilder.Build(rules, rulesState, review ?? ReviewSnapshot.Empty), GoalTileBuilder.Build(segment, report, party.Rows, context.NameOf), Moments(context), Records(context, records), Team(context));
        return new OverlayState(scenario, tiles, CharactersOf(party.Rows));
    }

    /// <summary>
    /// Each character's figures for the records, from the lines read so far (docs/phase-4-review-plan.md §4l). Worked out the way <see cref="Build"/>
    /// does it, so what is saved is what the Records tile showed.
    /// </summary>
    internal static ImmutableDictionary<string, ImmutableDictionary<string, int>> RecordFigures(ScenarioSegment segment, RulesDatabase? rules)
    {
        ArgumentNullException.ThrowIfNull(segment);
        var (_, party, report, conditions) = Analyse(segment, rules);
        return RecordStats.Of(segment.Events, report, conditions, CharactersOf(party.Rows));
    }

    private static (LiveState? Live, PartyMembers Party, ScenarioReport Report, ConditionReport Conditions) Analyse(ScenarioSegment segment, RulesDatabase? rules)
    {
        var live = segment.Live is { } line ? LiveState.From(line) : null;
        var cards = rules is null ? null : CardOwnership.From(rules);
        var party = PartyMembers.Of(segment.Events, live, rules);
        var report = ScenarioStats.From(segment.Events, segment.Round > 0 ? segment.Round : null, segment.Finished, cards, segment.ActiveCards, party.Classes, segment.Piles);
        return (live, party, report, ConditionLedger.From(segment));
    }

    /// <summary>The party's characters (not their summons), each once.</summary>
    private static ImmutableArray<string> CharactersOf(ImmutableArray<ActorKey> members) =>
        [.. members.Where(key => key.Type == PlayerType).Select(key => key.ClassId).Distinct(StringComparer.Ordinal)];

    private sealed record Context(ScenarioSegment Segment, LiveState? Live, ScenarioReport Report, RulesDatabase? Rules, RulesState RulesState, ImmutableArray<ActorKey> Members, ImmutableDictionary<ActorKey, LuckResult> Luck, ConditionReport Conditions, TeamSnapshot? Team = null)
    {
        public ActorStats StatsOf(ActorKey key) => Report.Actors.TryGetValue(key, out var stats) ? stats : ActorStats.None(key);

        public string NameOf(ActorKey key) => ActorNames.Of(Rules, key.ClassId, key.Type == SummonType);

        /// <summary>The rows of a tile in groups (<see cref="RowGroups"/>). <paramref name="hasRow"/> says which sub-rows have anything to show.</summary>
        public ImmutableArray<RowSlot> Slots(Func<ActorKey, bool> hasRow) =>
            RowGroups.Arrange(Members, Rules is { } rules ? SummonOwners.Of(rules) : ImmutableDictionary<string, string>.Empty, Report.Controllers, hasRow);

        /// <summary>A row's figures: the actor's own, or for a total the sum of its group.</summary>
        public ActorStats StatsOf(RowSlot slot) =>
            slot.Kind == RowKind.Total ? ActorStats.Sum(slot.Key, slot.Group.Select(StatsOf)) : StatsOf(slot.Key);

        public string NameOf(RowSlot slot) => slot.Kind switch
        {
            RowKind.Controlled => GhCoach.Engine.Advisor.ActorNames.OfMonster(Rules, slot.Key.ClassId),
            RowKind.Total => $"{NameOf(slot.Key)} total",
            _ => NameOf(slot.Key),
        };
    }

    // ---- tiles ----

    private static BoardTile Board(LiveState? live)
    {
        if (live is null)
            return new BoardTile(false, [], [], []);
        var monsters = live.Monsters
            .GroupBy(monster => monster.Faction)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new FactionGroup(group.Key, group.Count(), group.Sum(monster => monster.Health)))
            .ToImmutableArray();
        return new BoardTile(true, monsters, ElementsIn(live, StrongColumn), ElementsIn(live, WaningColumn));
    }

    private static ImmutableArray<string> ElementsIn(LiveState live, string column) =>
        [.. live.Elements.Where(pair => pair.Value == column).Select(pair => pair.Key).Order(StringComparer.Ordinal)];

    private static DamageTile Damage(Context context)
    {
        var rows = context.Slots(_ => true).Select(slot =>
        {
            var stats = context.StatsOf(slot);
            var judged = slot.Keys.Where(context.Luck.ContainsKey).Select(key => context.Luck[key]).ToList();
            return new DamageRow(
                slot.Key.ClassId,
                context.NameOf(slot),
                slot.Kind is RowKind.Summon or RowKind.Controlled,
                stats.EffectiveDamage,
                stats.Overkill,
                Ratio(stats.Overkill, stats.DamageDealt),
                stats.Kills,
                stats.KillsBeforeAct,
                Ratio(stats.KillsBeforeAct, stats.Kills),
                Round(stats.Conversion),
                judged.Count > 0 ? Math.Round(judged.Sum(result => result.Luck), LuckDigits) : null,
                judged.Sum(result => result.Attacks),
                stats.DamageAssist,
                slot.Owner,
                RowGroups.Wire(slot.Kind));
        });
        var (first, byRound) = RoundSeries(context.Report.EffectiveDamageByRound);
        return new DamageTile([.. rows], first, byRound)
        {
            Conditions = ConditionRows(context, context.Conditions.OnMonsters),
            Taken = ConditionRows(context, context.Conditions.OnYourSide),
        };
    }

    /// <summary>
    /// The ledger's rows by who put the condition on, one per applier and condition. The game types a summon as a player in some events and as
    /// a hero summon in others, so rows of one class are added together, and the party's own are named from the party list.
    /// </summary>
    private static ImmutableArray<ConditionDamageRow> ConditionRows(Context context, IEnumerable<ConditionRow> rows) =>
    [
        .. rows
            .GroupBy(row => (row.Applier.ClassId, row.Condition))
            .Select(group =>
            {
                var (name, isSummon) = ApplierName(context, group.First().Applier);
                var rounds = group.Sum(row => row.RoundsActive);
                var damage = group.Sum(row => row.Damage);
                return new ConditionDamageRow(group.Key.ClassId, name, isSummon, group.Key.Condition, group.Sum(row => row.PutOn), rounds, damage, rounds == 0 ? null : Math.Round((double)damage / rounds, LuckDigits), group.Sum(row => row.Cured));
            })
            .OrderByDescending(row => row.Damage)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .ThenBy(row => row.Condition, StringComparer.Ordinal),
    ];

    private static MomentsTile Moments(Context context) =>
        MomentsTileBuilder.Build(
            context.Segment,
            context.Rules,
            context.RulesState,
            classId => MemberName(context, classId),
            classId => GhCoach.Engine.Advisor.ActorNames.OfMonster(context.Rules, classId));

    private static TeamTile Team(Context context) =>
        TeamTileBuilder.Build(
            context.Segment,
            context.Report,
            context.Rules,
            CharactersOf(context.Members),
            classId => MemberName(context, classId),
            classId => GhCoach.Engine.Advisor.ActorNames.OfMonster(context.Rules, classId),
            context.Team);

    private static RecordsTile Records(Context context, RecordsInput? records)
    {
        var characters = CharactersOf(context.Members);
        return RecordsBook.TileOf(
            context.Segment,
            records,
            [.. characters.Select(classId => (classId, MemberName(context, classId)))],
            () => RecordStats.Of(context.Segment.Events, context.Report, context.Conditions, characters));
    }

    /// <summary>A party member's name from its class id: the party list says whether it is a summon, and a class it does not list is named as a character.</summary>
    private static string MemberName(Context context, string classId)
    {
        var member = context.Members.FirstOrDefault(key => key.ClassId == classId);
        return context.NameOf(member.ClassId is null ? new ActorKey(classId, PlayerType) : member);
    }

    private static (string Name, bool IsSummon) ApplierName(Context context, ActorKey applier)
    {
        if (string.IsNullOrEmpty(applier.ClassId))
            return ("Unknown", false);
        if (applier.Type is "Enemy" or "Enemy2")
            return (GhCoach.Engine.Advisor.ActorNames.OfMonster(context.Rules, applier.ClassId), false);

        var member = context.Members.FirstOrDefault(key => key.ClassId == applier.ClassId);
        var key = member.ClassId is null ? applier : member;
        return (context.NameOf(key), key.Type == SummonType);
    }

    private static (int FirstRound, ImmutableArray<int> Values) RoundSeries(ImmutableSortedDictionary<int, int> byRound)
    {
        if (byRound.IsEmpty)
            return (0, []);
        var first = byRound.Keys.First();
        var last = byRound.Keys.Last();
        return (first, [.. Enumerable.Range(first, last - first + 1).Select(round => byRound.GetValueOrDefault(round))]);
    }

    private static SupportTile Support(Context context)
    {
        var hits = context.Members.Sum(key => context.StatsOf(key).EnemyHitsTaken);
        var damage = context.Members.Sum(key => context.StatsOf(key).EnemyDamageTaken);
        var rows = context.Slots(key => key.Type != ScenarioStats.ControlledType || ShowsInSupport(context.StatsOf(key))).Select(slot =>
        {
            var stats = context.StatsOf(slot);
            return new SupportRow(
                slot.Key.ClassId,
                context.NameOf(slot),
                slot.Kind is RowKind.Summon or RowKind.Controlled,
                stats.DamageShielded,
                stats.HealingGiven + stats.HealingSelf,
                stats.WastedHeals,
                stats.Cleanses,
                Ratio(stats.EnemyHitsTaken, hits),
                Ratio(stats.EnemyDamageTaken, damage),
                stats.EnemyDamageTaken,
                stats.ShieldAssist,
                stats.HealAssist,
                stats.CleanseAssist,
                slot.Owner,
                RowGroups.Wire(slot.Kind),
                stats.CardsRecovered,
                stats.RecoverAssist);
        });
        return new SupportTile([.. rows]);
    }

    /// <summary>A monster a character controlled has a row in Support only when it did something there: it is not a member, so it has no row of its own to keep.</summary>
    private static bool ShowsInSupport(ActorStats stats) =>
        stats.DamageShielded + stats.HealingGiven + stats.HealingSelf + stats.WastedHeals + stats.Cleanses + stats.EnemyDamageTaken + stats.EnemyHitsTaken
        + stats.ShieldAssist + stats.HealAssist + stats.CleanseAssist + stats.CardsRecovered + stats.RecoverAssist > 0;

    private static PaceTile Pace(Context context)
    {
        var roundsPlayed = context.Segment.Round >= 1 ? context.Segment.Round - context.Segment.StartRound + 1 : 0;
        var rows = LivePlayersInOrder(context).Select(entry =>
        {
            var (key, player) = entry;
            var stats = context.StatsOf(key);
            var hand = Math.Max(0, player.HandCount);
            var discard = Math.Max(0, player.DiscardCount) + Math.Max(0, player.RoundCount); // this round's cards are discarded when the round ends
            var active = Math.Max(0, player.ActiveCount);
            var activeLost = Math.Min(active, Math.Max(0, player.ActiveLostCount));
            var turnsLeft = StaminaMath.TurnsLeft(hand, discard, player.LongResting);
            return new PaceRow(
                key.ClassId,
                context.NameOf(key),
                hand,
                discard,
                Math.Max(0, player.LostCount),
                turnsLeft,
                StaminaMath.LostCardCost(hand, discard),
                player.LongResting,
                stats.DamageNegated,
                stats.Xp,
                roundsPlayed > 0 ? Round((double)stats.Xp / roundsPlayed) : null,
                active,
                activeLost,
                StaminaMath.TurnsLeft(hand, discard + active - activeLost, player.LongResting) - turnsLeft,
                StaminaMath.TurnsLeft(hand, discard + activeLost, player.LongResting) - turnsLeft,
                PaceRecoveryBuilder.Of(context.Rules, player, hand, discard, turnsLeft));
        });
        return new PaceTile([.. rows]);
    }

    private static DeckTile Deck(Context context)
    {
        if (context.Live is null)
            return new DeckTile("no-live", null, []);
        if (context.Rules is not { } rules)
            return new DeckTile(context.RulesState.ToUnavailableWire(), context.Live.Phase, []);

        var rows = LivePlayersInOrder(context).Select(entry => DeckRowOf(context, rules, entry.Key, entry.Player));
        return new DeckTile("ok", context.Live.Phase, [.. rows]);
    }

    private static DeckRow DeckRowOf(Context context, RulesDatabase rules, ActorKey key, LivePlayer player)
    {
        var name = context.NameOf(key);
        if (player.ModifierDeck is not { } deck)
            return new DeckRow(key.ClassId, name, Hidden: true, Math.Max(0, player.ModifierDeckCount), 0, 0, 0, 0, false, 0, false, [], player.IsMine);

        var summary = DeckSummarizer.Summarize(deck, rules.Modifiers, BaseAttacks);
        return new DeckRow(
            key.ClassId,
            name,
            Hidden: false,
            summary.CardsLeft,
            summary.DoubleLeft,
            summary.NullLeft,
            summary.Bless,
            summary.Curse,
            summary.ShufflePending,
            summary.UnknownCards,
            summary.AfterReshuffle,
            [.. summary.Odds.Select(RoundedOdds)],
            player.IsMine);
    }

    private static ThreatTile Threat(Context context)
    {
        var round = context.Segment.Round;
        ThreatTile Unavailable(string availability) => new(availability, round, 0, 1.0, []);

        if (context.Segment.Live is not { } liveLine)
            return Unavailable("no-live");
        if (context.Rules is not { } rules)
            return Unavailable(context.RulesState.ToUnavailableWire());
        if (context.Segment.Map is not { } mapLine)
            return Unavailable("no-map");

        var decks = MonsterDeckTracker.From(rules, context.Segment.Events, round);
        var forecast = ThreatForecaster.Forecast(rules, BoardMap.From(mapLine), LiveBoard.From(liveLine), decks, MonsterRules.Observed);
        var rows = forecast.Targets
            .Where(target => target.Role != FigureRole.Monster)
            .Select(target => ThreatRowOf(context, rules, target));
        return new ThreatTile("ok", round, forecast.Acting, Math.Round(forecast.ModelledShare, RatioDigits), [.. rows]);
    }

    private static WinTile Win(Context context) =>
        WinTileBuilder.Build(context.Segment, context.Rules, context.RulesState, classId => context.NameOf(new ActorKey(classId, PlayerType)));

    private static CardsTile Cards(Context context) =>
        CardsTileBuilder.Build(context.Live, context.Rules, context.RulesState, LivePlayersInOrder(context).Select(entry => (entry.Key.ClassId, context.NameOf(entry.Key), entry.Player)));

    private static ThreatRow ThreatRowOf(Context context, RulesDatabase rules, TargetThreat target)
    {
        var isSummon = target.Role == FigureRole.HeroSummon;
        var sources = target.Sources.Select(source => new ThreatSourceRow(
            source.MonsterClassId,
            rules.Monsters.GetValueOrDefault(source.MonsterClassId) is { } monster && rules.DisplayName(monster.LocKey) is { Length: > 0 } name ? name : source.MonsterClassId,
            Math.Round(source.Expected, OddsDigits)));
        return new ThreatRow(
            target.ClassId,
            context.NameOf(new ActorKey(target.ClassId, isSummon ? SummonType : PlayerType)),
            isSummon,
            target.Health,
            Math.Round(target.Expected, OddsDigits),
            Math.Round(target.ChanceHit, RatioDigits),
            Math.Round(target.ChanceDown, RatioDigits),
            [.. sources]);
    }

    /// <summary>The live players that are members, in the members' order.</summary>
    private static IEnumerable<(ActorKey Key, LivePlayer Player)> LivePlayersInOrder(Context context)
    {
        if (context.Live is null)
            yield break;
        var byClass = context.Live.Players.GroupBy(player => player.ClassId).ToDictionary(group => group.Key, group => group.First());
        foreach (var key in context.Members.Where(member => member.Type == PlayerType))
        {
            if (byClass.TryGetValue(key.ClassId, out var player))
                yield return (key, player);
        }
    }

    // ---- rounding keeps the messages short and the golden files stable ----

    private static double? Ratio(int part, int whole) => whole == 0 ? null : Round((double)part / whole);

    private static double? Round(double? value) => value is { } number ? Math.Round(number, RatioDigits) : null;

    private static OddsRow RoundedOdds(OddsRow row) =>
        row with { Normal = RoundedPoint(row.Normal), Advantage = RoundedPoint(row.Advantage), Disadvantage = RoundedPoint(row.Disadvantage) };

    private static OddsPoint RoundedPoint(OddsPoint point) => new(Math.Round(point.Average, OddsDigits), Math.Round(point.ChanceOfZero, RatioDigits));
}
