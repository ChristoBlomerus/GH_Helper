namespace GhCoach.Engine.Tests;

/// <summary>
/// The tests that hold the advisor to its time limit. They run on their own, after the others: measured while the rest of the suite keeps
/// every core busy, they say how loaded the machine is and not how long the advice takes.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class LatencyCollection
{
    public const string Name = "latency";
}
