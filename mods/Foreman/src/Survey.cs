using System.Numerics;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace Foreman;

/// <summary>
/// A place of work as the survey found it. <see cref="Base"/> is <see cref="Survey.NoBase"/> for a rock away from every building.
/// </summary>
sealed record FoundPlace(string Work, string Site, string Name, Vector3 At, int Base, bool Rock)
{
    /// <summary>
    /// The goods made here without a crafting queue.
    /// </summary>
    public string? Makes { get; init; }

    /// <summary>
    /// The goods put in by hand here, and how many fit, for a machine without a crafting queue.
    /// </summary>
    public IReadOnlyList<(string Item, int Room)> Takes { get; init; } = [];
    public int Operators { get; init; } = 1;

    /// <summary>
    /// Whether the goods come out of the ground here.
    /// </summary>
    public bool Digs => Makes is not null && Work is "iron" or "copper" or "stone";

    /// <summary>
    /// The skill a training dummy trains, and the level it ends at.
    /// </summary>
    public int TrainsStat { get; init; }
    public float TrainsTo { get; init; }
}

/// <summary>
/// The player's buildings and the rocks near them, sorted into works. A pure reading of the world.
/// </summary>
sealed class Survey(PopulationData population)
{
    public const int NoBase = int.MinValue;

    /// <summary>
    /// What a building record is, worked out once.
    /// </summary>
    sealed record Kind(string? Work, MachineData? Data);

    readonly GameDatabase _data = population.Db;
    readonly Dictionary<string, Kind> _kinds = new(StringComparer.Ordinal);
    readonly List<(ResourceNode Rock, string Site, int Spot)> _rocks = [];
    (long Buildings, int Own, int Spots, float Range) _rocksFor = (-1, 0, 0, 0);
    double _rocksAt = double.NegativeInfinity;

    public IReadOnlyList<FoundPlace> Places { get; private set; } = [];

    /// <summary>
    /// The complete storages, with their base.
    /// </summary>
    public IReadOnlyList<(Machine Machine, int Base)> Storages { get; private set; } = [];

    /// <summary>
    /// The bases with a building, in order.
    /// </summary>
    public IReadOnlyList<int> Bases { get; private set; } = [];

    /// <summary>
    /// What there is to mine around each spot, in the order of the spots.
    /// </summary>
    public IReadOnlyList<string> RocksAtSpots { get; private set; } = [];

    public string NameOf(string item) => _data.Find(item)?.Name ?? item;

    /// <param name="rockRange">How far from a building rocks count, in units.</param>
    /// <param name="seconds">The world's time, for looking at the rocks again now and then.</param>
    public void Look(World world, int faction, IReadOnlyList<Spot> spots, float rockRange, double seconds)
    {
        List<(BuildSite Site, int Base)> own = [];
        foreach (var site in world.Buildings.All)
            if (site.Owner == faction && site is { Complete: true, Destroyed: false, Hibernated: false }) own.Add((site, BaseOf(site)));

        var state = (world.Buildings.Revision, own.Count, spots.Count == 0 ? 0 : spots[^1].Id * 1000 + spots.Count, rockRange);
        if (state != _rocksFor || seconds - _rocksAt >= Tuning.RocksEverySeconds)
        {
            (_rocksFor, _rocksAt) = (state, seconds);
            FindRocks(world, own, spots, rockRange);
        }

        List<FoundPlace> places = [];
        List<(Machine, int)> storages = [];
        HashSet<string> taken = new(StringComparer.Ordinal);
        foreach (var (site, home) in own)
        {
            var kind = KindOf(site.Record);
            if (kind.Data is { IsStorage: true } && world.Machines.Find(site.Id) is { Storage: not null } store) storages.Add((store, home));
            // A mine on ground without the resource never gives anything, and the game lets people dig there for ever.
            if (world.Machines.Find(site.Id) is { Farm: null, Yield: <= 0 }) continue;
            if (kind.Work is not null && taken.Add(site.Id)) places.Add(PlaceOf(kind, site.Id, site.Name, site.Position, home, rock: false));
        }

        foreach (var (rock, site, _) in _rocks)
        {
            var kind = KindOf(rock.Record);
            if (kind.Work is not null && taken.Add(site)) places.Add(PlaceOf(kind, site, _data.Find(rock.Record)?.Name ?? "Rock", rock.Position, NearestBase(own, rock.Position), rock: true));
        }

        Places = places;
        Storages = storages;
        Bases = [.. own.Select(o => o.Base).Distinct().Order()];
        RocksAtSpots = [.. spots.Select(RocksAt)];
    }

    string RocksAt(Spot spot)
    {
        var kinds = _rocks.Where(r => Near(r.Rock.Position, spot)).GroupBy(r => KindOf(r.Rock.Record).Work).Where(g => g.Key is not null)
            .Select(g => $"{g.Count()} {g.Key}").ToList();
        return kinds.Count == 0 ? "No rocks to mine" : $"Rocks: {string.Join(", ", kinds)}";
    }

    static FoundPlace PlaceOf(Kind kind, string site, string name, Vector3 at, int home, bool rock) => new(kind.Work!, site, name, at, home, rock)
    {
        Makes = kind.Data is { IsCrafting: false, Output: { } output } ? output.Item : null,
        Takes = kind.Data is { IsCrafting: false, IsAutomatic: false, IsStorage: false } machine ? [.. machine.Inputs.Where(i => i.Rate > 0).Select(i => (i.Item, i.Capacity))] : [],
        Operators = kind.Data?.MaxOperators ?? 1,
        TrainsStat = kind.Data is { IsTraining: true } dummy ? dummy.Stat : 0,
        TrainsTo = kind.Data?.OutputValue ?? 0,
    };

    static bool Near(Vector3 at, Spot spot) => Vector2.Distance(new(at.X, at.Z), new(spot.X, spot.Z)) <= Tuning.SpotRadius;

    /// <summary>
    /// Every building a player can build that does something, with its work and what that was told by, for the console.
    /// </summary>
    public List<string> Sorted() =>
    [
        .. _data.OfType(FcsRecordType.Building).Where(b => b.Strings.GetValueOrDefault("building category", "").Length > 0)
            .Select(b => (b.Name, Kind: KindOf(b.StringId))).Where(b => b.Kind.Data is not null)
            .Select(b => $"{b.Kind.Work ?? "nobody"}: {b.Name} {FactsOf(b.Kind.Data!)}").Order(StringComparer.Ordinal),
    ];

    Kind KindOf(string record)
    {
        if (_kinds.TryGetValue(record, out var known)) return known;

        var data = _data.Find(record) is { } building ? MachineData.From(_data, building) : null;
        return _kinds[record] = new(data is null ? null : Works.Of(FactsOf(data)), data);
    }

    static BuildingFacts FactsOf(MachineData d) => new(d.Function, d.Stat, d.Resource, d.Output?.Item)
    {
        Automatic = d.IsAutomatic,
        Farm = d.Farm is not null,
        Hauled = d.IsHauledAutomatic,
        Storage = d.IsStorageBuilding && (d.StorageLimit.Count > 0 || d.HaulsAnyOfType),
        Operable = d.Operable,
    };

    /// <summary>
    /// An outpost by its number; houses bought in a town belong together, by the town.
    /// </summary>
    int BaseOf(BuildSite site)
    {
        if (site.Town > 0) return site.Town;
        if (site.TownSiteIndex >= 0) return -1 - site.TownSiteIndex;

        int nearest = 0;
        float best = float.MaxValue;
        for (int i = 0; i < population.Sites.Count; i++)
        {
            float distance = Vector3.DistanceSquared(population.Sites[i].Position, site.Position);
            if (distance < best) (best, nearest) = (distance, i);
        }

        return -1 - nearest;
    }

    static int NearestBase(List<(BuildSite Site, int Base)> own, Vector3 at)
    {
        int nearest = NoBase;
        float best = ProductionSystem.JobRangeSq;
        foreach (var (site, home) in own)
        {
            float distance = Vector3.DistanceSquared(site.Position, at);
            if (distance < best) (best, nearest) = (distance, home);
        }

        return nearest;
    }

    void FindRocks(World world, List<(BuildSite Site, int Base)> own, IReadOnlyList<Spot> spots, float range)
    {
        _rocks.Clear();

        // Without the game's map, as in the determinism check, nobody knows of any rock.
        if (population.ResourceNodes is not { } nodes) return;

        HashSet<string> found = new(StringComparer.Ordinal);
        foreach (var spot in spots)
            foreach (var rock in nodes.Near(0, spot.X, spot.Z, Tuning.SpotRadius)) Take(rock, spot.Id);

        if (range <= 0) return;

        List<Vector2> searched = [];
        foreach (var (site, _) in own)
        {
            var at = new Vector2(site.Position.X, site.Position.Z);
            if (searched.Exists(s => Vector2.Distance(s, at) <= Tuning.SearchShared)) continue;

            searched.Add(at);
            foreach (var rock in nodes.Near(0, at.X, at.Y, range + Tuning.SearchShared))
                if (own.Exists(o => Vector2.Distance(new(o.Site.Position.X, o.Site.Position.Z), new(rock.Position.X, rock.Position.Z)) <= range)) Take(rock, 0);
        }

        void Take(ResourceNode rock, int spot)
        {
            if (!rock.Operable || rock.Record.Length == 0) return;

            // An original save stores worked rocks as buildings; the game then names the building.
            string id = ProductionSystem.BuildingAtRock(world, rock.Record, rock.Position)?.Id ?? ProductionSystem.NaturalId(rock.Record, rock.Position);
            if (found.Add(id)) _rocks.Add((rock, id, spot));
        }
    }

    /// <summary>
    /// How many of the goods the base's storages hold.
    /// </summary>
    public int Stored(int home, string item)
    {
        int count = 0;
        foreach (var (machine, at) in Storages)
        {
            if (at != home || machine.Storage is not { } grid) continue;
            foreach (var held in grid.Items)
                if (held.Record == item) count += held.Quantity;
        }

        return count;
    }

    /// <summary>
    /// How many of the goods lie ready at the base to be fetched: in its storages, and dug in its mines. A bare rock is not counted.
    /// </summary>
    public int Ready(World world, int home, string item)
    {
        int count = Stored(home, item);
        foreach (var place in Places)
            if (place is { Digs: true, Rock: false } && place.Makes == item && place.Base == home) count += world.Machines.Find(place.Site)?.Output?.Count ?? 0;

        return count;
    }

    /// <summary>
    /// How many of the goods this one carries, and how many they could at most.
    /// </summary>
    public (int Carried, int Pack) PackOf(Inventory? held, string item)
    {
        // More than fits anywhere: the largest backpack takes 12 raw stones.
        const int Many = 60;
        if (held is null || population.Items.Create(item, Many) is not { } goods) return default;

        int carried = held.Searched(carriedBags: false).Where(i => i.Record == item).Sum(i => i.Quantity);
        int room = held.Copy().Add(goods) ? Many : Many - goods.Quantity;
        return (carried, carried + room);
    }

    /// <summary>
    /// Whether the base has a storage for the goods, and whether one of them has room.
    /// </summary>
    public (bool Any, bool Room) StorageFor(int home, string item)
    {
        if (population.Items.Create(item) is not { } one) return default;

        bool any = false;
        foreach (var (machine, at) in Storages)
        {
            if (at != home || !machine.Data.IsStorageBuilding || !machine.Data.Accepts(item, one.Type)) continue;
            if (machine.Storage!.HasRoomFor(one)) return (true, true);

            any = true;
        }

        return (any, false);
    }
}
