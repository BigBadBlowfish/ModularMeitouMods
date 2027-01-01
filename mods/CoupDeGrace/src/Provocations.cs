namespace CoupDeGrace;

/// <summary>
/// How a fight between a squad and the player's people ended, as the world shows it.
/// </summary>
/// <param name="OnFeet">Someone of the squad is on their feet.</param>
/// <param name="Alive">Someone of the squad is alive.</param>
/// <param name="Present">The squad is in the loaded world.</param>
readonly record struct FightEnd(bool OnFeet, bool Alive, bool Present = true);

/// <summary>
/// What a squad has to say as it sets out to kill.
/// </summary>
enum KillLine
{
    None,
    Warned,
    Revenge,
}

/// <summary>
/// What one squad remembers of its fights with the people of one player (specs/006). Free of engine types, so the unit tests compile it directly.
/// </summary>
sealed class Feud
{
    /// <summary>The lasting ids of the squad's members: the game gives squads new numbers at every load.</summary>
    public readonly SortedSet<ulong> Members = [];
    /// <summary>Which player: the ordinal of the player faction.</summary>
    public int Player { get; init; }
    /// <summary>The squad's number in this world; -1: not seen since the load, or someone without a squad. Not saved.</summary>
    public int Squad = -1;

    public int Grievances, Returns;
    /// <summary>They won the last fight: the next attack on them is a return.</summary>
    public bool TheyWon;
    /// <summary>Beaten, and they have not won since.</summary>
    public bool OwesRevenge;
    /// <summary>The game hour the last fight ended.</summary>
    public double LastEnd;
    /// <summary>Out to kill everyone who is down; and the last one alive too.</summary>
    public bool Kills, KillsLast;
    /// <summary>What is still to be said as the first of them sets out.</summary>
    public KillLine Line;

    /// <summary>The player has ordered someone to attack one of the squad: as of the last tick, so before a blow of this one. Not saved.</summary>
    public bool Ordered;

    // The fight under way. Not saved.
    public bool Fighting;
    public bool IsReturn;
    /// <summary>The tick of the last blow.</summary>
    public long LastBlow;
    /// <summary>One of the squad went down to the player's people in this fight.</summary>
    public bool Felled;
    /// <summary>The player's people in this fight, by lasting id.</summary>
    public readonly SortedSet<ulong> Opponents = [];
    /// <summary>The first of the player's people they knocked out in this fight, by lasting id; 0: none.</summary>
    public ulong FirstDown;

    /// <summary>
    /// A blow between the two, stopped or not. The row of <see cref="Provocations.Warning"/> to say when it opens a return, else 0.
    /// </summary>
    /// <remarks>Who strikes first does not matter: both rush at each other. What makes a return is the player's order to attack.</remarks>
    public int Blow(long tick)
    {
        LastBlow = tick;
        if (Fighting) return 0;

        Fighting = true;
        (IsReturn, Felled, FirstDown) = (false, false, 0);
        // Whoever gets up while they kill, or comes to help, carries on the same fight.
        if (!Ordered || !TheyWon || Kills) return 0;

        IsReturn = true;
        TheyWon = false;
        Returns++;
        Grievances += Tuning.ReturnWeighs;
        return Math.Min(Grievances, Provocations.LastRow);
    }

    /// <summary>
    /// One of the player's people was knocked out by the squad.
    /// </summary>
    public void Lost(ulong who)
    {
        if (Fighting && FirstDown == 0) FirstDown = who;
    }

    /// <summary>
    /// The fight is over. True when they won one that calls for a roll (<see cref="Decide"/>).
    /// </summary>
    public bool End(double hour, FightEnd end)
    {
        Fighting = false;
        LastEnd = hour;
        if (end is { Present: true, OnFeet: false })
        {
            StopKilling();
            if (!end.Alive || !Felled) return false;
            Grievances += Tuning.BeatingWeighs;
            (TheyWon, OwesRevenge) = (false, true);
            return false;
        }

        if (FirstDown == 0) return false;
        TheyWon = true;
        bool rolls = end.Present && !Kills && (IsReturn || OwesRevenge);
        if (rolls)
        {
            Line = OwesRevenge ? KillLine.Revenge : KillLine.Warned;
            OwesRevenge = false;
        }

        return rolls;
    }

    /// <summary>
    /// Holds the one roll of this fight against the chances.
    /// </summary>
    public void Decide(float roll, EnemiesFinish setting)
    {
        Kills = roll < Provocations.Chance(Grievances, setting);
        KillsLast = roll < Provocations.ChanceOfLast(Grievances, setting);
        if (!Kills) Line = KillLine.None;
    }

    public void StopKilling() => (Kills, KillsLast, Line) = (false, false, KillLine.None);

    /// <summary>
    /// Nothing worth keeping: no fight, and nothing to remember or all of it too long ago.
    /// </summary>
    public bool IsOver(double hour) =>
        !Fighting && (hour - LastEnd > Tuning.RememberHours || Grievances == 0 && !TheyWon && !Kills);
}

/// <summary>
/// The chances and the lines of provoked squads (specs/006). Free of engine types.
/// </summary>
static class Provocations
{
    /// <summary>
    /// The last row of <see cref="Warning"/>, for everything from there on.
    /// </summary>
    public const int LastRow = 4;

    /// <summary>
    /// The chance that they set out to kill all who are down. It grows with every grievance, in the end to certainty.
    /// </summary>
    public static float Chance(int grievances, EnemiesFinish setting) => setting switch
    {
        EnemiesFinish.Rare => grievances switch { < 2 => 0, 2 => 0.10f, 3 => 0.25f, _ => MathF.Min(0.40f + Beyond(grievances) * Tuning.ChanceStep, 1) },
        EnemiesFinish.Often => grievances switch { < 2 => 0, 2 => 0.20f, 3 => 0.50f, _ => MathF.Min(0.75f + Beyond(grievances) * Tuning.ChanceStep, 1) },
        _ => 0,
    };

    /// <summary>
    /// The chance that they do not spare the last one alive either: a part of <see cref="Chance"/>, held against the same roll.
    /// </summary>
    public static float ChanceOfLast(int grievances, EnemiesFinish setting) => grievances < Tuning.LastFrom ? 0 : setting switch
    {
        EnemiesFinish.Rare => grievances == 3 ? 0.12f : MathF.Min(0.20f + Beyond(grievances) * Tuning.ChanceStep / 2, 0.5f),
        EnemiesFinish.Often => grievances == 3 ? 0.25f : MathF.Min(0.37f + Beyond(grievances) * Tuning.ChanceStep / 2, 0.5f),
        _ => 0,
    };

    static int Beyond(int grievances) => grievances - LastRow;

    /// <summary>
    /// The line at a return's first blow, a worse threat each time; null: they say nothing.
    /// </summary>
    /// <param name="row">1 to <see cref="LastRow"/>, from <see cref="Feud.Blow"/>: the grievances, this return's with them.</param>
    /// <param name="hours">Game hours since the last fight ended.</param>
    public static string? Warning(int row, double hours, bool alone)
    {
        int when = hours < Tuning.AtOnceHours ? 0 : hours <= Tuning.LaterHours ? 1 : 2;
        return (row, when) switch
        {
            (1, 0) => alone ? "Don't test me." : "Don't test us.",
            (1, 1) => "You again? Once wasn't enough?",
            (1, _) => "I remember you. You should have stayed away.",
            (2, 0) => "You're gonna regret this.",
            (2, 1) => alone ? "Back for more? Next time I'll end you." : "Back for more? Next time we'll end you.",
            (2, _) => alone ? "Still not over it? Come at me once more and I'll end you." : "Still not over it? Come at us once more and we'll end you.",
            (3, 0) => alone ? "I'm done playing around." : "We're done playing around.",
            (3, 1) => alone ? "I warned you." : "We warned you.",
            (3, _) => "All this time, and you still want to die.",
            (LastRow, _) => alone ? "This time I'll end you." : "This time we'll end you.",
            _ => null,
        };
    }

    /// <summary>
    /// The line after a fight they won and could have killed over, or will the next time; null: none.
    /// </summary>
    public static string? Mercy(int grievances, bool alone) => grievances switch
    {
        < 1 => null,
        1 => alone ? "Attack me again, and I'll kill you." : "Attack us again, and we'll kill you.",
        _ => alone ? "I'll let you live. This time." : "We'll let you live. This time.",
    };

    static readonly string[] Victory =
    [
        "Victory! Kill them. Let's not take any chances.",
        "Finish them. I'm not fighting them again.",
        "They had their turn. Now it's ours.",
    ];

    /// <summary>
    /// The line as the first of them sets out to kill.
    /// </summary>
    /// <param name="pick">Any number: which of several lines.</param>
    public static string? Verdict(KillLine line, bool alone, ulong pick) => line switch
    {
        KillLine.Revenge => alone ? "Got you at last. I'm not taking any chances." : Victory[pick % (ulong)Victory.Length],
        KillLine.Warned => "You were warned.",
        _ => null,
    };
}
