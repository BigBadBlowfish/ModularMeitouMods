namespace CoupDeGrace;

/// <summary>
/// How the attacker's faction stands to the victim's.
/// </summary>
public enum Stance
{
    Own,
    Ally,
    Neutral,
    Enemy,
}

/// <summary>
/// What the rules read of a victim.
/// </summary>
readonly record struct VictimFacts(DownState State, Stance Stance)
{
    /// <summary>The downed must be checked (the setting), so what the player knows of them is only the <see cref="Verdict"/>.</summary>
    public bool Checking { get; init; }
    /// <summary>What a check of this time down found; null: nobody has checked.</summary>
    public Verdict? Verdict { get; init; }
    public bool Animal { get; init; }
    public bool Carried { get; init; }
    /// <summary>In a bed, a cage or a restraint, or held by another mod.</summary>
    public bool Held { get; init; }
    /// <summary>A bandit, wanted by the attacker's faction, or with a crime of its own pending: the game books no assault on one.</summary>
    public bool Outlaw { get; init; }
}

/// <summary>
/// What the rules read of an attacker.
/// </summary>
readonly record struct AttackerFacts
{
    public bool Down { get; init; }
    public bool Animal { get; init; }
    /// <summary>Carrying someone, carried, held in something or unable to stand.</summary>
    public bool Hindered { get; init; }
}

/// <summary>
/// Who may finish or check whom. Asked by the menu, by the order and again as the strike falls. Free of engine types.
/// </summary>
static class Rules
{
    /// <summary>
    /// Whether the player sees only the verdict of a check, or "Unknown", in place of the real state.
    /// </summary>
    public static bool IsHidden(in VictimFacts v) =>
        v.Checking && v.State != DownState.NotDown && (v.Stance is Stance.Enemy or Stance.Neutral) && !v.Animal && !v.Held;

    public static bool CanBeChecked(in VictimFacts v) => IsHidden(v) && !v.Carried;

    /// <summary>
    /// Offered on the really dead too while the player cannot know: the attacker's own check then ends the order.
    /// </summary>
    public static bool CanBeFinished(in VictimFacts v)
    {
        if (v.State == DownState.NotDown || v.Stance is not (Stance.Enemy or Stance.Neutral) || v.Carried || v.Held) return false;
        return IsHidden(v) ? v.Verdict is not { Shown: DownState.Dead } : v.State != DownState.Dead;
    }

    /// <summary>
    /// The game's first aid rows show only on the living, so they would tell the player who is alive.
    /// </summary>
    public static bool HidesFirstAid(bool hidden, DownState? shown) => hidden && (shown is null or DownState.Dead);

    public static bool CanFinish(in AttackerFacts a) => !a.Down && !a.Animal && !a.Hindered;

    public static bool IsCrime(in VictimFacts v) => v.Stance == Stance.Neutral && !v.Outlaw;
}
