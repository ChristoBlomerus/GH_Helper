using System.Collections.Immutable;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace GhCoach.Engine.RulesData;

/// <summary>The root map of one YAML file, plus what the reader had to tolerate.</summary>
/// <param name="Warnings">Non-fatal findings, such as repeated keys.</param>
/// <param name="RepairedLines">1-based numbers of lines whose indentation was repaired so that the file would parse.</param>
public sealed record YamlDocument(YMapping Root, ImmutableArray<string> Warnings, ImmutableArray<int> RepairedLines);

/// <summary>
/// Reads export YAML into immutable <see cref="YNode"/> trees with YamlDotNet's event parser. It tolerates two quirks
/// that the game accepts and strict YAML doesn't: repeated keys (see <see cref="YMapping"/>), and stray indentation
/// (see <see cref="IndentationRepair"/>), which is repaired only when strict parsing fails.
/// </summary>
public static class YamlReader
{
    /// <exception cref="RulesDataException">The text is empty, isn't valid YAML even after repair, uses aliases, or its root isn't a map.</exception>
    public static YamlDocument Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return ParseStrict(text);
        }
        catch (RulesDataException)
        {
            if (TryRepair(text) is { } repaired)
                return repaired;
            throw; // the repair couldn't help: report the original error
        }
    }

    private static YamlDocument? TryRepair(string text)
    {
        var (repairedText, movedLines) = IndentationRepair.Apply(text);
        if (movedLines.IsEmpty)
            return null;
        try
        {
            return ParseStrict(repairedText) with { RepairedLines = movedLines };
        }
        catch (RulesDataException)
        {
            return null;
        }
    }

    private static YamlDocument ParseStrict(string text)
    {
        var warnings = ImmutableArray.CreateBuilder<string>();
        try
        {
            var parser = new Parser(new StringReader(text));
            parser.Consume<StreamStart>();
            if (parser.Accept<StreamEnd>(out _))
                throw new RulesDataException("The YAML file is empty.");
            parser.Consume<DocumentStart>();
            return ReadNode(parser, warnings) is YMapping root
                ? new YamlDocument(root, warnings.ToImmutable(), [])
                : throw new RulesDataException("The YAML root is not a map.");
        }
        catch (YamlException ex)
        {
            throw new RulesDataException($"Invalid YAML at line {ex.Start.Line}: {ex.Message}", ex);
        }
    }

    private static YNode ReadNode(IParser parser, ImmutableArray<string>.Builder warnings)
    {
        if (parser.TryConsume<Scalar>(out var scalar))
            return new YScalar(scalar.Value);

        if (parser.TryConsume<SequenceStart>(out _))
        {
            var items = ImmutableArray.CreateBuilder<YNode>();
            while (!parser.TryConsume<SequenceEnd>(out _))
                items.Add(ReadNode(parser, warnings));
            return new YSequence(items.ToImmutable());
        }

        if (parser.TryConsume<MappingStart>(out _))
            return ReadMapping(parser, warnings);

        var current = parser.Current;
        throw new RulesDataException($"Unsupported YAML ({current?.GetType().Name}) at line {current?.Start.Line}.");
    }

    private static YMapping ReadMapping(IParser parser, ImmutableArray<string>.Builder warnings)
    {
        var entries = ImmutableArray.CreateBuilder<KeyValuePair<string, YNode>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (!parser.TryConsume<MappingEnd>(out _))
        {
            var line = parser.Current?.Start.Line;
            if (ReadNode(parser, warnings) is not YScalar key)
                throw new RulesDataException($"The map key at line {line} is not a plain value.");
            if (!seen.Add(key.Value))
                warnings.Add($"Duplicate key '{key.Value}' at line {line}; maps merge, lists add up, other values keep the last one.");

            entries.Add(KeyValuePair.Create(key.Value, ReadNode(parser, warnings)));
        }
        return new YMapping(entries.ToImmutable());
    }
}
