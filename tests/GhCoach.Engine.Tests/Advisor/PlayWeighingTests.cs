using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Songs;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>
/// Which plays share what the monsters' reply makes of them (<see cref="PlayWeighing"/>): the search weighs thousands of plays that differ
/// only in where the figure walks or how hard it hits, and works that part out once for them.
/// </summary>
public sealed class PlayWeighingTests
{
    private const string Tank = "BruteID";

    private static readonly ImmutableDictionary<string, double> NoShields = ImmutableDictionary<string, double>.Empty;

    private static readonly PlayValue Plain = new([], [], [], 0, []);

    private static PlayValue Differing(string how) => how switch
    {
        "condition" => Plain with { Inflicted = [new ConditionPut(2, "Stun", false)] },
        "shield" => Plain with { Shields = [new Gain(1, 2)] },
        "share of a shield" => Plain with { Shields = [new Gain(1, 2) { Share = 0.5 }] },
        "heal" => Plain with { Heals = [new Gain(1, 2)] },
        "cure" => Plain with { Cleansed = [1] },
        "song" => Plain with { Sung = new Song(7, SongKind.Shield, 1, 0, SongCover.Allies) },
        "song replaced" => Plain with { Replaced = 7 },
        "song slot" => Plain with { SlotsAdded = 1 },
        _ => throw new ArgumentOutOfRangeException(nameof(how)),
    };

    [Fact]
    public void Plays_that_differ_only_in_where_they_end_and_what_they_hit_for_share_an_answer()
    {
        var walked = Plain with { EndHex = 7, Hits = [new AttackHit(2, 3, 0.5)], RetaliateTaken = 1, GroundTaken = 2 };

        Assert.True(PlayWeighing.SameToTheMonsters.Instance.Equals(Plain, walked));
        Assert.Equal(PlayWeighing.SameToTheMonsters.Instance.GetHashCode(Plain), PlayWeighing.SameToTheMonsters.Instance.GetHashCode(walked));
    }

    [Theory]
    [InlineData("condition")]
    [InlineData("shield")]
    [InlineData("share of a shield")]
    [InlineData("heal")]
    [InlineData("cure")]
    [InlineData("song")]
    [InlineData("song replaced")]
    [InlineData("song slot")]
    public void Plays_that_differ_in_what_the_monsters_answer_to_do_not_share_one(string how)
    {
        var other = Differing(how);

        // "share of a shield" is told apart from the whole shield too, not only from no shield.
        var against = how == "share of a shield" ? Differing("shield") : Plain;
        Assert.False(PlayWeighing.SameToTheMonsters.Instance.Equals(against, other));
    }

    [Fact]
    public void One_weighing_gives_each_play_what_it_is_worth_weighed_on_its_own()
    {
        var state = BoardSketch.State(
            BoardSketch.Map("......"),
            BoardSketch.Player("MindthiefID", 0) with { Health = 6, MaxHealth = 8 },
            BoardSketch.Player(Tank, 4) with { Health = 5, MaxHealth = 8 },
            BoardSketch.Monster("OozeID", 2) with { Health = 10, MaxHealth = 10 });
        var expected = new GreedyTurn.ExposureCache(MonsterReply.Totals(_ => ImmutableDictionary<string, double>.Empty.Add(Tank, 4.0))).On(state.Live);
        var shield = Plain with { Shields = [new Gain(1, 2)] };
        PlayValue[] plays =
        [
            shield,
            shield with { Hits = [new AttackHit(2, 3, 0.25)], EndHex = state.ActorHex },
            Plain with { Shields = [new Gain(1, 3)] },
            Plain with { Hits = [new AttackHit(2, 1, 0)] },
            shield,
        ];

        var weighing = new PlayWeighing(state, NoShields, new Lazy<Expected>(() => expected));

        Assert.All(plays, play => Assert.Equal(GreedyTurn.Benefit(state, play, expected, NoShields), weighing.Of(play)));
        Assert.Equal([2.0, 5.0, 3.0, 1.0, 2.0], plays.Select(weighing.Of));
    }
}
