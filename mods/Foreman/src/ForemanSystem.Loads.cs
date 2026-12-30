using Meitou.Simulation;
using Meitou.Simulation.Ai;

namespace Foreman;

/// <summary>
/// What the base digs is processed by the load (specs/002, <see cref="Loads"/>).
/// </summary>
sealed partial class ForemanSystem
{
    /// <summary>
    /// What somebody would process if there were a load of it. For the window alone, so not saved.
    /// </summary>
    readonly Dictionary<ulong, (string Item, string Text)> _waits = [];

    /// <summary>
    /// Notes where somebody digs now, whoever gave them the job and whoever leads them.
    /// </summary>
    void NoteDigging(World world)
    {
        double now = Now(world);
        Dictionary<string, FoundPlace> digs = new(StringComparer.Ordinal);
        foreach (var place in _survey.Places)
            if (place.Digs && place.Base != Survey.NoBase) digs[place.Site] = place;

        HashSet<(int Base, string Item)> dug = [];
        var table = world.Characters;
        for (int i = 0; i < table.Count && digs.Count > 0; i++)
            if (table.Next[i].Alive && table.Cold(i) is { } c && IsOwn(world, c) && Running(world, i, c)?.Site is { } site && digs.TryGetValue(site, out var at))
                dug.Add((at.Base, at.Makes!));

        HashSet<(int Base, string Item)> known = [.. digs.Values.Select(p => (p.Base, p.Makes!))];
        foreach (var gone in _book.Dug.Keys.Where(k => !known.Contains(k)).ToList()) _book.Dug.Remove(gone);
        foreach (var one in known)
            if (dug.Contains(one) || !_book.Dug.ContainsKey(one) || _survey.Ready(world, one.Base, one.Item) == 0) _book.Dug[one] = now;
    }

    /// <summary>
    /// The places without the processors that have no load for this one yet.
    /// </summary>
    /// <param name="work">What they do now; null for nothing, a job given by hand or a break.</param>
    List<Place> WithLoads(World world, int slot, CharacterCold cold, Person person, List<Work> works, string? work, List<Place> places)
    {
        _waits.Remove(person.Id);
        Dictionary<string, FoundPlace> processors = new(StringComparer.Ordinal);
        foreach (var p in _survey.Places)
            if (p.Takes.Any(t => _book.Dug.ContainsKey((p.Base, t.Item)))) processors[p.Site] = p;

        if (!places.Exists(p => processors.ContainsKey(p.Site)))
        {
            person.Load.Clear();
            return places;
        }

        double now = Now(world);
        var job = Running(world, slot, cold);
        if (job?.Site is { } running && processors.ContainsKey(running))
        {
            person.Load.Begin(running, now);
            person.Load.Seen = now;
        }

        // Somebody who would not leave their work for it takes no load from the others.
        bool byHand = job is not null && person.Given.Contains(Jobs.KeyOf(job));
        int at = work is null || Works.All[Works.IndexOf(work)].Urgent ? int.MaxValue : works.FindIndex(w => w.Id == work);

        Dictionary<(int Base, string Item), GoodsAt> goods = [];
        List<Place> ready = [];
        string? first = null;
        foreach (var place in places.Where(p => processors.ContainsKey(p.Site)).OrderBy(p => works.FindIndex(w => w.Id == p.Work)).ThenBy(p => p.Site == person.Load.Site ? 0 : 1).ThenBy(p => p.Distance).ThenBy(p => p.Site, StringComparer.Ordinal))
        {
            if (!HasLoad(world, cold, person, processors[place.Site], goods, now, out var needs) || byHand || works.FindIndex(w => w.Id == place.Work) > at) continue;

            ready.Add(place);
            if (first is not null) continue;

            first = place.Site;
            person.Load.Begin(first, now);
            person.Load.Needs.Clear();
            foreach (var (item, count) in needs) person.Load.Needs[item] = count;
        }

        if (first is null) person.Load.Clear();
        return [.. places.Where(p => !processors.ContainsKey(p.Site)), .. ready];
    }

    /// <summary>
    /// What one look asks of goods at a base, the same for every processor there.
    /// </summary>
    readonly record struct GoodsAt(int Carried, int Pack, int Ready, bool Room);

    GoodsAt GoodsOf(World world, CharacterCold cold, int home, string item)
    {
        var (carried, pack) = _survey.PackOf(cold.Inventory, item);
        return new(carried, pack, _survey.Ready(world, home, item), _survey.StorageFor(home, item).Room);
    }

    bool HasLoad(World world, CharacterCold cold, Person person, FoundPlace place, Dictionary<(int Base, string Item), GoodsAt> goods, double now, out List<(string Item, int Count)> needs)
    {
        needs = [];
        bool begun = person.Load.Site == place.Site;
        var others = _book.People.Values.Where(p => p != person && p.Load.Claims(now)).ToList();
        if (others.Count(p => p.Load.Site == place.Site) >= place.Operators) return false;

        foreach (var (item, room) in place.Takes)
        {
            if (!_book.Dug.TryGetValue((place.Base, item), out double dug)) continue;

            if (!goods.TryGetValue((place.Base, item), out var at)) at = goods[(place.Base, item)] = GoodsOf(world, cold, place.Base, item);
            int inside = world.Machines.Find(place.Site)?.Inputs.Where(i => i.Item == item).Sum(i => i.Count + (i.Level > 0.001f ? 1 : 0)) ?? 0;
            int load = Loads.Of(at.Pack, at.Room ? int.MaxValue : room);

            // Who began earlier has the first claim, so that two never wait for each other.
            int taken = others.Where(p => (!begun || (p.Load.Began, p.Id).CompareTo((person.Load.Began, person.Id)) < 0) && BaseOf(p.Load.Site) == place.Base)
                .Sum(p => p.Load.Needs.GetValueOrDefault(item));
            int own = at.Carried + inside, free = Math.Max(at.Ready - taken, 0);
            if (!Loads.Goes(begun, own, free, at.Pack, load, now - dug))
            {
                // With somebody else at it the number would jump about and explain nothing.
                if (taken == 0) _waits.TryAdd(person.Id, (item, $"{_survey.NameOf(item)}: {own + free} of {load} for a load"));
                return false;
            }

            needs.Add((item, Loads.Need(own, load)));
        }

        _waits.Remove(person.Id);
        return true;
    }

    int BaseOf(string site) => _survey.Places.FirstOrDefault(p => p.Site == site)?.Base ?? Survey.NoBase;
}
