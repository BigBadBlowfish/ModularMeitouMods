namespace CoupDeGrace;

/// <summary>
/// Every number of the mod that is a matter of taste (specs/001). Change them here only.
/// </summary>
static class Tuning
{
    /// <summary>Toughness from which a victim counts as fully tough.</summary>
    public const float FullToughness = 80;

    /// <summary>Unconscious: the chance to resist of a fully tough victim about to wake.</summary>
    public const float UnconsciousResist = 0.97f;
    /// <summary>With at most this many seconds left on the knockout timer the victim resists at full chance.</summary>
    public const float SoonSeconds = 10;
    /// <summary>From this many seconds left the chance is at its floor.</summary>
    public const float LateSeconds = 60;
    /// <summary>The floor: this share of the full chance for no toughness, and this much more for a fully tough victim.</summary>
    public const float LateShare = 0.25f, LateShareOfToughness = 0.5f;

    /// <summary>Playing dead: the chance to resist without toughness, and this much more when fully tough.</summary>
    public const float PlayingDeadResist = 0.35f, PlayingDeadResistOfToughness = 0.64f;

    /// <summary>A check of someone alive: the chance to see it without Medic skill, and with the skill at 100 (specs/002).</summary>
    public static (float Unskilled, float Skilled) Notice(DownState state) => state switch
    {
        DownState.Unconscious => (0.90f, 1.00f),
        DownState.Coma => (0.80f, 0.98f),
        DownState.Dying => (0.65f, 0.95f),
        DownState.PlayingDead => (0.35f, 0.90f),
        _ => (1, 1),
    };
    /// <summary>What Easy adds to every such chance and Hard takes away.</summary>
    public const float DifficultyStep = 0.15f;
    /// <summary>How long a check takes, kneeling.</summary>
    public const float CheckSeconds = 2;
    /// <summary>How far from the one clicked "Check all nearby" looks (units, 10 to the metre).</summary>
    public const float CheckAllRange = 300;

    /// <summary>How long a victim that resisted takes to get up (the game's own get-up takes about 8 s).</summary>
    public const float GetUpSeconds = 2.5f;

    /// <summary>How far from the victim the attacker stands to strike (units, 10 to the metre).</summary>
    public const float StrikeReach = 9;
    /// <summary>How fast a runner brakes (units/s²; measured, v0.52.0), and the speed below which it counts as standing.</summary>
    public const float Braking = 240, StandingSpeed = 4;

    /// <summary>Enemies who finish the player's people (specs/003): the relation above which there is no wish, and that of the full one.</summary>
    public const float HateFrom = -50, HateFull = -100;
    /// <summary>The chance that someone who hates the player's people that much wants to finish one who is down.</summary>
    public static float TopWish(EnemiesFinish setting) => setting switch
    {
        EnemiesFinish.Rare => 0.10f,
        EnemiesFinish.Often => 0.35f,
        _ => 0,
    };
    /// <summary>From how far an enemy comes, and how near a fight or a friend on his feet keeps him away (units, 10 to the metre).</summary>
    public const float EnemyRange = 300;
    /// <summary>How long after someone went down nobody sets out for him, and how long after a try that came to nothing.</summary>
    public const float GraceSeconds = 3, TryAgainSeconds = 15;
    /// <summary>How often enemies look for someone to finish.</summary>
    public const float WishEverySeconds = 1;

    /// <summary>Provoked squads (specs/006): what an attack after they won weighs, and what beating them does. The chances are in Provocations.cs.</summary>
    public const int ReturnWeighs = 1, BeatingWeighs = 2;
    /// <summary>What each grievance after the 4th adds to the chance to kill; half of it for the last one alive.</summary>
    public const float ChanceStep = 0.10f;
    /// <summary>From how many grievances on the last one alive may die too.</summary>
    public const int LastFrom = 3;
    /// <summary>How many game hours they remember, counted from the end of the last fight.</summary>
    public const double RememberHours = 72;
    /// <summary>Up to how many game hours after the last fight they speak as if it was just now (as long as the game keeps a squad hostile to whoever
    /// struck it, <c>SquadMemory.FadeAfterHours</c>), and as if it was the same day.</summary>
    public const double AtOnceHours = 6, LaterHours = 24;
    /// <summary>How long no blow must fall for a fight to be over, and how long when one side has nobody left standing.</summary>
    public const float FightOverSeconds = 10, FightWonSeconds = 3;
    /// <summary>They give up killing after so many game hours, or when nobody is left to kill within this range (units, 10 to the metre).</summary>
    public const double KillHours = 3;
    public const float KillRange = 1000;
}
