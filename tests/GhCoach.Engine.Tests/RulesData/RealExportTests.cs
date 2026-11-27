using GhCoach.Engine.Advisor;
using GhCoach.Engine.Odds;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Rules;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>
/// Loads your real export once: Campaign + Jaws of the Lion + Solo up front, Guildmaster on first use.
/// Set GHCOACH_EXPORT_DIR to the ModdingExport folder.
/// </summary>
public sealed class RealExportFixture
{
    public const string Variable = "GHCOACH_EXPORT_DIR";

    private static readonly string[] Dlcs = ["DLC_JoTL", "DLC_Solo"];

    private readonly Lazy<RulesDatabase?> _guildmaster;

    public RealExportFixture()
    {
        var directory = Environment.GetEnvironmentVariable(Variable);
        var source = string.IsNullOrWhiteSpace(directory) ? null : new DirectoryExportSource(directory);
        Source = source;
        Database = source is null ? null : ExportLoader.Load(source, RulesetSelection.For(GameMode.Campaign, Dlcs));
        _guildmaster = new(() => source is null ? null : ExportLoader.Load(source, RulesetSelection.For(GameMode.Guildmaster, Dlcs)));
    }

    public IExportSource? Source { get; }

    public RulesDatabase? Database { get; }

    public RulesDatabase? Guildmaster => _guildmaster.Value;
}

/// <summary>Spot checks against the real export (docs/yml-export-format.md §7). Skipped unless GHCOACH_EXPORT_DIR is set.</summary>
public sealed class RealExportTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private RulesDatabase Db
    {
        get
        {
            Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
            return fixture.Database!;
        }
    }

    [Fact]
    public void Import_is_clean()
    {
        Report(Db.Diagnostics);
        var abilities = Db.AbilityCards.Values
            .SelectMany(c => c.Top.Abilities.Concat(c.Bottom.Abilities).Select(a => (Source: $"AbilityCard {c.Id}", Ability: a)))
            .Concat(Db.MonsterCards.Values.SelectMany(c => c.Abilities.Select(a => (Source: $"EnemyCard {c.Id}", Ability: a))));
        var types = abilities.GroupBy(x => x.Ability.Type).OrderByDescending(g => g.Count()).ToList();
        output.WriteLine("Ability types: " + string.Join(", ", types.Select(g => $"{g.Key}({g.Count()})")));
        // Rare types are where a modifier listed first would show up as a fake type.
        foreach (var (source, ability) in types.Where(g => g.Count() <= 2).SelectMany(g => g))
            output.WriteLine($"  rare: {source} {ability.Name} = {ability.Type} <- {string.Join(", ", ability.Body.Entries.Select(e => e.Key))}");

        AssertNoErrors(Db.Diagnostics);
    }

    [Fact]
    public void Every_card_half_reads_into_typed_effects_and_every_merged_ability_has_its_parts()
    {
        var effects = Db.AbilityCards.Values
            .SelectMany(card => CardEffects.Of(card.Top).Concat(CardEffects.Of(card.Bottom)).Select(effect => (Card: card.Id, Effect: effect)))
            .SelectMany(pair => Flatten(pair.Effect).Select(effect => (pair.Card, Effect: effect)))
            .ToList();
        var byType = effects.GroupBy(pair => pair.Effect.Type).OrderByDescending(group => group.Count()).ToList();
        output.WriteLine($"{effects.Count} effects: " + string.Join(", ", byType.Select(group => $"{group.Key}({group.Count()})")));

        var untyped = effects.Where(pair => pair.Effect.Type == "Other").Select(pair => $"card {pair.Card} {pair.Effect.Name}").ToList();
        var partless = effects.Where(pair => pair.Effect.Type.StartsWith("Merged", StringComparison.Ordinal) && pair.Effect.Parts.IsEmpty)
            .Select(pair => $"card {pair.Card} {pair.Effect.Name} ({pair.Effect.Type})").ToList();

        Assert.Empty(untyped);
        Assert.Empty(partless);
    }

    private static IEnumerable<CardEffect> Flatten(CardEffect effect) => effect.Parts.SelectMany(Flatten).Prepend(effect);

    [Fact]
    public void Every_card_can_be_priced_and_the_types_left_unpriced_are_reported()
    {
        DeckGroup[] deck = [new(new ModifierCardKind(new ModifierMath(ModifierOperation.Add, 0), Rolling: false), 6)];
        var halves = Db.AbilityCards.Values
            .Select(card => CardValues.Of(card, [.. deck], hand: 8, discard: 0))
            .SelectMany(value => new[] { value.Top, value.Bottom })
            .ToList();

        var unpriced = halves.SelectMany(half => half.Unpriced).GroupBy(type => type).OrderByDescending(group => group.Count()).ToList();
        var pricedSomething = halves.Count(half => half.Damage + half.Heal + half.Shield + half.Retaliate + half.Move > 0);
        output.WriteLine($"{halves.Count} halves, {pricedSomething} with a damage, heal, shield, retaliate or move price. Unpriced: "
            + string.Join(", ", unpriced.Select(group => $"{group.Key}({group.Count()})")));

        Assert.All(halves, half => Assert.True(double.IsFinite(half.Damage), "A price must be a finite number."));
        Assert.True(pricedSomething > halves.Count / 2, "Most halves should have a damage, heal, shield, retaliate or move price.");
    }

    [Fact]
    public void Guildmaster_import_is_clean_and_complete()
    {
        Assert.SkipWhen(fixture.Guildmaster is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var db = fixture.Guildmaster!;
        Report(db.Diagnostics);

        AssertNoErrors(db.Diagnostics);
        Assert.Empty(IncompleteMonsters(db));
    }

    private void Report(ImportDiagnostics diagnostics)
    {
        output.WriteLine($"Files read: {diagnostics.FilesRead}");
        foreach (var group in diagnostics.Issues.GroupBy(i => i.Kind))
        {
            output.WriteLine($"{group.Key}: {group.Count()}");
            foreach (var issue in group.Take(20))
                output.WriteLine($"  {issue.Source}: {issue.Message}");
        }
    }

    private static void AssertNoErrors(ImportDiagnostics diagnostics)
    {
        Assert.Empty(diagnostics.Of(IssueKind.ParseError));
        Assert.Empty(diagnostics.Of(IssueKind.UnsupportedType));
        Assert.Empty(diagnostics.Of(IssueKind.BrokenReference));
        Assert.Empty(diagnostics.Of(IssueKind.UnexpectedAbilityShape));
        Assert.Empty(diagnostics.Of(IssueKind.TextError));
    }

    /// <summary>Monsters without stats for every scenario level 0–7. A mis-nested repair of "LevelN:" would show up here.</summary>
    private static List<string> IncompleteMonsters(RulesDatabase db) => db.Monsters.Values
        .Where(m => !m.StatsByLevel.Keys.SequenceEqual(Enumerable.Range(0, 8)))
        .Select(m => m.Id)
        .Order(StringComparer.Ordinal)
        .ToList();

    [Fact]
    public void Counts_match_the_catalogue()
    {
        output.WriteLine($"Monsters: {Db.Monsters.Count}, monster cards: {Db.MonsterCards.Count}, threats: {Db.Threats.Count}, text keys: {Db.Text.Count}");

        Assert.Equal(21, Db.Classes.Count);
        Assert.Equal(607, Db.AbilityCards.Count);
        var longRest = Assert.Single(Db.SharedCards.Values);
        Assert.Equal((-1, 99), (longRest.Id, longRest.Initiative));
        Assert.Equal(85, Db.Modifiers.Count); // 86 files: the Jaws of the Lion AMC_Fire_P2 replaces the base card.
        Assert.Equal(4, Db.ModifierDecks.Count);
        Assert.Equal(218, Db.Perks.Count);
        Assert.Equal(41, Db.Summons.Count);
        Assert.Equal(164, Db.Items.Count);
    }

    [Fact]
    public void Brute_matches_the_board_game()
    {
        var brute = Db.Classes["BruteID"];

        Assert.Equal(10, brute.HandSize);
        Assert.Equal(new[] { 10, 12, 14, 16, 18, 20, 22, 24, 26 }, brute.HealthByLevel);
        Assert.Equal("Brute", Db.DisplayName(brute.LocKey));
        Assert.Equal("Melee Damage/Tank", Db.DisplayName(brute.RoleKey!));
    }

    [Fact]
    public void Trample_bottom_is_lost_with_two_xp()
    {
        var trample = Db.CardsOf("BruteID").Single(c => c.NameKey == "$ABILITY_CARD_Trample$");

        Assert.Equal((CardPile.Discard, CardPile.Lost), (trample.TopPile, trample.BottomPile));
        Assert.Equal(2, trample.Bottom.Xp);
        var attack = Assert.Single(trample.Top.Abilities);
        Assert.Equal("Attack", attack.Type);
        Assert.Equal(3, attack.Amount);
    }

    [Fact]
    public void Inox_guard_level_0_matches_the_board_game()
    {
        var normal = Db.Monsters["InoxGuardID"];
        var elite = Db.Monsters["InoxGuardEliteID"];

        var n = normal.StatsAt(0);
        var e = elite.StatsAt(0);
        Assert.Equal((5, 2, 2), (n.Health, n.Move, n.Attack));
        Assert.Equal((9, 1, 3), (e.Health, e.Move, e.Attack));
        Assert.Equal("InoxGuardID", elite.NonEliteVariantId);
        Assert.Equal(normal.AbilityCardIds, elite.AbilityCardIds);
        Assert.All(normal.AbilityCardIds, id => Assert.NotNull(Db.MonsterCards.GetValueOrDefault(id)));
    }

    [Fact]
    public void Standard_deck_has_twenty_cards_with_one_crit_and_one_null()
    {
        var deck = Db.ModifierDecks["Standard"];
        var cards = deck.Cards.SelectMany(entry => Enumerable.Repeat(Db.Modifiers[entry.CardName], entry.Count)).ToList();

        Assert.Equal(20, deck.CardCount);
        Assert.Single(cards, c => c.IsCritical);
        Assert.Single(cards, c => c.IsNull);
        Assert.True(Db.Modifiers["Bless"].IsBless);
        Assert.True(Db.Modifiers["Curse"].IsCurse);
    }

    [Fact]
    public void Duplicate_monsters_keep_the_shared_definition_as_the_game_does()
    {
        // Two Enemy IDs exist in both Shared and Campaign; one Campaign file doubles a boss's health multipliers (docs/game-internals.md §8).
        var ignored = Db.Diagnostics.Of(IssueKind.Override).Where(issue => issue.Source.Contains("/Enemy/", StringComparison.Ordinal)).ToList();
        output.WriteLine("Ignored: " + string.Join(", ", ignored.Select(issue => issue.Source)));

        Assert.Equal(2, ignored.Count);
        foreach (var issue in ignored)
        {
            Assert.StartsWith("Campaign/Enemy/", issue.Source, StringComparison.Ordinal);
            var sharedPath = "Shared/" + issue.Source["Campaign/".Length..];
            var shared = MonsterParser.Parse(YamlReader.Parse(fixture.Source!.ReadAllText(sharedPath)).Root);
            var kept = Db.Monsters[shared.Id];
            Assert.Equal(shared.StandeeLimit, kept.StandeeLimit);
            Assert.Equal(shared.StatsByLevel.Values.Select(s => s.HealthFormula?.Multiplier), kept.StatsByLevel.Values.Select(s => s.HealthFormula?.Multiplier));
        }
    }

    [Fact]
    public void Every_monster_has_stats_for_levels_0_to_7()
    {
        var incomplete = IncompleteMonsters(Db);
        output.WriteLine("Incomplete: " + string.Join(", ", incomplete));

        Assert.Empty(incomplete);
    }

    /// <summary>Internal props that the game never names on screen.</summary>
    private static readonly string[] Unnamed = ["$PropDummyObject$"];

    [Fact]
    public void Every_class_and_monster_has_an_english_name()
    {
        var missing = Db.Classes.Values.Select(c => c.LocKey)
            .Concat(Db.Monsters.Values.Select(m => m.LocKey))
            .Where(key => Db.Text.Lookup(key) is null && !Unnamed.Contains(key))
            .Order(StringComparer.Ordinal)
            .ToList();
        output.WriteLine("Missing: " + string.Join(", ", missing));

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("Sawbones")]
    [InlineData("Berserker")]
    [InlineData("Plagueherald")]
    [InlineData("Beast Tyrant")]
    public void Classes_from_your_logs_load(string name)
    {
        var match = Assert.Single(Db.Classes.Values, c => Db.DisplayName(c.LocKey) == name);

        Assert.Equal(9, match.HealthByLevel.Length);
        Assert.NotEmpty(Db.CardsOf(match.Id));
    }
}
