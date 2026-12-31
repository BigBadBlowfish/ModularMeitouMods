namespace Foreman;

/// <summary>
/// The numbers to tune. Ten units are a metre.
/// </summary>
static class Tuning
{
    public const float UnitsPerMetre = 10;

    /// <summary>
    /// How often each person's list is looked at.
    /// </summary>
    public const float LookEverySeconds = 2;

    /// <summary>
    /// How often buildings are looked over for new and lost places. A new building or a change by the player is taken up at once.
    /// </summary>
    public const float SurveyEverySeconds = 3;

    /// <summary>
    /// Rocks do not move, so they are asked for again only now and then, or when a building or spot is new.
    /// </summary>
    public const float RocksEverySeconds = 60;

    public const float CountEverySeconds = 1;

    /// <summary>
    /// Game hours without a shift after which somebody no longer counts as a town's worker: the town does not say when the job is taken away.
    /// </summary>
    public const double TownHours = 48;

    public const float SpotRadius = 50 * UnitsPerMetre;

    /// <summary>
    /// Buildings this near each other share one search for rocks.
    /// </summary>
    public const float SearchShared = 1000;
}
