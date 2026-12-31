using System.Numerics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

namespace Foreman;

/// <summary>
/// What the window and the console show, and the test aids.
/// </summary>
sealed partial class ForemanSystem
{
    void Publish(World world)
    {
        List<PersonLine> people = [];
        Dictionary<CharacterId, string> lists = [];
        var table = world.Characters;
        for (int i = 0; i < table.Count; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { } c || !IsOwn(world, c)) continue;

            var id = table.IdOf(i);
            lists[id] = ListOf(world, i, c);
            if (CanHaveRole(world, c)) people.Add(LineOf(world, i, id, c));
        }

        HashSet<string> places = [.. _survey.Places.Select(p => p.Work)];
        view.Lists = lists;
        view.Places = [.. _survey.Places.Select(p => $"{p.Work}: {p.Name} ({p.Site}){(p.Rock ? ", rock" : "")}{InsideOf(world, p.Site)}")];
        view.Sites = _survey.Places.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First().Site, StringComparer.OrdinalIgnoreCase);
        view.Publish(new(
            [.. _book.Roles.Select(r => new RoleLine(r.Id, r.Name, [.. Works.All.Select(w => r.Priorities.GetValueOrDefault(w.Id))], people.Count(p => p.Role == r.Id)))],
            people,
            [.. _survey.Places.Select(p => p.Makes).OfType<string>().Concat(_book.Limits.Keys).Distinct().Select(StockOf).OrderBy(s => s.Name, StringComparer.Ordinal)],
            [.. _book.Spots.Select((s, i) => new SpotLine(s.Id, _survey.RocksAtSpots.ElementAtOrDefault(i) ?? ""))],
            [.. Works.All.Select(w => w.Jobs == WorkJobs.Once || places.Contains(w.Id))],
            _book.IsLater));
    }

    /// <summary>
    /// What lies ready in a machine or rock, and how well the place yields.
    /// </summary>
    static string InsideOf(World world, string site) => world.Machines.Find(site) is { Output: { } output } machine
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $", {output.Count + output.Progress:0.0} of {output.Recipe.Capacity} ready, yield {machine.Yield:0.##}") : "";

    PersonLine LineOf(World world, int slot, CharacterId id, CharacterCold cold)
    {
        var person = KnownOf(cold);
        var role = person is null ? null : _book.RoleOf(person.Role);
        return new(id, cold.Name, role?.Id ?? 0, role?.Name ?? "", DoingOf(world, slot, cold, person),
            [.. Works.All.Select(w => person is null ? Works.Never : _book.PriorityOf(person, w.Id))],
            [.. Works.All.Select(w => person?.Own.ContainsKey(w.Id) ?? false)],
            [.. Works.All.Select(w => w.Stat > 0 && cold.Stats is { } stats ? (int)stats[(StatsEnumerated)w.Stat] : -1)], person?.InTown is not null);
    }

    /// <summary>
    /// What somebody is at, or why nothing.
    /// </summary>
    string DoingOf(World world, int slot, CharacterCold cold, Person? person)
    {
        if (person?.InTown is not null)
        {
            if (!person.WantsManaging) return "Needs a role";
            if (!IsOnShift(cold)) return "Off shift";
        }

        if (person is not { WantsManaging: true }) return "Own job list";
        if (!person.Managed) return "Starts when the game runs";
        if (Running(world, slot, cold) is { } job)
        {
            string what = JobText(job);
            if (_waits.TryGetValue(person.Id, out var wait) && _survey.Places.Any(p => p.Site == job.Site && p.Makes == wait.Item)) what = $"{what}. {wait.Text}";
            return person.Given.Contains(Jobs.KeyOf(job)) ? $"{what} (given by hand)" : what;
        }

        if (!Orders.Has(cold, CharacterOrders.Jobs)) return "Jobs are switched off";
        if (cold.Jobs.Count == 0) return _waits.TryGetValue(person.Id, out var lone) ? $"Idle. {lone.Text}" : "Nothing here to do";
        // What was started last stays in Running after it has ended, so somebody who stands idle after a fight is not busy.
        bool idle = (Meitou.Simulation.Movement.CharacterTask)world.Characters.Next[slot].Task == Meitou.Simulation.Movement.CharacterTask.Idle;
        if (!idle && cold.Running is { Implicit: false }) return "Busy: an order, a meal or a fight";

        // The most important work with a reason says most.
        var stuck = cold.StuckJobs?.For(cold.Jobs) ?? [];
        for (int i = 0; i < stuck.Count && i < cold.Jobs.Count; i++)
            if (stuck[i].Shown) return $"Idle. {JobText(cold.Jobs[i])}: {stuck[i].Text.TrimEnd('.')}";

        return _waits.TryGetValue(person.Id, out var none) ? $"Idle. {none.Text}" : "Idle: no job right now";
    }

    string JobText(PermaJob job)
    {
        if (job.Site is { } site)
            return _survey.Places.FirstOrDefault(p => p.Site == site) is { } place ? $"{Works.All[Works.IndexOf(place.Work)].Name}: {place.Name}" : "A job elsewhere";

        return Works.All.FirstOrDefault(w => w.Jobs == WorkJobs.Once && Jobs.Of(w.Id, null).Any(j => j.Type == job.Type))?.Name
            ?? (PermaJobs.Follows(job.Type) ? "Follow somebody" : Jobs.IsWork(job) ? "Clear bodies" : "A job of their own");
    }

    /// <summary>
    /// The list as the game has it, for the console: the running job marked, and what stops the others.
    /// </summary>
    string ListOf(World world, int slot, CharacterCold cold)
    {
        var stuck = cold.StuckJobs?.For(cold.Jobs) ?? [];
        var running = Running(world, slot, cold);
        return cold.Jobs.Count == 0 ? "no jobs" : string.Join("; ", cold.Jobs.Select((job, i) =>
            $"{(running is not null && cold.Running?.Job == i ? "> " : "")}{(int)job.Type}{(job.Site is null ? "" : $" {_survey.Places.FirstOrDefault(p => p.Site == job.Site)?.Name ?? job.Site}")}"
            + (i < stuck.Count && stuck[i].Shown ? $" [{stuck[i].Text}]" : "")));
    }

    StockLine StockOf(string item)
    {
        Limit? limit = _book.Limits.TryGetValue(item, out var l) ? l : null;
        HashSet<int> makers = [.. _survey.Places.Where(p => p.Makes == item && p.Base != Survey.NoBase).Select(p => p.Base)];
        var homes = _survey.Bases.Where(b => makers.Contains(b) || _survey.Stored(b, item) > 0).ToList();
        string stored = homes.Count == 0 ? "0" : string.Join(" + ", homes.Select(b => _survey.Stored(b, item)));
        return new(item, _survey.NameOf(item), stored, limit, NowOf(item, limit, makers));
    }

    string NowOf(string item, Limit? limit, HashSet<int> makers)
    {
        if (makers.Count == 0) return "Nothing makes it";
        if (makers.All(b => !_survey.StorageFor(b, item).Any)) return "No storage for it";

        int paused = makers.Count(b => _book.Paused.Contains((b, item)));
        if (limit is { } l && paused > 0) return paused == makers.Count ? $"Paused until below {l.Start}" : $"Paused at {paused} of {makers.Count} bases";
        if (makers.All(b => _survey.StorageFor(b, item) is { Any: true, Room: false })) return "Storage full";

        return limit is null ? "No limit" : "Wanted";
    }

    #region Test aids

    void Build(World world, BuildAt build)
    {
        for (int i = 0; i < world.Characters.Count; i++)
        {
            if (world.Characters.Cold(i) is not { } c || !IsLed(world, c)) continue;

            var at = world.Characters.Next[i].Position + new Vector3(build.Offset.X, 0, build.Offset.Y);
            at.Y = world.Walkability.GroundHeight(at.X, at.Z);
            world.Defer(new DebugPlacePlayerBuildings([new PlannedBuilding(build.Record, at, Quaternion.Identity)]) { Tick = world.Tick + 1 });
            return;
        }
    }

    /// <summary>
    /// Whoever the player shall not lead gets a squad of their own first: the player's last squad stays led.
    /// </summary>
    void Lead(World world, LeadSquad lead)
    {
        if (!world.Characters.TryResolveNext(lead.Who, out int slot) || world.Characters.Cold(slot) is not { } c || !IsOwn(world, c)) return;

        int squad = c.SquadId;
        if (!lead.On)
        {
            squad = SquadManagement.NewSquad(world, population.Db, world.Characters.Next[slot].Position, "Away").Id;
            world.Defer(new MoveToSquadCommand(lead.Who, squad) { Tick = world.Tick + 1 });
        }

        world.Defer(new SetSquadAutonomy(squad, !lead.On, Independent: !lead.On) { Tick = world.Tick + 2 });
    }

    void SetShift(World world, TownShift shift)
    {
        if (!world.Characters.TryResolveNext(shift.Who, out int slot) || world.Characters.Cold(slot) is not { } c || !IsOwn(world, c)) return;

        world.LastingIds.GetOrGive(shift.Who);
        if (!shift.On)
        {
            int at = c.Jobs.FindIndex(j => j.Type == TownRow);
            if (at >= 0) world.Defer(new RemoveJob(shift.Who, at) { Tick = world.Tick + 1 });
        }
        else if (!IsOnShift(c))
        {
            c.Jobs.Add(new(TownRow, ""));
            c.Orders |= CharacterOrders.Jobs;
            DecisionSystem.Request(c);
        }
    }

    void Store(StoreGoods store)
    {
        int left = store.Count;
        foreach (var (machine, _) in _survey.Storages)
        {
            if (!machine.Data.IsStorageBuilding || population.Items.Create(store.Item) is not { } one || !machine.Data.Accepts(store.Item, one.Type)) continue;

            foreach (var held in machine.Storage!.Items.Where(i => i.Record == store.Item).ToList()) machine.Storage.Remove(held);
            for (; left > 0 && population.Items.Create(store.Item) is { } item && machine.Storage.HasRoomFor(item); left--) machine.Storage.Add(item);
        }

        log($"{store.Count - left} of {store.Item} stored");
    }

    #endregion
}
