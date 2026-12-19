using System.Collections.Immutable;
using GhCoach.Engine.RulesData;
using GhCoach.Engine.RulesData.Model;
using GhCoach.Host.Protocol;

namespace GhCoach.Host.State;

/// <summary>
/// The catalogue (docs/phase-4-plan.md §4d D5): every ability card of the party's classes as rows of words, icons and numbers, so the overlay
/// can draw any card the advice names. A class the rules don't have is left out.
/// </summary>
internal static class CatalogueBuilder
{
    public const string MessageType = "catalogue";

    public static CatalogueMessage Build(RulesDatabase rules, IEnumerable<string> classIds)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(classIds);
        ImmutableArray<CatalogueClass> classes =
        [
            .. classIds
                .Distinct(StringComparer.Ordinal)
                .Where(rules.Classes.ContainsKey)
                .Select(classId => new CatalogueClass(classId, ActorNames.Of(rules, classId, summon: false), [.. CardFaces.OfClass(rules, classId).Select(Card)])),
        ];
        return new CatalogueMessage(ProtocolVersion.Current, MessageType, classes);
    }

    private static CatalogueCard Card(CardFace face) =>
        new(face.Id, face.Name, face.Level, face.Initiative, Half(face.Top), Half(face.Bottom));

    private static CatalogueHalf Half(FaceHalf half) =>
        new(
            CardsTileBuilder.PileName(half.Pile),
            half.Persistent,
            half.RoundBonus,
            half.Xp,
            half.Tracker,
            [.. half.Rows.Select(row => ImmutableArray.CreateRange(row.Select(Segment)))]);

    private static CatalogueSegment Segment(FaceSegment segment) =>
        new(
            segment.Kind switch
            {
                FaceSegmentKind.Icon => "icon",
                FaceSegmentKind.Amount => "amount",
                _ => "text",
            },
            segment.Value);
}
