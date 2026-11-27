using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class YamlReaderTests
{
    [Fact]
    public void Reads_keys_in_file_order()
    {
        var document = YamlReader.Parse(Samples.AbilityCardCharge);

        Assert.Equal(
            new[] { "Parser", "Name", "Character", "ID", "Level", "Initiative", "Discard", "Data", "Layout" },
            document.Root.Entries.Select(e => e.Key));
        Assert.Empty(document.Warnings);
        Assert.Empty(document.RepairedLines);
    }

    [Fact]
    public void Keeps_every_duplicate_key_and_resolves_values_to_the_last_one()
    {
        var document = YamlReader.Parse("A: 1\nB: 2\nA: 3\n");

        Assert.Equal("3", document.Root.Str("A"));
        Assert.Equal(new[] { "A", "B" }, document.Root.Entries.Select(e => e.Key));
        Assert.Equal(new[] { "A", "B", "A" }, document.Root.RawEntries.Select(e => e.Key));
        Assert.Contains("Duplicate key 'A'", Assert.Single(document.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void Merges_duplicate_maps()
    {
        // One card in the export writes "Abilities:" twice in the same half; last-wins would drop an ability.
        var bottom = YamlReader.Parse(
            "Bottom:\n    Abilities:\n        BMove:\n            Move: 3\n    Abilities:\n        BPush:\n            Push: 1\n").Root.Map("Bottom");

        Assert.Equal(new[] { "BMove", "BPush" }, bottom?.Map("Abilities")?.Entries.Select(e => e.Key));
    }

    [Fact]
    public void Adds_up_duplicate_list_fields()
    {
        var root = YamlReader.Parse("Infuse: Fire\nInfuse: [Ice, Air]\n").Root;

        Assert.Equal(new[] { "Fire", "Ice", "Air" }, root.StrList("Infuse"));
    }

    [Fact]
    public void Adds_up_repeated_lists_in_the_resolved_value_too()
    {
        var root = YamlReader.Parse("Immunities: [Stun]\nImmunities: [Poison]\n").Root;

        Assert.Equal(new[] { "Stun", "Poison" }, Assert.IsType<YSequence>(root["Immunities"]).Items.Select(item => item.ToString()));
    }

    [Fact]
    public void Merged_maps_keep_the_last_value_of_a_field_set_twice()
    {
        var a = YamlReader.Parse("A:\n    x: 1\nA:\n    x: 2\n    y: 3\n").Root.Map("A");

        Assert.Equal("2", a?.Str("x"));
        Assert.Equal("3", a?.Str("y"));
    }

    [Fact]
    public void Repairs_files_with_windows_line_endings() =>
        Assert.Equal(new[] { 3 }, YamlReader.Parse("Level2:\r\n    Health: 10\r\n Level3:\r\n    Health: 12\r\n").RepairedLines);

    [Fact]
    public void Repairs_a_key_indented_to_no_open_level()
    {
        // The export has lines like " Level3:" after "Level2:" blocks. Strict YAML rejects them; the game reads them.
        var document = YamlReader.Parse("Level2:\n    Health: 10\n Level3:\n    Health: 12\n");

        Assert.Equal(new[] { "Level2", "Level3" }, document.Root.Entries.Select(e => e.Key));
        Assert.Equal(12, document.Root.Map("Level3")?.Int("Health"));
        Assert.Equal(new[] { 3 }, document.RepairedLines);
    }

    [Fact]
    public void Repairs_after_deep_blocks_without_breaking_list_items()
    {
        var document = YamlReader.Parse(
            "Level2:\n    StatIsBasedOnX:\n        Health:\n            Multiplier: 10\n    Layout:\n        - Row: a\n          Size: 2\n        - Row: b\n Level3:\n    Health: 0\n");

        var rows = Assert.IsType<YSequence>(document.Root.Map("Level2")?["Layout"]);
        Assert.Equal(2, rows.Items.Length);
        Assert.Equal("2", Assert.IsType<YMapping>(rows.Items[0]).Str("Size"));
        Assert.Equal(new[] { "Level2", "Level3" }, document.Root.Entries.Select(e => e.Key));
        Assert.Equal(new[] { 9 }, document.RepairedLines);
    }

    [Fact]
    public void Skips_comments_and_commented_out_blocks()
    {
        var abilities = YamlReader.Parse(Samples.MonsterCardSummon).Root.Map("Data")?.Map("Abilities");

        Assert.NotNull(abilities);
        Assert.Equal(new[] { "Summon1" }, abilities.Entries.Select(e => e.Key));
    }

    [Theory]
    [InlineData("")]
    [InlineData("- a list\n- not a map\n")]
    [InlineData("Key: [unclosed\n")]
    [InlineData("Key: *alias\n")]
    [InlineData("A:\n    B: 1\n  C: [unclosed\n")]
    [InlineData("Level2:\n    Text: |\n        a\n Level3:\n    Health: 1\n")] // block scalar: indentation is content, so no repair
    [InlineData("Level2:\n\tHealth: 10\n Level3:\n    Health: 12\n")] // tab indentation: levels are ambiguous, so no repair
    public void Rejects_yaml_it_cannot_read_or_safely_repair(string text) =>
        Assert.Throws<RulesDataException>(() => YamlReader.Parse(text));
}
