using System.Collections.Immutable;
using GhCoach.Engine.Advisor.SelfPlay;
using GhCoach.Engine.Journal;
using static GhCoach.Engine.Tests.Advisor.RoundPlayoutTests;

namespace GhCoach.Engine.Tests.Advisor.SelfPlay;

/// <summary>The players self-play compares (docs/phase-3-party-plan.md §3x, decision 4).</summary>
public sealed class SelfPlayerTests
{
    private static RoomStart Room()
    {
        var knight = new LivePlayer(Knight, 8, 8, false, 3, 0, 0, 0, null, 0) { HandCards = [11, 13, 14] };
        var bow = new LivePlayer(Bow, 8, 8, false, 3, 0, 0, 0, null, 0) { HandCards = [21, 22, 23] };
        var board = new LiveBoard(1, "SelectAbilityCardsOrLongRest", [Player(Knight, 1), Player(Bow, 0), Foe(Ooze, 4, 6), Foe(Rat, 6, 6)]);
        return new RoomStart("test", 1, Corridor(), board, [knight, bow], []);
    }

    private static ISelfPlayer Named(SelfPlayKind kind) => kind switch
    {
        SelfPlayKind.Advisor => new AdvisorPlayer(AdvisorBudgets.SelfPlay),
        SelfPlayKind.GreedySearch => new AdvisorPlayer(AdvisorBudgets.SelfPlay, greedySearch: true),
        _ => new NaivePlayer(),
    };

    private static string Told(ImmutableDictionary<string, CharacterPick> picks) =>
        string.Join(
            "; ",
            picks.OrderBy(pick => pick.Key, StringComparer.Ordinal)
                .Select(pick => $"{pick.Key}: {pick.Value.Lead?.Id} {pick.Value.Other?.Id} {pick.Value.ShortRests} {pick.Value.Loses?.Id}"));

    [Theory]
    [InlineData(SelfPlayKind.Advisor)]
    [InlineData(SelfPlayKind.Greedy)]
    [InlineData(SelfPlayKind.GreedySearch)]
    public void It_chooses_cards_in_hand_and_plays_the_round_with_them(SelfPlayKind kind)
    {
        var episode = new Episode(Room(), Rules, seed: 1);

        var picks = Named(kind).Choose(episode.View);
        foreach (var player in episode.View.Players)
        {
            var pick = picks[player.ClassId];
            Assert.Contains(pick.Lead!.Id, player.HandCards);
            Assert.Contains(pick.Other!.Id, player.HandCards);
            Assert.NotEqual(pick.Lead.Id, pick.Other.Id);
        }

        // A pick that isn't legal makes the episode throw.
        episode.PlayRound(Named(kind));

        Assert.All(episode.View.Players, player => Assert.Equal((1, 2), (player.HandCount, player.DiscardCount + player.LostCount + player.ActiveCount)));
    }

    [Theory]
    [InlineData(SelfPlayKind.Advisor)]
    [InlineData(SelfPlayKind.Greedy)]
    [InlineData(SelfPlayKind.GreedySearch)]
    public void It_chooses_the_same_in_worlds_whose_decks_are_in_another_order(SelfPlayKind kind)
    {
        var one = new Episode(Room(), Rules, seed: 1);
        var other = new Episode(Room(), Rules, seed: 2);

        Assert.Equal(Told(Named(kind).Choose(one.View)), Told(Named(kind).Choose(other.View)));
    }

    [Fact]
    public void The_naive_player_takes_the_pair_that_does_the_most_now_and_leads_with_its_lower_initiative()
    {
        // The knight at 1 closes on the ooze at 4 and strikes: Quick Strike's 3 is the most it can do, led at 10.
        var picks = new NaivePlayer().Choose(new Episode(Room(), Rules, seed: 1).View);

        Assert.Equal(11, picks[Knight].Lead!.Id);
    }
}
