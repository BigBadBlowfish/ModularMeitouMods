namespace Foreman;

/// <summary>
/// The work somebody is at, since when, and what they did before: who works on and who may be called away, and whose turn it is among works with the
/// same number. Hours are game hours.
/// </summary>
sealed class Shift
{
    /// <summary>
    /// Works with the same number change over after this long: five minutes at normal speed. A better number may call people away sooner.
    /// </summary>
    public const double TurnHours = 2.7;

    readonly SortedDictionary<string, double> _lastAt = new(StringComparer.Ordinal);

    /// <summary>
    /// The work id; empty for none yet.
    /// </summary>
    public string Work { get; private set; } = "";
    public double Since { get; private set; }

    /// <summary>
    /// The turn is over: the next work with the same number may take over until the next look.
    /// </summary>
    public bool Over { get; private set; }

    /// <summary>
    /// When this one last left the work: the longest ago comes first, and a work never done before all.
    /// </summary>
    public double LeftAt(string work) => _lastAt.GetValueOrDefault(work, double.NegativeInfinity);

    /// <summary>
    /// Notes what this one does now; null while at none of the role's works (an order, a meal, a fight, or nothing to do). Urgent work is a break, not
    /// a change of work.
    /// </summary>
    public void See(string? work, bool urgent, double now, double stickHours)
    {
        if (work is null || urgent) return;

        if (work != Work)
        {
            if (Work.Length > 0) _lastAt[Work] = now;
            Work = work;
            Since = now;
            Over = false;
        }
        else if (Over)
        {
            // Nothing else could take over at the change: another spell of the same.
            Since = now;
            Over = false;
        }
        else if (now - Since >= Math.Max(stickHours, TurnHours))
        {
            _lastAt[Work] = now;
            Over = true;
        }
    }

    /// <summary>
    /// Whether the work goes before all but the urgent ones.
    /// </summary>
    public bool Holds(string work, double now, double stickHours) => work == Work && !Over && now - Since < stickHours;

    /// <summary>
    /// Whether it is still this work's turn among those with its number.
    /// </summary>
    public bool HasTurn(string work) => work == Work && !Over;

    public void Clear()
    {
        _lastAt.Clear();
        (Work, Since, Over) = ("", 0, false);
    }

    public void Write(BinaryWriter w)
    {
        w.Write(Work);
        w.Write(Since);
        w.Write(Over);
        w.Write(_lastAt.Count);
        foreach (var (work, at) in _lastAt)
        {
            w.Write(work);
            w.Write(at);
        }
    }

    public void Read(BinaryReader r)
    {
        Work = r.ReadString();
        Since = r.ReadDouble();
        Over = r.ReadBoolean();
        for (int left = r.ReadInt32(); left > 0; left--) _lastAt[r.ReadString()] = r.ReadDouble();
    }
}

/// <summary>
/// A building or rock somebody could work at.
/// </summary>
readonly record struct Place(string Work, string Site, float Distance, bool Rock);

static class Planner
{
    /// <summary>
    /// The works in the order of the job list. The one place that answers whether somebody may do a work now: hours of the day would be asked here.
    /// </summary>
    /// <param name="person">Tells people apart: with several new works of the same number, everybody begins at another one.</param>
    public static List<Work> Order(Func<string, int> priority, Shift shift, double now, double stickHours, ulong person = 0) =>
    [
        .. Works.All
            .Select(work => (work, number: priority(work.Id)))
            .Where(w => w.number != Works.Never)
            .GroupBy(w => (tier: w.work.Urgent ? 0 : shift.Holds(w.work.Id, now, stickHours) ? 1 : 2, w.number, turn: shift.HasTurn(w.work.Id) ? 0 : 1, left: shift.LeftAt(w.work.Id)))
            .OrderBy(g => g.Key)
            .SelectMany(g => g.Key.tier == 0 ? g : g.Skip((int)(person % (ulong)g.Count())).Concat(g.Take((int)(person % (ulong)g.Count()))))
            .Select(w => w.work),
    ];

    /// <summary>
    /// The places of one work, best first: where they are, then what is built, then the nearest.
    /// </summary>
    public static IEnumerable<Place> Choose(IEnumerable<Place> places, string? current) => places
        .OrderBy(p => p.Site == current ? 0 : 1)
        .ThenBy(p => p.Rock ? 1 : 0)
        .ThenBy(p => p.Distance)
        .ThenBy(p => p.Site, StringComparer.Ordinal);
}
