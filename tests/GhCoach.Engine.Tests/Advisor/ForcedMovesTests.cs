using System.Collections.Immutable;
using GhCoach.Engine.Advisor;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Engine.Tests.RulesData;

namespace GhCoach.Engine.Tests.Advisor;

/// <summary>Reading the pushes and pulls on cards (docs/phase-3-plan.md §3j, C1).</summary>
public sealed class ForcedMovesTests
{
    private static CardEffect Effect(string body) => CardEffects.From(AbilityParser.Parse("TAbility", Samples.Root(body)));

    private static CardHalf Top(string data) => AbilityCardParser.Parse(Samples.Root($"""
        Parser: AbilityCard
        Name: $ABILITY_CARD_Shove$
        Character: KnightID
        ID: 920
        Level: 1
        Initiative: 20
        Discard: [Discard,Discard]
        Data:
            Top:
        {Indented(data, 8)}
        """)).Top;

    private static string Indented(string text, int by) => string.Join('\n', text.Split('\n').Select(line => new string(' ', by) + line.TrimEnd('\r')));

    [Fact]
    public void A_push_on_its_own_in_a_command_has_its_distance_range_and_targets()
    {
        var command = Effect("""
            ControlActor:
                Abilities:
                    BAllyMove:
                        Move:
                            Amount: 3
                    BAllyPush:
                        Push:
                            Amount: 2
                        Range: 1
                        Target: -1
                        Filter: Enemy
                ControlActorType: Player
            """);

        var push = command.Parts[1];

        Assert.Equal(("Push", new ForcedMove(2, Pulls: false)), (push.Type, push.Forced));
        Assert.Equal((1, -1), (push.Range, push.Targets));
        Assert.Null(command.Forced);
    }

    [Theory]
    [InlineData("""
        Attack:
            Amount: 4
        Range: 4
        SubAbilities:
            BAttackSubPush:
                Push:
                    Amount: 3
                IsInlineSubAbility: True
        """, 3, false)]
    [InlineData("""
        Attack:
            Amount: 2
        SubAbilities:
            BAllyAttack1SubPush:
                Push: 3
                AnimOverload: None
        """, 3, false)]
    [InlineData("""
        Attack:
            Amount: 3
        SubAbilities:
            TAttackSubPull:
                Pull: 2
        """, 2, true)]
    [InlineData("""
        Immobilize: True
        Filter: Enemy
        SubAbilities:
            BImmobilizeSubPush:
                Push: 1
        """, 1, false)]
    public void A_push_or_pull_under_an_ability_is_read_as_what_it_does_to_each_target(string body, int distance, bool pulls)
    {
        Assert.Equal(new ForcedMove(distance, pulls), Effect(body).Forced);
    }

    [Fact]
    public void A_pull_toward_a_hex_is_not_played()
    {
        var pull = Effect("""
            Pull:
                Amount: 2
            Range: 4
            PullType: PullTowardsTile
            """);

        Assert.Null(pull.Forced);
    }

    [Fact]
    public void A_pushs_extra_effect_is_named_and_the_push_itself_read()
    {
        var half = Top("""
            Abilities:
                TAttack:
                    Attack:
                        Amount: 3
                    SubAbilities:
                        TAttackSubPush:
                            Push:
                                Amount: 2
                            AdditionalPushEffect: TrackBlocked
                            AdditionalPushEffectDamage: 2
            """);

        var sources = ForcedMoves.Sources(half);

        Assert.Equal(new ForcedMove(2, false), CardEffects.Of(half)[0].Forced);
        Assert.Equal([new ForcedMoveSource("Push", null), new ForcedMoveSource("Push", "an extra effect of a push (TrackBlocked)")], sources);
    }

    [Fact]
    public void An_elements_push_is_named_and_not_read()
    {
        var half = Top("""
            Abilities:
                TAttack:
                    Attack:
                        Amount: 3
            Consumes:
                TCEarth:
                    Elements: Earth
                    AbilityOverrides:
                        TCEarthPush:
                            ParentName: TAttack
                            SubAbilities:
                                TCAttackSubPush:
                                    Push:
                                        Amount: 2
            """);

        Assert.Null(CardEffects.Of(half)[0].Forced);
        Assert.Equal([new ForcedMoveSource("Push", "from an element")], ForcedMoves.Sources(half));
    }

    [Fact]
    public void A_push_only_on_a_condition_is_named_as_such()
    {
        var half = Top("""
            Abilities:
                TAttack:
                    Attack:
                        Amount: 1
                    ConditionalOverrides:
                        TAttackSameTargetCO:
                            AbilityOverrides:
                                TSameTargetBuff:
                                    SubAbilities:
                                        TCOSubPush:
                                            Push: 2
            """);

        Assert.Null(CardEffects.Of(half)[0].Forced);
        Assert.Equal([new ForcedMoveSource("Push", "only when a condition is met")], ForcedMoves.Sources(half));
    }

    [Fact]
    public void A_half_with_no_push_or_pull_has_none()
    {
        var half = Top("""
            Abilities:
                TAttack:
                    Attack:
                        Amount: 3
                    Filter: Enemy
            """);

        Assert.Null(CardEffects.Of(half)[0].Forced);
        Assert.Empty(ForcedMoves.Sources(half));
    }
}

/// <summary>The pushes and pulls of the real export (docs/phase-3-plan.md §3j, C1). Skipped unless GHCOACH_EXPORT_DIR holds the export.</summary>
public sealed class ForcedMovesRealTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    [Theory]
    [InlineData(369, false, "Attack", 3, false)]
    [InlineData(371, true, "Attack", 2, false)]
    [InlineData(485, false, "Push", 2, false)]
    [InlineData(502, false, "Push", 2, false)]
    [InlineData(504, false, "Attack", 3, false)]
    public void The_partys_pushes_are_read(int cardId, bool top, string type, int distance, bool pulls)
    {
        var card = Cards()[cardId];

        var pushes = CardEffects.Leaves(CardEffects.Of(top ? card.Top : card.Bottom))
            .SelectMany(effect => effect.Type == Command.Type ? CardEffects.Leaves(effect.Parts) : [effect])
            .Where(effect => effect.Forced is not null)
            .ToList();

        var push = Assert.Single(pushes);
        Assert.Equal((type, new ForcedMove(distance, pulls)), (push.Type, push.Forced));
    }

    [Fact]
    public void Lash_outs_push_takes_every_adjacent_enemy_and_forceful_swipes_one()
    {
        var lashOut = PushOnItsOwn(Cards()[502].Bottom);
        var swipe = PushOnItsOwn(Cards()[485].Bottom);

        Assert.Equal((1, -1), (lashOut.Range, lashOut.Targets));
        Assert.Equal((1, null), (swipe.Range, swipe.Targets));
    }

    [Fact]
    public void Every_push_and_pull_on_a_card_is_read_or_named()
    {
        var read = 0;
        var named = new List<string>();
        foreach (var card in Cards().Values)
        {
            foreach (var half in new[] { card.Top, card.Bottom })
            {
                var written = Written(half.Raw).Count(key => key is "Push" or "Pull");
                var sources = ForcedMoves.Sources(half);

                // A push's extra effect is a source of its own besides the push.
                var extras = sources.Count(source => source.NotCounted?.StartsWith("an extra effect", StringComparison.Ordinal) == true);
                Assert.True(written == sources.Length - extras, $"card {card.Id}: {written} written, {sources.Length - extras} accounted for");

                read += sources.Count(source => source.IsRead);
                named.AddRange(sources.Where(source => !source.IsRead).Select(source => $"{card.Id} {source.Type}: {source.NotCounted}"));
            }
        }

        output.WriteLine($"{read} pushes and pulls read; {named.Count} not counted:");
        foreach (var line in named.Order(StringComparer.Ordinal))
            output.WriteLine($"  {line}");
        Assert.True(read > 0);
    }

    private static CardEffect PushOnItsOwn(CardHalf half) =>
        CardEffects.Leaves(CardEffects.Of(half))
            .SelectMany(effect => effect.Type == Command.Type ? CardEffects.Leaves(effect.Parts) : [effect])
            .Single(effect => effect.Type == "Push");

    /// <summary>Every key written anywhere under the node.</summary>
    private static IEnumerable<string> Written(YNode node) => node switch
    {
        YMapping map => map.Entries.SelectMany(entry => Written(entry.Value).Prepend(entry.Key)),
        YSequence sequence => sequence.Items.SelectMany(Written),
        _ => [],
    };

    private ImmutableDictionary<int, AbilityCard> Cards()
    {
        Assert.SkipWhen(fixture.Database is null || fixture.Database.AbilityCards.IsEmpty, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        return fixture.Database!.AbilityCards;
    }
}
