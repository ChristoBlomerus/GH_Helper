using System.Collections.Immutable;
using System.Globalization;

namespace GhCoach.Engine.RulesData;

/// <summary>
/// Tolerant accessors for export YAML: text is trimmed, booleans accept any case,
/// and numbers may be written as a value or as a map with an <c>Amount</c> key.
/// </summary>
public static class YNodeExtensions
{
    /// <summary>The trimmed text of a scalar field; null when the field is missing or isn't a scalar.</summary>
    public static string? Str(this YMapping map, string key) =>
        map[key] is YScalar scalar ? scalar.Value.Trim() : null;

    /// <exception cref="RulesDataException">The field is missing or empty.</exception>
    public static string RequireStr(this YMapping map, string key) =>
        map.Str(key) is { Length: > 0 } value ? value : throw Missing(key);

    /// <summary>A whole number written as <c>3</c>, <c>+3</c>, <c>-3</c> or <c>{Amount: 3}</c>; null when missing or empty.</summary>
    /// <exception cref="RulesDataException">The field holds something else.</exception>
    public static int? Int(this YMapping map, string key) => map[key] switch
    {
        null => null,
        YScalar { Value: var text } when string.IsNullOrWhiteSpace(text) => null,
        YScalar scalar => ParseInt(scalar.Value, key),
        YMapping nested when nested["Amount"] is YScalar amount => ParseInt(amount.Value, key),
        _ => throw new RulesDataException($"Field '{key}' is not a number."),
    };

    /// <exception cref="RulesDataException">The field is missing, empty or not a whole number.</exception>
    public static int RequireInt(this YMapping map, string key) => map.Int(key) ?? throw Missing(key);

    /// <exception cref="RulesDataException">The field holds something other than a finite decimal number (NaN and Infinity are rejected).</exception>
    public static double? Double(this YMapping map, string key) => map.Str(key) switch
    {
        null or "" => null,
        var text when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) => value,
        var text => throw new RulesDataException($"Field '{key}' is not a finite decimal number: '{text}'."),
    };

    /// <exception cref="RulesDataException">The field holds something other than True or False.</exception>
    public static bool Bool(this YMapping map, string key, bool fallback = false) => map.Str(key) switch
    {
        null or "" => fallback,
        var text when bool.TryParse(text, out var value) => value,
        var text => throw new RulesDataException($"Field '{key}' is not True or False: '{text}'."),
    };

    public static YMapping? Map(this YMapping map, string key) => map[key] as YMapping;

    /// <summary>
    /// A list of plain values, or a single value treated as a one-item list. Missing → empty.
    /// A key written twice contributes both: two <c>Infuse:</c> lines mean two elements.
    /// </summary>
    /// <exception cref="RulesDataException">The field is a map, or the list holds maps or lists.</exception>
    public static ImmutableArray<string> StrList(this YMapping map, string key)
    {
        ArgumentNullException.ThrowIfNull(map);
        return [.. map.All(key).SelectMany(node => ListItems(node, key))];
    }

    /// <exception cref="RulesDataException">An item isn't a whole number.</exception>
    public static ImmutableArray<int> IntList(this YMapping map, string key) =>
        [.. map.StrList(key).Select(text => ParseInt(text, key))];

    /// <summary>The number in an ability value: <c>Move: 3</c> → 3, <c>Attack: {Amount: 3}</c> → 3, anything else → null.</summary>
    public static int? AmountOf(YNode node) => node switch
    {
        YScalar scalar when TryParseInt(scalar.Value, out var value) => value,
        YMapping map when map["Amount"] is YScalar amount && TryParseInt(amount.Value, out var value) => value,
        _ => null,
    };

    internal static int ParseInt(string text, string key) =>
        TryParseInt(text, out var value) ? value : throw new RulesDataException($"Field '{key}' is not a whole number: '{text}'.");

    internal static bool TryParseInt(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);

    private static IEnumerable<string> ListItems(YNode node, string key) => node switch
    {
        YScalar scalar => scalar.Value.Trim() is { Length: > 0 } single ? [single] : [],
        YSequence sequence => sequence.Items.Select(item => item is YScalar plain
            ? plain.Value.Trim()
            : throw new RulesDataException($"Field '{key}' must list plain values.")),
        _ => throw new RulesDataException($"Field '{key}' is a map, not a list."),
    };

    private static RulesDataException Missing(string key) => new($"Required field '{key}' is missing or empty.");
}
