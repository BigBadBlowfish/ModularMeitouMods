using Meitou.Data.Gameplay.Ai;

namespace Fiefdom;

// Signatures only, as in Fiefdom's src/FiefdomApi.cs. A member that is renamed there must be renamed here.

public sealed record FiefdomJobKind
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public required TaskType Task { get; init; }
    public Func<int, int>? TownPlaces { get; init; }
    public bool RunsOwnJobList { get; init; }
}

public static class FiefdomApi
{
    public static bool RegisterJobKind(FiefdomJobKind kind) => throw new NotSupportedException("only for the compiler");
}
