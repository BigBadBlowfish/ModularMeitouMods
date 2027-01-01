using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace CoupDeGrace;

/// <summary>
/// Errands other mods ask for (specs/005). They get the same order as everyone; this part only tells the mod how it ended.
/// </summary>
sealed partial class CoupSystem
{
    sealed class Request(string mod, CharacterId who, CharacterId victim, OrderEntry order, Action<World, FinishResult> ended)
    {
        public readonly string Mod = mod;
        public readonly CharacterId Who = who, Victim = victim;
        public readonly OrderEntry Order = order;
        public readonly Action<World, FinishResult> Ended = ended;
        /// <summary>Stays so unless the check or the strike says otherwise.</summary>
        public FinishResult Result = FinishResult.Stopped;
    }

    /// <summary>
    /// Not saved: the mod asks again.
    /// </summary>
    readonly List<Request> _requests = [];

    public void Finish(string modId, World world, CharacterId who, CharacterId victim, Action<World, FinishResult> ended)
    {
        var request = new Request(modId, who, victim, new OrderEntry(CoupDeGraceMod.Row, this) { Target = victim }, ended);
        _requests.Add(request);
        if (world.Characters.TryResolveNext(who, out int slot)) PlayerOrders.Give(world, slot, request.Order, queued: false, show: false);
    }

    bool IsRequested(CharacterId who, CharacterId victim) => _requests.Exists(r => r.Who == who && r.Victim == victim);

    void Note(Act act, FinishResult result)
    {
        if (_requests.Find(r => r.Order == act.Order) is { } request) request.Result = result;
    }

    /// <summary>
    /// Tells the mods of the errands that are over: done, or their order is gone from the queue.
    /// </summary>
    void EndRequests(World world)
    {
        foreach (var request in _requests.ToList())
        {
            bool goesOn = _acts.Exists(a => a.Order == request.Order)
                || world.Characters.TryResolveNext(request.Who, out int slot) && world.Characters.Cold(slot)!.OrderQueue.Front == request.Order;
            if (goesOn) continue;

            _requests.Remove(request);
            log($"the errand {request.Mod} asked for ended: {request.Result}");
            try
            {
                request.Ended(world, request.Result);
            }
            catch (Exception e)
            {
                log($"{request.Mod} failed as it was told how its errand ended: {e}");
            }
        }
    }
}
