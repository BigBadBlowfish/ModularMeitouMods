using System.Runtime.CompilerServices;
using Fiefdom;
using Meitou.Modding;

namespace Foreman;

/// <summary>
/// Gives Fiefdom's towns the job "Foreman" (specs/004). The only place that names its types: it is optional, and the runtime looks for them when it
/// compiles a method that does.
/// </summary>
static class FiefdomLink
{
    const string Id = "fiefdom";

    /// <summary>
    /// Fiefdom saves it with whoever has the job, so it never changes.
    /// </summary>
    const string Kind = "mmm.foreman:worker";

    public static void Connect(ModContext c)
    {
        if (!c.HasDependency(Id) || c.Dependency<object>(Id) is not { } fiefdom) return;

        // Asked for by name: an older Fiefdom lacks the option, and code that sets it would fail there.
        if (fiefdom.GetType().Assembly.GetType("Fiefdom.FiefdomJobKind")?.GetProperty("RunsOwnJobList") is null)
        {
            c.Log("roles for a town's residents need Fiefdom 1.3.0 or later");
            return;
        }

        Register(c);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Register(ModContext c)
    {
        bool done = FiefdomApi.RegisterJobKind(new()
        {
            Id = Kind,
            DisplayName = "Foreman",
            Task = ForemanSystem.TownRow,
            TownPlaces = residents => residents,
            RunsOwnJobList = true,
        });
        c.Log(done ? "Fiefdom's residents can have roles" : "Fiefdom already knows the job Foreman");
    }
}
