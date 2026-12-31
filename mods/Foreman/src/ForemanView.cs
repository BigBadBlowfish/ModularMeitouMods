using Meitou.Simulation;

namespace Foreman;

/// <summary>
/// The priorities are in the order of <see cref="Works.All"/>.
/// </summary>
sealed record RoleLine(int Id, string Name, IReadOnlyList<int> Priorities, int People);

/// <summary>
/// <see cref="Own"/> tells which priorities are set for this one alone, <see cref="Skills"/> the skill for each work (-1 for none), <see cref="InTown"/> a town's worker.
/// </summary>
sealed record PersonLine(CharacterId Id, string Name, int Role, string RoleName, string Doing, IReadOnlyList<int> Priorities, IReadOnlyList<bool> Own, IReadOnlyList<int> Skills, bool InTown)
{
    public int Exceptions => Own.Count(o => o);
}

sealed record StockLine(string Item, string Name, string Stored, Limit? Limit, string Now);

sealed record SpotLine(int Id, string Text);

/// <summary>
/// <see cref="Here"/> tells which works have a building or rock, or need none.
/// </summary>
sealed record ForemanData(IReadOnlyList<RoleLine> Roles, IReadOnlyList<PersonLine> People, IReadOnlyList<StockLine> Stock, IReadOnlyList<SpotLine> Spots, IReadOnlyList<bool> Here, bool ReadOnly)
{
    public static ForemanData Empty { get; } = new([], [], [], [], [.. Works.All.Select(_ => false)], false);

    public RoleLine? RoleNamed(string text) => Roles.FirstOrDefault(r => r.Name.Equals(text, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// What the interface may know, made by the simulation and swapped in whole: the interface runs while a tick is in flight and may not read the world.
/// </summary>
sealed class ForemanView
{
    volatile ForemanData _now = ForemanData.Empty;

    /// <summary>
    /// The job lists with what stops each job, for the console; also of those the player does not lead.
    /// </summary>
    public volatile IReadOnlyDictionary<CharacterId, string> Lists = new Dictionary<CharacterId, string>();

    /// <summary>
    /// The places with their work, for the console.
    /// </summary>
    public volatile IReadOnlyList<string> Places = [];

    /// <summary>
    /// The first building or rock of each name, for the console.
    /// </summary>
    public volatile IReadOnlyDictionary<string, string> Sites = new Dictionary<string, string>();

    /// <summary>
    /// Every building a player can build, by work, for the console.
    /// </summary>
    public volatile IReadOnlyList<string> Buildings = [];

    public ForemanData Now => _now;

    public void Publish(ForemanData data) => _now = data;
}
