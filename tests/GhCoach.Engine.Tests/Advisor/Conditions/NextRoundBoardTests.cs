using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Recorded;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor.Conditions;

/// <summary>
/// The board next round's forecast is made on (docs/phase-3-plan.md §3h): the game takes a monster's Stun, Disarm, Immobilize, Muddle,
/// Strengthen and Invisible off at the end of its turn, so a monster yet to act this round does not have them any more next round.
/// </summary>
public sealed class NextRoundBoardTests
{
    private const int Strike = 11;
    private const int Step = 12;
    private const int OozeCard = 901;

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static string Live(string phase) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'KnightID','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],"
            + "'longResting':false,'round':[11,12]}],'heroSummons':[],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[5,0],"
            + "'conditions':['Immobilize','Strengthen','Poison','Wound','Stun','Disarm','Muddle','Invisible'],'guid':'g1','health':5,'maxHealth':5}]}");

    private static string Started(int card) =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','CardType':'CharacterAbility','CardID':{card},"
            + "'ActorClassID':'KnightID','ActorType':'Player','AbilityType':'Move','Round':1}}");

    private static string OozeDraws =>
        J($"{{'v':1,'kind':'event','data':{{'$type':'SEventAbilityMove','AbilitySubType':'AbilityStart','CardType':'MonsterAbility','CardID':{OozeCard},"
            + "'ActorClassID':'OozeID','ActorType':'Enemy','AbilityType':'Move','Round':1}}");

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id) => new(id, "KnightID", "$card$", "1", id, CardPile.Discard, CardPile.Discard, Half("Attack", 2), Half("Move", 1));

    private static RulesDatabase Rules() =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: new[] { Card(Strike), Card(Step) }.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty.Add(
                "OozeID",
                MonsterParser.Parse(YamlReader.Parse(
                    $"Parser: Enemy\nID: OozeID\nLocKey: $OozeID$\nMonsterType: Monster\nStandeeLimit: 6\nAbilityCards: [{OozeCard}]\nLevel1:\n    Health: 5\n    Move: 2\n    Attack: 2\n    Range: 0\n    Target: 1\n").Root)),
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: LocalizationTable.Empty,
            Diagnostics: new ImportDiagnostics(0, []));

    private static MonsterReply Nothing(LiveBoard board) => MonsterReply.Total(ImmutableDictionary<string, double>.Empty);

    /// <summary>The ooze's conditions on every board next round's reply was asked about, while the turn in <paramref name="lines"/> was advised.</summary>
    private static List<string[]> AskedAboutNextRound(params string[] lines)
    {
        var history = JournalReader.Read(lines).Events;
        var turn = Assert.Single(RecordedTurns.Of(RecordedHalfExtractor.Extract(history)));
        var asked = new List<string[]>();

        var advice = TurnAdvisor.For(turn, Rules(), history, Nothing, nextRoundReply: board =>
        {
            lock (asked)
                asked.Add([.. board.Figures.Single(figure => figure.ClassId == "OozeID").Conditions.Order(StringComparer.Ordinal)]);
            return Nothing(board);
        });

        Assert.Null(advice.Unavailable);
        Assert.NotEmpty(asked);
        return asked;
    }

    [Fact]
    public void A_monster_yet_to_act_does_not_keep_into_next_round_what_ends_with_its_turn()
    {
        var asked = AskedAboutNextRound(Corridor, Live("ActionSelection"), Started(Strike), Live("EndTurn"));

        Assert.All(asked, conditions => Assert.Equal(["Poison", "Wound"], conditions));
    }

    [Fact]
    public void A_monster_that_has_had_its_turn_keeps_it_all_for_next_round()
    {
        var asked = AskedAboutNextRound(Corridor, OozeDraws, Live("ActionSelection"), Started(Strike), Live("EndTurn"));

        Assert.All(asked, conditions => Assert.Equal(["Disarm", "Immobilize", "Invisible", "Muddle", "Poison", "Strengthen", "Stun", "Wound"], conditions));
    }
}
