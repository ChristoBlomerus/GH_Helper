using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Live;
using GhCoach.Engine.Journal;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.Songs.SongCards;

namespace GhCoach.Engine.Tests.Advisor.Songs;

/// <summary>"What should I do next?" for a Soothsinger: the songs on the live line's board reach the search, and the advice says what it sings and what that replaces (docs/phase-3-plan.md §3g).</summary>
public sealed class SongAdviceTests
{
    private const int FillerId = 2;
    private const int OtherId = 4;

    private static string J(string text) => text.Replace('\'', '"');

    private static readonly string Corridor = J(
        "{'v':1,'kind':'map','round':1,'width':8,'height':1,'houseRules':'FrosthavenLOS','hexes':[[0,0,1,0,-1],[1,0,1,0,-1],[2,0,1,0,-1],"
        + "[3,0,1,0,-1],[4,0,1,0,-1],[5,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],'props':[]}");

    private static readonly AbilityCard Filler = Card(FillerId, Half("Attack", 1), Half("Move", 1));

    private static readonly AbilityCard Other = Card(OtherId, Half("Attack", 1), Half("Move", 1));

    /// <summary>The Soothsinger, with the cards the line lists and the ones it shows on the board (<paramref name="active"/>).</summary>
    private static string SingerLine(string hand = "[]", string round = "[]", string active = "[]", int x = 3) =>
        $"{{'class':'{Singer}','health':8,'maxHealth':8,'tile':[{x},0],'conditions':[],'longResting':false,'hand':{hand},'round':{round},'modifierDeck':{{'available':{{}},'discarded':{{}}}},'discard':[],'active':{active}}}";

    /// <summary>Another player, whose cards the line only counts, as the plugin writes it in co-op.</summary>
    private static string Counted(string classId, int x) =>
        $"{{'class':'{classId}','health':8,'maxHealth':8,'tile':[{x},0],'conditions':[],'longResting':false,'handCount':3,'roundCount':2}}";

    private static string Live(string phase, params string[] players) =>
        J($"{{'v':1,'kind':'live','phase':'{phase}','round':1,'players':[{string.Join(',', players)}],'heroSummons':[],"
            + "'monsters':[{'faction':'enemy','class':'OozeID','level':1,'tile':[1,0],'conditions':[],'guid':'g-ooze','health':9,'maxHealth':9}]}");

    private static string Played(string classId, string guid, int card, string type) =>
        J("{'v':1,'kind':'event','t':2,'data':{'$type':'SEventAbilityAttack','AbilitySubType':'AbilityStart','CardType':'CharacterAbility',"
            + $"'CardID':{card},'AbilityType':'{type}','ActorClassID':'{classId}','ActorType':'Player','Round':1,'CurrentPhaseActorGuid':'{guid}'}}}}");

    /// <summary>The ooze makes two attacks on each of the other two, from <paramref name="distance"/> hexes, for 4 in all.</summary>
    private static MonsterReply Attacked(int distance)
    {
        const string ooze = "OozeID@1,0";
        return new MonsterReply(ImmutableDictionary<string, double>.Empty.Add("AxeID", 4.0).Add("BowID", 4.0))
        {
            ByMonster = ImmutableDictionary<string, ImmutableDictionary<string, double>>.Empty
                .Add(ooze, ImmutableDictionary<string, double>.Empty.Add("AxeID", 4.0).Add("BowID", 4.0)),
            Attacks = ImmutableDictionary<string, ImmutableDictionary<string, ImmutableDictionary<int, double>>>.Empty
                .Add(ooze, ImmutableDictionary<string, ImmutableDictionary<int, double>>.Empty
                    .Add("AxeID", ImmutableDictionary<int, double>.Empty.Add(distance, 2.0))
                    .Add("BowID", ImmutableDictionary<int, double>.Empty.Add(distance, 2.0))),
        };
    }

    private static LiveAnswer Ask(RulesDatabase rules, int distance, params string[] lines) =>
        LiveAdvisor.Ask(JournalReader.Read(lines).Events, rules, TimeSpan.FromSeconds(5), _ => Attacked(distance));

    [Fact]
    public void At_a_card_selection_the_best_pair_sings_the_shield_song_when_the_allies_are_attacked()
    {
        var rules = Rules(Ditty, Filler, Other, Aria);
        var live = Live("SelectAbilityCardsOrLongRest", SingerLine(hand: "[349,2,4]"), Counted("AxeID", 4), Counted("BowID", 5));

        var answer = Ask(rules, 1, Corridor, live);

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.Contains($"Card {DittyId}", best.Title);
        Assert.Contains("sing the song (Shield 1 for every ally)", string.Join(" | ", best.Steps));
        Assert.Equal(4.0, best.DamageTaken, 9);
    }

    [Fact]
    public void A_song_up_on_the_board_is_named_when_a_new_one_takes_its_place()
    {
        // Echoing Aria is up, but the attacks are made from 3 hexes and her range is 2: she answers none, so Defensive Ditty replaces her.
        var rules = Rules(Ditty, Filler, Other, Aria);
        var live = Live("SelectAbilityCardsOrLongRest", SingerLine(hand: "[349,2,4]", active: $"[{AriaId}]"), Counted("AxeID", 4), Counted("BowID", 5));

        var answer = Ask(rules, 3, Corridor, live);

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.Contains($"sing the song (Shield 1 for every ally), replacing Card {AriaId}", string.Join(" | ", best.Steps));
    }

    [Fact]
    public void A_song_up_that_does_more_is_kept()
    {
        // The same attacks from next to the allies: Echoing Aria answers four of them, and Defensive Ditty would only take 1 off each.
        var rules = Rules(Ditty, Filler, Other, Aria);
        var live = Live("SelectAbilityCardsOrLongRest", SingerLine(hand: "[349,2,4]", active: $"[{AriaId}]"), Counted("AxeID", 4), Counted("BowID", 5));

        var answer = Ask(rules, 1, Corridor, live);

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.DoesNotContain("sing the song", string.Join(" | ", best.Steps));
    }

    [Fact]
    public void The_second_half_of_a_turn_sings_too()
    {
        // The first half was card 2's bottom, a move; the half left is card 349's top: its song or the default attack.
        var rules = Rules(Ditty, Filler, Other, Aria);

        var answer = Ask(
            rules,
            1,
            Corridor,
            Live("ActionSelection", SingerLine(round: "[2,349]"), Counted("AxeID", 4), Counted("BowID", 5)),
            Played(Singer, "g-singer", FillerId, "Move"),
            Live("ActionSelection", SingerLine(round: "[349]"), Counted("AxeID", 4), Counted("BowID", 5)));

        var best = Assert.Single(answer.Characters).Plays[0];
        Assert.StartsWith($"Second half: Card {DittyId} top", best.Title);
        Assert.Contains("sing the song (Shield 1 for every ally)", string.Join(" | ", best.Steps));
    }

    [Fact]
    public void A_song_the_advisor_does_not_price_is_listed_as_a_song_that_is_not_counted()
    {
        // She is too far from the ooze for any attack, so the song is all there is to do: a song worth nothing is still what is offered first.
        var unpriced = Card(348, CardsOfSong("PlaySong", "Song:\n    Filter: Ally\n    SongEffect:\n        AbilityType: Attack\n"), Half("Move", 1));
        var rules = Rules(unpriced, Filler, Other);
        var live = Live("SelectAbilityCardsOrLongRest", SingerLine(hand: "[348,2,4]", x: 7), Counted("AxeID", 4), Counted("BowID", 5));

        var answer = Ask(rules, 1, Corridor, live);

        var singer = Assert.Single(answer.Characters);
        Assert.Contains("Song", singer.NotPriced);
        Assert.DoesNotContain("PlaySong", singer.NotPriced);
    }

    private static CardHalf CardsOfSong(string type, string extra) =>
        new([new Ability("TPlaySong", type, 1, Body($"PlaySong: 1\nFilter: Self\n{extra}ActiveBonus:\n    Duration: Persistent\n"))], 0, [], YMapping.Empty);
}
