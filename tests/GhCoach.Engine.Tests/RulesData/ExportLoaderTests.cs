using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class ExportLoaderTests
{
    /// <summary>20 YAML files in the type folders the importer reads, plus files it must skip.</summary>
    private static Dictionary<string, string> BaseExport()
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LanguageExport.csv"] = Samples.LanguageCsv,
            ["Global/Character/Knight.yml"] = Samples.Character,
            ["Global/AbilityCard/901_Knight_Charge.yml"] = Samples.AbilityCardCharge,
            ["Global/AbilityCard/902_Knight_Bulwark.yml"] = Samples.AbilityCardBulwark,
            ["Global/AttackModifierDeck/Standard.yml"] = Samples.StandardDeck,
            ["Global/Perk/Perk_Knight_02.yml"] = Samples.Perk,
            ["Global/HeroSummon/KnightHound.yml"] = Samples.SummonHound,
            ["Global/ItemCard/Item_OakShield.yml"] = Samples.Item,
            ["Global/Difficulty/Difficulties.yml"] = Samples.Difficulty,
            ["Shared/EnemyCard/801_Guard.yml"] = Samples.MonsterCardGuard,
            ["Shared/EnemyCard/802_Strike.yml"] = Samples.MonsterCardStrike,
            ["Campaign/Enemy/Sentry.yml"] = Samples.MonsterNormal,
            ["Campaign/Enemy/SentryElite.yml"] = Samples.MonsterElite,
            ["Campaign/MonsterData/Monsters.yml"] = Samples.MonsterData,
            ["Guildmaster/Enemy/Sentry.yml"] = Samples.MonsterNormal.Replace("Health: 4", "Health: 40", StringComparison.Ordinal),
            ["Campaign/Quest/Quest_Campaign_001.yml"] = "Parser: Quest\nID: Quest_Campaign_001\n",
            ["Campaign/CustomLevels/Scenario_Campaign_001.lvldat"] = "not yaml",
        };
        foreach (var (name, math) in Samples.StandardCards)
            files[$"Global/AttackModifier/{name}.yml"] = Samples.Modifier(name, math);
        return files;
    }

    private static RulesDatabase Load(Dictionary<string, string> files, GameMode mode = GameMode.Campaign, params string[] dlcs) =>
        ExportLoader.Load(new InMemoryExportSource(files), RulesetSelection.For(mode, dlcs));

    [Fact]
    public void Loads_every_supported_type_from_the_selected_layers()
    {
        var db = Load(BaseExport());

        Assert.Single(db.Classes);
        Assert.Equal(2, db.AbilityCards.Count);
        Assert.Equal(7, db.Modifiers.Count);
        Assert.Single(db.ModifierDecks);
        Assert.Single(db.Perks);
        Assert.Equal(2, db.Monsters.Count);
        Assert.Equal(2, db.MonsterCards.Count);
        Assert.Single(db.Summons);
        Assert.Single(db.Items);
        Assert.Equal(3, db.Difficulties.Length);
        Assert.Equal(2, db.Threats.Count);
        Assert.Equal(20, db.Diagnostics.FilesRead);
        Assert.Empty(db.Diagnostics.Issues);
    }

    [Fact]
    public void Uses_the_monster_stats_of_the_selected_mode()
    {
        var files = BaseExport();

        Assert.Equal(4, Load(files, GameMode.Campaign).Monsters["SentryID"].StatsAt(0).Health);
        Assert.Equal(40, Load(files, GameMode.Guildmaster).Monsters["SentryID"].StatsAt(0).Health);
    }

    [Fact]
    public void Later_layers_override_by_id_and_report_it()
    {
        var files = BaseExport();
        files["DLC_JoTL/Global/Character/Knight.yml"] =
            Samples.Character.Replace("NumberAbilityCardsInBattle: 11", "NumberAbilityCardsInBattle: 9", StringComparison.Ordinal);

        var withDlc = Load(files, GameMode.Campaign, "DLC_JoTL");
        var withoutDlc = Load(files);

        Assert.Equal(9, withDlc.Classes["KnightID"].HandSize);
        var issue = Assert.Single(withDlc.Diagnostics.Of(IssueKind.Override));
        Assert.Equal("DLC_JoTL/Global/Character/Knight.yml", issue.Source);
        Assert.Equal(11, withoutDlc.Classes["KnightID"].HandSize);
    }

    [Fact]
    public void Every_dlc_folder_the_export_has_is_loaded_in_name_order_and_other_folders_are_not()
    {
        var files = BaseExport();
        files["DLC_Zeta/Global/Character/Knight.yml"] =
            Samples.Character.Replace("NumberAbilityCardsInBattle: 11", "NumberAbilityCardsInBattle: 7", StringComparison.Ordinal);
        files["DLC_Alpha/Global/Character/Knight.yml"] =
            Samples.Character.Replace("NumberAbilityCardsInBattle: 11", "NumberAbilityCardsInBattle: 5", StringComparison.Ordinal);
        files["Notes/Global/Character/Knight.yml"] =
            Samples.Character.Replace("NumberAbilityCardsInBattle: 11", "NumberAbilityCardsInBattle: 3", StringComparison.Ordinal);
        var source = new InMemoryExportSource(files);

        var selection = RulesetSelection.ForAllDlcs(GameMode.Campaign, source);
        var db = ExportLoader.Load(source, selection);

        Assert.Equal(["DLC_Alpha", "DLC_Zeta"], selection.Dlcs);
        Assert.Equal(7, db.Classes["KnightID"].HandSize); // the last DLC wins, as with the fixed list
    }

    [Fact]
    public void An_export_with_no_dlc_folder_loads_the_base_game_and_a_source_that_cannot_list_folders_reads_no_dlc()
    {
        var files = BaseExport();

        Assert.Empty(RulesetSelection.ForAllDlcs(GameMode.Campaign, new InMemoryExportSource(files)).Dlcs);
        Assert.Empty(RulesetSelection.ForAllDlcs(GameMode.Campaign, new FileOnlySource(new InMemoryExportSource(files))).Dlcs);
    }

    /// <summary>A source written before folders could be listed: it doesn't implement <c>ListDirectories</c>.</summary>
    private sealed class FileOnlySource(IExportSource inner) : IExportSource
    {
        public IReadOnlyList<string> ListFiles(string relativeDirectory) => inner.ListFiles(relativeDirectory);

        public string ReadAllText(string relativePath) => inner.ReadAllText(relativePath);
    }

    [Theory]
    [InlineData("Shared/Enemy/Sentry.yml")]
    [InlineData("DLC_JoTL/Shared/Enemy/Sentry.yml")]
    public void Keeps_the_first_monster_definition_as_the_game_does(string earlierPath)
    {
        // The game appends every Enemy file and looks monsters up with FirstOrDefault (docs/game-internals.md §8).
        var files = BaseExport();
        files[earlierPath] = Samples.MonsterNormal.Replace("Health: 4", "Health: 9", StringComparison.Ordinal);

        var db = Load(files, GameMode.Campaign, "DLC_JoTL");

        Assert.Equal(9, db.Monsters["SentryID"].StatsAt(0).Health);
        var issue = Assert.Single(db.Diagnostics.Of(IssueKind.Override));
        Assert.Equal("Campaign/Enemy/Sentry.yml", issue.Source);
    }

    [Fact]
    public void Lists_layers_in_the_games_load_order() =>
        Assert.Equal(
            new[]
            {
                "Global", "DLC_JoTL/Global", "DLC_Solo/Global",
                "Shared", "DLC_JoTL/Shared", "DLC_Solo/Shared",
                "Guildmaster", "DLC_JoTL/Guildmaster", "DLC_Solo/Guildmaster",
            },
            RulesetSelection.For(GameMode.Guildmaster, "DLC_JoTL", "DLC_Solo").LayerRoots());

    [Fact]
    public void Reads_trap_and_hazard_damage_by_level_from_the_played_modes_headquarters()
    {
        var files = BaseExport();
        files["Campaign/Headquarters/Headquarters.yml"] = Samples.Headquarters;
        files["Guildmaster/Headquarters/Headquarters.yml"] =
            Samples.Headquarters.Replace("[ 2,  3,  4,  5,  6,  7,  8,  9]", "[ 1,  1,  1,  1,  1,  1,  1,  1]", StringComparison.Ordinal);

        var campaign = Load(files);
        var guildmaster = Load(files, GameMode.Guildmaster);

        Assert.Equal((2, 8, 9), (campaign.GroundDamage.TrapAt(0), campaign.GroundDamage.TrapAt(6), campaign.GroundDamage.TrapAt(7)));
        Assert.Equal((1, 4), (campaign.GroundDamage.HazardAt(0), campaign.GroundDamage.HazardAt(6)));
        Assert.Equal(1, guildmaster.GroundDamage.TrapAt(6));
        Assert.Empty(campaign.Diagnostics.Issues);
    }

    [Fact]
    public void A_dlcs_headquarters_without_the_level_table_keeps_the_one_already_read()
    {
        var files = BaseExport();
        files["Campaign/Headquarters/Headquarters.yml"] = Samples.Headquarters;
        files["DLC_JoTL/Campaign/Headquarters/Headquarters_JOTL.yml"] = "Parser: Headquarters\nJobLocations: []\n";

        var db = Load(files, GameMode.Campaign, "DLC_JoTL");

        Assert.Equal(8, db.GroundDamage.TrapAt(6));
        Assert.Empty(db.Diagnostics.Issues);
    }

    [Fact]
    public void Without_a_headquarters_file_the_ground_does_no_damage()
    {
        var db = Load(BaseExport());

        Assert.Equal((0, 0), (db.GroundDamage.TrapAt(6), db.GroundDamage.HazardAt(6)));
    }

    [Theory]
    [InlineData(-1, 2)]
    [InlineData(9, 9)]
    public void A_level_outside_the_table_takes_its_nearest_entry(int level, int expected)
    {
        var files = BaseExport();
        files["Campaign/Headquarters/Headquarters.yml"] = Samples.Headquarters;

        Assert.Equal(expected, Load(files).GroundDamage.TrapAt(level));
    }

    [Fact]
    public void Reports_parse_errors_with_the_file_path_and_keeps_going()
    {
        var files = BaseExport();
        files["Global/Character/Broken.yml"] = "Parser: Character\nID: [unclosed\n";

        var db = Load(files);

        var issue = Assert.Single(db.Diagnostics.Of(IssueKind.ParseError));
        Assert.Equal("Global/Character/Broken.yml", issue.Source);
        Assert.NotNull(db.Classes.GetValueOrDefault("KnightID"));
    }

    [Fact]
    public void Reports_unsupported_parser_types()
    {
        var files = BaseExport();
        files["Global/Character/Odd.yml"] = "Parser: Mystery\nID: Odd\n";

        var issue = Assert.Single(Load(files).Diagnostics.Of(IssueKind.UnsupportedType));

        Assert.Equal("Global/Character/Odd.yml", issue.Source);
    }

    [Fact]
    public void Reports_broken_references()
    {
        var files = BaseExport();
        files["Global/Perk/Perk_Ghost_01.yml"] = Samples.Perk
            .Replace("ID: Knight02", "ID: Ghost01", StringComparison.Ordinal)
            .Replace("CharacterID: KnightID", "CharacterID: GhostID", StringComparison.Ordinal)
            .Replace("CardsToAdd: [AMC_Basic_P1]", "CardsToAdd: [AMC_Missing]", StringComparison.Ordinal);

        var broken = Load(files).Diagnostics.Of(IssueKind.BrokenReference);

        Assert.Equal(2, broken.Length);
        Assert.All(broken, issue => Assert.Equal("Perk Ghost01", issue.Source));
    }

    [Fact]
    public void Reports_broken_references_from_cards_monsters_and_decks()
    {
        var files = BaseExport();
        files["Global/AbilityCard/903_Ghost_Card.yml"] = Samples.AbilityCardCharge
            .Replace("ID: 901", "ID: 903", StringComparison.Ordinal)
            .Replace("Character: KnightID", "Character: GhostID", StringComparison.Ordinal);
        files["Campaign/Enemy/LostElite.yml"] = Samples.MonsterElite
            .Replace("ID: SentryEliteID", "ID: LostEliteID", StringComparison.Ordinal)
            .Replace("NonEliteVariant: SentryID", "NonEliteVariant: LostID", StringComparison.Ordinal)
            .Replace("AbilityCards: [801,802]", "AbilityCards: [801,899]", StringComparison.Ordinal);
        files["Global/AttackModifierDeck/Odd.yml"] = Samples.StandardDeck
            .Replace("Name: Standard", "Name: Odd", StringComparison.Ordinal)
            .Replace("[AMC_Basic_P0, 6]", "[AMC_Missing, 6]", StringComparison.Ordinal);

        var broken = Load(files).Diagnostics.Of(IssueKind.BrokenReference).Select(i => i.Source).Order(StringComparer.Ordinal);

        Assert.Equal(new[] { "AbilityCard 903", "AttackModifierDeck Odd", "Enemy LostEliteID", "Enemy LostEliteID" }, broken);
    }

    [Fact]
    public void Reports_monster_card_abilities_without_a_type()
    {
        var files = BaseExport();
        files["Shared/EnemyCard/804_Odd.yml"] = "Parser: EnemyCard\nID: 804\nInitiative: 50\nData:\n    Abilities:\n        Odd1:\n            Range: 2\n";

        var issue = Assert.Single(Load(files).Diagnostics.Of(IssueKind.UnexpectedAbilityShape));

        Assert.Equal("EnemyCard 804", issue.Source);
    }

    [Fact]
    public void Resolves_display_names_and_applies_dlc_text_updates()
    {
        var files = BaseExport();
        files["DLC_JoTL/LangUpdates/LangUpdate.csv"] = Samples.LanguageUpdateCsv;

        var withDlc = Load(files, GameMode.Campaign, "DLC_JoTL");

        Assert.Equal("Knight", Load(files).DisplayName("$Knight$"));
        Assert.Equal("Knight Errant", withDlc.DisplayName("$Knight$"));
        Assert.Equal("Sentry", withDlc.DisplayName("$Sentry$"));
    }

    [Fact]
    public void Reports_a_missing_language_file()
    {
        var files = BaseExport();
        files.Remove("LanguageExport.csv");

        var issue = Assert.Single(Load(files).Diagnostics.Of(IssueKind.TextError));

        Assert.Equal(ExportLoader.LanguageFile, issue.Source);
    }

    [Fact]
    public void Keeps_the_long_rest_apart_from_class_cards()
    {
        var files = BaseExport();
        files["Global/AbilityCard/LongRest.yml"] = Samples.LongRest;

        var db = Load(files);

        Assert.Equal(99, db.SharedCards[-1].Initiative);
        Assert.Equal(2, db.AbilityCards.Count);
        Assert.Empty(db.Diagnostics.Issues);
    }

    [Fact]
    public void Repairs_stray_indentation_and_reports_it()
    {
        var files = BaseExport();
        files["Campaign/Enemy/Sentry.yml"] = Samples.Lf(Samples.MonsterNormal).Replace("\nLevel1:", "\n Level1:", StringComparison.Ordinal);

        var db = Load(files);

        Assert.Equal(new[] { 0, 1 }, db.Monsters["SentryID"].StatsByLevel.Keys);
        var issue = Assert.Single(db.Diagnostics.Of(IssueKind.RepairedIndentation));
        Assert.Equal("Campaign/Enemy/Sentry.yml", issue.Source);
    }

    [Fact]
    public void Merges_difficulty_settings_by_mode_and_key_and_reports_overrides()
    {
        var files = BaseExport();
        files["DLC_JoTL/Global/Difficulty/Difficulties.yml"] =
            "Parser: Difficulty\nCampaign:\n    Healthy:\n        Text: $DIFFICULTY_HEALTHY$\n        HeroHealth: 2.0\n";

        var db = Load(files, GameMode.Campaign, "DLC_JoTL");

        Assert.Equal(3, db.Difficulties.Length);
        Assert.Equal(2.0, db.Difficulties.Single(d => d.Key == "Healthy").HeroHealthMultiplier);
        Assert.Equal("DLC_JoTL/Global/Difficulty/Difficulties.yml", Assert.Single(db.Diagnostics.Of(IssueKind.Override)).Source);
    }

    [Fact]
    public void Loads_files_in_the_same_order_whatever_order_the_source_lists_them()
    {
        var files = BaseExport();
        files["Global/Character/Knight2.yml"] =
            Samples.Character.Replace("NumberAbilityCardsInBattle: 11", "NumberAbilityCardsInBattle: 9", StringComparison.Ordinal);
        var selection = RulesetSelection.For(GameMode.Campaign);

        var listed = ExportLoader.Load(new InMemoryExportSource(files), selection);
        var reversed = ExportLoader.Load(new ReversedExportSource(new InMemoryExportSource(files)), selection);

        Assert.Equal(9, listed.Classes["KnightID"].HandSize);
        Assert.Equal(9, reversed.Classes["KnightID"].HandSize);
    }

    [Fact]
    public void Reports_malformed_language_lines_by_number()
    {
        var files = BaseExport();
        files["LanguageExport.csv"] = "Key,English [en-GB]\nKnight,Knight\nBroken,\"bad\"quote\n";

        var issue = Assert.Single(Load(files).Diagnostics.Of(IssueKind.TextError));

        Assert.Equal(ExportLoader.LanguageFile, issue.Source);
        Assert.Equal("Skipped malformed line(s) 3.", issue.Message);
    }

    [Fact]
    public void Reports_a_malformed_language_header_and_keeps_going()
    {
        var files = BaseExport();
        files["LanguageExport.csv"] = "Key,\"English\nKnight,Knight\n";

        var db = Load(files);

        Assert.Equal(ExportLoader.LanguageFile, Assert.Single(db.Diagnostics.Of(IssueKind.TextError)).Source);
        Assert.Single(db.Classes);
    }

    [Fact]
    public void Ignores_files_that_are_not_yaml()
    {
        var files = BaseExport();
        files["Global/Character/notes.txt"] = "not an export file";

        Assert.Equal(20, Load(files).Diagnostics.FilesRead);
    }

    [Fact]
    public void Returns_a_classes_cards_in_id_order() =>
        Assert.Equal(new[] { 901, 902 }, Load(BaseExport()).CardsOf("KnightID").Select(c => c.Id));

    [Theory]
    [InlineData("../Global")]
    [InlineData("DLC_JoTL/Global")]
    [InlineData("DLC\\JoTL")]
    [InlineData("")]
    public void Rejects_dlc_names_that_are_not_plain_folder_names(string dlc) =>
        Assert.Throws<ArgumentException>(() => RulesetSelection.For(GameMode.Campaign, dlc));

    /// <summary>Lists files in reverse, to show the loader doesn't rely on the source's order.</summary>
    private sealed class ReversedExportSource(IExportSource inner) : IExportSource
    {
        public IReadOnlyList<string> ListFiles(string relativeDirectory) => [.. inner.ListFiles(relativeDirectory).Reverse()];

        public string ReadAllText(string relativePath) => inner.ReadAllText(relativePath);
    }
}
