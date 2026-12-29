using Foreman;
using Xunit;

public class WorksTests
{
    static BuildingFacts Manual(int function, int stat, int resource = 0, string? output = null) => new(function, stat, resource, output) { Operable = true };

    static BuildingFacts Automatic(int function, int stat, int resource = 0, string? output = null) => Manual(function, stat, resource, output) with { Automatic = true, Hauled = true };

    static readonly BuildingFacts Store = new(2, 0, 0, null) { Automatic = true, Storage = true };

    /// <summary>
    /// What the game's records say, as the console's fm-sort printed it with no other mods.
    /// </summary>
    static readonly (string Building, string? Work, BuildingFacts Facts)[] Buildings =
    [
        ("Mounted Crossbow", "turrets", new(12, 11, 0, null)),
        ("Harpoon Turret", "turrets", new(12, 11, 0, null)),
        ("Double-Barrel Harpoon Turret", "turrets", new(12, 11, 0, null)),
        ("Corpse Furnace", "corpses", new(11, 0, 0, null)),
        ("Small Generator", "generators", Automatic(5, 0)),
        ("Generator II", "generators", Automatic(5, 0)),
        ("Wind Generator", null, new(5, 0, 0, null) { Automatic = true }),
        ("Wheat Farm M", "farm", Manual(1, 12, 6, "1913-gamedata.base") with { Farm = true }),
        ("Hydroponic Vegetables", "farm", Manual(1, 12, 6, "42309-changes_otto.mod") with { Farm = true }),
        ("Well", "water", Manual(1, 3, 5, "1914-gamedata.base")),
        ("Grain Silo", "mill", Manual(4, 12, 0, "1932-gamedata.base")),
        ("Cooking Stove", "cook", Manual(10, 13)),
        ("Grog Machine", "brew", Manual(4, 13, 0, "42311-changes_otto.mod")),
        ("Rum Still", "brew", Manual(4, 13, 0, "1015-gamedata.base")),
        ("Sake Still", "brew", Manual(4, 13, 0, "42310-changes_otto.mod")),
        ("Ore Mine", "iron", Manual(1, 3, 1, Works.RawIron)),
        ("Ore Drill II", "iron", Manual(1, 3, 1, Works.RawIron)),
        ("Iron Resource (rock)", "iron", Manual(27, 3, 1, Works.RawIron)),
        ("Copper Ore Drill", "copper", Manual(1, 3, 3, Works.CopperOre)),
        ("Copper Resource (rock)", "copper", Manual(27, 3, 3, Works.CopperOre)),
        ("Stone Mine", "stone", Manual(1, 3, 2, Works.RawStone)),
        ("Hybrid Stone Mine", "stone", Manual(1, 3, 2, "580-gamedata.base")),
        ("Stone Resource (rock)", "stone", Manual(27, 3, 2, Works.RawStone)),
        ("Iron Refinery", "smelt", Manual(4, 3, 0, "42159-gamedata.base")),
        ("Steel Refinery", "smelt", Manual(4, 3, 0, "579-gamedata.base")),
        ("Manual Stone Processor", "smelt", Manual(4, 3, 0, "580-gamedata.base")),
        ("Fabric Loom (hemp)", "weave", Manual(4, 3, 0, "584-gamedata.base")),
        ("Biofuel Distillery (Hemp)", "biofuel", Manual(4, 3, 0, "1514-gamedata.base")),
        ("Leather Tanning Bench", "armour-materials", Manual(4, 8, 0, "2292-gamedata.base")),
        ("Plate Beating Station", "armour-materials", Manual(4, 8, 0, "2288-gamedata.base")),
        ("Chainmail Sheet Fabrication Bench", "armour-materials", Manual(4, 8, 0, "2289-gamedata.base")),
        ("Clothing Bench", "armour", Manual(10, 8)),
        ("Heavy Armour Smithy", "armour", Manual(10, 8)),
        ("Weapon Smith III", "weapons", Manual(10, 7)),
        ("Crossbow Crafting Bench", "crossbows", Manual(10, 38)),
        ("Arrow Making Bench", "crossbows", Manual(10, 38)),
        ("Robotics Bench", "robotics", Manual(10, 6)),
        ("Skeleton Limb Bench", "robotics", Manual(10, 6)),
        ("Electrical Workbench", "components", Manual(4, 4, 0, "42164-gamedata.base")),
        ("Copper Alloy Bench", "components", Manual(4, 5, 0, "42160-gamedata.base")),
        ("Medical Workbench", "medical", Manual(10, 9)),
        ("Hemp Processor", "hemp", Manual(4, 4, 0, "1230-gamedata.base")),
        ("Small Research Bench", "research", Manual(3, 4)),
        ("Research Bench VI", "research", Manual(3, 4)),
        ("Bread Oven", "automatic", Automatic(4, 13, 0, "1946-gamedata.base")),
        ("Campfire", "automatic", Automatic(4, 13, 0, "42334-changes_otto.mod")),
        ("Hemp Auto-Loom", "automatic", Automatic(4, 3, 0, "584-gamedata.base")),
        ("Ore Drill III (Automated)", "automatic", Automatic(1, 3, 1, Works.RawIron)),
        ("Steel Refinery III", "automatic", Automatic(4, 3, 0, "579-gamedata.base")),
        ("Automatic Grain Silo", "automatic", Automatic(4, 12, 0, "1932-gamedata.base")),
        ("Well II", "automatic", Automatic(1, 3, 5, "1914-gamedata.base")),
        ("Rain Collector", "automatic", Automatic(26, 3, 0, "1914-gamedata.base")),
        ("Storage: Ore", "haul", Store),
        ("Secure Weapon Cabinet", "haul", Store),
        ("Training Dummy MkI", "train", new(7, 2, 0, null)),
        ("Assassination Dummy", "train", new(7, 22, 0, null)),
        ("Training Turret", "train", new(7, 11, 0, null)),
        ("General Storage Chest", null, new(13, 0, 0, null)),
        ("Item Furnace", null, new(14, 3, 0, Works.RawIron) { Automatic = true }),
        ("Battery Bank", null, new(23, 0, 0, null) { Automatic = true }),
        ("Bed", null, new(6, 0, 0, null)),
    ];

    public static TheoryData<string> Names => [.. Buildings.Select(b => b.Building)];

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_building_has_its_line(string building)
    {
        var (_, work, facts) = Buildings.Single(b => b.Building == building);
        Assert.Equal(work, Works.Of(facts));
    }

    [Theory]
    [InlineData(10, 20)]
    [InlineData(4, 20)]
    [InlineData(99, 3)]
    public void What_fits_nowhere_is_another_machine(int function, int stat) => Assert.Equal("other", Works.Of(Manual(function, stat)));

    [Fact]
    public void A_mine_whose_ground_a_mod_took_away_goes_by_what_it_gives() => Assert.Equal("copper", Works.Of(Manual(1, 3, 0, Works.CopperOre)));

    [Fact]
    public void Every_work_is_known_once_and_reached()
    {
        Assert.Equal(Works.All.Count, Works.All.Select(w => w.Id).Distinct().Count());
        var reached = Buildings.Select(b => b.Work).ToHashSet();
        Assert.Equal(["other"], Works.All.Where(w => w.Jobs == WorkJobs.ByBuilding && !reached.Contains(w.Id)).Select(w => w.Id));
    }

    [Fact]
    public void Clicks_go_from_nothing_to_first_and_back()
    {
        int[] up = [0, 4, 3, 2, 1, 1];
        for (int i = 0; i + 1 < up.Length; i++) Assert.Equal(up[i + 1], Works.Step(up[i], raise: true));

        int[] down = [1, 2, 3, 4, 0, 0];
        for (int i = 0; i + 1 < down.Length; i++) Assert.Equal(down[i + 1], Works.Step(down[i], raise: false));
    }
}
