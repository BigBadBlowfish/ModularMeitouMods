using System.Numerics;
using Meitou.Simulation;

namespace CoupDeGrace;

/// <summary>
/// One character that is down, as the menu, the panel and the console show it.
/// </summary>
sealed record VictimEntry(string Name, DownState State, float Toughness, float SecondsLeft, float Resist, bool Crime)
{
    public Vector3 Position { get; init; }
    /// <summary>The player sees <see cref="Shown"/> in place of the real <see cref="State"/>.</summary>
    public bool Hidden { get; init; }
    /// <summary>The verdict of the last check; null: nobody has checked.</summary>
    public DownState? Shown { get; init; }
    /// <summary>The chance that the player's best medic sees whether this one is alive.</summary>
    public float Notice { get; init; }
    public bool CanFinish { get; init; }
    public bool CanCheck { get; init; }
}

/// <summary>
/// One of the player's who is down, for the console.
/// </summary>
/// <param name="Wish">The highest wish of the enemies about to finish him; null: none were free to.</param>
/// <param name="TakenForDead">An enemy checked and was fooled.</param>
/// <param name="Last">Nobody else of the player's is alive: spared.</param>
sealed record OwnEntry(string Name, DownState State, float? Wish, bool TakenForDead, bool Last);

/// <summary>
/// What the interface may know, made by the simulation and swapped in whole: the interface runs while a tick is in flight and may not read the world.
/// </summary>
sealed class VictimView
{
    volatile Data _now = new([], [], [], [], []);

    sealed record Data(Dictionary<CharacterId, VictimEntry> Victims, HashSet<CharacterId> Attackers, HashSet<CharacterId> People,
        Dictionary<CharacterId, OwnEntry> Own, Dictionary<CharacterId, string> Feuds);

    /// <param name="attackers">Those of the player's who can go now.</param>
    /// <param name="people">All of the player's but the animals.</param>
    /// <param name="own">Those of the player's who are down.</param>
    /// <param name="feuds">What the squads about remember, by member, in words for the console.</param>
    public void Publish(Dictionary<CharacterId, VictimEntry> victims, HashSet<CharacterId> attackers, HashSet<CharacterId> people,
        Dictionary<CharacterId, OwnEntry> own, Dictionary<CharacterId, string> feuds) => _now = new(victims, attackers, people, own, feuds);

    /// <summary>Anyone at all of a squad that remembers something.</summary>
    public CharacterId? AnyFeud() => _now.Feuds.Count > 0 ? _now.Feuds.Keys.First() : null;

    public string? Feud(CharacterId id) => _now.Feuds.GetValueOrDefault(id);

    public OwnEntry? Own(CharacterId id) => _now.Own.GetValueOrDefault(id);

    public VictimEntry? Victim(CharacterId id) => _now.Victims.GetValueOrDefault(id);

    public bool AnyAttacker(IReadOnlyList<CharacterId> ids) => ids.Any(_now.Attackers.Contains);

    public bool AnyPerson(IReadOnlyList<CharacterId> ids) => ids.Any(_now.People.Contains);

    /// <summary>
    /// Whether "Check all nearby" on <paramref name="id"/> has anyone else to go to.
    /// </summary>
    public bool OthersUnknownNear(CharacterId id)
    {
        var victims = _now.Victims;
        if (!victims.TryGetValue(id, out var centre)) return false;
        foreach (var (other, entry) in victims)
        {
            if (other != id && entry is { CanCheck: true, Shown: null }
                && Vector3.DistanceSquared(entry.Position, centre.Position) <= Tuning.CheckAllRange * Tuning.CheckAllRange) return true;
        }

        return false;
    }
}
