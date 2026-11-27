using GhCoach.Engine.RulesData;

namespace GhCoach.Engine.Tests.RulesData;

public sealed class LocalizationTests
{
    private static LocalizationTable Base => LocalizationTable.Empty.With(LocalizationCsv.ParseEnglish(Samples.LanguageCsv).Entries);

    [Fact]
    public void Reads_english_with_quotes_commas_and_line_breaks()
    {
        var csv = LocalizationCsv.ParseEnglish(Samples.LanguageCsv);
        var table = LocalizationTable.Empty.With(csv.Entries);

        Assert.Empty(csv.MalformedLines);
        Assert.Equal("Melee Damage/Tank", table.Lookup("Knight_ROLE"));
        Assert.Equal("Hard: Monsters, Traps and Gold will be 1 level higher", table.Lookup("DIFFICULTY_Hard_Enemies"));
        Assert.Equal("Replace one <color=\"purple\">-1</color> card with one +1 card", table.Lookup("PERK_Knight_02_Desc"));
        Assert.Equal("First line\nsecond line", table.Lookup("Multi_Line")?.ReplaceLineEndings("\n"));
        Assert.Null(table.Lookup("Consoles/"));
    }

    [Theory]
    [InlineData("$DIFFICULTY_HARD_ENEMIES$")]
    [InlineData("difficulty_hard_enemies")]
    public void Looks_up_keys_and_tokens_case_insensitively(string key) =>
        Assert.Equal("Hard: Monsters, Traps and Gold will be 1 level higher", Base.Lookup(key));

    [Fact]
    public void Later_files_override_without_changing_the_earlier_table()
    {
        var original = Base;

        var updated = original.With(LocalizationCsv.ParseEnglish(Samples.LanguageUpdateCsv).Entries);

        Assert.Equal("Knight Errant", updated.Lookup("Knight"));
        Assert.Equal("Sentry", updated.Lookup("Sentry"));
        Assert.Equal("Knight", original.Lookup("Knight"));
    }

    [Fact]
    public void Display_names_strip_rich_text_and_fall_back_to_the_bare_key()
    {
        Assert.Equal("Replace one -1 card with one +1 card", Base.DisplayName("$PERK_Knight_02_Desc$"));
        Assert.Equal("Unknown_Key", Base.DisplayName("$Unknown_Key$"));
        Assert.Null(Base.Lookup("$Unknown_Key$"));
    }

    [Theory]
    [InlineData("Gain <sprite name=XP1> for each <nobr>round.</nobr>", "Gain for each round.")]
    [InlineData("<b>Bold</b>  text", "Bold text")]
    [InlineData("plain", "plain")]
    public void Strips_rich_text_tags(string input, string expected) =>
        Assert.Equal(expected, RichText.Strip(input));

    [Fact]
    public void Reports_malformed_lines_by_number_and_keeps_reading()
    {
        var csv = LocalizationCsv.ParseEnglish("Key,English [en-GB]\nA,\"bad\"quote\nB,Fine\n");

        Assert.Equal(new long[] { 2 }, csv.MalformedLines);
        Assert.Equal("Fine", LocalizationTable.Empty.With(csv.Entries).Lookup("B"));
    }

    [Fact]
    public void Loses_only_the_line_with_an_unclosed_quote()
    {
        // Left alone, the parser reads to the end of the file looking for the closing quote.
        var csv = LocalizationCsv.ParseEnglish("Key,English\nA,\"unclosed\nB,Fine\nC,Also fine\n");
        var table = LocalizationTable.Empty.With(csv.Entries);

        Assert.Equal(new long[] { 2 }, csv.MalformedLines);
        Assert.Equal("Fine", table.Lookup("B"));
        Assert.Equal("Also fine", table.Lookup("C"));
    }

    [Fact]
    public void Treats_extra_filled_columns_as_malformed_but_allows_empty_ones()
    {
        // An unquoted comma in the text shifts every later column.
        var csv = LocalizationCsv.ParseEnglish("Key,English,French\nA,Hello, world,Bonjour\nB,Fine,Bien,,\n");
        var table = LocalizationTable.Empty.With(csv.Entries);

        Assert.Equal(new long[] { 2 }, csv.MalformedLines);
        Assert.Null(table.Lookup("A"));
        Assert.Equal("Fine", table.Lookup("B"));
    }

    [Theory]
    [InlineData("Key,French\nA,B\n")]
    [InlineData("")]
    [InlineData("Key,\"English\nA,B\n")]
    public void Rejects_a_csv_without_a_readable_english_column(string text) =>
        Assert.Throws<RulesDataException>(() => LocalizationCsv.ParseEnglish(text));
}
