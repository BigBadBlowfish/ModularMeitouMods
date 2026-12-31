using System.Text;

namespace Foreman;

sealed class Role(int id, string name)
{
    public const int NameLength = 24;

    /// <summary>
    /// Fixed, apart from the name: what a later version keeps by role stays with it.
    /// </summary>
    public int Id { get; } = id;
    public string Name { get; set; } = name;

    /// <summary>
    /// By work id. Works this version does not know are kept.
    /// </summary>
    public SortedDictionary<string, int> Priorities { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// An entry of the game's job list: its type number, and its building if it has one.
/// </summary>
readonly record struct JobKey(int Type, string? Site);

/// <summary>
/// One of the player's people, by lasting id.
/// </summary>
sealed class Person(ulong id)
{
    public ulong Id { get; } = id;

    /// <summary>
    /// 0 for none.
    /// </summary>
    public int Role { get; set; }

    /// <summary>
    /// The priorities set for this one alone.
    /// </summary>
    public SortedDictionary<string, int> Own { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether the mod keeps this one's job list now.
    /// </summary>
    public bool Managed { get; set; }

    /// <summary>
    /// Jobs the player gave since; they go first.
    /// </summary>
    public List<JobKey> Given { get; } = [];

    /// <summary>
    /// The jobs from before the mod took over the list; they come back when it lets go.
    /// </summary>
    public List<JobKey> Aside { get; } = [];

    /// <summary>
    /// The hour a town they live in last had them on shift as a Foreman worker; null for the player's own people.
    /// </summary>
    public double? InTown { get; set; }

    public Shift Shift { get; } = new();
    public Load Load { get; } = new();

    public bool WantsManaging => Role != 0 || Own.Count > 0;
    public bool IsBlank => !WantsManaging && !Managed;
}

/// <summary>
/// Start making the goods below <see cref="Start"/>, stop at <see cref="Stop"/>.
/// </summary>
readonly record struct Limit(int Start, int Stop)
{
    public const int Most = 9999;

    public static Limit Of(int start, int stop)
    {
        stop = Math.Clamp(stop, 1, Most);
        return new(Math.Clamp(start, 1, stop), stop);
    }

    /// <summary>
    /// The next number up or down for the window's buttons: by 5 to 50, by 10 to 200, by 50 to 1000, by 500 beyond.
    /// </summary>
    public static int More(int amount) => Math.Min(amount < 5 ? 5 : amount + StepAt(amount), Most);

    /// <inheritdoc cref="More"/>
    public static int Less(int amount) => amount <= 5 ? 1 : amount - StepAt(amount - 1);

    static int StepAt(int amount) => amount switch { < 50 => 5, < 200 => 10, < 1000 => 50, _ => 500 };

    /// <summary>
    /// Whether making the goods is paused; between the two numbers it stays as it was.
    /// </summary>
    public bool Pauses(int stored, bool paused) => stored >= Stop || paused && stored >= Start;
}

/// <summary>
/// A place away from any building whose rocks are to be mined.
/// </summary>
readonly record struct Spot(int Id, float X, float Y, float Z);

/// <summary>
/// Everything the player decided, and what has to be remembered for it.
/// </summary>
sealed class Book
{
    /// <summary>
    /// 2: loads. 3: a town's workers.
    /// </summary>
    const byte Version = 3;

    public List<Role> Roles { get; } = [];
    public SortedDictionary<ulong, Person> People { get; } = [];

    /// <summary>
    /// By the goods' string id.
    /// </summary>
    public SortedDictionary<string, Limit> Limits { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The goods whose making is paused, by base.
    /// </summary>
    public SortedSet<(int Base, string Item)> Paused { get; } = new(ByBase);

    public List<Spot> Spots { get; } = [];

    /// <summary>
    /// By base and goods, the hour somebody last dug it or there was none.
    /// </summary>
    public SortedDictionary<(int Base, string Item), double> Dug { get; } = new(ByBase);

    static readonly Comparer<(int Base, string Item)> ByBase = Comparer<(int Base, string Item)>.Create((a, b) =>
        a.Base != b.Base ? a.Base.CompareTo(b.Base) : string.CompareOrdinal(a.Item, b.Item));

    int _lastRole, _lastSpot;

    /// <summary>
    /// The data of a later version of the mod, written back as it was.
    /// </summary>
    byte[]? _later;

    /// <summary>
    /// The save is a later version's: nothing may be changed, or its data would be lost.
    /// </summary>
    public bool IsLater => _later is not null;

    #region Roles and people

    public Role? RoleOf(int id) => Roles.Find(r => r.Id == id);

    public Role? RoleNamed(string name) => Roles.Find(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public Role AddRole(string name)
    {
        var role = new Role(++_lastRole, NameFor(name, null));
        Roles.Add(role);
        return role;
    }

    public Role? CopyRole(int id)
    {
        if (RoleOf(id) is not { } from) return null;

        var copy = AddRole(from.Name);
        foreach (var (work, priority) in from.Priorities) copy.Priorities[work] = priority;
        return copy;
    }

    public void Rename(int id, string name)
    {
        if (RoleOf(id) is { } role && Cleaned(name).Length > 0) role.Name = NameFor(name, role);
    }

    public void DeleteRole(int id)
    {
        Roles.RemoveAll(r => r.Id == id);
        foreach (var person in People.Values)
            if (person.Role == id) person.Role = 0;
    }

    static string Cleaned(string name)
    {
        name = string.Concat(name.Where(c => !char.IsControl(c))).Trim();
        return name.Length <= Role.NameLength ? name : name[..Role.NameLength].Trim();
    }

    /// <summary>
    /// The name, with a number behind it when another role has it.
    /// </summary>
    string NameFor(string wanted, Role? self)
    {
        string name = Cleaned(wanted);
        if (name.Length == 0) name = "Role";
        if (Free(name)) return name;

        string stem = name.TrimEnd("0123456789".ToCharArray()).Trim();
        if (stem.Length == 0) stem = "Role";
        for (int n = 2; ; n++)
            if (Free($"{stem} {n}")) return $"{stem} {n}";

        bool Free(string text) => !Roles.Exists(r => r != self && r.Name.Equals(text, StringComparison.OrdinalIgnoreCase));
    }

    public Person PersonOf(ulong id) => People.TryGetValue(id, out var known) ? known : People[id] = new(id);

    /// <summary>
    /// How much the work matters to this one: 1 first to 4 last, 0 never.
    /// </summary>
    public int PriorityOf(Person person, string work) =>
        person.Own.TryGetValue(work, out int own) ? own : RoleOf(person.Role)?.Priorities.GetValueOrDefault(work) ?? Works.Never;

    public static void Set(SortedDictionary<string, int> priorities, string work, int priority)
    {
        if (priority is >= Works.Highest and <= Works.Lowest) priorities[work] = priority;
        else priorities.Remove(work);
    }

    /// <summary>
    /// Sets a priority for one person alone; null: follow the role again.
    /// </summary>
    public void SetOwn(Person person, string work, int? priority)
    {
        if (priority is { } p and >= Works.Never and <= Works.Lowest) person.Own[work] = p;
        else person.Own.Remove(work);

        // Without a role there is nothing to follow, so "never" says nothing and would keep the job list taken over for good.
        if (person.Role == 0 && person.Own.GetValueOrDefault(work) == Works.Never) person.Own.Remove(work);
    }

    /// <summary>
    /// Exceptions stay with the person when the role changes.
    /// </summary>
    public void Give(Person person, int role)
    {
        person.Role = RoleOf(role) is null ? 0 : role;
        if (person.Role != 0) return;

        foreach (string work in person.Own.Where(o => o.Value == Works.Never).Select(o => o.Key).ToList()) person.Own.Remove(work);
    }

    #endregion

    #region Stock and spots

    public void SetLimit(string item, Limit? limit)
    {
        if (limit is { } l) Limits[item] = Limit.Of(l.Start, l.Stop);
        else Limits.Remove(item);
    }

    /// <summary>
    /// Notes what is stored: which goods are paused at which base. Gives whether anything changed.
    /// </summary>
    public bool Count(IEnumerable<int> bases, Func<int, string, int> stored)
    {
        List<(int Base, string Item)> now = [];
        foreach (int home in bases)
            foreach (var (item, limit) in Limits)
                if (limit.Pauses(stored(home, item), Paused.Contains((home, item)))) now.Add((home, item));

        if (Paused.SetEquals(now)) return false;

        Paused.Clear();
        Paused.UnionWith(now);
        return true;
    }

    public Spot AddSpot(float x, float y, float z)
    {
        var spot = new Spot(++_lastSpot, x, y, z);
        Spots.Add(spot);
        return spot;
    }

    #endregion

    #region State and saves

    public void Write(BinaryWriter w)
    {
        if (_later is not null)
        {
            w.Write(_later);
            return;
        }

        w.Write(Version);
        w.Write(_lastRole);
        w.Write(_lastSpot);
        w.Write(Roles.Count);
        foreach (var role in Roles)
        {
            w.Write(role.Id);
            w.Write(role.Name);
            WritePriorities(w, role.Priorities);
        }

        w.Write(People.Count);
        foreach (var person in People.Values)
        {
            w.Write(person.Id);
            w.Write(person.Role);
            WritePriorities(w, person.Own);
            w.Write(person.Managed);
            WriteJobs(w, person.Given);
            WriteJobs(w, person.Aside);
            person.Shift.Write(w);
            person.Load.Write(w);
            w.Write(person.InTown ?? -1);
        }

        w.Write(Limits.Count);
        foreach (var (item, limit) in Limits)
        {
            w.Write(item);
            w.Write(limit.Start);
            w.Write(limit.Stop);
        }

        w.Write(Paused.Count);
        foreach (var (home, item) in Paused)
        {
            w.Write(home);
            w.Write(item);
        }

        w.Write(Spots.Count);
        foreach (var spot in Spots)
        {
            w.Write(spot.Id);
            w.Write(spot.X);
            w.Write(spot.Y);
            w.Write(spot.Z);
        }

        w.Write(Dug.Count);
        foreach (var ((home, item), hour) in Dug)
        {
            w.Write(home);
            w.Write(item);
            w.Write(hour);
        }
    }

    /// <summary>
    /// False for the data of a later version, which is kept and left alone.
    /// </summary>
    public bool Read(Stream stream)
    {
        using var all = new MemoryStream();
        stream.CopyTo(all);
        byte[] bytes = all.ToArray();
        if (bytes.Length == 0) return true;
        if (bytes[0] > Version)
        {
            _later = bytes;
            return false;
        }

        using var r = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
        byte version = r.ReadByte();
        _lastRole = r.ReadInt32();
        _lastSpot = r.ReadInt32();
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            var role = new Role(r.ReadInt32(), r.ReadString());
            ReadPriorities(r, role.Priorities);
            Roles.Add(role);
        }

        for (int left = r.ReadInt32(); left > 0; left--)
        {
            var person = PersonOf(r.ReadUInt64());
            person.Role = r.ReadInt32();
            ReadPriorities(r, person.Own);
            person.Managed = r.ReadBoolean();
            ReadJobs(r, person.Given);
            ReadJobs(r, person.Aside);
            person.Shift.Read(r);
            if (version >= 2) person.Load.Read(r);
            if (version >= 3 && r.ReadDouble() is >= 0 and var hour) person.InTown = hour;
        }

        for (int left = r.ReadInt32(); left > 0; left--) Limits[r.ReadString()] = new(r.ReadInt32(), r.ReadInt32());
        for (int left = r.ReadInt32(); left > 0; left--) Paused.Add((r.ReadInt32(), r.ReadString()));
        for (int left = r.ReadInt32(); left > 0; left--) Spots.Add(new(r.ReadInt32(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
        if (version >= 2)
            for (int left = r.ReadInt32(); left > 0; left--) Dug[(r.ReadInt32(), r.ReadString())] = r.ReadDouble();

        return true;
    }

    static void WritePriorities(BinaryWriter w, SortedDictionary<string, int> priorities)
    {
        w.Write(priorities.Count);
        foreach (var (work, priority) in priorities)
        {
            w.Write(work);
            w.Write(priority);
        }
    }

    static void ReadPriorities(BinaryReader r, SortedDictionary<string, int> priorities)
    {
        for (int left = r.ReadInt32(); left > 0; left--) priorities[r.ReadString()] = r.ReadInt32();
    }

    static void WriteJobs(BinaryWriter w, List<JobKey> jobs)
    {
        w.Write(jobs.Count);
        foreach (var job in jobs)
        {
            w.Write(job.Type);
            w.Write(job.Site ?? "");
        }
    }

    static void ReadJobs(BinaryReader r, List<JobKey> jobs)
    {
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            int type = r.ReadInt32();
            jobs.Add(new(type, r.ReadString() is { Length: > 0 } site ? site : null));
        }
    }

    #endregion
}
