using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Reading the halves a character played out of a journal, and checking each against the legal plays (docs/phase-3-plan.md, P3-M3).</summary>
public sealed class RecordedHalvesTests
{
    /// <summary>A card whose top has the knight's wolf move and attack +1 at its own stats, and whose bottom has it attack 4 at two targets.</summary>
    public const string CommandCard = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_Sic$
        Character: KnightID
        ID: 903
        Level: 1
        Initiative: 30
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TAlly:
                        ControlActor:
                            Abilities:
                                TAllyMove:
                                    Move: +0
                                TAllyAttack:
                                    Attack:
                                        Amount: 1
                            ControlActorType: Player
                        Target: -1
                        Targeting: All
                        Filter: Companion
            Bottom:
                Abilities:
                    BAlly:
                        ControlActor:
                            Abilities:
                                BAllyAttack:
                                    Attack:
                                        Amount: 4
                                    Target:
                                        Amount: 2
                                    StrengthIsBase: True
                                    RangeIsBase: True
                                    TargetIsBase: True
                            ControlActorType: Player
                        Target: -1
                        Filter: Companion
        """;

    /// <summary>A song on its top, which the export prints as the shield it gives (the game starts it as a PlaySong), and a bottom that prevents damage.</summary>
    public const string SongCard = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_DefensiveDitty$
        Character: KnightID
        ID: 904
        Level: 1
        Initiative: 9
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TPlaySong:
                        Shield: 1
                        Filter: Self
                        ActiveBonus:
                            Duration: Persistent
                            OverrideAsSong: True
                            Filter: Ally
            Bottom:
                Abilities:
                    BPrevent:
                        PreventDamage: 1
                        Range: 2
                        Target: -1
                        Filter: [Self]
        """;

    /// <summary>The knight's wolf: move 3, attack 2, melee.</summary>
    public static HeroSummon Wolf { get; } = new("WolfID", "$Wolf$", [], 6, 3, 2, 0, YMapping.Empty);

    /// <summary>A second summon of the knight's, to be commanded after the wolf: move 2, attack 3, melee.</summary>
    private static HeroSummon Bear { get; } = new("BearID", "$Bear$", [], 8, 2, 3, 0, YMapping.Empty);

    // Charge (card 901): top attack 2, pierce 1; bottom move 3 with a jump, then attack 1.
    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: ImmutableDictionary<int, AbilityCard>.Empty
                .Add(901, AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardCharge)))
                .Add(903, AbilityCardParser.Parse(Samples.Root(CommandCard)))
                .Add(904, AbilityCardParser.Parse(Samples.Root(SongCard))),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty.Add("WolfID", Wolf).Add("BearID", Bear),
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    /// <summary>JSON written with single quotes, so the lines read without escapes.</summary>
    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private const string OneOoze = "{'faction':'enemy','class':'OozeID','level':1,'tile':[4,0],'conditions':[],'guid':'g1','health':5}";

    private static string Live(string phase, int knightAt, string monsters = OneOoze, int? wolfAt = null, int? bearAt = null)
    {
        var summons = new[] { ("WolfID", wolfAt), ("BearID", bearAt) }
            .Where(summon => summon.Item2 is not null)
            .Select(summon => $"{{'class':'{summon.Item1}','tile':[{summon.Item2},0],'conditions':[]}}");
        return J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'KnightID','tile':[{knightAt},0],'conditions':[],"
            + $"'longResting':false,'round':[901]}}],'heroSummons':[{string.Join(",", summons)}],"
            + $"'monsters':[{monsters}]}}");
    }

    private static string Event(string body) => J($"{{'v':1,'kind':'event','data':{{{body},'Round':1}}}}");

    private static string Start(string type, string actor = "KnightID", int card = 901, string cardType = "CharacterAbility", int? strength = null) =>
        Event($"'$type':'SEventAbility{type}','AbilitySubType':'AbilityStart','CardType':'{cardType}','CardID':{card},'ActorClassID':'{actor}',"
            + $"'ActorType':'Player','AbilityType':'{type}'" + (strength is { } amount ? $",'Strength':{amount}" : ""));

    private static string Hit(string guid, int healthAfter, int damage, string attacker = "KnightID", int card = 901) =>
        Event($"'$type':'SEventActorDamaged','ActorGuid':'{guid}','ActorClassID':'OozeID','CardID':{card},'AbilityType':'Attack',"
            + $"'ActedOnByClassID':'{attacker}','Health':{healthAfter},'DamageTaken':{damage}");

    /// <summary>The game's record of a shield applied to one figure (one event for each figure it reaches).</summary>
    private static string Shielded(string target, int strength, int card = 901, string cardType = "CharacterAbility") =>
        Event($"'$type':'SEventAbilityTargeting','AbilitySubType':'ApplyToActor','CardType':'{cardType}','CardID':{card},'ActorClassID':'KnightID',"
            + $"'ActorType':'Player','AbilityType':'Shield','Strength':{strength},'ActedOnByClassID':'{target}','ActedOnType':'Player'");

    private static readonly string ItemUsed = Event("'$type':'SEventActorUsedItem','ActorClassID':'KnightID'");

    private static readonly string DefaultMove = Event("'$type':'SEventAction','SubTypeAction':'ActionOnFirstAbilityStarted','DefaultAbility':'GUI_DEFAULT_MOVE'");

    private static IReadOnlyList<JournalEvent> Journal(params string[] lines) => JournalReader.Read(lines).Events;

    // ---- elements (docs/phase-3-completion-plan.md §3o) ----

    /// <summary>A card whose attack 2 reaches 3 further for Air.</summary>
    private const string GustCard = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_Gust$
        Character: KnightID
        ID: 905
        Level: 1
        Initiative: 30
        Discard: [Discard,Discard]
        Data:
            Top:
                Abilities:
                    TAttack:
                        Attack: 2
                Consumes:
                    TCAir:
                        Elements: Air
                        AbilityOverrides:
                            Buff:
                                ParentName: TAttack
                                Range: 3
            Bottom:
                Abilities:
                    BMove:
                        Move: 1
        """;

    private static RulesDatabase WithGust() =>
        Rules() with { AbilityCards = Rules().AbilityCards.Add(905, AbilityCardParser.Parse(Samples.Root(GustCard))) };

    /// <summary>A half in which the knight hits an ooze four hexes off, with Air strong at its start.</summary>
    private static RecordedHalf FarHit(params string[] used) =>
        Assert.Single(RecordedHalfExtractor.Extract(Journal(
            [
                Corridor,
                Live("ActionSelection", 0).Replace("\"phase\":", "\"elements\":{\"Air\":\"Strong\"},\"phase\":", StringComparison.Ordinal),
                Start("Attack", card: 905),
                .. used.Select(element => Event($"'$type':'SEventElement','ElementSubType':'Consumed','Element':'{element}','ActorClassID':'KnightID','ActorType':'Player'")),
                Hit("g1", 3, 2, card: 905),
                Live("EndTurn", 0),
            ])));

    [Fact]
    public void The_elements_a_half_used_are_read_with_it()
    {
        Assert.Equal(["Air"], FarHit("Air").ElementsUsed);
        Assert.Empty(FarHit().ElementsUsed);
    }

    [Fact]
    public void A_half_that_used_an_element_is_checked_with_its_consume()
    {
        var result = RecordedHalfCheck.Check(FarHit("Air"), WithGust());

        Assert.Equal((HalfOutcome.Agree, "card 905 top, using Air"), (result.Outcome, result.Detail));
        Assert.Equal(HalfSlot.Top, RecordedHalfCheck.SlotPlayed(FarHit("Air"), WithGust()));
    }

    [Fact]
    public void A_half_that_used_none_is_checked_as_printed()
    {
        var result = RecordedHalfCheck.Check(FarHit(), WithGust());

        Assert.Equal(HalfOutcome.Disagree, result.Outcome);
    }

    private static string[] ChargeBottom(int endsAt) =>
        [Corridor, Live("ActionSelection", 0), Start("Move"), Start("Attack"), Hit("g1", 3, 2), Live("EndTurn", endsAt)];

    // ---- reading the halves ----

    [Fact]
    public void A_half_is_everything_between_two_action_selections_with_its_card_abilities_and_victims()
    {
        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(ChargeBottom(endsAt: 3))));

        Assert.Equal((901, "KnightID"), (half.CardId, half.Actor));
        Assert.Equal(["Move", "Attack"], half.TypesOf("KnightID"));
        Assert.Equal(new RecordedVictim("g1", "OozeID", 5, "KnightID"), Assert.Single(half.Victims));
        Assert.Equal((0, 3), (half.Before.Figures[0].X, half.After.Figures[0].X));
        Assert.NotNull(half.Map);
        Assert.False(half.MapChanged);
    }

    [Fact]
    public void A_half_keeps_the_live_line_it_started_on_and_how_much_of_the_journal_came_before_it()
    {
        var entries = Journal(Corridor, Live("ActionSelection", 0), Start("Move"), Live("EndTurn", 2));

        var half = Assert.Single(RecordedHalfExtractor.Extract(entries));

        Assert.Same(entries[1], half.BeforeLine);
        Assert.Equal(1, half.EntriesBefore);
    }

    [Fact]
    public void A_shield_the_half_gives_is_noted_for_each_figure_that_got_it()
    {
        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(
            Corridor, Live("ActionSelection", 0), Start("Shield", strength: 2), Shielded("KnightID", 2), Shielded("WolfID", 1), Shielded("WolfID", 1), Live("EndTurn", 0))));

        Assert.Equal([new RecordedShield("KnightID", 2), new RecordedShield("WolfID", 1), new RecordedShield("WolfID", 1)], half.Shielded);
    }

    [Fact]
    public void A_shield_of_another_card_or_a_monsters_is_not_the_halfs()
    {
        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(
            Corridor, Live("ActionSelection", 0), Start("Shield", strength: 2), Shielded("KnightID", 2),
            Shielded("KnightID", 1, card: 905), Shielded("OozeID", 2, cardType: "MonsterAbility"), Live("EndTurn", 0))));

        Assert.Equal([new RecordedShield("KnightID", 2)], half.Shielded);
    }

    [Fact]
    public void A_half_that_gives_no_shield_notes_none()
    {
        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(ChargeBottom(endsAt: 3))));

        Assert.Empty(half.Shielded);
    }

    [Fact]
    public void A_stretch_with_no_character_ability_is_not_a_half()
    {
        var halves = RecordedHalfExtractor.Extract(Journal(
            Corridor, Live("ActionSelection", 0), Start("Move", "OozeID", 2147483647, "MonsterAbility"), Live("EndTurn", 0),
            Live("ActionSelection", 0), Start("Heal", card: 13, cardType: "Item"), Live("EndTurn", 0)));

        Assert.Empty(halves);
    }

    [Fact]
    public void A_door_opening_inside_the_half_a_default_move_an_item_and_a_commanded_summon_are_all_noted()
    {
        var wider = Corridor.Replace("\"width\":8", "\"width\":9", StringComparison.Ordinal);

        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(
            Corridor, Live("ActionSelection", 0), ItemUsed, DefaultMove, Start("Move"), Start("Attack", actor: "WolfID"), wider, Live("ActionSelection", 2))));

        Assert.Equal("GUI_DEFAULT_MOVE", half.DefaultAbility);
        Assert.Equal(1, half.ItemsUsed);
        Assert.Equal(["KnightID", "WolfID"], half.Actors);
        Assert.True(half.MapChanged);
    }

    [Fact]
    public void A_map_line_before_the_halfs_first_event_is_the_board_it_starts_on()
    {
        // The plugin writes the live line, then the map line, at the same phase change: a door opened (or loot picked up) in the half
        // before shows up right after the line that opens this one, and this half is played on the new board.
        var wider = Corridor.Replace("\"width\":8", "\"width\":9", StringComparison.Ordinal);

        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(Corridor, Live("ActionSelection", 0), wider, Start("Move"), Live("EndTurn", 2))));

        Assert.False(half.MapChanged);
        Assert.Equal(9, half.Map!.Width);
    }

    [Fact]
    public void A_map_line_right_after_the_live_line_that_closes_a_half_means_that_half_changed_the_board()
    {
        // Same ordering as above seen from the half before: it opened a door, and the new board is only written at the next phase change.
        var wider = Corridor.Replace("\"width\":8", "\"width\":9", StringComparison.Ordinal);

        var halves = RecordedHalfExtractor.Extract(Journal(
            Corridor, Live("ActionSelection", 0), Start("Move"), Live("ActionSelection", 2), wider, Start("Move"), Live("EndTurn", 4)));

        Assert.Equal([true, false], halves.Select(half => half.MapChanged));
        Assert.Equal(9, halves[1].Map!.Width);
    }

    [Fact]
    public void A_map_line_after_the_turns_last_live_line_means_the_last_half_changed_the_board()
    {
        var wider = Corridor.Replace("\"width\":8", "\"width\":9", StringComparison.Ordinal);

        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(Corridor, Live("ActionSelection", 0), Start("Move"), Live("EndTurn", 2), wider)));

        Assert.True(half.MapChanged);
    }

    [Fact]
    public void A_token_picked_up_changes_no_half_because_loot_is_not_part_of_how_a_figure_moves_or_aims()
    {
        var picked = Corridor.Replace("\"props\":[]}", "\"props\":[],\"loot\":[[1,0,\"MoneyToken\"]]}", StringComparison.Ordinal);
        var taken = Corridor;

        var closedFirst = RecordedHalfExtractor.Extract(Journal(
            picked, Live("ActionSelection", 0), Start("Move"), Live("ActionSelection", 2), taken, Start("Move"), Live("EndTurn", 4)));
        var insideTheHalf = RecordedHalfExtractor.Extract(Journal(picked, Live("ActionSelection", 0), Start("Move"), taken, Live("EndTurn", 2)));

        Assert.Equal([false, false], closedFirst.Select(half => half.MapChanged));
        Assert.False(Assert.Single(insideTheHalf).MapChanged);
    }

    [Fact]
    public void A_map_line_that_follows_no_half_flags_no_earlier_one()
    {
        var wider = Corridor.Replace("\"width\":8", "\"width\":9", StringComparison.Ordinal);

        var halves = RecordedHalfExtractor.Extract(Journal(
            Corridor, Live("ActionSelection", 0), Start("Move"), Live("EndTurn", 2), Live("ActionSelection", 2), wider, Start("Move"), Live("EndTurn", 4)));

        Assert.Equal([false, false], halves.Select(half => half.MapChanged));
    }

    [Fact]
    public void A_second_hit_on_the_same_monster_is_one_victim()
    {
        var half = Assert.Single(RecordedHalfExtractor.Extract(Journal(
            Corridor, Live("ActionSelection", 3), Start("Attack"), Hit("g1", 3, 2), Hit("g1", 1, 2), Live("EndTurn", 3))));

        Assert.Equal(5, Assert.Single(half.Victims).HealthBefore);
    }

    // ---- checking them ----

    private static HalfResult CheckOnly(params string[] lines) => Assert.Single(RecordedHalfCheck.Run(Journal(lines), Rules()).Results);

    [Fact]
    public void A_half_played_as_the_rules_allow_agrees_and_says_which_half_it_was()
    {
        var result = CheckOnly(ChargeBottom(endsAt: 3));

        Assert.Equal(HalfOutcome.Agree, result.Outcome);
        Assert.Equal("card 901 bottom", result.Detail);
    }

    [Fact]
    public void A_move_further_than_the_card_allows_disagrees_and_says_where_the_plays_end()
    {
        var result = CheckOnly(ChargeBottom(endsAt: 6));

        Assert.Equal(HalfOutcome.Disagree, result.Outcome);
        Assert.Contains("ends on (6, 0) from (0, 0)", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Hitting_a_monster_out_of_reach_disagrees()
    {
        // The top half is a melee attack, and the ooze is four hexes away.
        var result = CheckOnly(Corridor, Live("ActionSelection", 0), Start("Attack"), Hit("g1", 3, 2), Live("EndTurn", 0));

        Assert.True(result.Outcome == HalfOutcome.Disagree, $"{result.Outcome}: {result.Detail}");
        Assert.Contains("no play from there attacks [OozeID(4,0)]", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_monster_ids_a_victim_is_found_by_its_class_and_its_health()
    {
        const string twoOozes =
            "{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'health':5},"
            + "{'faction':'enemy','class':'OozeID','level':1,'tile':[6,0],'conditions':[],'health':7}";

        var result = CheckOnly(Corridor, Live("ActionSelection", 0, twoOozes), Start("Attack"), Hit("", 3, 2), Live("EndTurn", 0, twoOozes));

        Assert.Equal(HalfOutcome.Agree, result.Outcome);
    }

    [Fact]
    public void A_move_the_game_made_longer_than_printed_is_checked_at_the_games_amount_and_says_so()
    {
        var result = CheckOnly(Corridor, Live("ActionSelection", 0), Start("Move", strength: 5), Start("Attack"), Live("EndTurn", 5));

        Assert.Equal(HalfOutcome.Agree, result.Outcome);
        Assert.Equal("card 901 bottom (the game's move 5, printed 3)", result.Detail);
    }

    [Fact]
    public void A_commanded_summon_is_checked_from_its_own_hex_at_its_own_stats()
    {
        const string oozeAtFive = "{'faction':'enemy','class':'OozeID','level':1,'tile':[5,0],'conditions':[],'guid':'g1','health':5}";

        var result = CheckOnly(
            Corridor,
            Live("ActionSelection", 0, oozeAtFive, wolfAt: 1),
            Start("ControlActor", card: 903),
            Start("Move", actor: "WolfID", card: 903, strength: 3),
            Start("Attack", actor: "WolfID", card: 903),
            Hit("g1", 2, 3, attacker: "WolfID", card: 903),
            Live("EndTurn", 0, oozeAtFive, wolfAt: 4));

        Assert.True(result.Outcome == HalfOutcome.Agree, result.Detail);
        Assert.Equal("card 903 top, commanding WolfID", result.Detail);
    }

    [Fact]
    public void A_commanded_summon_that_went_further_than_its_move_disagrees()
    {
        var result = CheckOnly(
            Corridor,
            Live("ActionSelection", 0, OneOoze, wolfAt: 1),
            Start("ControlActor", card: 903),
            Start("Move", actor: "WolfID", card: 903, strength: 3),
            Start("Attack", actor: "WolfID", card: 903),
            Live("EndTurn", 0, OneOoze, wolfAt: 7));

        Assert.Equal(HalfOutcome.Disagree, result.Outcome);
        Assert.StartsWith("card 903 top, WolfID: ends on (7, 0) from (1, 0)", result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_commanded_summon_may_end_on_the_hex_the_first_one_left()
    {
        // The wolf starts on 3 and moves to 6; then the bear moves from 2 onto 3. On the board from before the half that hex is held by
        // the wolf, so the bear's move only agrees when it is played after the wolf's.
        var result = CheckOnly(
            Corridor,
            Live("ActionSelection", 0, monsters: "", wolfAt: 3, bearAt: 2),
            Start("ControlActor", card: 903),
            Start("Move", actor: "WolfID", card: 903, strength: 3),
            Start("Move", actor: "BearID", card: 903, strength: 2),
            Live("EndTurn", 0, monsters: "", wolfAt: 6, bearAt: 3));

        Assert.True(result.Outcome == HalfOutcome.Agree, result.Detail);
        Assert.Equal("card 903 top, commanding WolfID and BearID", result.Detail);
    }

    [Fact]
    public void A_commanded_summon_still_may_not_end_on_a_hex_held_by_a_figure_that_did_not_move()
    {
        // The wolf stays on 3 (it is not commanded), so the bear cannot end there.
        var result = CheckOnly(
            Corridor,
            Live("ActionSelection", 0, monsters: "", wolfAt: 3, bearAt: 2),
            Start("ControlActor", card: 903),
            Start("Move", actor: "BearID", card: 903, strength: 2),
            Live("EndTurn", 0, monsters: "", wolfAt: 3, bearAt: 3));

        Assert.Equal(HalfOutcome.Disagree, result.Outcome);
        Assert.StartsWith("card 903 top, BearID: ends on (3, 0) from (2, 0)", result.Detail, StringComparison.Ordinal);
    }

    // ---- the slot a half was played in ----

    private static HalfSlot? SlotOf(params string[] lines) =>
        RecordedHalfCheck.SlotPlayed(Assert.Single(RecordedHalfExtractor.Extract(Journal(lines))), Rules());

    private static readonly string DefaultAttack = Event("'$type':'SEventAction','SubTypeAction':'ActionOnFirstAbilityStarted','DefaultAbility':'GUI_DEFAULT_ATTACK'");

    [Fact]
    public void A_half_that_started_the_abilities_of_a_cards_top_was_played_in_the_top_slot()
    {
        var slot = SlotOf(Corridor, Live("ActionSelection", 0), Start("Attack"), Live("EndTurn", 0));

        Assert.Equal(HalfSlot.Top, slot);
    }

    [Fact]
    public void A_half_that_started_the_abilities_of_a_cards_bottom_was_played_in_the_bottom_slot()
    {
        var slot = SlotOf(Corridor, Live("ActionSelection", 0), Start("Move"), Start("Attack"), Live("EndTurn", 3));

        Assert.Equal(HalfSlot.Bottom, slot);
    }

    [Fact]
    public void A_default_move_is_the_bottom_slot_and_a_default_attack_the_top_whatever_the_card_prints()
    {
        var move = SlotOf(Corridor, Live("ActionSelection", 0), DefaultMove, Start("Move"), Live("EndTurn", 2));
        var attack = SlotOf(Corridor, Live("ActionSelection", 3), DefaultAttack, Start("Attack"), Live("EndTurn", 3));

        Assert.Equal(HalfSlot.Bottom, move);
        Assert.Equal(HalfSlot.Top, attack);
    }

    [Fact]
    public void The_slot_is_not_known_when_the_card_is_not_in_the_rules_or_the_abilities_fit_neither_half_or_both()
    {
        var unknownCard = SlotOf(Corridor, Live("ActionSelection", 0), Start("Move", card: 902), Live("EndTurn", 1));
        var fitsNeither = SlotOf(Corridor, Live("ActionSelection", 0), Start("Heal"), Live("EndTurn", 0));
        // Card 903 has a command on both halves, so a command says nothing of which one was played.
        var fitsBoth = SlotOf(Corridor, Live("ActionSelection", 0), Start("ControlActor", card: 903), Live("EndTurn", 0));

        Assert.Null(unknownCard);
        Assert.Null(fitsNeither);
        Assert.Null(fitsBoth);
    }

    [Fact]
    public void A_song_is_the_top_slot_though_the_game_starts_it_as_a_play_song_and_the_export_prints_the_shield_it_gives()
    {
        var song = SlotOf(Corridor, Live("ActionSelection", 0), Start("PlaySong", card: 904), Live("EndTurn", 0));
        var bottom = SlotOf(Corridor, Live("ActionSelection", 0), Start("PreventDamage", card: 904), Live("EndTurn", 0));

        Assert.Equal(HalfSlot.Top, song);
        Assert.Equal(HalfSlot.Bottom, bottom);
    }

    [Fact]
    public void A_command_on_both_halves_is_told_apart_by_what_the_commanded_summon_started()
    {
        // Card 903 commands the wolf to move and attack 1 on its top, and to attack 4 on its bottom.
        var top = SlotOf(
            Corridor, Live("ActionSelection", 0, wolfAt: 1), Start("ControlActor", card: 903),
            Start("Move", actor: "WolfID", card: 903), Start("Attack", actor: "WolfID", card: 903), Live("EndTurn", 0, wolfAt: 2));
        var bottom = SlotOf(
            Corridor, Live("ActionSelection", 0, wolfAt: 1), Start("ControlActor", card: 903),
            Start("Attack", actor: "WolfID", card: 903), Live("EndTurn", 0, wolfAt: 1));

        Assert.Equal(HalfSlot.Top, top);
        Assert.Equal(HalfSlot.Bottom, bottom);
    }

    [Fact]
    public void The_default_move_is_checked_as_a_move_of_two()
    {
        var result = CheckOnly(Corridor, Live("ActionSelection", 0), DefaultMove, Start("Move"), Live("EndTurn", 2));

        Assert.Equal((HalfOutcome.Agree, "default move"), (result.Outcome, result.Detail));
    }

    [Theory]
    [InlineData("map", "no map line")]
    [InlineData("door", "the board changed")]
    [InlineData("item", "an item was used")]
    [InlineData("summon", "WolfID acted, but card 901 bottom commands no summon")]
    [InlineData("heal", "neither half of card 901 starts Heal (card 901 top: Attack; card 901 bottom: Move, Attack)")]
    [InlineData("card", "card 902 is not in the rules")]
    public void Halves_that_cannot_be_checked_yet_are_skipped_with_the_reason(string what, string reason)
    {
        string[] lines = what switch
        {
            "map" => [Live("ActionSelection", 0), Start("Move"), Live("EndTurn", 1)],
            "door" => [Corridor, Live("ActionSelection", 0), Start("Move"), Corridor.Replace("\"width\":8", "\"width\":9", StringComparison.Ordinal), Live("EndTurn", 1)],
            "item" => [Corridor, Live("ActionSelection", 0), Start("Move"), ItemUsed, Live("EndTurn", 1)],
            "summon" => [Corridor, Live("ActionSelection", 0, wolfAt: 7), Start("Move"), Start("Attack", actor: "WolfID"), Live("EndTurn", 1, wolfAt: 7)],
            "card" => [Corridor, Live("ActionSelection", 0), Start("Move", card: 902), Live("EndTurn", 0)],
            _ => [Corridor, Live("ActionSelection", 0), Start("Heal"), Live("EndTurn", 0)],
        };

        var result = CheckOnly(lines);

        Assert.Equal(HalfOutcome.Skipped, result.Outcome);
        Assert.Contains(reason, result.Detail, StringComparison.Ordinal);
    }
}

/// <summary>
/// The golden test on your saved journals: every half you played that can be checked must be among the legal plays. Skipped unless
/// GHCOACH_JOURNAL_DIR points at the saved journals and GHCOACH_EXPORT_DIR at the ModdingExport folder. The report lists the skips by reason.
/// </summary>
public sealed class RecordedHalvesRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private const string JournalVariable = "GHCOACH_JOURNAL_DIR";

    [Fact]
    public void Every_half_you_played_is_among_the_legal_plays()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        Assert.SkipWhen(fixture.Database!.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");
        var directory = Environment.GetEnvironmentVariable(JournalVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {JournalVariable} to the folder of saved journals to run this test.");

        var results = new List<HalfResult>();
        foreach (var journal in Directory.EnumerateFiles(directory!, "*journal*.ndjson").Order(StringComparer.Ordinal))
        {
            var report = RecordedHalfCheck.Run(JournalReader.Read(File.ReadLines(journal)).Events, fixture.Database!);
            output.WriteLine($"{Path.GetFileName(journal)}: {report.Count(HalfOutcome.Agree)} agree, {report.Count(HalfOutcome.Disagree)} disagree, {report.Count(HalfOutcome.Skipped)} skipped");
            results.AddRange(report.Results);
        }

        var agreed = results.Where(r => r.Outcome == HalfOutcome.Agree).Select(r => r.Half).ToList();
        output.WriteLine($"  of the {agreed.Count} that agree: {agreed.Count(Moved)} moved a figure, {agreed.Count(h => h.Victims.Length > 0)} attacked, {agreed.Count(h => h.Actors.Length > 1)} commanded a summon");
        var skipped = results.Where(r => r.Outcome == HalfOutcome.Skipped).ToList();
        foreach (var group in skipped.GroupBy(r => SkipKind(r.Detail)).OrderByDescending(g => g.Count()))
            output.WriteLine($"  skipped {group.Count(),3}: {group.Key}");
        foreach (var detail in skipped.Select(r => r.Detail).Where(d => d.StartsWith("neither half", StringComparison.Ordinal)).Distinct())
            output.WriteLine($"    {detail}");
        foreach (var detail in results.Where(r => r.Outcome == HalfOutcome.Agree && r.Detail.Contains("the game's", StringComparison.Ordinal)).Select(r => r.Detail))
            output.WriteLine($"  agree with the game's move: {detail}");
        foreach (var result in results.Where(r => !r.Half.ElementsUsed.IsEmpty))
        {
            output.WriteLine($"  used {string.Join("+", result.Half.ElementsUsed)} (round {result.Half.Round}, card {result.Half.CardId}): {result.Outcome}, {result.Detail}");
            foreach (var line in ConsumeValues(result.Half, fixture.Database!))
                output.WriteLine(line);
        }
        var disagreements = results.Where(r => r.Outcome == HalfOutcome.Disagree).ToList();
        foreach (var result in disagreements)
            output.WriteLine($"  DISAGREE round {result.Half.Round} {result.Half.Actor} [{string.Join(",", result.Half.Abilities)}]: {result.Detail}");

        Assert.SkipWhen(results.Count(r => r.Outcome != HalfOutcome.Skipped) == 0, "None of the saved journals has a half that can be checked.");
        Assert.Empty(disagreements.Select(result => $"round {result.Half.Round} {result.Half.Actor}: {result.Detail}"));
    }

    /// <summary>The half with the elements it used against the half without them, in health on the printed numbers (§3o).</summary>
    private static IEnumerable<string> ConsumeValues(RecordedHalf half, RulesDatabase rules)
    {
        if (RecordedHalfCheck.SlotPlayed(half, rules) is not { } slot || !rules.AbilityCards.TryGetValue(half.CardId, out var card))
            return [];

        var side = slot == HalfSlot.Top ? card.Top : card.Bottom;
        var printed = CardEffects.Of(side);
        return ElementPlays.Uses(half.Before.Elements, printed, side.Consumes)
            .Where(use => use.Elements.Order(StringComparer.Ordinal).SequenceEqual(half.ElementsUsed.Order(StringComparer.Ordinal)))
            .Select(use => string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"      worth {CardValues.HealthOf(printed, []):0.0} without, {CardValues.HealthOf(use.Effects, []):0.0} with ({string.Join(", ", use.Changes)})"));
    }

    /// <summary>Whether any figure that acted in the half stands somewhere else after it.</summary>
    private static bool Moved(RecordedHalf half) =>
        half.Actors.Any(actor =>
            half.Before.Figures.FirstOrDefault(f => f.ClassId == actor) is { } before
            && half.After.Figures.FirstOrDefault(f => f.ClassId == actor) is { } after
            && (before.X, before.Y) != (after.X, after.Y));

    /// <summary>A skip reason without the card and its halves, so the same reason on different cards counts once.</summary>
    private static string SkipKind(string detail)
    {
        if (!detail.StartsWith("neither half of card", StringComparison.Ordinal))
            return detail;
        var started = detail[(detail.IndexOf(" starts ", StringComparison.Ordinal) + " starts ".Length)..];
        var printed = started.IndexOf(" (", StringComparison.Ordinal);
        return "neither half starts " + (printed < 0 ? started : started[..printed]);
    }
}
