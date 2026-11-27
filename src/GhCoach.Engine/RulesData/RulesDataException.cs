namespace GhCoach.Engine.RulesData;

/// <summary>An export file isn't valid YAML, or lacks a field the importer needs.</summary>
public sealed class RulesDataException : Exception
{
    public RulesDataException()
    {
    }

    public RulesDataException(string message)
        : base(message)
    {
    }

    public RulesDataException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
