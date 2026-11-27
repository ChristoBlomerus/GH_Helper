using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Metrics;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// "What should I do next?" answered from the journal as it stands (docs/phase-3-plan.md, P3-M6): who is acting, whose cards the player may
/// see, whether it is a card selection or a turn, and the top three plays each with its figures and its why.
/// </summary>
public sealed class LiveAdvisorTests
{
    private const int Strike = 11;
    private const int Step = 12;
    private const int Bump = 13;
    private const int Volley = 21;
    private const int Snipe = 22;

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    /// <summary>A character whose cards the line lists.</summary>
    private static string Listed(string classId, int x, string hand = "[]", string round = "[]", string discard = "[]") =>
        $"{{'class':'{classId}','health':8,'maxHealth':8,'tile':[{x},0],'conditions':[],'longResting':false,'hand':{hand},'round':{round},'discard':{discard}}}";

    /// <summary>A character whose cards the line only counts, as the plugin writes another player's in co-op.</summary>
    private static string Counted(string classId, int x) =>
        $"{{'class':'{classId}','health':8,'maxHealth':8,'tile':[{x},0],'conditions':[],'longResting':false,'handCount':3,'roundCount':2}}";

    private static string Live(string phase, params string[] players) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{string.Join(',', players)}],'heroSummons':[],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g-ooze','health':3,'maxHealth':5}]}");

    private static string TurnStart(string guid) =>
        J("{'v':1,'kind':'event','t':1,'data':{'$type':'SEventPhase','SubType':'StartTurn','SubTypePhase':'PhaseStart','Type':'Phase','Round':1,'CurrentPhaseActorGuid':'GUID'}}")
            .Replace("GUID", guid, StringComparison.Ordinal);

    private static string AbilityStart(string classId, string guid) =>
        J("{'v':1,'kind':'event','t':2,'data':{'$type':'SEventAbilityAttack','AbilitySubType':'AbilityStart','ActorClassID':'CLASS','ActorType':'Player','Round':1,'CurrentPhaseActorGuid':'GUID'}}")
            .Replace("CLASS", classId, StringComparison.Ordinal)
            .Replace("GUID", guid, StringComparison.Ordinal);

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, string classId, int initiative, CardHalf top, CardHalf bottom, CardPile topPile = CardPile.Discard) =>
        new(id, classId, $"$card{id}$", "1", initiative, topPile, CardPile.Discard, top, bottom);

    /// <summary>Attack 3 on top: enough to kill the ooze, which has 3 health, where the default attack of 2 any card may play is not.</summary>
    private static readonly AbilityCard StrikeCard = Card(Strike, "KnightID", 30, Half("Attack", 3), Half("Move", 1));

    private static readonly AbilityCard StepCard = Card(Step, "KnightID", 40, Half("Attack", 1), Half("Move", 2));

    private static readonly AbilityCard BumpCard = Card(Bump, "KnightID", 50, Half("Attack", 1), Half("Move", 1));

    private static readonly AbilityCard VolleyCard = Card(Volley, "BowID", 20, Half("Attack", 3), Half("Move", 1));

    private static readonly AbilityCard SnipeCard = Card(Snipe, "BowID", 60, Half("Attack", 1), Half("Move", 2));

    private static RulesDatabase Rules(params AbilityCard[] cards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: cards.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static readonly RulesDatabase AllCards = Rules(StrikeCard, StepCard, BumpCard, VolleyCard, SnipeCard);

    /// <summary>The same rules with the game's names for the classes and the monster, as the export has them.</summary>
    private static RulesDatabase Named(RulesDatabase rules) => rules with
    {
        Classes = ImmutableDictionary<string, CharacterClass>.Empty
            .Add("KnightID", new CharacterClass("KnightID", "$Knight$", 10, [], null))
            .Add("BowID", new CharacterClass("BowID", "$Bow$", 10, [], null)),
        Monsters = ImmutableDictionary<string, MonsterClass>.Empty.Add(
            "OozeID",
            new MonsterClass("OozeID", "$Ooze$", MonsterKind.Monster, 6, null, [], ImmutableSortedDictionary<int, MonsterStats>.Empty)),
        Text = LocalizationTable.Empty.With(
        [
            KeyValuePair.Create("Knight", "Knight Errant"),
            KeyValuePair.Create("Bow", "Longbow"),
            KeyValuePair.Create("Ooze", "Living Ooze"),
        ]),
    };

    private static MonsterReply NoReply(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    private static LiveAnswer Ask(RulesDatabase rules, params string[] lines) =>
        LiveAdvisor.Ask(JournalReader.Read(lines).Events, rules, TimeSpan.FromSeconds(5), NoReply);

    [Fact]
    public void At_a_card_selection_the_best_pairs_are_the_plays_each_with_its_figures_and_why()
    {
        var answer = Ask(AllCards, Corridor, Live("SelectAbilityCardsOrLongRest", Listed("KnightID", 0, hand: "[11,12,13]")));

        var knight = Assert.Single(answer.Characters);
        Assert.Equal((AdviceMode.Selection, "KnightID", true), (knight.Mode, knight.ClassId, knight.Complete));
        Assert.Equal(3, knight.Plays.Length);
        var best = knight.Plays[0];
        Assert.Contains($"Card {Strike}", best.Title);
        Assert.Equal((3.0, 1.0), (best.Damage, best.Kills));
        Assert.StartsWith("Trades the most health", best.Why);
        Assert.All(knight.Plays.Skip(1), play => Assert.Contains("below the best", play.Why));
        Assert.True(knight.Plays[0].Score >= knight.Plays[1].Score && knight.Plays[1].Score >= knight.Plays[2].Score);
        Assert.False(answer.Provisional);
    }

    /// <summary>The ooze's one card, at initiative 35, does 2 to the knight.</summary>
    private static MonsterReply OozeAt35(LiveBoard board)
    {
        var does = ImmutableDictionary<string, double>.Empty.Add("KnightID", 2);
        var oozes = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToList();
        return new MonsterReply(does)
        {
            ByMonster = oozes.ToImmutableDictionary(key => key, _ => does),
            Cards = oozes.ToImmutableDictionary(key => key, _ => new MonsterByCard(0, "OozeID", [new CardPart(901, 35, does)])),
        };
    }

    [Fact]
    public void At_a_card_selection_each_pair_names_its_lead_and_when_that_acts_against_the_monsters()
    {
        var events = JournalReader.Read([Corridor, Live("SelectAbilityCardsOrLongRest", Listed("KnightID", 0, hand: "[11,12,13]"))]).Events;

        var plays = Assert.Single(LiveAdvisor.Ask(events, Named(AllCards), TimeSpan.FromSeconds(30), OozeAt35).Characters).Plays;

        Assert.All(plays, play => Assert.Matches(@"^Card \d+ \+ Card \d+, lead Card \d+ \(initiative \d+\)$", play.Title));
        var best = plays[0]; // the attack 3 kills the ooze before it acts, leading at 30
        Assert.Contains($"lead Card {Strike} (initiative 30)", best.Title);
        Assert.Contains(" Acts before the Living Oozes.", best.Why);
        var late = plays.First(play => !play.Title.Contains($"Card {Strike}", StringComparison.Ordinal));
        Assert.Contains(" Acts after the Living Oozes; 2 of the damage comes before your turn.", late.Why);
    }

    [Fact]
    public void At_the_first_card_choice_the_answer_says_once_where_the_companion_was_put()
    {
        var rules = Named(AllCards);
        rules = rules with
        {
            Classes = rules.Classes.SetItem("KnightID", rules.Classes["KnightID"] with { CompanionSummonId = "PupID" }),
            Summons = ImmutableDictionary<string, HeroSummon>.Empty.Add("PupID", new HeroSummon("PupID", "$Pup$", [8], null, 3, 2, 1, YMapping.Empty)),
            Text = rules.Text.With([KeyValuePair.Create("Pup", "War Pup")]),
        };

        var knight = Listed("KnightID", 4, hand: "[11,12,13]").Replace("'health':8", "'level':1,'health':8", StringComparison.Ordinal);

        var answer = Ask(rules, Corridor, Live("SelectAbilityCardsOrLongRest", knight, Listed("BowID", 6, hand: "[21,22]")));

        Assert.Equal(2, answer.Characters.Length);
        Assert.Equal("Round 1: the War Pup is placed at (3,0) for this advice. You place it after choosing cards, and the starting hexes can still change.", answer.Note);
    }

    [Theory]
    [InlineData("SelectAbilityCardsOrLongRest", "[11,12,13]", "[]")]
    [InlineData("ActionSelection", "[]", "[11,12]")]
    public void The_steps_of_a_play_name_the_figures_as_the_game_does(string phase, string hand, string round)
    {
        var answer = Ask(Named(AllCards), Corridor, Live(phase, Listed("KnightID", 0, hand: hand, round: round)));

        var steps = string.Join('\n', Assert.Single(answer.Characters).Plays.SelectMany(play => play.Steps));
        Assert.Contains("attack Living Ooze at (1,0)", steps);
        Assert.DoesNotContain("OozeID", steps);
    }

    [Fact]
    public void Only_the_top_three_plays_are_returned_however_many_there_are()
    {
        var answer = Ask(AllCards, Corridor, Live("SelectAbilityCardsOrLongRest", Listed("KnightID", 0, hand: "[11,12,13]")));
        var wider = Ask(Rules(StrikeCard, StepCard, BumpCard, Card(14, "KnightID", 70, Half("Attack", 1), Half("Move", 1))), Corridor,
            Live("SelectAbilityCardsOrLongRest", Listed("KnightID", 0, hand: "[11,12,13,14]")));

        Assert.Equal(3, Assert.Single(answer.Characters).Plays.Length);
        var knight = Assert.Single(wider.Characters);
        Assert.Equal(6, knight.Possible);
        Assert.Equal(3, knight.Plays.Length);
    }

    [Fact]
    public void On_a_turn_nobody_is_named_for_every_listed_character_with_two_cards_is_advised_and_it_is_marked_provisional()
    {
        var answer = Ask(AllCards, Corridor, Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"), Listed("BowID", 2, round: "[21,22]")));

        Assert.True(answer.Provisional);
        Assert.Equal(["KnightID", "BowID"], answer.Characters.Select(character => character.ClassId));
        Assert.All(answer.Characters, character =>
        {
            Assert.Equal(AdviceMode.Turn, character.Mode);
            Assert.NotEmpty(character.Plays);
        });
        var knightBest = answer.Characters[0].Plays[0];
        Assert.Equal((3.0, 1.0), (knightBest.Damage, knightBest.Kills));
        Assert.Contains($"Card {Strike} top", knightBest.Title);
    }

    [Fact]
    public void On_a_monsters_turn_nothing_is_advised_and_the_note_says_whose_turn_it_is()
    {
        var answer = Ask(AllCards, Corridor, TurnStart("g-ooze"), Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]")));

        Assert.Empty(answer.Characters);
        Assert.False(answer.Provisional);
        Assert.Contains("OozeID", answer.Note);
    }

    [Fact]
    public void The_note_for_a_monsters_turn_names_the_monster_as_the_game_does()
    {
        var answer = Ask(Named(AllCards), Corridor, TurnStart("g-ooze"), Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]")));

        Assert.Equal("Living Ooze is acting. Your turn comes when it has acted.", answer.Note);
    }

    [Fact]
    public void On_your_summons_turn_the_note_says_it_is_taking_it_and_to_ask_again_on_yours()
    {
        var rules = Named(AllCards);
        rules = rules with
        {
            Summons = ImmutableDictionary<string, HeroSummon>.Empty.Add("PupID", new HeroSummon("PupID", "$Pup$", [8], null, 3, 2, 1, YMapping.Empty)),
            Text = rules.Text.With([KeyValuePair.Create("Pup", "War Pup")]),
        };
        var line = Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"))
            .Replace("\"heroSummons\":[]", "\"heroSummons\":[{\"class\":\"PupID\",\"tile\":[3,0],\"health\":8}]", StringComparison.Ordinal);

        var answer = Ask(
            rules,
            Corridor,
            AbilityStart("PupID", "g-pup").Replace("\"ActorType\":\"Player\"", "\"ActorType\":\"HeroSummon\"", StringComparison.Ordinal),
            TurnStart("g-pup"),
            line);

        Assert.Empty(answer.Characters);
        Assert.Equal("Your War Pup is taking its turn. Ask again on your turn.", answer.Note);
    }

    [Fact]
    public void The_note_for_a_character_whose_cards_are_not_listed_names_the_character()
    {
        var answer = Ask(
            Named(AllCards),
            Corridor,
            AbilityStart("BowID", "g-bow"),
            TurnStart("g-bow"),
            Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"), Counted("BowID", 2)));

        Assert.Equal("Longbow is acting, and its cards are not listed to you.", answer.Note);
    }

    [Fact]
    public void A_character_with_one_card_left_and_no_first_half_in_the_journal_is_named_in_the_reason_there_is_no_advice()
    {
        var answer = Ask(Named(AllCards), Corridor, Live("ActionSelection", Listed("KnightID", 0, round: "[12]")));

        var knight = Assert.Single(answer.Characters);
        Assert.Equal("KnightID", knight.ClassId);
        Assert.Equal(
            "Knight Errant has one card left to play, and which half of the other card was played is not known, so the half left is not either.",
            knight.Unavailable);
    }

    // ---- the second half of a turn ----

    /// <summary>One ability of a card half the character is playing, as the game logs it when it starts.</summary>
    private static string Played(string classId, string guid, int card, string type) =>
        J("{'v':1,'kind':'event','t':2,'data':{'$type':'SEventAbilityAttack','AbilitySubType':'AbilityStart','CardType':'CharacterAbility',"
            + $"'CardID':{card},'AbilityType':'{type}','ActorClassID':'{classId}','ActorType':'Player','Round':1,'CurrentPhaseActorGuid':'{guid}'}}}}");

    /// <summary>A knight with both cards chosen, one half played (<paramref name="firstType"/> of card 11), and one card left.</summary>
    private static LiveAnswer AfterTheFirstHalf(string firstType) => Ask(
        AllCards,
        Corridor,
        Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]")),
        Played("KnightID", "g-knight", Strike, firstType),
        Live("ActionSelection", Listed("KnightID", 0, round: "[12]")));

    [Fact]
    public void After_a_top_half_the_second_half_is_the_other_cards_bottom_or_the_default_move()
    {
        var answer = AfterTheFirstHalf("Attack");

        Assert.False(answer.Provisional);
        var knight = Assert.Single(answer.Characters);
        Assert.Equal((AdviceMode.Turn, 2, true), (knight.Mode, knight.Possible, knight.Complete));
        Assert.Null(knight.Unavailable);
        Assert.Equal(2, knight.Plays.Length);
        Assert.All(knight.Plays, play => Assert.StartsWith($"Second half: Card {Step} bottom", play.Title));
        Assert.Contains(knight.Plays, play => play.Title.EndsWith("(default)", StringComparison.Ordinal));
    }

    [Fact]
    public void After_a_bottom_half_the_second_half_is_the_other_cards_top_and_the_default_attack_is_weighed_against_it()
    {
        // The ooze has 3 health: card 12's own top is attack 1, the default attack of 2 does more.
        var answer = AfterTheFirstHalf("Move");

        var knight = Assert.Single(answer.Characters);
        var (best, own) = (knight.Plays[0], knight.Plays[1]);
        Assert.Equal($"Second half: Card {Step} top (default)", best.Title);
        Assert.Equal(2.0, best.Damage, precision: 9);
        Assert.Equal($"Second half: Card {Step} top", own.Title);
        Assert.Equal(1.0, own.Damage, precision: 9);
        Assert.StartsWith("Trades the most health", best.Why);
    }

    [Fact]
    public void The_second_half_is_advised_on_the_board_the_first_half_left()
    {
        // The first half left the knight on the tile next to the ooze, so the default attack reaches it.
        var answer = Ask(
            AllCards,
            Corridor,
            Live("ActionSelection", Listed("KnightID", 4, round: "[11,12]")),
            Played("KnightID", "g-knight", Strike, "Move"),
            Live("ActionSelection", Listed("KnightID", 0, round: "[12]")));

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.Equal(2.0, best.Damage, precision: 9);
    }

    [Fact]
    public void A_hand_the_line_does_not_list_is_named_in_the_reason_at_a_card_selection()
    {
        var answer = Ask(Named(AllCards), Corridor, Live("SelectAbilityCardsOrLongRest", Listed("KnightID", 0, hand: "[11]")));

        var knight = Assert.Single(answer.Characters);
        Assert.StartsWith("Knight Errant's hand is not listed", knight.Unavailable);
    }

    [Fact]
    public void The_character_the_journal_names_is_the_only_one_advised()
    {
        var answer = Ask(
            AllCards,
            Corridor,
            AbilityStart("BowID", "g-bow"),
            TurnStart("g-bow"),
            Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"), Listed("BowID", 2, round: "[21,22]")));

        var bow = Assert.Single(answer.Characters);
        Assert.Equal("BowID", bow.ClassId);
        Assert.False(answer.Provisional);
    }

    [Fact]
    public void A_character_whose_cards_the_line_only_counts_is_never_advised()
    {
        var provisional = Ask(AllCards, Corridor, Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"), Counted("BowID", 2)));
        var named = Ask(AllCards, Corridor, AbilityStart("BowID", "g-bow"), TurnStart("g-bow"), Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]"), Counted("BowID", 2)));

        Assert.Equal(["KnightID"], provisional.Characters.Select(character => character.ClassId));
        Assert.Empty(named.Characters);
        Assert.Contains("BowID", named.Note);
    }

    [Fact]
    public void A_lost_card_costs_the_turns_of_stamina_the_stamina_arithmetic_says()
    {
        var lossy = Card(Strike, "KnightID", 30, Half("Attack", 3), Half("Move", 1), topPile: CardPile.Lost);
        var live = Live(
            "ActionSelection",
            Listed("KnightID", 0, hand: "[13,14,15,16]", round: "[11,12]", discard: "[17,18]"));

        var answer = Ask(Rules(lossy, StepCard), Corridor, live);

        // 4 in hand, 2 discarded and 2 played this round count as discarded: losing one more card takes floor((4 + 4 - 1) / 2) turns.
        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.Contains($"Card {Strike} top", best.Title);
        Assert.Equal(StaminaMath.LostCardCost(4, 4), best.StaminaTurns);
        Assert.Contains("[card lost]", string.Join('\n', best.Steps));
    }

    [Fact]
    public void Plays_that_lose_no_card_cost_no_stamina()
    {
        var answer = Ask(
            AllCards,
            Corridor,
            Live("ActionSelection", Listed("KnightID", 0, hand: "[13,14,15,16]", round: "[11,12]", discard: "[17,18]")));

        Assert.All(Assert.Single(answer.Characters).Plays, play => Assert.Equal(0, play.StaminaTurns));
    }

    [Fact]
    public void One_card_left_to_play_with_no_first_half_known_is_not_advised_and_it_says_so()
    {
        var answer = Ask(AllCards, Corridor, Live("ActionSelection", Listed("KnightID", 0, round: "[12]")));

        var knight = Assert.Single(answer.Characters);
        Assert.Empty(knight.Plays);
        Assert.Contains("one card", knight.Unavailable);
    }

    [Fact]
    public void Without_a_map_line_each_character_says_why_there_is_no_advice()
    {
        var answer = Ask(AllCards, Live("ActionSelection", Listed("KnightID", 0, round: "[11,12]")));

        var knight = Assert.Single(answer.Characters);
        Assert.Empty(knight.Plays);
        Assert.Contains("map", knight.Unavailable);
    }

    [Fact]
    public void Without_a_live_line_there_is_nothing_to_advise_and_the_note_says_so()
    {
        var answer = Ask(AllCards, Corridor);

        Assert.Empty(answer.Characters);
        Assert.Contains("live", answer.Note);
    }
}
