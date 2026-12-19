using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.MonsterAi;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.Advisor.Timing;

/// <summary>
/// In a turn, a monster yet to act has not drawn a card below the character's initiative, that of the round card listed first
/// (docs/phase-3-plan.md §3i, decision 10 and item 13): it would have acted before the turn.
/// </summary>
public sealed class TurnTimingTests
{
    private const string Knight = "KnightID";
    private const int Early = 31; // initiative 27
    private const int Late = 32; // 40

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    /// <summary>The knight next to an ooze with too much health to kill, with these round cards.</summary>
    private static string Live(string phase, string round) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{{'class':'{Knight}','health':8,'maxHealth':8,'tile':[0,0],'conditions':[],'longResting':false,'hand':[],'round':{round},'modifierDeck':{{'available':{{}},'discarded':{{}}}},'discard':[]}}],"
            + "'heroSummons':[],'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g-ooze','health':30,'maxHealth':30}]}");

    private static string Played(int card) =>
        J("{'v':1,'kind':'event','t':2,'data':{'$type':'SEventAbilityAttack','AbilitySubType':'AbilityStart','CardType':'CharacterAbility',"
            + $"'CardID':{card},'AbilityType':'Attack','ActorClassID':'{Knight}','ActorType':'Player','Round':1,'CurrentPhaseActorGuid':'g-knight'}}}}");

    private static CardHalf Half(string type, int amount) => new([new Ability("A", type, amount, YMapping.Empty)], 0, [], YMapping.Empty);

    private static AbilityCard Card(int id, int initiative) =>
        new(id, Knight, $"$card{id}$", "1", initiative, CardPile.Discard, CardPile.Discard, Half("Attack", 1), Half("Move", 1));

    private static readonly RulesDatabase Rules = new(
        Classes: ImmutableDictionary<string, CharacterClass>.Empty,
        AbilityCards: new[] { Card(Early, 27), Card(Late, 40) }.ToImmutableDictionary(card => card.Id),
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

    /// <summary>Each ooze yet to act draws one of three cards: initiative 6 doing 1 to the knight, 30 doing 2, or 72 doing 4.</summary>
    private static MonsterReply ThreeCards(LiveBoard board)
    {
        ImmutableDictionary<string, double> Does(double damage) => ImmutableDictionary<string, double>.Empty.Add(Knight, damage);
        var oozes = board.Figures.Where(figure => figure.Role == FigureRole.Monster).Select(MonsterReply.KeyOf).ToList();
        var whole = Does(7.0 / 3);
        return new MonsterReply(Does(7.0 / 3 * oozes.Count))
        {
            ByMonster = oozes.ToImmutableDictionary(key => key, _ => whole),
            Cards = oozes.ToImmutableDictionary(
                key => key,
                _ => new MonsterByCard(0, "OozeID", [new CardPart(901, 6, Does(1)), new CardPart(902, 30, Does(2)), new CardPart(903, 72, Does(4))])),
        };
    }

    private static LivePlay BestOf(params string[] lines) =>
        Assert.Single(LiveAdvisor.Ask(JournalReader.Read(lines).Events, Rules, TimeSpan.FromSeconds(30), ThreeCards).Characters).Plays[0];

    [Theory]
    [InlineData("[31,32]", 3.0)] // it leads at 27: a 6 would have come already, so the ooze draws the 30 or the 72
    [InlineData("[32,31]", 4.0)] // it leads at 40: only the 72 is left
    public void In_a_turn_a_monster_yet_to_act_draws_a_card_at_the_listed_first_cards_initiative_or_above(string round, double taken)
    {
        var best = BestOf(Corridor, Live("ActionSelection", round));

        Assert.Equal(taken, best.DamageTaken, precision: 9);
    }

    [Theory]
    [InlineData("[31,32]", Early, 3.0)] // the lead card was played first, and the one left, at 40, is not the lead: it still led at 27
    [InlineData("[32,31]", Early, 4.0)] // it led at 40, and the lead card is the one left
    [InlineData("[32,31]", Late, 4.0)]
    public void In_the_second_half_the_lead_is_the_card_the_line_listed_first_before_the_first_half(string round, int playedFirst, double taken)
    {
        var left = playedFirst == Early ? $"[{Late}]" : $"[{Early}]";

        var best = BestOf(Corridor, Live("ActionSelection", round), Played(playedFirst), Live("ActionSelection", left));

        Assert.Equal(taken, best.DamageTaken, precision: 9);
    }
}
