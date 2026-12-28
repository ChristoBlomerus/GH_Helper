using System.Collections.Immutable;
using GhCoach.Engine.Advisor.Review;
using GhCoach.Engine.Advisor.Team;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor.Team;

/// <summary>
/// Which turns are judged for the team (docs/phase-4-play-plan.md §4p, part A): the turns of every character whose cards are listed, yours or an
/// ally's, and only where every character that acts after it has its round cards listed too, because the playout needs them.
/// </summary>
public sealed class TeamMomentsTests
{
    private const string Knight = "KnightID";
    private const string Rogue = "RogueID";
    private const int Strike = 11;
    private const int Step = 12;
    private const int Stab = 21;
    private const int Dash = 22;

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    /// <summary>A live line with both characters; each one's round cards are what they chose, or empty when the line does not list them.</summary>
    private static string Live(string phase, string knightRound, string rogueRound, bool rogueYours = false, bool oozeAlive = true) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':["
            + $"{{'class':'{Knight}','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],'longResting':false,'yours':true,'hand':[],'round':{knightRound}}},"
            + $"{{'class':'{Rogue}','health':6,'maxHealth':6,'tile':[2,0],'conditions':[],'longResting':false,'yours':{(rogueYours ? "true" : "false")},'hand':[],'round':{rogueRound}}}],"
            + "'heroSummons':[],'monsters':[" + (oozeAlive ? "{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g1','health':3,'maxHealth':5}" : "") + "]}");

    private static string Started(string actor, int card, string abilityType) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','CardType':'CharacterAbility','CardID':{card},"
            + $"'ActorClassID':'{actor}','ActorType':'Player','AbilityType':'{abilityType}','Round':1}}}}");

    private static CardHalf Half(string type, int amount) =>
        new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, string owner, int initiative, CardHalf top, CardHalf bottom) =>
        new(id, owner, $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, top, bottom);

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[]
            {
                Card(Strike, Knight, 30, Half("Attack", 3), Half("Move", 1)),
                Card(Step, Knight, 40, Half("Attack", 1), Half("Move", 2)),
                Card(Stab, Rogue, 60, Half("Attack", 3), Half("Move", 1)),
                Card(Dash, Rogue, 70, Half("Attack", 1), Half("Move", 2)),
            }.ToImmutableDictionary(card => card.Id),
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

    private static IReadOnlyList<JournalEvent> History(params string[] lines) => JournalReader.Read(lines).Events;

    /// <summary>
    /// A round in which the knight takes its turn (two moves) and then the rogue takes its own. <paramref name="rogueRound"/> is what the
    /// lines say the rogue chose.
    /// </summary>
    private static IReadOnlyList<JournalEvent> KnightThenRogue(string rogueRound = "[21,22]", string knightRound = "[11,12]", bool rogueYours = false) =>
        History(
            Corridor,
            Live("ActionSelection", knightRound, rogueRound, rogueYours), Started(Knight, Strike, "Move"),
            Live("ActionSelection", knightRound, rogueRound, rogueYours), Started(Knight, Step, "Move"),
            Live("ActionSelection", knightRound, rogueRound, rogueYours), Started(Rogue, Stab, "Move"),
            Live("ActionSelection", knightRound, rogueRound, rogueYours), Started(Rogue, Dash, "Move"),
            Live("EndTurn", knightRound, rogueRound, rogueYours));

    [Fact]
    public void Every_turn_with_cards_listed_is_due_whether_it_is_yours_or_an_allys()
    {
        var due = TeamMoments.Due(KnightThenRogue(rogueYours: false), Rules());

        Assert.Equal(
            [new MomentKey(1, Knight, ReviewKind.Turn), new MomentKey(1, Rogue, ReviewKind.Turn)],
            due.Select(turn => turn.Key).OrderBy(key => key.ClassId, StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void A_turn_is_not_due_while_a_character_that_acts_after_it_has_no_cards_listed()
    {
        // The rogue acts after the knight, and its round cards are not on the line: the playout would leave it out.
        var due = TeamMoments.Due(KnightThenRogue(rogueRound: "[]"), Rules());

        Assert.DoesNotContain(due, turn => turn.Key.ClassId == Knight);
    }

    [Fact]
    public void A_character_whose_own_cards_are_not_listed_has_no_turn_due_and_nor_has_the_one_before_it()
    {
        var due = TeamMoments.Due(KnightThenRogue(rogueRound: "[]"), Rules());

        // The rogue's own turn is not due, and the knight's, which comes before it, needs the rogue's cards for its playout.
        Assert.Empty(due);
    }

    [Fact]
    public void A_turn_that_nobody_acts_after_is_due_without_the_cards_of_those_who_already_acted()
    {
        // Knight's cards are on the line, the rogue's are listed: both are due. With the knight's hidden, the rogue still is, since the knight has acted.
        var due = TeamMoments.Due(KnightThenRogue(knightRound: "[]"), Rules());

        Assert.Equal([new MomentKey(1, Rogue, ReviewKind.Turn)], due.Select(turn => turn.Key));
    }

    [Fact]
    public void A_turn_of_a_card_the_rules_do_not_have_is_not_due()
    {
        var due = TeamMoments.Due(KnightThenRogue(rogueRound: "[21,99]"), Rules());

        Assert.DoesNotContain(due, turn => turn.Key.ClassId == Knight);
        Assert.DoesNotContain(due, turn => turn.Key.ClassId == Rogue);
    }

    [Fact]
    public void A_journal_with_no_turns_has_nothing_due()
    {
        Assert.Empty(TeamMoments.Due(History(Corridor), Rules()));
    }

    private static string Hit(string attacker, int damage, int health) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventActorDamaged','ActorClassID':'OozeID','ActorType':'Enemy','ActorGuid':'g1',"
            + $"'ActedOnByClassID':'{attacker}','ActedOnType':'Player','DamageTaken':{damage},'Health':{health},'Round':1}}}}");

    /// <summary>The knight attacks with the Strike card's top, which kills the ooze (3 health), and moves with the Step card's bottom; the rogue then has nothing to attack.</summary>
    private static IReadOnlyList<JournalEvent> KnightTakesTheKill() =>
        History(
            Corridor,
            Live("ActionSelection", "[11,12]", "[21,22]"), Started(Knight, Strike, "Attack"), Hit(Knight, 3, 0),
            Live("ActionSelection", "[11,12]", "[21,22]", oozeAlive: false), Started(Knight, Step, "Move"),
            Live("ActionSelection", "[11,12]", "[21,22]", oozeAlive: false), Started(Rogue, Stab, "Attack"),
            Live("ActionSelection", "[11,12]", "[21,22]", oozeAlive: false), Started(Rogue, Dash, "Move"),
            Live("EndTurn", "[11,12]", "[21,22]", oozeAlive: false));

    [Fact]
    public void A_turn_that_takes_the_kill_an_ally_was_lined_up_for_is_selfish()
    {
        var events = KnightTakesTheKill();
        var knight = TeamMoments.Due(events, Rules()).Single(turn => turn.Key.ClassId == Knight);

        var outcome = knight.Judge(TimeSpan.FromSeconds(1));

        Assert.True(outcome.Judgement is not null, outcome.Why);
        var judgement = outcome.Judgement!;
        // The kill is the knight's own damage, and the rogue was going to take it anyway: the round comes to the same for the party.
        Assert.True(judgement.Selfish);
        Assert.True(judgement.OwnGain > TeamScoring.Tie);
        Assert.True(judgement.Cost > TeamScoring.SelfishCost);
        Assert.Equal(0, judgement.Gain, precision: 6);
    }

    [Fact]
    public void Titles_that_are_still_the_same_are_told_apart_by_which_was_played_and_a_number()
    {
        var titles = TeamMoments.Untied(["A top", "A top (hitting the Ooze)", "A top (hitting the Ooze)", "B bottom", "A top (hitting the Ooze)"], [false, false, true, false, false]);

        Assert.Equal(
            ["A top", "A top (hitting the Ooze) (another way 1)", "A top (hitting the Ooze) (as played)", "B bottom", "A top (hitting the Ooze) (another way 2)"],
            titles);
    }

    [Fact]
    public void A_title_that_is_the_same_as_one_other_says_another_way_without_a_number()
    {
        Assert.Equal(["A top (as played)", "A top (another way)"], TeamMoments.Untied(["A top", "A top"], [true, false]));
        Assert.Equal(["A top (another way)", "A top (as played)"], TeamMoments.Untied(["A top", "A top"], [false, true]));
        Assert.Equal(["A top", "B top"], TeamMoments.Untied(["A top", "B top"], [true, false]));
    }

    [Fact]
    public void A_turn_is_judged_on_its_own_when_asked_and_says_why_when_it_cannot_be()
    {
        // No monster has a card in these rules and the advisor is given no reply, so the outcome is whatever the advisor can make of it: the
        // outcome carries either a judgement or a reason, never neither.
        var due = TeamMoments.Due(KnightThenRogue(), Rules());

        foreach (var turn in due)
        {
            var outcome = turn.Judge(TimeSpan.FromMilliseconds(250));
            Assert.True(outcome.Judgement is not null || !string.IsNullOrEmpty(outcome.Why));
            Assert.True(outcome.Judgement is null || outcome.Why is null);
        }
    }
}
