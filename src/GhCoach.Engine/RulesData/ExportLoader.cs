using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Loads the parts of a <c>ModdingExport</c> folder the engine uses, layer by layer, and reports problems
/// as diagnostics instead of failing (docs/yml-export-format.md §7).
/// </summary>
public static class ExportLoader
{
    public const string LanguageFile = "LanguageExport.csv";

    /// <summary>The type folders read in each layer. Each file's own <c>Parser:</c> line decides how it is parsed.</summary>
    private static readonly ImmutableArray<string> TypeFolders =
    [
        "Character", "AbilityCard", "AttackModifier", "AttackModifierDeck", "Perk", "ItemCard",
        "HeroSummon", "Difficulty", "Enemy", "EnemyCard", "MonsterData", "Headquarters",
    ];

    /// <remarks>I/O errors from <paramref name="source"/> propagate: a partial database must not pass for a complete one.</remarks>
    public static RulesDatabase Load(IExportSource source, RulesetSelection selection)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(selection);

        var builder = new RulesDatabaseBuilder();
        foreach (var path in YamlPaths(source, selection))
            LoadYaml(source, path, builder);
        builder.Text = LoadText(source, selection, builder);

        var database = builder.Build();
        var problems = RulesValidator.Validate(database).ToImmutableArray();
        return problems.IsEmpty
            ? database
            : database with { Diagnostics = database.Diagnostics with { Issues = database.Diagnostics.Issues.AddRange(problems) } };
    }

    /// <remarks>Sorted here rather than trusted to the source, so which file wins an override never depends on listing order.</remarks>
    private static IEnumerable<string> YamlPaths(IExportSource source, RulesetSelection selection) =>
        from layer in selection.LayerRoots()
        from folder in TypeFolders
        from path in source.ListFiles($"{layer}/{folder}").Order(StringComparer.Ordinal)
        where path.EndsWith(".yml", StringComparison.OrdinalIgnoreCase)
        select path;

    private static void LoadYaml(IExportSource source, string path, RulesDatabaseBuilder builder)
    {
        builder.CountFile();
        var text = source.ReadAllText(path); // outside the try: I/O errors propagate
        try
        {
            var document = YamlReader.Parse(text);
            foreach (var warning in document.Warnings)
                builder.Report(IssueKind.DuplicateKey, path, warning);
            if (!document.RepairedLines.IsEmpty)
                builder.Report(IssueKind.RepairedIndentation, path, $"Repaired the indentation of line(s) {string.Join(", ", document.RepairedLines)}.");
            builder.Add(path, document.Root);
        }
        catch (RulesDataException ex)
        {
            builder.Report(IssueKind.ParseError, path, ex.Message);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            // One file must not abort the other 3,500. The exception type keeps a bug visible in the diagnostics.
            builder.Report(IssueKind.ParseError, path, $"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static LocalizationTable LoadText(IExportSource source, RulesetSelection selection, RulesDatabaseBuilder builder)
    {
        var basePath = source.ListFiles(string.Empty).FirstOrDefault(path => path.Equals(LanguageFile, StringComparison.OrdinalIgnoreCase));
        if (basePath is null)
            builder.Report(IssueKind.TextError, LanguageFile, "The base language file is missing, so names fall back to their keys.");

        var updates = selection.Dlcs
            .SelectMany(dlc => source.ListFiles($"{dlc}/LangUpdates").Order(StringComparer.Ordinal))
            .Where(path => path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase));
        var paths = basePath is null ? updates : updates.Prepend(basePath);

        var table = LocalizationTable.Empty;
        foreach (var path in paths)
        {
            try
            {
                var csv = LocalizationCsv.ParseEnglish(source.ReadAllText(path));
                table = table.With(csv.Entries);
                if (!csv.MalformedLines.IsEmpty)
                    builder.Report(IssueKind.TextError, path, $"Skipped malformed line(s) {DescribeLines(csv.MalformedLines)}.");
            }
            catch (RulesDataException ex)
            {
                builder.Report(IssueKind.TextError, path, ex.Message);
            }
        }
        return table;
    }

    private static string DescribeLines(ImmutableArray<long> lines)
    {
        const int Shown = 10;
        var listed = string.Join(", ", lines.Take(Shown));
        return lines.Length > Shown ? $"{listed} and {lines.Length - Shown} more" : listed;
    }
}
