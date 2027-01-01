using Meitou.Simulation;

namespace CoupDeGrace;

/// <summary>
/// How an errand to finish someone ended (specs/005).
/// </summary>
public enum FinishResult
{
    /// <summary>The strike killed the victim.</summary>
    Killed,
    /// <summary>The check found the victim dead, who is alive.</summary>
    TakenForDead,
    /// <summary>The check found the victim dead, and that is so.</summary>
    AlreadyDead,
    /// <summary>The victim woke as the strike fell, and fights.</summary>
    Resisted,
    /// <summary>It came to no strike: another order, an attack, a knock-out, the victim got up or is gone, or a third mod cancelled the blow.</summary>
    Stopped,
}

/// <summary>
/// What other mods may change (specs/004): <c>Dependency&lt;ICoupDeGraceApi&gt;("mmm.coupdegrace")</c>.
/// </summary>
public interface ICoupDeGraceApi
{
    /// <summary>
    /// Adds to how much an enemy wants to finish one of the player's people who is down. 0 is no wish (relation -50) and 1 the full one (relation
    /// -100, or a grudge). The sum of all mods is held to 0..1, then multiplied by the chance the player set at most, so nobody can go above that.
    /// Slavers, eaters and those with a bounty on the victim are never asked about.
    /// </summary>
    /// <param name="modId">The calling mod's id. A second call replaces the first.</param>
    /// <param name="addend">Asked with the enemy and the one who is down, in a serial step. It must be a pure read and give the same answer for the
    /// same world. One that throws, or gives no finite number, is dropped with a line in the log.</param>
    void AddWish(string modId, Func<World, CharacterId, CharacterId, float> addend);

    /// <summary>
    /// Sends <paramref name="who"/> to finish <paramref name="victim"/>, who is down: the walk, the check and the strike of the player's own order,
    /// with its chances. The caller has decided that it is to be: what the two factions think of each other does not matter, nor who would be spared.
    /// Serial steps only. A request does not outlive a load.
    /// </summary>
    /// <param name="modId">The calling mod's id.</param>
    /// <param name="ended">Told once how it ended, in a later serial step. One that throws gets a line in the log.</param>
    void Finish(string modId, World world, CharacterId who, CharacterId victim, Action<World, FinishResult> ended);
}
