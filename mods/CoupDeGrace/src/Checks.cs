namespace CoupDeGrace;

/// <summary>
/// The setting "Difficulty": how easily your people are fooled, and the other way round for their enemies.
/// </summary>
public enum CheckDifficulty
{
    Easy,
    Normal,
    Hard,
}

/// <summary>
/// What a check found.
/// </summary>
/// <param name="Shown">What the player is told: the state, or dead for someone alive who fooled the checker.</param>
/// <param name="Real">The state it was at the check: the verdict is not judged afresh while it lasts.</param>
readonly record struct Verdict(DownState Shown, DownState Real);

/// <summary>
/// Is he dead? (specs/002). Free of engine types, so the unit tests compile it directly.
/// </summary>
static class Checks
{
    /// <summary>
    /// The chance (0 to 1) that a checker with this Medic skill sees that someone in <paramref name="state"/> is alive.
    /// </summary>
    public static float Notice(DownState state, float medic, CheckDifficulty difficulty)
    {
        var (unskilled, skilled) = Tuning.Notice(state);
        float shift = difficulty switch
        {
            CheckDifficulty.Easy => Tuning.DifficultyStep,
            CheckDifficulty.Hard => -Tuning.DifficultyStep,
            _ => 0,
        };
        return Math.Clamp(unskilled + (skilled - unskilled) * Math.Clamp(medic / 100, 0, 1) + shift, 0, 1);
    }

    /// <summary>
    /// The difficulty as an enemy's check reads it: what is easy for the player is hard for them.
    /// </summary>
    public static CheckDifficulty ForEnemies(CheckDifficulty difficulty) => difficulty switch
    {
        CheckDifficulty.Easy => CheckDifficulty.Hard,
        CheckDifficulty.Hard => CheckDifficulty.Easy,
        _ => difficulty,
    };

    /// <summary>
    /// The verdict of one check. The roll is the person's own for this time down and state, so only a better chance gives a better result, and
    /// what was seen once in this state stays seen.
    /// </summary>
    /// <param name="last">The verdict before, if any.</param>
    public static Verdict Judge(DownState real, float roll, float chance, Verdict? last)
    {
        bool sees = real == DownState.Dead || roll < chance || last is { Shown: not DownState.Dead } known && known.Real == real;
        return new(sees ? real : DownState.Dead, real);
    }

    /// <summary>
    /// Whether an attacker checks before the strike: nobody has, or the victim's condition has changed since.
    /// </summary>
    public static bool NeededBeforeStrike(Verdict? last, DownState real) => last is not { } known || known.Real != real;

    /// <summary>
    /// The panel's word for a verdict; null: nobody has checked.
    /// </summary>
    public static string Word(DownState? shown) => shown switch
    {
        DownState.Dead => "Dead",
        DownState.Dying => "Dying",
        DownState.Coma => "Recovery coma",
        DownState.Unconscious => "Unconscious",
        DownState.PlayingDead => "Playing dead",
        _ => "Unknown",
    };

    /// <summary>
    /// The panel's tooltip for <see cref="Word"/>.
    /// </summary>
    public static string Tip(DownState? shown) =>
        shown is null ? "Nobody has checked whether this person is alive." : "What your character found at the last check. It may have changed since.";

    /// <summary>
    /// What the checker says.
    /// </summary>
    public static string Line(DownState shown, bool female, bool cameToStrike)
    {
        string who = female ? "She" : "He";
        return shown switch
        {
            DownState.Dying => $"{who}'s dying.",
            DownState.Coma => $"{who} won't wake up any time soon.",
            DownState.Unconscious => $"{who}'s unconscious.",
            DownState.PlayingDead => $"{who}'s faking it!",
            _ => cameToStrike ? $"{who}'s already dead..." : $"{who}'s dead.",
        };
    }
}
