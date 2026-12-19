using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// What the first play of the 19:26 installer showed to be wrong, on that play's journal with the real export (docs/phase-3-plan.md §3i,
/// Step 1). Skipped unless GHCOACH_JOURNAL_DIR holds that journal and GHCOACH_EXPORT_DIR the export.
/// </summary>
public sealed class FirstPlayCasesRealTests(RealExportFixture fixture) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";
    private const string JournalFile = "2026-11-25-journal-23744.ndjson";
    private const string SelectionPhase = "SelectAbilityCardsOrLongRest";
    private const string Bear = "BeastTyrantBearID";
    private const string BeastTyrant = "BeastTyrantID";
    private const string Soothsinger = "SoothsingerID";
    private const int SongOfSpeed = 350;
    private const int MelodyAndHarmony = 366;
    private const int EchoingAria = 362;
    private const int PatchFur = 483;
    private const int Maul = 484;
    private const int EnergizingStrike = 490;

    /// <summary>Long enough that every pair is weighed, so what is asserted does not depend on how fast the machine is.</summary>
    private static readonly TimeSpan Unhurried = TimeSpan.FromSeconds(60);

    [Fact]
    public void At_the_first_card_choice_the_bear_is_put_beside_the_beast_tyrant_and_the_answer_says_so()
    {
        var (rules, events) = Recorded();
        var (asked, liveAt) = AtFirstChoice(events, 1);
        var line = LiveBoard.From(asked[liveAt]);
        Assert.DoesNotContain(line.Figures, figure => figure.ClassId == Bear);

        var (board, placed) = Companions.At(MapAt(asked), line, 1, rules);

        var companion = Assert.Single(placed);
        Assert.Equal((Bear, BeastTyrant), (companion.SummonClassId, companion.OwnerClassId));
        var tyrant = board.Figures[IndexOf(board, BeastTyrant)];
        Assert.True(Beside((tyrant.X, tyrant.Y), (companion.X, companion.Y)), $"({companion.X},{companion.Y}) is not beside ({tyrant.X},{tyrant.Y})");
        var asTheGamePlacedIt = events.Where(entry => entry.Kind == JournalKind.Live)
            .SelectMany(entry => LiveBoard.From(entry).Figures)
            .First(figure => figure.ClassId == Bear);
        var asPlaced = board.Figures[IndexOf(board, Bear)];
        Assert.Equal((asTheGamePlacedIt.Health, asTheGamePlacedIt.Level), (asPlaced.Health, asPlaced.Level));
        var answer = LiveAdvisor.Ask(asked, rules, Unhurried);
        Assert.StartsWith($"Round 1: the {ActorNames.OfSummon(rules, Bear)} is placed at ({companion.X},{companion.Y})", answer.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void At_the_second_card_choice_the_board_is_the_games_own()
    {
        var (rules, events) = Recorded();
        var (asked, liveAt) = AtFirstChoice(events, 2);
        var line = LiveBoard.From(asked[liveAt]);

        var (board, placed) = Companions.At(MapAt(asked), line, 2, rules);

        Assert.Empty(placed);
        Assert.Same(line, board);
        Assert.Contains(board.Figures, figure => figure.ClassId == Bear);
        Assert.Null(LiveAdvisor.Ask(asked, rules, Unhurried).Note);
    }

    [Fact]
    public void At_the_first_card_choice_the_bear_has_its_turn_before_the_beast_tyrants()
    {
        var (rules, events) = Recorded();
        var (asked, liveAt) = AtFirstChoice(events, 1);
        var live = asked[liveAt];
        var selection = new RecordedSelection(
            live.Round, live, LiveBoard.From(live), MapAt(asked), liveAt, ImmutableDictionary<string, ImmutableArray<int>>.Empty, []);

        var advice = CardSelectionAdvisor.For(selection, BeastTyrant, rules, asked, budget: Unhurried);

        Assert.Null(advice.Unavailable);
        Assert.All(advice.Ranked.Pairs, pair => Assert.Equal(Bear, Assert.Single(pair.Best.Opening).SummonClassId));
        var opening = advice.Ranked.Pairs[0].Best.Opening[0];
        TestContext.Current.TestOutputHelper?.WriteLine($"The bear at {opening.From}: {string.Join(" and ", opening.Steps)}.");
    }

    [Fact]
    public void At_the_first_card_choice_a_late_lead_finds_the_hounds_moved_and_an_early_one_does_not()
    {
        var (rules, events) = Recorded();
        var (asked, liveAt) = AtFirstChoice(events, 1);
        var map = MapAt(asked);
        var board = Companions.At(map, LiveBoard.From(asked[liveAt]), 1, rules).Board;
        var before = PlayedHistory.Before(asked, liveAt);
        var forecast = TurnAdvisor.StartReply(rules, map, board, before, 1);
        var solve = TurnAdvisor.EndsSolver(rules, map, before, 1);

        var late = OpeningBoard.For(board, forecast, Lead.At(27, forecast), solve);
        var early = OpeningBoard.For(board, forecast, Lead.At(8, forecast), solve);

        Assert.Empty(early.Acted);
        Assert.Equal(board.Figures, early.Board.Figures);
        var hounds = Indices(board, figure => figure.Role == FigureRole.Monster);
        Assert.Equal(6, hounds.Count);
        Assert.Equal(6, late.Acted.Count);
        Assert.NotEqual(board.Figures, late.Board.Figures);

        // You moved to other starting hexes after choosing your cards, so the moves are checked from where the party stood when the Hounds
        // moved: the first turn of the round, with every Hound still where it started. The game moves them by standee number, which the
        // journal does not record, so they are listed in the order it moved them.
        var turns = LiveBoard.From(events.First(entry => entry.Kind == JournalKind.Live && entry.Round == 1 && entry.Phase == "ActionSelection"));
        (int X, int Y)[] asMoved = [(7, 5), (8, 7), (7, 3), (8, 5), (9, 6), (8, 4)];
        var inOrder = turns with
        {
            Figures =
            [
                .. turns.Figures.Where(figure => figure.Role != FigureRole.Monster),
                .. asMoved.Select(at => turns.Figures.Single(figure => figure.Role == FigureRole.Monster && (figure.X, figure.Y) == at)),
            ],
        };
        var asStood = OpeningBoard.For(inOrder, TurnAdvisor.StartReply(rules, map, inOrder, before, 1), Lead.At(27, forecast), solve);
        var lastSeen = events.Where(entry => entry.Kind == JournalKind.Live && entry.Round == 1)
            .SelectMany(entry => LiveBoard.From(entry).Figures.Where(figure => figure.Role == FigureRole.Monster))
            .GroupBy(figure => figure.Guid)
            .Select(monster => (monster.Last().X, monster.Last().Y))
            .Order()
            .ToList();
        var predicted = asStood.Board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(figure => (figure.X, figure.Y)).Order().ToList();
        TestContext.Current.TestOutputHelper?.WriteLine($"At lead 27 the Hounds end on {string.Join(' ', predicted)}; yours ended round 1 on {string.Join(' ', lastSeen)}");
        Assert.Equal(lastSeen, predicted);
    }

    [Fact]
    public void At_the_first_card_choice_the_hounds_go_where_they_are_told_to_come()
    {
        var (rules, events) = Recorded();
        var (asked, liveAt) = AtFirstChoice(events, 1);
        var map = MapAt(asked);
        var board = Companions.At(map, LiveBoard.From(asked[liveAt]), 1, rules).Board;
        var forecast = TurnAdvisor.StartReply(rules, map, board, PlayedHistory.Before(asked, liveAt), 1);

        var told = OpeningBoard.For(board, forecast, Lead.At(8, forecast), comesFirst: _ => true);
        var held = OpeningBoard.For(board, forecast, Lead.At(27, forecast), comesFirst: _ => false);

        Assert.Equal(board.Figures, held.Board.Figures);
        Assert.Empty(held.Acted);
        // Their cards below 8 are the 6 and the 7: each Hound stands where one of those takes it, or stays where it was.
        Assert.Equal(6, told.Acted.Count);
        foreach (var index in Indices(board, figure => figure.Role == FigureRole.Monster))
        {
            var was = board.Figures[index];
            var now = told.Board.Figures[index];
            var ends = forecast.Cards![MonsterReply.KeyOf(was)].Parts.Where(part => part.Initiative < 8).SelectMany(part => part.Ends).Select(end => (end.X, end.Y));
            Assert.Contains((now.X, now.Y), ends.Append((was.X, was.Y)));
        }
        Assert.NotEqual(board.Figures, told.Board.Figures);
    }

    [Fact]
    public void At_the_first_card_choice_each_characters_best_pairs_and_yours_are_as_read()
    {
        var (rules, events) = Recorded();
        var selection = RecordedSelections.Of(events).First(one => one.Round == 1);
        var output = TestContext.Current.TestOutputHelper;
        var read = new List<string>();

        foreach (var (classId, chosen) in selection.Chosen.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var advice = CardSelectionAdvisor.For(selection, classId, rules, events, budget: Unhurried);
            Assert.Null(advice.Unavailable);
            var ranked = advice.Ranked;
            Assert.True(ranked.Complete, $"{classId}: {ranked.Cut} of {ranked.Possible} pairs were cut short");
            var yours = ranked.Pairs.ToList().FindIndex(pair => new[] { pair.First.Id, pair.Second.Id }.Order().SequenceEqual(chosen.Order()));
            read.Add(string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{classId}: {string.Join(", ", ranked.Pairs.Take(3).Select(Pinned))}; yours {yours + 1}"));
            output?.WriteLine($"{classId}: yours ranks {yours + 1} of {ranked.Pairs.Length}");
            foreach (var (pair, position) in ranked.Pairs.Take(3).Select((pair, position) => (pair, position)).Append((ranked.Pairs[yours], yours)))
            {
                output?.WriteLine($"  {position + 1}. {Pinned(pair)}, damage {pair.Best.Damage:0.00}, takes {pair.Best.Exposure:0.00}");
                output?.WriteLine($"     {PlayWhy.WhenItActs(PlayTiming.Of(pair, rules))}");
                foreach (var half in pair.Best.Halves)
                    output?.WriteLine($"       {PlayText.HalfLine(rules, [pair.First, pair.Second], half)}");
                foreach (var line in PlayText.BoardLines(rules, [pair.First, pair.Second], pair.Cases))
                    output?.WriteLine($"       {line}");
            }
        }

        // Read on 2026-11-27 with both starting positions checked (§3l, L7): each pair as first+second@lead, its boards and its score.
        // Read again on 2026-11-28 with commands looked ahead (§3j Part B): Rampage's or Jaws of Death's bottom moves the Bear among the
        // Hounds, so that Lash Out's top reaches four of them; the other characters' lines are unchanged.
        // Read again on 2026-11-28 with pushes (§3j Part C): where the Hounds act first, Jaws of Death's bottom pushes the elite Hound out
        // of its retaliate and beside where the Bear goes next, so that Lash Out's top reaches three of them instead of two; the others are unchanged.
        // Read again on 2026-12-08 with Wound and Poison priced until cured (§3i, item 15): round 1 starts with Wounds, so the pairs that
        // cure them rose (Energizing Strike's party heal, Tranquil Trill's heal song, 315's party heal), each cure worth one more tick.
        // Read again on 2026-12-17 with elements (§3o): an infusion an ally holds a consume for is worth half its bonus next round, 0.5
        // here. Blistering Vortex's Air (where its top attacks) lifts 302+315 by three quarters of that, and the Air or Dark from the bottoms
        // of Wild Animation and Living Night puts them ahead of Biting Wind beside Unwavering Hand.
        // Read again on 2026-12-17 with what §3q prices. The Soothsinger's Bless (364) and prevention (349) put their pairs with Echoing
        // Aria first. The Summoner's second and third are now Endless Spikes' retaliate on the Bear and Negative Energy's curses. Yours
        // moved as other pairs gained or lost: Mass Extinction for the Plagueherald, Negative Energy and the summons for the Summoner.
        Assert.Equal(
            [
                "BeastTyrantID: 486+490@490 x2 -1.45, 490+502@490 x2 -2.84, 492+490@492 x1 -2.94; yours 3",
                "PlagueheraldID: 302+315@315 x2 +2.04, 308+315@308 x2 +1.55, 289+315@289 x2 +0.91; yours 33",
                "SoothsingerID: 364+362@362 x2 +5.70, 349+362@362 x2 +2.74, 362+369@362 x2 +1.08; yours 9",
                "SummonerID: 240+237@240 x2 -6.63, 253+240@240 x2 -8.13, 255+237@255 x1 -8.27; yours 20",
            ],
            read);
    }

    private static string Pinned(CardPair pair) => string.Create(
        System.Globalization.CultureInfo.InvariantCulture,
        $"{pair.First.Id}+{pair.Second.Id}@{pair.Lead.Id} x{pair.Cases.Length} {pair.Score:+0.00;-0.00}");

    [Fact]
    public void Patch_furs_shield_reaches_the_bear_wherever_it_stands_and_not_the_beast_tyrant()
    {
        var (rules, events) = Recorded();
        var (map, board) = RoundOne(rules, events);
        var tyrant = board.Figures[IndexOf(board, BeastTyrant)];
        var far = map.Hexes
            .Where(hex => hex.IsWalkable && !board.Figures.Any(figure => (figure.X, figure.Y) == (hex.X, hex.Y)))
            .MaxBy(hex => Math.Abs(hex.X - tyrant.X) + Math.Abs(hex.Y - tyrant.Y))!;
        var bearAt = IndexOf(board, Bear);
        var moved = board with { Figures = board.Figures.SetItem(bearAt, board.Figures[bearAt] with { X = far.X, Y = far.Y }) };

        var shields = Aimed(State(map, moved, BeastTyrant), rules.AbilityCards[PatchFur].Top, PatchFur, "Shield");

        var summons = Indices(moved, figure => figure.Role == FigureRole.HeroSummon);
        Assert.NotEmpty(shields);
        Assert.All(shields, targets => Assert.Equal(summons, targets.Order().ToList()));
    }

    [Fact]
    public void Echoing_arias_shield_still_reaches_the_allies_within_three()
    {
        var (rules, events) = Recorded();
        var (map, board) = RoundOne(rules, events);

        var shields = Aimed(State(map, board, Soothsinger), rules.AbilityCards[EchoingAria].Bottom, EchoingAria, "Shield");

        // At the start the whole party stands within 3 of the Soothsinger, and the shield is not for the one who plays it.
        var allies = Indices(board, figure => figure.Role != FigureRole.Monster && figure.ClassId != Soothsinger);
        Assert.NotEmpty(shields);
        Assert.All(shields, targets => Assert.Equal(allies, targets.Order().ToList()));
    }

    [Fact]
    public void Mauls_shield_goes_to_one_ally_and_the_bear_is_one_of_them()
    {
        var (rules, events) = Recorded();
        var (map, board) = RoundOne(rules, events);
        var tyrantAt = IndexOf(board, BeastTyrant);
        var bearAt = IndexOf(board, Bear);

        var shields = Aimed(State(map, board, BeastTyrant), rules.AbilityCards[Maul].Bottom, Maul, "Shield");

        Assert.NotEmpty(shields);
        Assert.All(shields, targets => Assert.NotEqual(tyrantAt, Assert.Single(targets)));
        Assert.Contains(shields, targets => targets[0] == bearAt);
    }

    [Fact]
    public void Energizing_strikes_heal_reaches_every_ally_at_once()
    {
        var (rules, events) = Recorded();
        var (map, board) = RoundOne(rules, events);

        var heals = Aimed(State(map, board, BeastTyrant), rules.AbilityCards[EnergizingStrike].Bottom, EnergizingStrike, "Heal");

        var allies = Indices(board, figure => figure.Role != FigureRole.Monster && figure.ClassId != BeastTyrant);
        Assert.NotEmpty(heals);
        Assert.All(heals, targets => Assert.Equal(allies, targets.Order().ToList()));
    }

    [Fact]
    public void In_the_empty_room_of_round_three_the_only_card_lost_is_for_the_song_slot_and_the_song_of_speed_stays_up()
    {
        var (rules, events) = Recorded();
        var (asked, liveAt) = AtFirstChoice(events, 3);
        var live = asked[liveAt];
        var players = LiveState.From(live).Players;
        Assert.Contains(SongOfSpeed, players.Single(player => player.ClassId == Soothsinger).ActiveCards);
        var selection = new RecordedSelection(
            live.Round, live, LiveBoard.From(live), MapAt(asked), liveAt, ImmutableDictionary<string, ImmutableArray<int>>.Empty, []);

        foreach (var player in players)
        {
            var advice = CardSelectionAdvisor.For(selection, player.ClassId, rules, asked, budget: Unhurried);

            Assert.Null(advice.Unavailable);
            var best = advice.Ranked.Pairs[0].Best;
            // With nothing to hit, the one card worth losing is the second song slot (docs/phase-3-completion-plan.md §3s): the Soothsinger
            // keeps the Song of Speed up for the walk and can still sing another. You asked for it after the first play of this room.
            Assert.Equal(player.ClassId == Soothsinger ? [MelodyAndHarmony] : [], best.Halves.Where(half => half.Loses).Select(half => half.CardId));
            Assert.Equal((0, 0), (best.GroundCards, best.SongsReplaced));
        }
    }

    private (RulesDatabase Rules, IReadOnlyList<JournalEvent> Events) Recorded()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        var path = string.IsNullOrWhiteSpace(directory) ? null : Path.Combine(directory, JournalFile);
        Assert.SkipWhen(path is null || !File.Exists(path), $"Set {JournalVariable} to a folder holding {JournalFile} to run this test.");
        return (fixture.Database!, JournalReader.Read(File.ReadLines(path!)).Events);
    }

    /// <summary>
    /// The journal as it was at the first card choice of a round, and where that choice's live line is in it: every line up to that one,
    /// with the map line written straight after it, if any (at the scenario's first choice the plugin writes the map after the live line).
    /// </summary>
    private static (IReadOnlyList<JournalEvent> Asked, int LiveAt) AtFirstChoice(IReadOnlyList<JournalEvent> events, int round)
    {
        var at = events.Select((entry, index) => (Entry: entry, Index: index))
            .First(item => item.Entry.Kind == JournalKind.Live && item.Entry.Phase == SelectionPhase && item.Entry.Round == round)
            .Index;
        var mapFollows = at + 1 < events.Count && events[at + 1].Kind == JournalKind.Map;
        return ([.. events.Take(at + (mapFollows ? 2 : 1))], at);
    }

    private static BoardMap MapAt(IReadOnlyList<JournalEvent> asked) => BoardMap.From(asked.Last(entry => entry.Kind == JournalKind.Map));

    /// <summary>The board at the first card choice as the advice reads it, with the Bear on it.</summary>
    private static (BoardMap Map, LiveBoard Board) RoundOne(RulesDatabase rules, IReadOnlyList<JournalEvent> events)
    {
        var (asked, liveAt) = AtFirstChoice(events, 1);
        var map = MapAt(asked);
        return (map, Companions.At(map, LiveBoard.From(asked[liveAt]), 1, rules).Board);
    }

    private static TurnState State(BoardMap map, LiveBoard board, string classId) => TurnState.For(map, board, IndexOf(board, classId));

    private static int IndexOf(LiveBoard board, string classId) => board.Figures.ToList().FindIndex(figure => figure.ClassId == classId);

    private static List<int> Indices(LiveBoard board, Func<BoardFigure, bool> which) =>
        [.. Enumerable.Range(0, board.Figures.Length).Where(index => which(board.Figures[index]))];

    /// <summary>The figures each way of playing a card half aims an ability of a type at, leaving out the ways that leave it out.</summary>
    private static List<ImmutableArray<int>> Aimed(TurnState state, CardHalf half, int cardId, string type) =>
        [.. LegalPlays.Of(state, CardEffects.Of(half, cardId))
            .SelectMany(play => play.Steps.OfType<TargetStep>())
            .Where(step => step.Type == type && !step.Targets.IsEmpty)
            .Select(step => step.Targets)];

    /// <summary>Whether two tiles are neighbours in the game's tile array, where odd rows are shifted half a hex to the right.</summary>
    private static bool Beside((int X, int Y) from, (int X, int Y) to)
    {
        var (across, down) = (to.X - from.X, to.Y - from.Y);
        if (down == 0)
            return Math.Abs(across) == 1;
        return Math.Abs(down) == 1 && (from.Y % 2 != 0 ? across is 0 or 1 : across is -1 or 0);
    }
}
