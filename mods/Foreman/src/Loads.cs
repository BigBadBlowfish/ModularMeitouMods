namespace Foreman;

/// <summary>
/// Whether somebody goes to process what the base digs (specs/002): not for a single stone, but once a load of it is ready.
/// </summary>
static class Loads
{
    /// <summary>
    /// Raw stone does not stack: without a backpack two fill the pack, and two are not worth the way.
    /// </summary>
    public const int Least = 5;

    /// <summary>
    /// Nobody has dug for this long, so what lies there is processed however little it is.
    /// </summary>
    public const double IdleHours = 3;

    /// <param name="pack">How many somebody can carry.</param>
    /// <param name="most">With no storage the processor itself has to take the load, so it is never more than fits in there.</param>
    public static int Of(int pack, int most) => Math.Max(Math.Min(Math.Max(pack, Least), most), 1);

    /// <summary>
    /// Whether to begin, or once begun to go on.
    /// </summary>
    /// <param name="own">What this one carries and what is in the processor.</param>
    /// <param name="free">What lies in the storages and mines and is nobody else's load.</param>
    /// <param name="load">From <see cref="Of"/>.</param>
    /// <param name="idle">Hours since somebody dug the last of it.</param>
    public static bool Goes(bool begun, int own, int free, int pack, int load, double idle)
    {
        if (own + free <= 0) return false;
        if (idle >= IdleHours || own + free >= load) return true;

        return begun && (own > 0 || free >= Math.Min(Math.Max(pack, 1), load));
    }

    /// <summary>
    /// What of the storages and mines is still to be fetched for the load.
    /// </summary>
    public static int Need(int own, int load) => Math.Max(load - own, 0);
}

/// <summary>
/// The load somebody is at.
/// </summary>
sealed class Load
{
    /// <summary>
    /// A claim on goods and on a place at the processor lapses after this long without working there: 10 seconds at normal speed.
    /// </summary>
    const double ClaimHours = 0.1;

    /// <summary>
    /// The processor; empty for none.
    /// </summary>
    public string Site { get; private set; } = "";
    public double Began { get; private set; }

    /// <summary>
    /// When this one last worked there, or began.
    /// </summary>
    public double Seen { get; set; }

    /// <summary>
    /// By goods, what they still have to fetch.
    /// </summary>
    public SortedDictionary<string, int> Needs { get; } = new(StringComparer.Ordinal);

    public void Begin(string site, double now)
    {
        if (site == Site) return;

        Clear();
        (Site, Began, Seen) = (site, now, now);
    }

    public bool Claims(double now) => Site.Length > 0 && now - Seen < ClaimHours;

    public void Clear()
    {
        (Site, Began, Seen) = ("", 0, 0);
        Needs.Clear();
    }

    public void Write(BinaryWriter w)
    {
        w.Write(Site);
        w.Write(Began);
        w.Write(Seen);
        w.Write(Needs.Count);
        foreach (var (item, count) in Needs)
        {
            w.Write(item);
            w.Write(count);
        }
    }

    public void Read(BinaryReader r)
    {
        (Site, Began, Seen) = (r.ReadString(), r.ReadDouble(), r.ReadDouble());
        for (int left = r.ReadInt32(); left > 0; left--) Needs[r.ReadString()] = r.ReadInt32();
    }
}
