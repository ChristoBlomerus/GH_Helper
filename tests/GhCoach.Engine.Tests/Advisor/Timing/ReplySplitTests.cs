using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.Advisor.Timing;
using GhCoach.Engine.MonsterAi;

namespace GhCoach.Engine.Tests.Advisor.Timing;

/// <summary>
/// The monsters' reply split by who acts first (docs/phase-3-plan.md §3i, items 9 and 12a): what comes before a lead's initiative and what
/// comes after it, what a monster that has not acted by a turn can still do, and the cards thinned by another character's summon.
/// </summary>
public sealed class ReplySplitTests
{
    private const string Ooze = "OozeID@0,0";
    private const string Hound = "HoundID@1,0";

    /// <summary>
    /// The Ooze's cards do 6 to the Axe at 6, 3 at 30 and nothing at 72; the Hound's do 4 to the Axe at 50 and 2 to the Bow at 10. Nothing
    /// reaches the Spell.
    /// </summary>
    private static MonsterReply Reply() => From(
        ["AxeID", "BowID", "SpellID"],
        (Ooze, "OozeID", [Part(6, ("AxeID", 6, 1)), Part(30, ("AxeID", 3, 2)), Part(72)]),
        (Hound, "HoundID", [Part(50, ("AxeID", 4, 1)), Part(10, ("BowID", 2, 3))]));

    private static Lead At(int initiative) => Lead.At(initiative, Reply());

    [Fact]
    public void Before_and_after_a_lead_add_up_to_the_whole()
    {
        var whole = Reply();

        var before = whole.Before(At(31));
        var after = whole.After(At(31));

        Assert.Equal(3.0, before.ToParty["AxeID"], precision: 9);
        Assert.Equal(1.0, before.ToParty["BowID"], precision: 9);
        Assert.Equal(2.0, after.ToParty["AxeID"], precision: 9);
        Assert.Equal(0.0, after.ToParty["BowID"], precision: 9);
        Assert.Equal(0.0, after.ToParty["SpellID"]);
        Assert.All(whole.ToParty.Keys, classId => Assert.Equal(whole.ToParty[classId], before.ToParty[classId] + after.ToParty[classId], precision: 9));
        Assert.Equal(1.0 / 3, before.Attacks![Ooze]["AxeID"][1], precision: 9);
        Assert.Equal(1.0 / 3, before.Attacks[Ooze]["AxeID"][2], precision: 9);
        Assert.Equal(0.5, after.Attacks![Hound]["AxeID"][1], precision: 9);
        Assert.False(after.Attacks.ContainsKey(Ooze));
        Assert.False(after.ByMonster!.ContainsKey(Ooze));
        Assert.Equal(2.0, after.ByMonster[Hound]["AxeID"], precision: 9);
    }

    [Fact]
    public void With_every_card_below_the_lead_everything_comes_before()
    {
        var before = Reply().Before(At(99));
        var after = Reply().After(At(99));

        Assert.Equal(5.0, before.ToParty["AxeID"], precision: 9);
        Assert.Equal(1.0, before.ToParty["BowID"], precision: 9);
        Assert.All(after.ToParty.Values, value => Assert.Equal(0.0, value));
        Assert.Empty(after.ByMonster!);
        Assert.Empty(after.Attacks!);
    }

    [Fact]
    public void A_card_at_the_leads_initiative_comes_after()
    {
        Assert.Equal(2.0, Reply().Before(At(30)).ByMonster![Ooze]["AxeID"], precision: 9);
        Assert.Equal(1.0, Reply().After(At(30)).ByMonster![Ooze]["AxeID"], precision: 9);
    }

    [Fact]
    public void Given_an_initiative_only_the_cards_at_or_above_it_are_averaged()
    {
        var given = Reply().Given(30);

        Assert.Equal(1.5, given.ByMonster![Ooze]["AxeID"], precision: 9); // the 30 and the 72
        Assert.Equal(4.0, given.ByMonster[Hound]["AxeID"], precision: 9); // the 50
        Assert.Equal(5.5, given.ToParty["AxeID"], precision: 9);
        Assert.Equal(0.0, given.ToParty["BowID"], precision: 9);
        Assert.Equal(0.5, given.Attacks![Ooze]["AxeID"][2], precision: 9);
    }

    [Fact]
    public void Given_an_initiative_above_every_card_the_whole_deck_is_used()
    {
        var given = Reply().Given(80);

        Assert.Equal(3.0, given.ByMonster![Ooze]["AxeID"], precision: 9);
        Assert.Equal(5.0, given.ToParty["AxeID"], precision: 9);
        Assert.Equal(1.0, given.ToParty["BowID"], precision: 9);
    }

    [Fact]
    public void A_view_forecasts_a_monster_again_the_same_way()
    {
        // With a condition on it the Ooze does 8 on its 6, nothing on the others.
        var alone = From(["AxeID"], (Ooze, "OozeID", [Part(6, ("AxeID", 8, 1)), Part(30), Part(72)]));
        var whole = Reply() with { Alone = (_, _) => alone };

        var after = whole.After(At(31)).Alone!(Ooze, ["Muddle"]);
        var before = whole.Before(At(31)).Alone!(Ooze, ["Muddle"]);
        var given = whole.Given(30).Alone!(Ooze, ["Muddle"]);

        Assert.False(after.ByMonster!.ContainsKey(Ooze));
        Assert.Equal(8.0 / 3, before.ByMonster![Ooze]["AxeID"], precision: 9);
        Assert.False(given.ByMonster!.ContainsKey(Ooze));
    }

    [Fact]
    public void A_reply_without_cards_is_split_by_the_chances_alone()
    {
        var whole = Reply() with { Cards = null };
        var lead = new Lead(31, ImmutableSortedDictionary<string, DeckSplit>.Empty.Add("OozeID", new DeckSplit(2, 3)).Add("HoundID", new DeckSplit(1, 2)));

        var before = whole.Before(lead);
        var after = whole.After(lead);

        Assert.Equal(2.0, before.ByMonster![Ooze]["AxeID"], precision: 9);
        Assert.Equal(1.0, after.ByMonster![Ooze]["AxeID"], precision: 9);
        Assert.Equal(3.0, before.ToParty["AxeID"], precision: 9);
        Assert.Equal(2.0, after.ToParty["AxeID"], precision: 9);
        Assert.Equal(0.5, before.ToParty["BowID"], precision: 9);
        Assert.Equal(1.0 / 3 / 3, after.Attacks![Ooze]["AxeID"][1], precision: 9); // 1 in 3 attacks from 1 hex, 1 time in 3 after
    }

    [Fact]
    public void A_total_cannot_be_split_and_all_comes_after()
    {
        var total = MonsterReply.Total(ImmutableDictionary<string, double>.Empty.Add("AxeID", 4));

        Assert.Equal(0.0, total.Before(At(31)).ToParty["AxeID"]);
        Assert.Equal(4.0, total.After(At(31)).ToParty["AxeID"]);
        Assert.Equal(4.0, total.Given(30).ToParty["AxeID"]);
    }

    [Fact]
    public void Thinning_scales_each_card_before_it_is_split()
    {
        var thinned = Reply().Thinned((monster, initiative) => monster == Ooze && initiative >= 30 ? 0.5 : 1.0);

        Assert.Equal(2.5, thinned.ByMonster![Ooze]["AxeID"], precision: 9); // (6 + 1.5 + 0) / 3
        Assert.Equal(4.5, thinned.ToParty["AxeID"], precision: 9);
        Assert.Equal(2.5, thinned.Before(At(31)).ByMonster![Ooze]["AxeID"], precision: 9);
        Assert.Equal(0.75, thinned.Given(30).ByMonster![Ooze]["AxeID"], precision: 9);
        Assert.Equal(1.0 / 6, thinned.Attacks![Ooze]["AxeID"][2], precision: 9);
    }

    [Fact]
    public void Thinning_a_view_made_again_thins_it_too()
    {
        var alone = From(["AxeID"], (Ooze, "OozeID", [Part(6, ("AxeID", 8, 1)), Part(30), Part(72)]));
        var whole = Reply() with { Alone = (_, _) => alone };

        var again = whole.Thinned((_, _) => 0.5).Before(At(31)).Alone!(Ooze, ["Muddle"]);

        Assert.Equal(4.0 / 3, again.ByMonster![Ooze]["AxeID"], precision: 9);
    }

    // ---- one deck's cards cut down (§3l, L1): the case where it came first, or where it didn't ----

    /// <summary>The Ooze's deck cut to its cards below <paramref name="lead"/>, or to those at or above it.</summary>
    private static MonsterReply OozeCut(MonsterReply reply, int lead, bool below) =>
        reply.Keeping("OozeID", part => (part.Initiative < lead) == below);

    private static IEnumerable<string> Written(MonsterReply reply) =>
    [
        .. reply.ToParty.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"to {pair.Key} {Math.Round(pair.Value, 9)}"),
        .. reply.ByMonster!.SelectMany(monster => monster.Value.Select(does => $"{monster.Key} {does.Key} {Math.Round(does.Value, 9)}")).Order(StringComparer.Ordinal),
        .. reply.Attacks!.SelectMany(monster => monster.Value.SelectMany(byClass => byClass.Value.Select(made => $"{monster.Key} {byClass.Key}@{made.Key} {Math.Round(made.Value, 9)}")))
            .Order(StringComparer.Ordinal),
    ];

    [Theory]
    [InlineData(true, 6.0, 0.0)] // came first: the 6 alone is what comes before, and nothing of the deck comes after
    [InlineData(false, 0.0, 1.5)] // didn't: nothing comes before, and after it come the 30 and the 72, averaged
    public void A_deck_cut_to_one_side_of_the_lead_is_the_average_of_that_sides_cards(bool below, double before, double after)
    {
        var cut = OozeCut(Reply(), 10, below);

        Assert.Equal(before, cut.Before(At(10)).ByMonster!.GetValueOrDefault(Ooze)?.GetValueOrDefault("AxeID") ?? 0, precision: 9);
        Assert.Equal(after, cut.After(At(10)).ByMonster!.GetValueOrDefault(Ooze)?.GetValueOrDefault("AxeID") ?? 0, precision: 9);
    }

    [Fact]
    public void The_two_sides_weighed_by_their_chances_give_the_whole_replys_split()
    {
        var lead = At(10);
        var p = lead.ChanceOf("OozeID"); // 1 card in 3 comes first
        var (first, later) = (OozeCut(Reply(), 10, below: true), OozeCut(Reply(), 10, below: false));

        foreach (var split in new Func<MonsterReply, MonsterReply>[] { reply => reply.Before(lead), reply => reply.After(lead) })
        {
            var whole = split(Reply());
            Assert.All(whole.ToParty.Keys, classId => Assert.Equal(
                whole.ToParty[classId], (p * split(first).ToParty[classId]) + ((1 - p) * split(later).ToParty[classId]), precision: 9));
        }
    }

    [Fact]
    public void Cutting_one_deck_leaves_the_others_and_works_in_either_order_with_thinning()
    {
        static double Survives(string monster, int initiative) => monster == Ooze && initiative >= 30 ? 0.5 : 1.0;

        var cut = OozeCut(Reply(), 10, below: false);

        Assert.Equal(Reply().ByMonster![Hound], cut.ByMonster![Hound]);
        Assert.Equal(Written(OozeCut(Reply().Thinned(Survives), 10, below: false)), Written(cut.Thinned(Survives)));
        Assert.Equal(0.75, cut.Thinned(Survives).ByMonster![Ooze]["AxeID"], precision: 9); // (1.5 + 0) / 2
    }

    [Fact]
    public void A_reply_without_cards_is_not_cut()
    {
        var whole = Reply() with { Cards = null };

        Assert.Same(whole, OozeCut(whole, 10, below: true));
    }

    [Theory]
    [InlineData(true, 8.0)]
    [InlineData(false, 0.0)]
    public void A_view_made_again_is_cut_too(bool below, double expected)
    {
        var alone = From(["AxeID"], (Ooze, "OozeID", [Part(6, ("AxeID", 8, 1)), Part(30), Part(72)]));
        var whole = Reply() with { Alone = (_, _) => alone };

        var again = OozeCut(whole, 10, below).Alone!(Ooze, ["Muddle"]);

        Assert.Equal(expected, again.ByMonster!.GetValueOrDefault(Ooze)?.GetValueOrDefault("AxeID") ?? 0, precision: 9);
    }

    private static CardPart Part(int initiative, params (string ClassId, double Damage, int Distance)[] hits) =>
        new(initiative, initiative, hits.ToImmutableDictionary(hit => hit.ClassId, hit => hit.Damage))
        {
            Attacks = hits.ToImmutableDictionary(hit => hit.ClassId, hit => ImmutableDictionary<int, double>.Empty.Add(hit.Distance, 1)),
        };

    /// <summary>A reply as the forecast makes one: what each monster does is the average of its cards.</summary>
    private static MonsterReply From(string[] party, params (string Monster, string Deck, CardPart[] Parts)[] monsters)
    {
        var byMonster = monsters.ToImmutableDictionary(
            monster => monster.Monster,
            monster => monster.Parts
                .SelectMany(part => part.Expected)
                .GroupBy(pair => pair.Key)
                .ToImmutableDictionary(group => group.Key, group => group.Sum(pair => pair.Value) / monster.Parts.Length));
        var attacks = monsters.ToImmutableDictionary(
            monster => monster.Monster,
            monster => monster.Parts
                .SelectMany(part => part.Attacks)
                .GroupBy(pair => pair.Key)
                .ToImmutableDictionary(
                    byClass => byClass.Key,
                    byClass => byClass
                        .SelectMany(pair => pair.Value)
                        .GroupBy(pair => pair.Key)
                        .ToImmutableDictionary(byDistance => byDistance.Key, byDistance => byDistance.Sum(pair => pair.Value) / monster.Parts.Length)));
        return new MonsterReply(party.ToImmutableDictionary(classId => classId, classId => byMonster.Values.Sum(does => does.GetValueOrDefault(classId))))
        {
            ByMonster = byMonster,
            Attacks = attacks,
            Cards = monsters.ToImmutableDictionary(monster => monster.Monster, monster => new MonsterByCard(0, monster.Deck, [.. monster.Parts])),
        };
    }
}
