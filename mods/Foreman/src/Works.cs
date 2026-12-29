namespace Foreman;

/// <summary>
/// How a kind of work becomes jobs in the game's list.
/// </summary>
enum WorkJobs
{
    /// <summary>One job at each building.</summary>
    ByBuilding,

    /// <summary>One entry for the whole base; the game finds the work.</summary>
    Once,
}

/// <summary>
/// A kind of work with a priority. Roles are saved by <see cref="Id"/>: never change one after release. <see cref="Stat"/> is the game's number of the
/// skill (StatsEnumerated), 0 for none.
/// </summary>
sealed record Work(string Id, string Name, string Skill, int Stat, WorkJobs Jobs = WorkJobs.ByBuilding, bool Urgent = false);

/// <summary>
/// What a building does, as the game's data has it. The engine's own type cannot run in a unit test.
/// </summary>
readonly record struct BuildingFacts(int Function, int Stat, int Resource, string? Output)
{
    /// <summary>
    /// Works with nobody at it; somebody only fills and empties it.
    /// </summary>
    public bool Automatic { get; init; }
    public bool Farm { get; init; }

    /// <summary>
    /// A generator that burns fuel, or an automatic machine with something to fill or empty.
    /// </summary>
    public bool Hauled { get; init; }

    /// <summary>
    /// A storage for certain goods or one kind of gear, which haulers fill.
    /// </summary>
    public bool Storage { get; init; }

    /// <summary>
    /// Characters can work at it.
    /// </summary>
    public bool Operable { get; init; }
}

static class Works
{
    public const int Highest = 1, Lowest = 4, Never = 0;

    const int Mine = 1, Research = 3, Refinery = 4, Generator = 5, Training = 7, Crafting = 10, Corpses = 11, Turret = 12, NaturalMine = 27;
    const int Iron = 1, Stone = 2, Copper = 3, Water = 5;
    const int Labouring = 3, Science = 4, Engineering = 5, Robotics = 6, WeaponSmith = 7, ArmourSmith = 8, Medic = 9, Turrets = 11, Farming = 12, Cooking = 13, CrossbowSmith = 38;

    public const string RawIron = "1866-gamedata.base", CopperOre = "42158-gamedata.base", RawStone = "1515-gamedata.base";
    const string Fuel = "1514-gamedata.base", Fabrics = "584-gamedata.base", Hashish = "1230-gamedata.base";

    /// <summary>
    /// In the order of the window, which also breaks ties between works nobody has done yet.
    /// </summary>
    public static readonly IReadOnlyList<Work> All =
    [
        new("turrets", "Man turrets", "Turrets", Turrets),
        new("rescue", "Rescue the downed", "", 0, WorkJobs.Once, Urgent: true),
        new("medic", "Treat wounds", "Field Medic", Medic, WorkJobs.Once, Urgent: true),
        new("intruders", "Throw out intruders", "", 0, WorkJobs.Once),
        new("corpses", "Clear bodies", "", 0),
        new("build", "Build and repair", "Engineering", Engineering, WorkJobs.Once),
        new("generators", "Fuel generators", "", 0),
        new("farm", "Farm", "Farming", Farming),
        new("water", "Draw water", "Labouring", Labouring),
        new("mill", "Mill grain", "Farming", Farming),
        new("cook", "Cook", "Cooking", Cooking),
        new("brew", "Brew", "Cooking", Cooking),
        new("iron", "Mine iron", "Labouring", Labouring),
        new("copper", "Mine copper", "Labouring", Labouring),
        new("stone", "Quarry stone", "Labouring", Labouring),
        new("smelt", "Smelt and process stone", "Labouring", Labouring),
        new("weave", "Weave", "Labouring", Labouring),
        new("biofuel", "Distill biofuel", "Labouring", Labouring),
        new("armour-materials", "Make armor materials", "Armour Smith", ArmourSmith),
        new("armour", "Make armor and clothes", "Armour Smith", ArmourSmith),
        new("weapons", "Make weapons", "Weapon Smith", WeaponSmith),
        new("crossbows", "Make crossbows and bolts", "Crossbow Smith", CrossbowSmith),
        new("robotics", "Make robotics", "Robotics", Robotics),
        new("components", "Make components", "Science", Science),
        new("medical", "Make medical supplies", "Field Medic", Medic),
        new("hemp", "Process hemp", "Science", Science),
        new("research", "Research", "Science", Science),
        new("automatic", "Tend automatic machines", "", 0),
        new("haul", "Haul to storage", "", 0),
        new("animals", "Loot dead animals", "", 0, WorkJobs.Once),
        new("train", "Train", "", 0),
        new("other", "Other machines", "", 0),
    ];

    static readonly Dictionary<string, int> Indices = All.Select((w, i) => (w.Id, i)).ToDictionary(StringComparer.Ordinal);

    /// <summary>
    /// The place of a work in <see cref="All"/>; -1 for one this version does not know.
    /// </summary>
    public static int IndexOf(string id) => Indices.GetValueOrDefault(id, -1);

    /// <summary>
    /// The work a building belongs to; null for one nobody works at.
    /// </summary>
    public static string? Of(in BuildingFacts b) => b.Function switch
    {
        Turret => "turrets",
        Corpses => "corpses",
        Training => b.Stat > 0 ? "train" : null,
        Generator when b.Hauled => "generators",
        _ when b.Storage => "haul",
        _ when b.Hauled => "automatic",
        _ when !b.Operable || b.Automatic => null,
        Research => "research",
        _ when b.Farm => "farm",
        Mine or NaturalMine => OfMine(b),
        Refinery => OfRefinery(b),
        Crafting => OfBench(b),
        _ => "other",
    };

    static string OfMine(in BuildingFacts b) => b.Resource switch
    {
        Iron => "iron",
        Stone => "stone",
        Copper => "copper",
        Water => "water",
        // A mod may take the ground's yield out of a mine; what comes out still tells.
        _ => b.Output switch
        {
            RawIron => "iron",
            CopperOre => "copper",
            RawStone => "stone",
            _ => "other",
        },
    };

    static string OfRefinery(in BuildingFacts b) => b.Stat switch
    {
        Farming => "mill",
        Cooking => "brew",
        ArmourSmith => "armour-materials",
        Labouring => b.Output switch
        {
            Fuel => "biofuel",
            Fabrics => "weave",
            _ => "smelt",
        },
        Science => b.Output == Hashish ? "hemp" : "components",
        Engineering => "components",
        _ => "other",
    };

    static string OfBench(in BuildingFacts b) => b.Stat switch
    {
        ArmourSmith => "armour",
        WeaponSmith => "weapons",
        CrossbowSmith => "crossbows",
        Robotics => "robotics",
        Medic => "medical",
        Cooking => "cook",
        _ => "other",
    };

    /// <summary>
    /// The number after a click (<paramref name="raise"/>) or a right click: nothing, 4, 3, 2, 1.
    /// </summary>
    public static int Step(int priority, bool raise) => raise
        ? priority switch { Never => Lowest, > Highest => priority - 1, _ => Highest }
        : priority switch { Never or >= Lowest => Never, _ => priority + 1 };
}
