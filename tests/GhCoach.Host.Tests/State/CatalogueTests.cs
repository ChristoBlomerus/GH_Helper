using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;
using GhCoach.Host.Rules;
using GhCoach.Host.State;
using Microsoft.Extensions.Time.Testing;

namespace GhCoach.Host.Tests.State;

/// <summary>The catalogue (docs/phase-4-plan.md §4d D5): the party classes' cards as rows of words, icons and numbers, sent once per rules and party.</summary>
public sealed class CatalogueTests : IDisposable
{
    private const string Select = "SelectAbilityCardsOrLongRest";
    private const string ExportVariable = "GHCOACH_EXPORT_DIR";
    private const int SizeBudgetBytes = 200_000;

    private readonly string _sessions = Path.Combine(Path.GetTempPath(), "ghcoach-catalogue-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(DateTimeOffset.FromUnixTimeMilliseconds(10_000));
    private readonly StringWriter _stdout = new() { NewLine = "\n" };
    private readonly RulesHolder _rules = new();
    private readonly JournalPipeline _pipeline;

    public CatalogueTests() => _pipeline = new JournalPipeline(_rules, new SessionDumper(_sessions, TextWriter.Null), _time);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_sessions, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // Nothing was written.
        }
    }

    private const string StrikeYaml =
        "Parser: AbilityCard\nName: $Strike$\nCharacter: AxeID\nID: 1\nLevel: 1\nInitiative: 20\nDiscard: [Discard,Lost]\nData:\n    Top:\n        Abilities:\n            TAttack:\n                Attack: 2\n    Bottom:\n        Abilities:\n            BMove:\n                Move: 3\n        XP: 1\nLayout:\n    Top:\n        - Row: \"<b>$Attack$ <sprite name=Attack> *TAttack* @TAttack@\"\n    Bottom:\n        - Row: \"$Move$ <sprite name=Move> *BMove*\"\n        - XP: 1\n";

    private const string BoltYaml =
        "Parser: AbilityCard\nName: $Bolt$\nCharacter: BoltID\nID: 2\nLevel: X\nInitiative: 75\nDiscard: [Permanently Lost,Discard]\nData:\n    Top:\n        Abilities:\n            THeal:\n                Heal: 3\n    Bottom:\n        Abilities:\n            BShield:\n                Shield: 1\nLayout:\n    Top:\n        - Row: \"$Heal$ <sprite name=Heal> *THeal*\"\n    Bottom:\n        - Row: \"$Shield$ <sprite name=Shield> *BShield*\"\n";

    private static RulesDatabase Rules(params string[] classIds) =>
        new(
            Classes: classIds.ToImmutableDictionary(id => id, id => new CharacterClass(id, $"${id}$", 10, [], null)),
            AbilityCards: new[] { StrikeYaml, BoltYaml }.Select(yaml => AbilityCardParser.Parse(YamlReader.Parse(yaml).Root)).ToImmutableDictionary(card => card.Id),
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
            Text: LocalizationTable.Empty.With(
            [
                KeyValuePair.Create("AxeID", "Axe Thrower"),
                KeyValuePair.Create("BoltID", "Bolt Caster"),
                KeyValuePair.Create("Strike", "Strike"),
                KeyValuePair.Create("Bolt", "Bolt"),
            ]),
            Diagnostics: new ImportDiagnostics(0, []));

    private static string Player(string classId) =>
        $"{{\"class\":\"{classId}\",\"health\":8,\"maxHealth\":10,\"longResting\":false,\"hand\":[1],\"round\":[],\"modifierDeck\":{{\"available\":{{}},\"discarded\":{{}}}},\"discard\":[],\"lost\":[]}}";

    private static string Live(params string[] classIds) =>
        $"{{\"v\":1,\"kind\":\"live\",\"phase\":\"{Select}\",\"round\":2,\"players\":[{string.Join(',', classIds.Select(Player))}],\"monsters\":[],\"heroSummons\":[],\"elements\":{{}}}}";

    private JsonElement[] Messages()
    {
        var lines = _stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return [.. lines.Select(line => JsonDocument.Parse(line).RootElement.Clone())];
    }

    private static string TypeOf(JsonElement message) => message.GetProperty("type").GetString()!;

    private StatePublisher Create() => new(_pipeline, _rules, () => null, new ProtocolWriter(_stdout), _time, TextWriter.Null);

    private async Task LoadAsync(RulesDatabase database) =>
        await _rules.LoadAsync(Path.GetTempPath(), _ => database, TextWriter.Null, CancellationToken.None);

    private void Feed(params string[] lines)
    {
        _pipeline.FileOpened("journal-1.ndjson");
        _pipeline.LinesRead(lines);
    }

    // ---- the builder ----

    [Fact]
    public void A_class_carries_every_card_in_order_with_its_name_piles_and_rows()
    {
        var message = CatalogueBuilder.Build(Rules("AxeID", "BoltID"), ["AxeID"]);

        var axe = Assert.Single(message.Classes);
        Assert.Equal(("catalogue", 1, "AxeID", "Axe Thrower"), (message.Type, message.V, axe.ClassId, axe.Name));
        var strike = Assert.Single(axe.Cards);
        Assert.Equal((1, "Strike", "1", 20), (strike.Id, strike.Name, strike.Level, strike.Initiative));
        Assert.Equal(("discard", "lost", 1), (strike.Top.Pile, strike.Bottom.Pile, strike.Bottom.Xp));
        Assert.Equal([new CatalogueSegment("text", "Attack"), new CatalogueSegment("icon", "Attack"), new CatalogueSegment("amount", "2")], strike.Top.Rows.Single());
        Assert.Equal([new CatalogueSegment("text", "Move"), new CatalogueSegment("icon", "Move"), new CatalogueSegment("amount", "3")], strike.Bottom.Rows.Single());
    }

    [Fact]
    public void A_class_the_rules_do_not_have_is_left_out_and_a_repeated_one_comes_once()
    {
        var message = CatalogueBuilder.Build(Rules("AxeID", "BoltID"), ["NobodyID", "BoltID", "BoltID"]);

        var bolt = Assert.Single(message.Classes);
        Assert.Equal("BoltID", bolt.ClassId);
        Assert.Equal("permanently-lost", Assert.Single(bolt.Cards).Top.Pile);
    }

    // ---- the publisher ----

    [Fact]
    public async Task The_catalogue_goes_out_once_before_the_state_that_may_name_its_cards()
    {
        await LoadAsync(Rules("AxeID", "BoltID"));
        var publisher = Create();
        Feed(Live("AxeID"));

        publisher.PublishState();
        _pipeline.LinesRead([Live("AxeID")]);
        publisher.PublishState();

        Assert.Equal(["catalogue", "state", "state"], Messages().Select(TypeOf));
        var classes = Messages()[0].GetProperty("classes");
        Assert.Equal(["AxeID"], classes.EnumerateArray().Select(entry => entry.GetProperty("classId").GetString()));
    }

    [Fact]
    public async Task The_catalogue_goes_out_again_when_the_party_changes_and_when_the_rules_are_loaded_again()
    {
        await LoadAsync(Rules("AxeID", "BoltID"));
        var publisher = Create();
        Feed(Live("AxeID"));
        publisher.PublishState();

        _pipeline.LinesRead([Live("AxeID", "BoltID")]);
        publisher.PublishState();
        await LoadAsync(Rules("AxeID", "BoltID"));
        _pipeline.MarkDirty();
        publisher.PublishState();

        var catalogues = Messages().Where(message => TypeOf(message) == "catalogue").ToArray();
        Assert.Equal(3, catalogues.Length);
        Assert.Equal(["AxeID", "BoltID"], catalogues[1].GetProperty("classes").EnumerateArray().Select(entry => entry.GetProperty("classId").GetString()));
    }

    [Fact]
    public void No_catalogue_goes_out_while_the_rules_are_loading()
    {
        var publisher = Create();
        Feed(Live("AxeID"));

        publisher.PublishState();

        Assert.Equal(["state"], Messages().Select(TypeOf));
    }

    [Fact]
    public async Task No_catalogue_goes_out_when_none_of_the_party_classes_are_in_the_rules()
    {
        await LoadAsync(Rules("BoltID"));
        var publisher = Create();
        Feed(Live("AxeID"));

        publisher.PublishState();
        _pipeline.LinesRead([Live("AxeID")]);
        publisher.PublishState();

        Assert.Equal(["state", "state"], Messages().Select(TypeOf));
    }

    // ---- the real export ----

    [Fact]
    public void The_catalogue_of_four_real_classes_is_within_the_size_budget()
    {
        var directory = Environment.GetEnvironmentVariable(ExportVariable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory), $"Set {ExportVariable} to the ModdingExport folder to run this test.");
        var rules = RulesHolder.DefaultLoad("campaign")(new DirectoryExportSource(directory!));
        Assert.SkipWhen(rules.AbilityCards.IsEmpty, $"The export in {ExportVariable} has no ability cards.");

        var largest = rules.Classes.Keys.OrderByDescending(classId => rules.CardsOf(classId).Length).Take(4).ToArray();
        var message = CatalogueBuilder.Build(rules, largest);
        var everything = CatalogueBuilder.Build(rules, rules.Classes.Keys);
        var bytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(message, ProtocolJson.Default.CatalogueMessage));
        var allBytes = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(everything, ProtocolJson.Default.CatalogueMessage));

        Assert.Equal(largest.Length, message.Classes.Length);
        Assert.InRange(bytes, 1, SizeBudgetBytes);
        Assert.True(allBytes > bytes, $"{allBytes} bytes for all {everything.Classes.Length} classes, {bytes} for the four largest ({string.Join(", ", largest)})");
    }
}
