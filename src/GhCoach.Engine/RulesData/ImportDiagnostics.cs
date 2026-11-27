using System.Collections.Immutable;

namespace GhCoach.Engine.RulesData;

public enum IssueKind
{
    /// <summary>The file isn't valid YAML or lacks a required field, so it was skipped.</summary>
    ParseError,

    /// <summary>The file's <c>Parser:</c> type isn't imported.</summary>
    UnsupportedType,

    /// <summary>
    /// Two files define the same ID. A later layer replaces the earlier definition, except for monsters (<c>Enemy</c>),
    /// where the game keeps the first one. The source is the later file.
    /// </summary>
    Override,

    /// <summary>A key appeared twice in one map. Maps were merged, lists added up, and other values kept the last one.</summary>
    DuplicateKey,

    /// <summary>
    /// Strict YAML rejected the file over stray indentation such as <c>" Level3:"</c>, which the game accepts.
    /// The listed lines were moved to the nearest open level, and the file was then parsed strictly.
    /// </summary>
    RepairedIndentation,

    /// <summary>An ID points at something that wasn't loaded.</summary>
    BrokenReference,

    /// <summary>An ability has no key that sets its type, so the game would reject it.</summary>
    UnexpectedAbilityShape,

    /// <summary>A language file is missing or has malformed lines.</summary>
    TextError,
}

/// <param name="Source">The file path, or for cross-reference checks the entity, such as <c>Perk Brute01</c>.</param>
public sealed record ImportIssue(IssueKind Kind, string Source, string Message);

public sealed record ImportDiagnostics(int FilesRead, ImmutableArray<ImportIssue> Issues)
{
    public ImmutableArray<ImportIssue> Of(IssueKind kind) => [.. Issues.Where(issue => issue.Kind == kind)];
}
