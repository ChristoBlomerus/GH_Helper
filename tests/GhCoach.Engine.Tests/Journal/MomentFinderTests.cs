using GhCoach.Engine.Journal;
using GhCoach.Engine.Journal.Moments;

namespace GhCoach.Engine.Tests.Journal;

/// <summary>The moments the game's events show made a difference (docs/phase-4-review-plan.md §4k, K3): one hand-written case for each kind.</summary>
public sealed class MomentFinderTests
{
    private const string Axe = "AxeID";
    private const string Heal = "HealerID";
    private const string Ooze = "OozeID";

    private static string J(string text) => text.Replace('\'', '"');

    private static string Event(string type, string fields) => J($"{{'v':1,'kind':'event','data':{{'$type':'{type}',{fields}}}}}");

    private static string Healed(string target, int amount, int health, int round, string healer = Heal) =>
        Event("SEventActorHealed", $"'ActorClassID':'{target}','ActorType':'Player','ActorGuid':'{target}-guid','ActedOnByClassID':'{healer}','HealAmount':{amount},'Health':{health},'Round':{round}");

    private static string HitOn(string victim, string victimType, int health, int taken, int round, string attacker, string attackerType, int shielded = 0, int avoided = 0, string cause = "EnemyAttack", string played = "") =>
        Event(
            "SEventActorDamaged",
            $"'ActorClassID':'{victim}','ActorType':'{victimType}','ActorGuid':'{victim}-guid','ActedOnByClassID':'{attacker}','ActedOnType':'{attackerType}',"
            + $"'DamageTaken':{taken},'Shielded':{shielded},'Avoided':{avoided},'CauseOfDamage':'{cause}','Health':{health},'Round':{round}{played}");

    private static string HurtAxe(int health, int round, int taken = 3, int shielded = 0, int avoided = 0, string cause = "EnemyAttack") =>
        HitOn(Axe, "Player", health, taken, round, Ooze, "Enemy", shielded, avoided, cause);

    private static string AxeHitsOoze(int round, int taken = 5, int health = 3, string guid = "o1", string played = ",'PlayedThisRound':true") =>
        Event(
            "SEventActorDamaged",
            $"'ActorClassID':'{Ooze}','ActorType':'Enemy','ActorGuid':'{guid}','ActedOnByClassID':'{Axe}','ActedOnType':'Player','DamageTaken':{taken},'CauseOfDamage':'PlayerAttack','Health':{health},'Round':{round}{played}");

    private static string Died(string classId, string type, string cause, int round) =>
        Event("SEventActor", $"'ActorSubType':'ActorOnDeath','ActorType':'{type}','ActorClassID':'{classId}','CauseOfDeath':'{cause}','Round':{round}");

    private static Found Find(params string[] lines) => new(MomentFinder.Find(JournalReader.Read(lines).Events));

    /// <summary>Just enough of the result to read it by.</summary>
    private sealed class Found(IEnumerable<KeyMoment> moments)
    {
        public IReadOnlyList<KeyMoment> All { get; } = [.. moments];

        public KeyMoment Single(MomentKind kind) => All.Single(moment => moment.Kind == kind);

        public bool Has(MomentKind kind) => All.Any(moment => moment.Kind == kind);
    }

    // ---- a heal that kept someone in ----

    [Fact]
    public void A_heal_after_which_the_character_was_left_on_less_than_it_restored_kept_them_in()
    {
        var moments = Find(
            Healed(Axe, 4, 6, round: 2),
            HurtAxe(health: 2, round: 2, taken: 4),
            AxeHitsOoze(round: 3, taken: 5, health: 3));

        var moment = moments.Single(MomentKind.KeptIn);
        Assert.Equal((2, Heal, Axe, 4.0), (moment.Round, moment.Actor, moment.Subject, moment.Amount));
        Assert.Equal(5, moment.Later);
    }

    [Fact]
    public void A_heal_they_did_not_need_is_not_a_moment()
    {
        var moments = Find(Healed(Axe, 4, 10, round: 2), HurtAxe(health: 8, round: 2, taken: 2));

        Assert.False(moments.Has(MomentKind.KeptIn));
    }

    [Fact]
    public void Health_after_the_next_round_does_not_count_against_the_heal()
    {
        var moments = Find(Healed(Axe, 4, 10, round: 2), HurtAxe(health: 1, round: 4, taken: 9));

        Assert.False(moments.Has(MomentKind.KeptIn));
    }

    [Fact]
    public void Two_heals_of_one_close_call_are_one_moment_and_the_first_is_it()
    {
        var moments = Find(
            Healed(Axe, 3, 5, round: 2),
            HurtAxe(health: 1, round: 2, taken: 4),
            Healed(Axe, 3, 4, round: 2, healer: "OtherID"),
            HurtAxe(health: 2, round: 3, taken: 2));

        var moment = moments.Single(MomentKind.KeptIn);

        Assert.Equal(Heal, moment.Actor);
    }

    [Fact]
    public void A_self_heal_names_the_character_as_both_the_healer_and_the_one_kept_in()
    {
        var moments = Find(Healed(Axe, 4, 6, round: 2, healer: Axe), HurtAxe(health: 2, round: 2, taken: 4));

        var moment = moments.Single(MomentKind.KeptIn);

        Assert.Equal((Axe, Axe), (moment.Actor, moment.Subject));
    }

    [Fact]
    public void A_heal_that_restored_nothing_is_not_a_moment()
    {
        var moments = Find(Healed(Axe, 0, 1, round: 2), HurtAxe(health: 0, round: 2, taken: 1));

        Assert.False(moments.Has(MomentKind.KeptIn));
    }

    // ---- a shield, or cards lost, that kept someone up ----

    [Fact]
    public void A_shield_that_took_off_the_part_of_a_hit_that_would_have_downed_them_is_a_moment()
    {
        var moments = Find(HurtAxe(health: 2, round: 3, taken: 2, shielded: 3));

        var moment = moments.Single(MomentKind.ShieldSaved);

        Assert.Equal((3, Axe, 3.0), (moment.Round, moment.Subject, moment.Amount));
    }

    [Theory]
    [InlineData(5, 3, "EnemyAttack")]
    [InlineData(0, 3, "EnemyAttack")]
    [InlineData(2, 3, "Self")]
    public void A_shield_that_was_not_the_difference_is_not_a_moment(int healthLeft, int shielded, string cause)
    {
        var moments = Find(HurtAxe(health: healthLeft, round: 3, taken: 2, shielded: shielded, cause: cause));

        Assert.False(moments.Has(MomentKind.ShieldSaved));
    }

    [Fact]
    public void Cards_lost_to_negate_what_would_have_downed_them_are_a_moment_and_a_shield_comes_first_when_both_would_have()
    {
        var lost = Find(HurtAxe(health: 1, round: 3, taken: 0, avoided: 4));
        var both = Find(HurtAxe(health: 1, round: 3, taken: 0, shielded: 2, avoided: 4));

        Assert.Equal(4.0, lost.Single(MomentKind.CardsLost).Amount);
        Assert.True(both.Has(MomentKind.ShieldSaved));
        Assert.False(both.Has(MomentKind.CardsLost));
    }

    [Fact]
    public void Several_saves_of_one_character_in_one_round_are_one_moment_with_the_amounts_added_and_another_round_is_another_moment()
    {
        var moments = Find(
            HurtAxe(health: 2, round: 3, taken: 2, avoided: 5),
            HurtAxe(health: 1, round: 3, taken: 1, avoided: 3),
            HurtAxe(health: 2, round: 4, taken: 1, avoided: 4));

        var lost = moments.All.Where(moment => moment.Kind == MomentKind.CardsLost).ToList();

        Assert.Equal([(3, 8.0), (4, 4.0)], lost.Select(moment => (moment.Round, moment.Amount)));
    }

    // ---- a kill before the monster acted ----

    [Fact]
    public void The_first_lethal_hit_on_a_monster_that_had_not_played_yet_is_a_kill_before_it_acted()
    {
        var moments = Find(
            AxeHitsOoze(round: 4, taken: 6, health: -2, guid: "o9", played: ",'PlayedThisRound':false"),
            AxeHitsOoze(round: 4, taken: 1, health: -3, guid: "o9", played: ",'PlayedThisRound':false"));

        var moment = moments.Single(MomentKind.KillBeforeAct);

        Assert.Equal((4, Axe, Ooze, 4), (moment.Round, moment.Actor, moment.Subject, moment.Health));
    }

    [Theory]
    [InlineData(",'PlayedThisRound':true", 0)]
    [InlineData("", 0)]
    [InlineData(",'PlayedThisRound':false", 3)]
    public void A_kill_after_the_monster_acted_or_with_no_word_of_it_is_not(string played, int health)
    {
        var moments = Find(AxeHitsOoze(round: 4, taken: 5, health: -health, played: played));

        Assert.Equal(played.EndsWith("false", StringComparison.Ordinal), moments.Has(MomentKind.KillBeforeAct));
    }

    [Fact]
    public void A_hit_that_left_the_monster_standing_is_not_a_kill()
    {
        var moments = Find(AxeHitsOoze(round: 4, taken: 2, health: 3, played: ",'PlayedThisRound':false"));

        Assert.False(moments.Has(MomentKind.KillBeforeAct));
    }

    // ---- an exhaustion ----

    [Fact]
    public void A_character_being_exhausted_is_a_moment_with_its_cause_and_a_summon_or_a_monster_dying_is_not()
    {
        var moments = Find(
            Died("PlagueheraldID", "Player", "NoMoreCards", round: 17),
            Died("WolfID", "HeroSummon", "Damage", round: 17),
            Died(Ooze, "Enemy", "Damage", round: 17));

        var moment = Assert.Single(moments.All);

        Assert.Equal((MomentKind.Exhaustion, 17, "PlagueheraldID", "NoMoreCards"), (moment.Kind, moment.Round, moment.Subject, moment.Detail));
    }

    [Fact]
    public void Moments_come_back_in_the_order_they_happened()
    {
        var moments = Find(
            Died("PlagueheraldID", "Player", "Damage", round: 5),
            HurtAxe(health: 2, round: 3, taken: 2, shielded: 3),
            Healed(Axe, 4, 6, round: 3),
            HurtAxe(health: 2, round: 3, taken: 4));

        Assert.Equal([MomentKind.ShieldSaved, MomentKind.KeptIn, MomentKind.Exhaustion], moments.All.Select(moment => moment.Kind));
    }

    [Fact]
    public void Lines_that_are_not_events_and_a_journal_with_nothing_in_it_give_nothing()
    {
        Assert.Empty(Find().All);
        Assert.Empty(Find(J("{'v':1,'kind':'phase','phase':'SelectAbilityCardsOrLongRest','round':1}")).All);
    }
}
