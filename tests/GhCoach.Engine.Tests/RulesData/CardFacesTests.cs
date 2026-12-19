using System.Collections.Immutable;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;

namespace GhCoach.Engine.Tests.RulesData;

/// <summary>
/// A card drawn as data (docs/phase-4-plan.md §4d, decision 4): each half's rows of words, icons and numbers, read from the export's
/// <c>Layout:</c> block, its abilities and its language file. The overlay shows the card from this.
/// </summary>
public sealed class CardFacesTests(RealExportFixture fixture, ITestOutputHelper output) : IClassFixture<RealExportFixture>
{
    private static LocalizationTable Words(params (string Key, string Text)[] entries) =>
        LocalizationTable.Empty.With(entries.Select(entry => KeyValuePair.Create(entry.Key, entry.Text)));

    private static readonly LocalizationTable Common = Words(
        ("ABILITY_CARD_Charge", "Charge"),
        ("ABILITY_CARD_Test", "Test Card"),
        ("ABILITY_CARD_BloodHunger", "Blood Hunger"),
        ("499_T", "After your bear's next five attacks, it performs a \"Heal 2, Self\" action."),
        ("Attack", "Attack"),
        ("Move", "Move"),
        ("Heal", "Heal"),
        ("Self", "Self"),
        ("Range", "Range"));

    /// <summary>An invented card with a ranged attack on top and a move and a heal below, to which a test adds its own layout.</summary>
    private const string TestCardData = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_Test$
        Character: KnightID
        ID: 910
        Level: 3
        Initiative: 25
        Discard: [Discard,Lost]
        Data:
            Top:
                Abilities:
                    TAttack:
                        Attack:
                            Amount: 2
                            Enhancements: 1
                        Range: 4
                    TLoot:
                        Loot: 1
                        Target: -1
                        LootData:
                            AdditionalLootEffect: ExtraGoldPerAdjacentEnemy
                        Filter: Enemy
            Bottom:
                Abilities:
                    BMoveAttack:
                        MergedMoveAttack:
                            Abilities:
                                BMove:
                                    Move:
                                        Amount: 3
                    BHeal:
                        Heal:
                            Amount: 2
                        Range: 1
                XP: 2
        """;

    /// <summary>The Blood Hunger card as the export has it (an active bonus with an XP tracker above, a command below), cut down to what a face reads.</summary>
    private const string BloodHunger = """
        Parser: AbilityCard
        Name: $ABILITY_CARD_BloodHunger$
        Character: BeastTyrantID
        ID: 499
        Level: 6
        Initiative: 42
        Discard: [Lost,Discard]
        Data:
            Top:
                Abilities:
                    TActive:
                        AddActiveBonus:
                            Heal: 2
                            Filter: Self
                        Filter: Self
                        ActiveBonus:
                            Duration: Persistent
                            Behaviour: DuringActionAbilityOnAttackAbilityFinished
                            XPTracker: [1,0,1,0,1]
                            IsAura: True
            Bottom:
                Abilities:
                    BAlly:
                        ControlActor:
                            Abilities:
                                BAllyAttack:
                                    Attack:
                                        Amount: 3
                                        Enhancements: 1
                                    StrengthIsBase: True
                                BAllyHeal:
                                    Heal:
                                        Amount: 3
                                        Enhancements: 1
                                    Filter: Self
                            ControlActorType: Player
                        Target: -1
                        Filter: Companion
                XP: 1
        Layout:
            Top:
                - Active:
                    Ability: "TActive"
                    Icon: "Heal"
                    ListLayout: "$499_T$"
                    Layout: "$499_T$"
                - Row: "<size=50%> "
                - XPTracker: TActive
            Bottom:
                - Command: True
                - Row: "<b><size=130%>$Attack$ <sprite name=Attack> *BAllyAttack* <size=100%><voffset=1>@BAllyAttack@"
                - Row: "<size=50%> "
                - Row: "<size=130%><b>$Heal$ <sprite name=Heal> *BAllyHeal* <size=100%><voffset=1>@BAllyHeal@"
                - Row: "$Self$"
                - Row: "<size=50%> "
                - XP: 1
        """;

    private static string Row(string text) => $"- Row: \"{text}\"";

    /// <summary>The test card with these layout entries (each may span lines) under its Top and Bottom.</summary>
    private static string TestCard(string[] top, string[] bottom) =>
        Samples.Lf(TestCardData) + "\nLayout:\n    Top:\n" + Indented(top) + "    Bottom:\n" + Indented(bottom);

    private static string Indented(string[] entries) =>
        string.Concat(entries.Select(entry => "        " + entry.Replace("\n", "\n        ") + "\n"));

    private static CardFace Face(string yaml, LocalizationTable? words = null) =>
        CardFaces.Of(AbilityCardParser.Parse(Samples.Root(Samples.Lf(yaml))), words ?? Common);

    private static string Text(ImmutableArray<FaceSegment> row) =>
        string.Join(' ', row.Select(segment => segment.Kind switch
        {
            FaceSegmentKind.Icon => $"[{segment.Value}]",
            FaceSegmentKind.Amount => $"#{segment.Value}",
            _ => segment.Value,
        }));

    private static string[] Lines(FaceHalf half) => [.. half.Rows.Select(Text)];

    [Fact]
    public void A_card_has_its_name_level_initiative_and_piles()
    {
        var face = Face(Samples.AbilityCardCharge);

        Assert.Equal((901, "Charge", "1", 41), (face.Id, face.Name, face.Level, face.Initiative));
        Assert.Equal((CardPile.Discard, CardPile.Lost), (face.Top.Pile, face.Bottom.Pile));
    }

    [Fact]
    public void A_plain_attack_row_reads_attack_its_icon_and_the_number()
    {
        var face = Face(Samples.AbilityCardCharge);

        Assert.Equal(["Attack [Attack] #2"], Lines(face.Top));
    }

    [Fact]
    public void A_number_is_found_in_an_ability_nested_inside_another_and_the_xp_is_kept()
    {
        var face = Face(Samples.AbilityCardCharge);

        Assert.Equal(["Move [Move] #3"], Lines(face.Bottom));
        Assert.Equal(2, face.Bottom.Xp);
    }

    [Fact]
    public void Enhancement_marks_formatting_tags_and_spacer_rows_are_gone()
    {
        var face = Face(BloodHunger);

        var everything = face.Top.Rows.Concat(face.Bottom.Rows).SelectMany(row => row).Select(segment => segment.Value).ToList();
        Assert.DoesNotContain(everything, value => value.IndexOfAny(['@', '<', '>', '*', '$']) >= 0);
        Assert.All(face.Top.Rows.Concat(face.Bottom.Rows), row => Assert.NotEmpty(row));
        Assert.Equal(4, face.Bottom.Rows.Length);
    }

    [Fact]
    public void Blood_Hunger_reads_as_a_persistent_bonus_with_a_five_box_tracker()
    {
        var face = Face(BloodHunger);

        Assert.Equal("Blood Hunger", face.Name);
        Assert.Equal(["After your bear's next five attacks, it performs a \"Heal 2, Self\" action."], Lines(face.Top));
        Assert.True(face.Top.Persistent);
        Assert.Equal(5, face.Top.Tracker);
        Assert.Equal(CardPile.Lost, face.Top.Pile);
    }

    [Fact]
    public void Blood_Hunger_bottom_is_a_command_whose_numbers_come_from_the_abilities_inside_it()
    {
        var face = Face(BloodHunger);

        Assert.Equal(["Command", "Attack [Attack] #3", "Heal [Heal] #3", "Self"], Lines(face.Bottom));
        Assert.False(face.Bottom.Persistent);
        Assert.Equal(0, face.Bottom.Tracker);
        Assert.Equal(1, face.Bottom.Xp);
        Assert.Equal(CardPile.Discard, face.Bottom.Pile);
    }

    [Fact]
    public void A_number_that_cannot_be_found_is_a_question_mark_not_a_guess()
    {
        var face = Face(TestCard([Row("$Attack$ *NoSuchAbility*")], []));

        Assert.Equal(["Attack #?"], Lines(face.Top));
    }

    [Fact]
    public void A_range_is_read_from_the_ability_it_names()
    {
        var face = Face(TestCard([Row("$Attack$ *TAttack* $Range$ <sprite name=Range> *TAttack.Range*")], [Row("$Heal$ *BHeal* $Range$ *BHeal.Range*")]));

        Assert.Equal(["Attack #2 Range [Range] #4"], Lines(face.Top));
        Assert.Equal(["Heal #2 Range #1"], Lines(face.Bottom));
    }

    [Fact]
    public void A_language_text_with_marks_of_its_own_is_read_again()
    {
        var words = Common.With([KeyValuePair.Create("Gain", "Gain <sprite name=Shield> and $Self$")]);

        var face = Face(TestCard([Row("$Gain$ *TAttack*")], []), words);

        Assert.Equal(["Gain [Shield] and Self #2"], Lines(face.Top));
    }

    [Fact]
    public void A_key_the_language_file_does_not_have_stays_as_the_key()
    {
        var face = Face(TestCard([Row("$NotInTheFile$ <sprite name=Attack> *TAttack*")], []));

        Assert.Equal(["NotInTheFile [Attack] #2"], Lines(face.Top));
    }

    [Fact]
    public void A_round_bonus_is_marked_by_its_duration_entry()
    {
        var face = Face(TestCard([Row("$Attack$ *TAttack*"), "- Duration: Round"], []));

        Assert.True(face.Top.RoundBonus);
        Assert.False(face.Top.Persistent);
        Assert.Equal(["Attack #2"], Lines(face.Top));
    }

    [Fact]
    public void Columns_are_read_row_by_row_and_a_picture_in_one_is_named()
    {
        var face = Face(TestCard(["- Column:\n    " + Row("$Attack$ *TAttack*"), "- Column: \"£Area£\""], []));

        Assert.Equal(["Attack #2", "Area"], Lines(face.Top));
    }

    [Fact]
    public void An_infusion_is_a_row_with_the_element()
    {
        var face = Face(TestCard([], [Row("$Move$ <sprite name=Move> *BMove*"), "- Infuse: Earth", "- XP: 2"]));

        Assert.Equal(["Move [Move] #3", "Infuse [Earth]"], Lines(face.Bottom));
        Assert.Equal(2, face.Bottom.Xp);
    }

    [Fact]
    public void A_number_beside_extra_data_is_read_from_the_abilitys_own_key()
    {
        // Loot: 1 sits beside LootData:, which the parser reads last as the type's data, so it has no number of its own.
        var face = Face(TestCard([Row("$Loot$ *TLoot*")], []));

        Assert.Equal(["Loot #1"], Lines(face.Top));
    }

    [Fact]
    public void A_row_of_columns_reads_each_column_in_turn()
    {
        var columns = "- Row:\n    - ColumnWidths: \"65,30\"\n    - Column:\n        " + Row("$Attack$ *TAttack*") + "\n        "
            + Row("$Range$ <sprite name=Range> *TAttack.Range*") + "\n    - Column:\n        " + Row("£Area£");

        var face = Face(TestCard([columns], []));

        Assert.Equal(["Attack #2", "Range [Range] #4", "Area"], Lines(face.Top));
    }

    [Fact]
    public void An_active_bonus_whose_layout_is_a_list_shows_the_summon_and_its_words_and_stays_on_the_board()
    {
        var active = "- Active:\n    Ability: TAttack\n    Icon: Summon\n    Layout:\n        - Summon:\n            Ability: TAttack\n            SummonName: $Self$\n"
            + "            SpecialText:\n                - Row: \"$Heal$ <sprite name=Heal> 1\"";
        var footer = "- Row:\n    - ColumnWidths: \"30,20,20\"\n    - Column:\n    - Column:\n        - XP: 2\n    - Column:\n        - Duration: Persistent";

        var face = Face(TestCard([active, Row("<size=20%> "), footer], []));

        Assert.Equal(["[Summon] Self", "Heal [Heal] 1"], Lines(face.Top));
        Assert.True(face.Top.Persistent);
        Assert.Equal(2, face.Top.Xp);
    }

    [Fact]
    public void A_round_bonus_with_an_active_entry_is_not_persistent()
    {
        var active = "- Active:\n    Ability: TAttack\n    Icon: Attack\n    Layout:\n        " + Row("$Attack$ *TAttack*");

        var face = Face(TestCard([active, "- Duration: Round"], []));

        Assert.True(face.Top.RoundBonus);
        Assert.False(face.Top.Persistent);
        Assert.Equal(["Attack #2"], Lines(face.Top));
    }

    [Fact]
    public void A_consume_shows_the_words_the_element_buys()
    {
        var consume = "- Consume:\n    Name: TCFire\n    Text:\n        - Row: \"<nobr>+2 $Attack$ <sprite name=Attack></nobr>\"";

        var face = Face(TestCard([consume], []));

        Assert.Equal(["+2 Attack [Attack]"], Lines(face.Top));
    }

    [Fact]
    public void A_card_without_a_layout_still_has_its_name_and_halves_but_no_rows()
    {
        var card = AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardCharge)) with { Layout = null };

        var face = CardFaces.Of(card, Common);

        Assert.Equal("Charge", face.Name);
        Assert.Empty(face.Top.Rows);
        Assert.Empty(face.Bottom.Rows);
    }

    [Fact]
    public void The_faces_of_a_class_come_in_card_order()
    {
        var rules = RulesWith(
            AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardBulwark)),
            AbilityCardParser.Parse(Samples.Root(Samples.AbilityCardCharge)));

        var faces = CardFaces.OfClass(rules, "KnightID");

        Assert.Equal([901, 902], faces.Select(face => face.Id));
        Assert.Empty(CardFaces.OfClass(rules, "NobodyID"));
    }

    private static RulesDatabase RulesWith(params AbilityCard[] cards) =>
        new(
            Classes: ImmutableDictionary<string, CharacterClass>.Empty,
            AbilityCards: cards.ToImmutableDictionary(card => card.Id),
            SharedCards: ImmutableDictionary<int, SharedCard>.Empty,
            Modifiers: ImmutableDictionary<string, AttackModifierCard>.Empty,
            ModifierDecks: ImmutableDictionary<string, AttackModifierDeck>.Empty,
            Perks: ImmutableDictionary<string, Perk>.Empty,
            Monsters: ImmutableDictionary<string, MonsterClass>.Empty,
            MonsterCards: ImmutableDictionary<int, MonsterAbilityCard>.Empty,
            Summons: ImmutableDictionary<string, HeroSummon>.Empty,
            Items: ImmutableDictionary<string, ItemCard>.Empty,
            Difficulties: [],
            Threats: ImmutableDictionary<string, MonsterThreat>.Empty,
            Text: Common,
            Diagnostics: new ImportDiagnostics(0, []));

    // The real export.

    [Fact]
    public void Every_card_of_every_class_in_the_real_export_has_a_face_with_few_unknown_numbers()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var rules = fixture.Database!;
        Assert.SkipWhen(rules.AbilityCards.IsEmpty, $"The export in {RealExportFixture.Variable} has no ability cards: is the folder (or the PC it is on) reachable?");

        var cards = rules.Classes.Keys.SelectMany(classId => rules.CardsOf(classId)).ToList();
        var faces = cards.Select(card => CardFaces.Of(card, rules.Text)).ToList();

        var rows = faces.SelectMany(face => new[] { face.Top, face.Bottom }).SelectMany(half => half.Rows).ToList();
        var amounts = rows.SelectMany(row => row).Where(segment => segment.Kind == FaceSegmentKind.Amount).ToList();
        var unknown = amounts.Count(segment => segment.Value == "?");
        // A half that has abilities but no rows is a layout shape the reader missed: the card would be drawn with half of it gone.
        var emptyHalves = cards.Zip(faces).SelectMany(pair => new[]
            {
                (Card: pair.First, Half: "top", pair.First.Top.Abilities, Face: pair.Second.Top),
                (Card: pair.First, Half: "bottom", pair.First.Bottom.Abilities, Face: pair.Second.Bottom),
            })
            .Where(half => !half.Abilities.IsEmpty && half.Face.Rows.IsEmpty).ToList();
        output.WriteLine($"{faces.Count} faces, {amounts.Count} amounts of which {unknown} unknown, {emptyHalves.Count} halves with abilities but no rows");
        foreach (var face in faces.Where(HasUnknownAmount).Take(15))
            output.WriteLine($"  unknown number: card {face.Id} {face.Name}: {string.Join(" | ", face.Top.Rows.Concat(face.Bottom.Rows).Select(Text))}");
        foreach (var half in emptyHalves.Take(15))
            output.WriteLine($"  no rows: card {half.Card.Id} {half.Half}");
        foreach (var face in faces.Where(face => face.Id is 163 or 173 or 233 or 290 or 450))
            output.WriteLine($"  sample {face.Id} {face.Name}: top{(face.Top.Persistent ? " (persistent)" : string.Empty)} {string.Join(" | ", Lines(face.Top))}; bottom{(face.Bottom.Persistent ? " (persistent)" : string.Empty)}{(face.Bottom.RoundBonus ? " (round)" : string.Empty)} {string.Join(" | ", Lines(face.Bottom))}");

        Assert.True(faces.Count >= 600, $"{faces.Count} faces");
        Assert.Empty(emptyHalves);
        Assert.Equal(0, unknown);
    }

    [Fact]
    public void Blood_Hunger_in_the_real_export_reads_as_a_persistent_bonus_with_its_sentence()
    {
        Assert.SkipWhen(fixture.Database is null, $"Set {RealExportFixture.Variable} to the ModdingExport folder to run this test.");
        var rules = fixture.Database!;
        Assert.SkipWhen(!rules.AbilityCards.ContainsKey(499), $"The export in {RealExportFixture.Variable} has no Blood Hunger card.");

        var face = CardFaces.Of(rules.AbilityCards[499], rules.Text);

        output.WriteLine($"{face.Name}: top {string.Join(" | ", Lines(face.Top))}; bottom {string.Join(" | ", Lines(face.Bottom))}");
        Assert.Equal("Blood Hunger", face.Name);
        Assert.True(face.Top.Persistent);
        Assert.Equal(5, face.Top.Tracker);
        var sentence = Assert.Single(face.Top.Rows);
        Assert.Contains("five attacks", Text(sentence), StringComparison.Ordinal);
    }

    private static bool HasUnknownAmount(CardFace face) =>
        face.Top.Rows.Concat(face.Bottom.Rows).SelectMany(row => row).Any(segment => segment is { Kind: FaceSegmentKind.Amount, Value: "?" });
}
