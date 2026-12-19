using GhCoach.Engine.Journal;
using GhCoach.Engine.Odds;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>Reading the figures of a <c>live</c> line (docs/journal-format.md §4): where they stand and how much health they have and can have.</summary>
public sealed class LiveBoardTests
{
    private static LiveBoard Read(string players, string monsters) =>
        LiveBoard.From(JournalReader.Read([$"{{\"v\":1,\"kind\":\"live\",\"phase\":\"ActionSelection\",\"round\":2,\"players\":[{players}],\"monsters\":[{monsters}]}}"]).Events.Single());

    [Fact]
    public void A_figure_has_its_health_and_the_most_it_can_have()
    {
        var board = Read(
            "{\"class\":\"KnightID\",\"health\":7,\"maxHealth\":12,\"tile\":[1,2],\"conditions\":[],\"round\":[]}",
            "{\"faction\":\"enemy\",\"class\":\"OozeID\",\"health\":3,\"maxHealth\":5,\"tile\":[4,2],\"conditions\":[],\"guid\":\"g1\"}");

        Assert.Equal([(7, 12), (3, 5)], board.Figures.Select(figure => (figure.Health, figure.MaxHealth)));
    }

    [Fact]
    public void A_line_without_max_health_gives_zero_which_means_unknown()
    {
        var board = Read("{\"class\":\"KnightID\",\"health\":7,\"tile\":[1,2],\"conditions\":[],\"round\":[]}", "");

        Assert.Equal(0, Assert.Single(board.Figures).MaxHealth);
    }

    [Fact]
    public void Reads_a_monsters_standee_and_drawn_card_and_a_summons_standee()
    {
        var board = LiveBoard.From(JournalReader.Read(
        [
            "{\"v\":1,\"kind\":\"live\",\"phase\":\"StartTurn\",\"round\":2,\"players\":[],"
            + "\"monsters\":[{\"faction\":\"enemy\",\"class\":\"OozeID\",\"tile\":[4,2],\"conditions\":[],\"standee\":3,\"card\":587}],"
            + "\"heroSummons\":[{\"class\":\"BearID\",\"tile\":[1,1],\"conditions\":[],\"standee\":1}]}",
        ]).Events.Single());

        Assert.Equal([(FigureRole.HeroSummon, (int?)1, (int?)null), (FigureRole.Monster, 3, 587)], board.Figures.Select(figure => (figure.Role, figure.Standee, figure.Card)));
    }

    [Fact]
    public void A_line_without_standees_or_cards_gives_none()
    {
        var figure = Assert.Single(Read("", "{\"faction\":\"enemy\",\"class\":\"OozeID\",\"tile\":[4,2],\"conditions\":[]}").Figures);

        Assert.Equal(((int?)null, (int?)null), (figure.Standee, figure.Card));
    }

    [Theory]
    [InlineData("", AttackAdvantage.None)]
    [InlineData("\"Strengthen\"", AttackAdvantage.Advantage)]
    [InlineData("\"Muddle\"", AttackAdvantage.Disadvantage)]
    [InlineData("\"Strengthen\",\"Muddle\"", AttackAdvantage.None)]
    public void A_strengthened_figure_attacks_with_advantage_a_muddled_one_with_disadvantage_and_both_cancel(string conditions, AttackAdvantage expected)
    {
        var board = Read($"{{\"class\":\"KnightID\",\"health\":7,\"tile\":[1,2],\"conditions\":[{conditions}],\"round\":[]}}", "");

        Assert.Equal(expected, Assert.Single(board.Figures).Advantage);
    }
}
