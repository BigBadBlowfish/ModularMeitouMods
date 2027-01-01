namespace CoupDeGrace;

/// <summary>
/// The ways of being down that the rules tell apart.
/// </summary>
public enum DownState
{
    /// <summary>Up.</summary>
    NotDown,
    /// <summary>Only the knockout timer keeps the character down.</summary>
    Unconscious,
    /// <summary>A vital part or blood keeps the character down after the timer.</summary>
    Coma,
    /// <summary>Will die without help.</summary>
    Dying,
    /// <summary>Awake, lying still.</summary>
    PlayingDead,
    Dead,
}

/// <summary>
/// States and chances. Free of engine types, so the unit tests compile it directly.
/// </summary>
static class Chances
{
    /// <summary>
    /// The first state that fits: dead, playing dead, dying, coma, unconscious.
    /// </summary>
    public static DownState StateOf(bool dead, bool down, bool playingDead, bool dying, bool wakesWithTimer)
    {
        if (dead) return DownState.Dead;
        if (!down) return DownState.NotDown;
        if (playingDead) return DownState.PlayingDead;
        if (dying) return DownState.Dying;
        return wakesWithTimer ? DownState.Unconscious : DownState.Coma;
    }

    /// <summary>
    /// The chance (0 to 1) that the victim wakes as the strike falls.
    /// </summary>
    public static float Resist(DownState state, float toughness, float secondsLeft)
    {
        float tough = Math.Clamp(toughness / Tuning.FullToughness, 0, 1);
        switch (state)
        {
            case DownState.PlayingDead:
                return Tuning.PlayingDeadResist + Tuning.PlayingDeadResistOfToughness * tough;
            case DownState.Unconscious:
                float late = Math.Clamp((secondsLeft - Tuning.SoonSeconds) / (Tuning.LateSeconds - Tuning.SoonSeconds), 0, 1);
                float floor = Tuning.LateShare + Tuning.LateShareOfToughness * tough;
                return Tuning.UnconsciousResist * tough * (1 + (floor - 1) * late);
            default:
                return 0;
        }
    }
}
