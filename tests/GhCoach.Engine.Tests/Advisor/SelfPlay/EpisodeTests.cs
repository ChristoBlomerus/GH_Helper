using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Party;
using GhCoach.Engine.Advisor.SelfPlay;
using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using static GhCoach.Engine.Tests.Advisor.RoundPlayoutTests;

namespace GhCoach.Engine.Tests.Advisor.SelfPlay;

/// <summary>A room played to its end (docs/phase-3-party-plan.md §3x, decisions 1 to 3), on a straight corridor.</summary>
public sealed class EpisodeTests
{
    private const int FirstFiller = 100;

    /// <summary>The playout tests' rules with twenty cards that move nowhere, for a character that has to last.</summary>
    private static readonly RulesDatabase Deep = Rules with
    {
        AbilityCards = Rules.AbilityCards.AddRange(
            Enumerable.Range(FirstFiller, 20).Select(id => KeyValuePair.Create(id, Card(id, Knight, 60, Half("Move", 0))))),
    };

    private static LivePlayer Holding(int health, int[] hand, params int[] discard) =>
        new(Knight, health, 8, false, hand.Length, 0, discard.Length, 0, null, 0) { HandCards = [.. hand], DiscardCards = [.. discard] };

    private static RoomStart Room(LivePlayer player, BoardMap map, params BoardFigure[] foes) =>
        new("test", 1, map, new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Player(Knight, 0, player.Health), .. foes]), [player], []);

    /// <summary>A corridor with a gap in it, so that what is past the gap reaches no one.</summary>
    private static BoardMap Parted() => BoardMap.From(JournalReader.Read(
        ["""{"v":1,"kind":"map","round":1,"width":8,"height":1,"houseRules":"","hexes":[[0,0,1,0,-1],[1,0,1,0,-1],[6,0,1,0,-1],[7,0,1,0,-1]],"props":[]}"""]).Events.Single());

    [Fact]
    public void One_seed_gives_the_same_episode_twice()
    {
        var room = Room(Holding(8, [11, 12, 13, 14]), Corridor(), Foe(Ooze, 4, 9), Foe(Rat, 6, 9));

        var first = new Episode(room, Rules, seed: 7).Play(new FirstTwo(Rules), TestContext.Current.CancellationToken);
        var again = new Episode(room, Rules, seed: 7).Play(new FirstTwo(Rules), TestContext.Current.CancellationToken);

        Assert.Equal(first with { Time = default }, again with { Time = default });
    }

    [Fact]
    public void The_room_is_won_when_its_last_monster_dies()
    {
        var episode = new Episode(Room(Holding(8, [11, 13]), Corridor(), Foe(Ooze, 1, 3)), Rules, seed: 1);

        var result = episode.Play(new FirstTwo(Rules), TestContext.Current.CancellationToken);

        Assert.True(result.Won);
        Assert.Equal((1, 8, 0), (result.Rounds, result.Health, result.Exhausted));
    }

    [Fact]
    public void It_is_lost_after_fifteen_rounds()
    {
        var hand = Enumerable.Range(FirstFiller, 20).ToArray();
        var episode = new Episode(Room(Holding(8, hand), Parted(), Foe(Ooze, 7, 9)), Deep, seed: 1);

        var result = episode.Play(new FirstTwo(Deep), TestContext.Current.CancellationToken);

        Assert.False(result.Won);
        Assert.Equal((Episode.MostRounds, 0), (result.Rounds, result.Exhausted));
    }

    [Fact]
    public void It_is_lost_when_every_character_is_exhausted()
    {
        // The rat acts at 15, before the knight at 50, and its attack of 2 takes all 2 health; the knight holds nothing else to lose.
        var episode = new Episode(Room(Holding(2, [12, 13]), Corridor(), Foe(Rat, 1, 9)), Rules, seed: 1);

        var result = episode.Play(new FirstTwo(Rules), TestContext.Current.CancellationToken);

        Assert.False(result.Won);
        Assert.Equal((1, 1, 0), (result.Rounds, result.Exhausted, result.Cards));
    }

    [Fact]
    public void A_character_facing_a_killing_hit_loses_its_least_valued_card_instead()
    {
        // Kept back: Fiery, an attack of 2, and Quick Strike, an attack of 3.
        var episode = new Episode(Room(Holding(2, [12, 13, 14, 11]), Corridor(), Foe(Rat, 1, 9)), Rules, seed: 1);

        episode.PlayRound(new FirstTwo(Rules));

        var knight = Assert.Single(episode.View.Players);
        Assert.Equal([14], knight.LostCards);
        Assert.Equal([11], knight.HandCards);
        Assert.Equal([12, 13], knight.DiscardCards.Order());
        Assert.Equal(2, knight.Health);
        Assert.Contains(episode.View.Board.Figures, figure => figure.ClassId == Knight);
    }

    [Fact]
    public void A_character_with_one_card_in_hand_and_one_discarded_is_exhausted_at_the_card_choice()
    {
        var episode = new Episode(Room(Holding(8, [13], 12), Corridor(), Foe(Rat, 5, 9)), Rules, seed: 1);

        episode.PlayRound(new FirstTwo(Rules));

        Assert.True(episode.Over);
        Assert.False(episode.Won);
        Assert.DoesNotContain(episode.View.Board.Figures, figure => figure.ClassId == Knight);
    }

    [Fact]
    public void A_wounded_character_loses_1_health_at_the_start_of_its_turn()
    {
        var board = new LiveBoard(
            1,
            "SelectAbilityCardsOrLongRest",
            [Player(Knight, 0, 5) with { Conditions = ["Wound"] }, Foe(Ooze, 7, 9)]);
        var episode = new Episode(new RoomStart("test", 1, Parted(), board, [Holding(5, [11, 12, 13, 14])], []), Rules, seed: 1);

        episode.PlayRound(new FirstTwo(Rules));

        Assert.Equal(4, Assert.Single(episode.View.Players).Health);
    }

    [Fact]
    public void Each_attack_of_the_monsters_lands_on_its_own_and_may_cost_a_card_of_its_own()
    {
        // Two rats act before the knight, one on each side, each with an attack of 2 on its 2 health: two cards go and its health stays.
        var hand = Enumerable.Range(FirstFiller, 6).ToArray();
        var board = new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Player(Knight, 1, 2), Foe(Rat, 0, 9), Foe(Rat, 2, 9)]);
        var episode = new Episode(new RoomStart("test", 1, Corridor(), board, [Holding(2, hand)], []), Deep, seed: 1);

        episode.PlayRound(new FirstTwo(Deep));

        var knight = Assert.Single(episode.View.Players);
        Assert.Equal((2, 2, 2), (knight.Health, knight.LostCount, knight.HandCount));
    }

    [Fact]
    public void A_long_rest_loses_a_discarded_card_and_takes_the_others_back()
    {
        var episode = new Episode(Room(Holding(6, [13], 12, 11), Parted(), Foe(Ooze, 7, 9)), Rules, seed: 1);

        episode.PlayRound(new FirstTwo(Rules));

        var knight = Assert.Single(episode.View.Players);
        Assert.Equal((2, 0, 1), (knight.HandCount, knight.DiscardCount, knight.LostCount));
        Assert.Equal(8, knight.Health); // healed 2
    }

    [Fact]
    public void The_monsters_cards_drawn_are_what_the_next_card_choice_knows_of_them()
    {
        var episode = new Episode(Room(Holding(8, [11, 12, 13, 14]), Parted(), Foe(Ooze, 7, 9)), Rules, seed: 1);

        episode.PlayRound(new FirstTwo(Rules));

        var drawn = Assert.Single(episode.View.Before);
        Assert.Equal((Ooze, 1), (drawn.Str("ActorClassID"), drawn.Round));
        Assert.Contains(drawn.Int("CardID"), new[] { OozeCard, 990 });
        Assert.Equal(2, episode.View.Round);
    }

    /// <summary>Plays the first two cards of each hand, and long rests with fewer.</summary>
    private sealed class FirstTwo(RulesDatabase rules) : ISelfPlayer
    {
        public string Name => "first two";

        public TimeSpan TurnBudget => TimeSpan.FromSeconds(5);

        public ImmutableDictionary<string, CharacterPick> Choose(PartyAsk view) =>
            view.Players.ToImmutableDictionary(
                player => player.ClassId,
                player => player.HandCards.Length < 2
                    ? CharacterPick.LongRest()
                    : new CharacterPick(rules.AbilityCards[player.HandCards[0]], rules.AbilityCards[player.HandCards[1]]));

        public RankedTurns Turns(
            TurnState start,
            AbilityCard first,
            AbilityCard second,
            ImmutableArray<DeckGroup> deck,
            Func<LiveBoard, MonsterReply> monstersReply,
            TimeSpan budget,
            CommandRules? commands) =>
            TurnSearch.RankWithin(start, first, second, deck, monstersReply, budget, commands);
    }
}
