using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace Foreman;

/// <summary>
/// Writes the game's own job lists by priority (specs/001); the game does the work. What the player decided is in <see cref="Book"/>, the order in
/// <see cref="Planner"/>, the places in <see cref="Survey"/>.
/// </summary>
sealed partial class ForemanSystem(ForemanSettings settings, ForemanView view, PopulationData population, Action<string> log)
    : ITickSystem, IPausedCommandHandler, IWorldReady, IProductionHold, IStateHashed, IModSaveData
{
    /// <summary>
    /// What the list of one of the player's people was last made from. Not saved: after a load the list is made anew.
    /// </summary>
    sealed class Written
    {
        public readonly List<PermaJob> List = [];

        /// <summary>
        /// The work and building of each entry the mod wrote.
        /// </summary>
        public readonly Dictionary<JobKey, (string Work, string? Site)> Mine = [];
        public List<string> Works = [], Places = [];
        public string? At;
    }

    /// <summary>
    /// The job a town gives those who follow a role. Nobody works at it: while it is on the list, they are on shift (specs/004).
    /// </summary>
    internal const TaskType TownRow = (TaskType)47400;

    readonly Book _book = new();
    readonly Survey _survey = new(population);
    readonly Dictionary<ulong, Written> _written = [];

    /// <summary>
    /// Whose list the next step looks at whatever the time; <see cref="_all"/>: everybody's.
    /// </summary>
    readonly HashSet<ulong> _stale = [];
    bool _all = true, _surveyStale = true;

    /// <summary>
    /// Hours the console added (<see cref="PassHours"/>).
    /// </summary>
    double _passed;

    double Now(World world) => world.GameHours + _passed;

    static double Seconds(World world) => world.Tick * (double)world.TickSeconds;

    static bool IsTurn(World world, float everySeconds, int offset = 0) => (world.Tick + offset) % (long)MathF.Ceiling(everySeconds / world.TickSeconds) == 0;

    #region The step

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        // The game asks the hold in the middle of a step and wants one answer all through it.
        _holds = _nextHolds;
        foreach (var command in commands)
        {
            if (command is AddJob add) NoteGiven(world, world.Ordered(add, add.Characters), add.Type, add.Site);
            else if (command is AddOrderJob order) NoteGiven(world, world.Ordered(order, order.Characters), order.Ordered, null);
            else if (!_book.IsLater) Take(world, command);
        }

        if (world.ApplyingPausedInputs && _surveyStale) Show(world);
    }

    /// <summary>
    /// While paused only commands are taken: the window shows what they changed, and the job lists follow in the next step.
    /// </summary>
    void Show(World world)
    {
        Look(world);
        CountStock();
        Publish(world);
    }

    void Take(World world, SimCommand command)
    {
        switch (command)
        {
            case MakeRole make:
                if (_book.CopyRole(make.CopyOf) is null) _book.AddRole(make.Name);
                else if (make.Name.Length > 0) _book.Rename(_book.Roles[^1].Id, make.Name);
                break;
            case RenameRole rename:
                _book.Rename(rename.Role, rename.Name);
                break;
            case DeleteRole delete:
                _book.DeleteRole(delete.Role);
                break;
            case SetRolePriority set when Works.IndexOf(set.Work) >= 0 && _book.RoleOf(set.Role) is { } role:
                Book.Set(role.Priorities, set.Work, set.Priority);
                break;
            case GiveRole give when PersonOf(world, give.Who) is { } person:
                _book.Give(person, give.Role);
                break;
            case SetOwnPriority own when Works.IndexOf(own.Work) >= 0 && PersonOf(world, own.Who) is { } person:
                _book.SetOwn(person, own.Work, own.Priority);
                break;
            case SetLimit limit:
                _book.SetLimit(limit.Item, limit.Stop <= 0 ? null : Limit.Of(limit.Start, limit.Stop));
                break;
            case MineHere mine when world.Characters.TryResolveNext(mine.Who, out int slot) && world.Characters.Cold(slot) is { } c && IsWorker(world, c):
                var at = world.Characters.Next[slot].Position;
                _book.AddSpot(at.X, at.Y, at.Z);
                break;
            case RemoveSpot remove:
                _book.Spots.RemoveAll(s => s.Id == remove.Spot);
                break;
            case PassHours pass:
                _passed += Math.Max(pass.Hours, 0);
                break;
            case LeadSquad lead:
                Lead(world, lead);
                return;
            case TownShift shift:
                SetShift(world, shift);
                return;
            case BuildAt build:
                Build(world, build);
                return;
            case Raze raze:
                if (_survey.Places.FirstOrDefault(p => !p.Rock && p.Name == raze.Name) is { } gone) world.Defer(new DebugRemovePlayerBuilding(gone.Site) { Tick = world.Tick + 1 });
                return;
            case StoreGoods store:
                Store(store);
                break;
            case RipenCrops:
                foreach (var place in _survey.Places)
                    if (world.Machines.Find(place.Site)?.Farm is { } farm) farm.Growth = 1;
                break;
            default:
                return;
        }

        _all = _surveyStale = true;
    }

    public void SlowWorld(World world)
    {
        bool survey = _surveyStale || IsTurn(world, Tuning.SurveyEverySeconds) || world.Buildings.Revision != _surveyed;
        if (survey) Look(world);
        if (survey || IsTurn(world, Tuning.CountEverySeconds))
        {
            CountStock();
            NoteDigging(world);
        }

        var table = world.Characters;
        for (int i = 0; i < table.Count; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { } c || !IsOwn(world, c)) continue;
            if (c.LastingId.IsNone) continue;

            NoteTown(world, c);
            if (!_book.People.TryGetValue(c.LastingId.Value, out var person)) continue;
            if (!IsWorker(world, c)) StepBack(world, i, c, person);
            else if (_all || _stale.Contains(person.Id) || IsTurn(world, Tuning.LookEverySeconds, i)) Look(world, i, c, person);
        }

        bool changed = _all;
        _all = false;
        _stale.Clear();
        if (changed || IsTurn(world, Tuning.CountEverySeconds)) Publish(world);
    }

    long _surveyed = -1;

    void Look(World world)
    {
        _surveyStale = false;
        _surveyed = world.Buildings.Revision;
        _survey.Look(world, world.Players.Factions[0].Index, _book.Spots, settings.RockDistance * Tuning.UnitsPerMetre, Seconds(world));
    }

    public void Ready(World world, bool fromSave)
    {
        if (fromSave)
        {
            var kept = world.LastingIds.KeptIds().Select(id => id.Value).ToHashSet();
            foreach (ulong id in _book.People.Keys.Where(id => !kept.Contains(id)).ToList()) _book.People.Remove(id);
        }

        Look(world);
        CountStock();
        _holds = _nextHolds;
        view.Buildings = _survey.Sorted();
        Publish(world);
    }

    #endregion

    #region Job lists

    /// <summary>
    /// The host's people; animals get no base work from the game. Other players' people are their own affair.
    /// </summary>
    static bool IsOwn(World world, CharacterCold c) => c.IsPlayer && c.Faction == world.Players.Factions[0].Index && !SquadRegistry.IsAnimal(c);

    /// <summary>
    /// One of the host's people in a squad the player leads. Another mod runs the others, such as a town's residents.
    /// </summary>
    static bool IsLed(World world, CharacterCold c) => IsOwn(world, c) && world.Squads.Find(c.SquadId) is not { Independent: true };

    /// <summary>
    /// Whether the mod may write this one's list now: they are led by the player, or on shift for a town.
    /// </summary>
    static bool IsWorker(World world, CharacterCold c) => IsLed(world, c) || IsOwn(world, c) && IsOnShift(c);

    static bool IsOnShift(CharacterCold c) => c.Jobs.Exists(j => j.Type == TownRow);

    /// <summary>
    /// Whether this one can have a role: a town's worker keeps it off shift.
    /// </summary>
    bool CanHaveRole(World world, CharacterCold c) => IsWorker(world, c) || IsOwn(world, c) && KnownOf(c)?.InTown is not null;

    Person? KnownOf(CharacterCold c) => c.LastingId.IsNone ? null : _book.People.GetValueOrDefault(c.LastingId.Value);

    /// <summary>
    /// Keeps track of who works for a town. Back in the player's squad, or long without a shift, they no longer do.
    /// </summary>
    void NoteTown(World world, CharacterCold c)
    {
        if (!IsLed(world, c) && IsOnShift(c))
        {
            _book.PersonOf(c.LastingId.Value).InTown = Now(world);
            return;
        }

        if (KnownOf(c) is not { InTown: { } last } person || !IsLed(world, c) && Now(world) - last < Tuning.TownHours) return;

        person.InTown = null;
        // The role was taken away in town: the old jobs from before it are forgotten, as when a role is deleted meanwhile.
        if (person.IsBlank) _book.People.Remove(person.Id);
    }

    Person? PersonOf(World world, CharacterId who) =>
        world.Characters.TryResolveNext(who, out int slot) && world.Characters.Cold(slot) is { } c && CanHaveRole(world, c)
            ? _book.PersonOf(world.LastingIds.GetOrGive(who).Value) : null;

    /// <summary>
    /// A job the player gives goes first even when the list has it already, in which case the game changes nothing.
    /// </summary>
    void NoteGiven(World world, IReadOnlyList<CharacterId> people, TaskType ordered, string? site)
    {
        if (PermaJobs.JobOf(ordered) is not { } type) return;

        foreach (var id in people)
        {
            if (!world.Characters.TryResolveNext(id, out int slot) || world.Characters.Cold(slot) is not { } c || c.LastingId.IsNone) continue;
            if (!_book.People.TryGetValue(c.LastingId.Value, out var person) || !person.Managed) continue;

            var job = new PermaJob(type, site, Hand.Null);
            var key = Jobs.KeyOf(job);
            if (Jobs.IsWork(job) && !person.Given.Contains(key)) person.Given.Add(key);
            _stale.Add(person.Id);
        }
    }

    void Look(World world, int slot, CharacterCold cold, Person person)
    {
        if (!person.Managed && !person.WantsManaging) return;

        if (!person.Managed) TakeOver(person, cold);
        else if (!person.WantsManaging)
        {
            LetGo(world, slot, cold, person);
            return;
        }

        if (!_written.TryGetValue(person.Id, out var written)) written = _written[person.Id] = new();
        var kept = KeepGiven(cold, person, written);
        var (work, site) = Running(world, slot, cold) is { } job && !person.Given.Contains(Jobs.KeyOf(job)) ? WorkOf(written, job) : default;
        double now = Now(world);
        person.Shift.See(work, work is not null && Works.All[Works.IndexOf(work)].Urgent, now, settings.HoursAtWork);

        var works = Planner.Order(w => _book.PriorityOf(person, w), person.Shift, now, settings.HoursAtWork, person.Id);
        // Once the time is over a better place of the same work may take over too, such as a free drill for a rock.
        string? current = work is not null && person.Shift.HasTurn(work) ? site : null;
        var places = WithLoads(world, slot, cold, person, works, work, PlacesFor(world, slot, cold, works));
        List<string> order = [.. works.Select(w => w.Id)], sites = [.. places.Select(p => p.Site)];

        // Distances change with every step, so a list that only differs by them stays until the place of work changes.
        if (written.List.SequenceEqual(cold.Jobs) && written.Works.SequenceEqual(order) && written.Places.SequenceEqual(sites) && written.At == current) return;

        (written.Works, written.Places, written.At) = (order, sites, current);
        written.Mine.Clear();
        List<PermaJob> list = [.. kept];
        HashSet<JobKey> listed = [.. kept.Select(Jobs.KeyOf)];
        foreach (var w in works)
        {
            if (w.Jobs == WorkJobs.Once) Add(w.Id, null);
            else foreach (var place in Planner.Choose(places.Where(p => p.Work == w.Id), current)) Add(w.Id, place.Site);
        }

        Write(world, slot, cold, list, written);

        void Add(string name, string? at)
        {
            foreach (var entry in Jobs.Of(name, at))
            {
                var key = Jobs.KeyOf(entry);
                if (!listed.Add(key)) continue;

                // The player may have set an entry's hauling; the old one carries that.
                list.Add(cold.Jobs.Find(j => Jobs.IsWork(j) && Jobs.KeyOf(j) == key) ?? entry);
                written.Mine[key] = (name, at);
            }
        }
    }

    /// <summary>
    /// The old base jobs go aside, with those from before they left the player's squads if they did. What the mod knows nothing of stays: Follow,
    /// Bodyguard, another mod's job.
    /// </summary>
    void TakeOver(Person person, CharacterCold cold)
    {
        person.Managed = true;
        person.Given.Clear();
        // In a town the old jobs are the town's.
        foreach (var job in person.InTown is null ? cold.Jobs : [])
            if (Jobs.IsWork(job) && new JobKey((int)job.Type, job.Site) is var old && !person.Aside.Contains(old)) person.Aside.Add(old);

        log($"{cold.Name}: {person.Aside.Count} old jobs put aside");
    }

    /// <summary>
    /// The player leads this one no longer: the list loses the mod's entries, and the role and the old jobs wait for the return. Whoever lost the role
    /// meanwhile is forgotten.
    /// </summary>
    void StepBack(World world, int slot, CharacterCold cold, Person person)
    {
        if (person.Managed)
        {
            // After a load the mod's entries are not known, and whoever runs this one may have written the list.
            if (_written.TryGetValue(person.Id, out var written))
                Write(world, slot, cold, [.. cold.Jobs.Where(j => !Jobs.IsWork(j) || !written.Mine.ContainsKey(Jobs.KeyOf(j)))], null);
            // A town clears only some kinds of jobs when a shift ends, and gives its own again.
            else if (person.InTown is not null)
                Write(world, slot, cold, [.. cold.Jobs.Where(j => !Jobs.IsWork(j))], null);

            log(person.InTown is null ? $"{cold.Name}: no longer in a squad of the player's" : $"{cold.Name}: off shift");
            person.Managed = false;
            person.Given.Clear();
            Rest(person);
        }

        if (!person.WantsManaging && person.InTown is null) _book.People.Remove(person.Id);
    }

    /// <summary>
    /// Forgets what somebody was at, so that nobody waits for them.
    /// </summary>
    void Rest(Person person)
    {
        person.Shift.Clear();
        person.Load.Clear();
        _waits.Remove(person.Id);
        _written.Remove(person.Id);
    }

    void LetGo(World world, int slot, CharacterCold cold, Person person)
    {
        if (person.InTown is not null)
        {
            // Jobs put aside are from their time in the player's squads and no business of the town's.
            StepBack(world, slot, cold, person);
            return;
        }

        _written.TryGetValue(person.Id, out var written);
        List<PermaJob> list = KeepGiven(cold, person, written);
        HashSet<JobKey> listed = [.. list.Select(Jobs.KeyOf)];
        foreach (var (type, site) in person.Aside)
        {
            var job = new PermaJob((TaskType)type, site, Hand.Null);
            if (listed.Add(Jobs.KeyOf(job))) list.Add(cold.Jobs.Find(j => Jobs.IsWork(j) && Jobs.KeyOf(j) == Jobs.KeyOf(job)) ?? job);
        }

        Write(world, slot, cold, list, null);
        log($"{cold.Name}: {person.Aside.Count} old jobs back");
        person.Managed = false;
        person.Given.Clear();
        person.Aside.Clear();
        Rest(person);
        _book.People.Remove(person.Id);
    }

    /// <summary>
    /// The entries of the list that are not the mod's, in their order. One the mod did not write counts as the player's from now on, and one the player
    /// took off the list no longer does.
    /// </summary>
    static List<PermaJob> KeepGiven(CharacterCold cold, Person person, Written? written)
    {
        List<PermaJob> kept = [];
        foreach (var job in cold.Jobs)
        {
            var key = Jobs.KeyOf(job);
            if (Jobs.IsWork(job) && !person.Given.Contains(key))
            {
                if (written is null || written.List.Count == 0 || written.List.Exists(j => Jobs.KeyOf(j) == key)) continue;
                person.Given.Add(key);
            }

            kept.Add(job);
        }

        person.Given.RemoveAll(k => !kept.Exists(j => Jobs.KeyOf(j) == k));
        return kept;
    }

    /// <summary>
    /// The entry of the list this one works at now; null for an order, a fight, a meal, or nothing.
    /// </summary>
    static PermaJob? Running(World world, int slot, CharacterCold cold) =>
        cold.Running is { Source: TaskSource.Job, Implicit: false, Job: >= 0 } run && run.Job < cold.Jobs.Count
        && run.Runs((Meitou.Simulation.Movement.CharacterTask)world.Characters.Next[slot].Task) ? cold.Jobs[run.Job] : null;

    /// <summary>
    /// The work an entry was written for. After a load the mod has written nothing yet, but the building tells.
    /// </summary>
    (string? Work, string? Site) WorkOf(Written written, PermaJob job)
    {
        if (written.Mine.TryGetValue(Jobs.KeyOf(job), out var mine)) return mine;
        if (job.Site is { } site) return _survey.Places.FirstOrDefault(p => p.Site == site) is { } place ? (place.Work, site) : default;

        return (Works.All.FirstOrDefault(w => w.Jobs == WorkJobs.Once && Jobs.Of(w.Id, null).Any(j => j.Type == job.Type))?.Id, null);
    }

    /// <summary>
    /// The places in the game's job range for the works somebody has a number for.
    /// </summary>
    List<Place> PlacesFor(World world, int slot, CharacterCold cold, List<Work> works)
    {
        var at = world.Characters.Next[slot].Position;
        List<Place> places = [];
        foreach (var p in _survey.Places)
        {
            float distance = Vector3.DistanceSquared(at, p.At);
            if (distance >= ProductionSystem.JobRangeSq || !works.Exists(w => w.Id == p.Work)) continue;
            if (p.TrainsStat > 0 && cold.Stats is { } stats && stats[(StatsEnumerated)p.TrainsStat] >= p.TrainsTo - 1) continue;

            places.Add(new(p.Work, p.Site, distance, p.Rock));
        }

        return places;
    }

    /// <summary>
    /// Puts the list in place of the old one. The running job stays the running job wherever it is now. One that is no longer listed goes to the end
    /// and is taken off by the game's own command a step later, which also ends the work.
    /// </summary>
    static void Write(World world, int slot, CharacterCold cold, List<PermaJob> list, Written? written)
    {
        if (cold.Running is { Source: TaskSource.Job, Implicit: false, Job: >= 0 } run && run.Job < cold.Jobs.Count)
        {
            var job = cold.Jobs[run.Job];
            int k = list.FindIndex(j => j.Type == job.Type && j.Character == job.Character && Jobs.KeyOf(j) == Jobs.KeyOf(job));
            if (k < 0)
            {
                list.Add(job);
                k = list.Count - 1;
                world.Defer(new RemoveJob(world.Characters.IdOf(slot), k) { Tick = world.Tick + 1 });
            }

            if (k != run.Job) cold.Running = run with { Job = k };
        }

        written?.List.Clear();
        written?.List.AddRange(list);
        if (cold.Jobs.SequenceEqual(list)) return;

        cold.Jobs.Clear();
        cold.Jobs.AddRange(list);
        DecisionSystem.Request(cold);
        // A resident has a mind of their own, whose goal, such as a stroll, goes before the list until it is asked to choose afresh. The game does the
        // same when it adds a job.
        if (!IsLed(world, cold)) cold.Ai?.AskReplan();
    }

    #endregion

    #region Stock limits

    /// <summary>
    /// The base of every place that makes goods, and the goods paused there. Read from any thread, so it is never changed, only replaced.
    /// </summary>
    sealed record HoldList(Dictionary<string, int> BaseOf, HashSet<(int Base, string Item)> Paused);

    volatile HoldList _holds = new([], []);
    HoldList _nextHolds = new([], []);
    IReadOnlyList<FoundPlace>? _heldFor;

    void CountStock()
    {
        bool changed = _book.Count(_survey.Bases, _survey.Stored);
        if (changed) _all = true;
        if (!changed && ReferenceEquals(_heldFor, _survey.Places)) return;

        _heldFor = _survey.Places;
        Dictionary<string, int> homes = new(StringComparer.Ordinal);
        foreach (var place in _survey.Places)
            if (place.Makes is not null && place.Base != Survey.NoBase) homes[place.Site] = place.Base;

        _nextHolds = new(homes, [.. _book.Paused]);
    }

    public bool Holds(World world, in ProductionHoldAsk ask)
    {
        var now = _holds;
        return now.Paused.Count > 0 && now.BaseOf.TryGetValue(ask.Site, out int home) && now.Paused.Contains((home, ask.Item));
    }

    #endregion

    #region State and saves

    public void Hash(ref StateHasher hasher)
    {
        using var stream = new MemoryStream();
        Write(stream);
        hasher.Add(Rng.StableHash(Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length)));
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        _book.Write(w);
    }

    public void Read(Stream stream)
    {
        if (!_book.Read(stream)) log("the save is from a later version of this mod: its roles are kept but not used");
    }

    #endregion
}
