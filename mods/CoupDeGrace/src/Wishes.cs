namespace CoupDeGrace;

/// <summary>
/// The setting "Enemies finish the downed": how often, at worst.
/// </summary>
public enum EnemiesFinish
{
    Off,
    Rare,
    Often,
}

/// <summary>
/// What the wish reads of an enemy and the one who is down.
/// </summary>
readonly record struct WishFacts
{
    /// <summary>How the enemy's faction stands to the victim's, -100 to 100.</summary>
    public float Relation { get; init; }
    /// <summary>The enemy's squad remembers that the victim's people killed one of its own.</summary>
    public bool Grudge { get; init; }
    /// <summary>A slaver, or one who eats people: wants the victim alive, or for dinner.</summary>
    public bool HasOtherUse { get; init; }
    /// <summary>The enemy's faction has a bounty on the victim.</summary>
    public bool WouldArrest { get; init; }
    /// <summary>What other mods add to the hatred (specs/004): 1 is as much as a relation of -100.</summary>
    public float Added { get; init; }
}

/// <summary>
/// Whether an enemy wants to finish one of the player's people (specs/003). Free of engine types, so the unit tests compile it directly.
/// </summary>
static class Wishes
{
    /// <summary>
    /// The chance (0 to 1). The victim's one roll for this time down is held against it, so more enemies do not mean more rolls.
    /// </summary>
    public static float Chance(in WishFacts facts, EnemiesFinish setting)
    {
        if (facts.HasOtherUse || facts.WouldArrest) return 0;

        float hate = (Tuning.HateFrom - facts.Relation) / (Tuning.HateFrom - Tuning.HateFull);
        return Tuning.TopWish(setting) * Math.Clamp((facts.Grudge ? 1 : Math.Clamp(hate, 0, 1)) + facts.Added, 0, 1);
    }
}
