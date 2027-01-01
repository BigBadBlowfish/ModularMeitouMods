using Meitou.Simulation;
using Meitou.Simulation.Network;
using Meitou.Simulation.Player;

namespace CoupDeGrace;

/// <summary>
/// The player's order: the nearest able one of <see cref="Attackers"/> finishes <see cref="Victim"/>.
/// </summary>
public sealed record FinishOrder(IReadOnlyList<CharacterId> Attackers, CharacterId Victim) : OrderCommand;

/// <summary>
/// The player's order: the best medic of <see cref="Checkers"/> checks whether <see cref="Subject"/> is alive, with <see cref="All"/> everyone
/// unknown near it.
/// </summary>
public sealed record CheckOrder(IReadOnlyList<CharacterId> Checkers, CharacterId Subject, bool All) : OrderCommand;

/// <summary>
/// Test aid (console <c>coup-force</c>): every later victim resists, or none does; null rolls again.
/// </summary>
public sealed record ForceResist(bool? Resists) : SimCommand;

/// <summary>
/// Test aid (console <c>check-force</c>): every later check is right, or takes everyone for dead; null rolls again.
/// </summary>
public sealed record ForceCheck(bool? Right) : SimCommand;

/// <summary>
/// Test aid (console <c>wish-force</c>): every enemy with any chance to want to finish someone does.
/// </summary>
public sealed record ForceWish(bool Certain) : SimCommand;

/// <summary>
/// Test aid (console <c>provoke-stay</c>): the member's squad, spawned by the console, no longer patrols.
/// </summary>
public sealed record StayPut(CharacterId Member) : SimCommand;

/// <summary>
/// Test aid (console <c>provoke-hours</c>): for provoked squads so many game hours more have passed.
/// </summary>
public sealed record PassHours(double Hours) : SimCommand;

/// <summary>
/// Carries a joined player's order to finish someone to the server.
/// </summary>
sealed class FinishOrderCodec : ICommandCodec<FinishOrder>
{
    public void Write(BinaryWriter writer, FinishOrder command)
    {
        writer.Write(command.Queued);
        OrderCodec.Write(writer, command.Victim, command.Attackers);
    }

    public FinishOrder Read(BinaryReader reader, long tick)
    {
        bool queued = reader.ReadBoolean();
        var (victim, attackers) = OrderCodec.Read(reader);
        return new FinishOrder(attackers, victim) { Tick = tick, Queued = queued };
    }
}

/// <summary>
/// Carries a joined player's order to check someone to the server.
/// </summary>
sealed class CheckOrderCodec : ICommandCodec<CheckOrder>
{
    public void Write(BinaryWriter writer, CheckOrder command)
    {
        writer.Write(command.Queued);
        writer.Write(command.All);
        OrderCodec.Write(writer, command.Subject, command.Checkers);
    }

    public CheckOrder Read(BinaryReader reader, long tick)
    {
        bool queued = reader.ReadBoolean(), all = reader.ReadBoolean();
        var (subject, checkers) = OrderCodec.Read(reader);
        return new CheckOrder(checkers, subject, all) { Tick = tick, Queued = queued };
    }
}

/// <summary>
/// The target and the people of an order.
/// </summary>
static class OrderCodec
{
    const int Most = 1000;

    public static void Write(BinaryWriter writer, CharacterId target, IReadOnlyList<CharacterId> people)
    {
        Write(writer, target);
        writer.Write(people.Count);
        foreach (var id in people) Write(writer, id);
    }

    public static (CharacterId Target, CharacterId[] People) Read(BinaryReader reader)
    {
        var target = ReadId(reader);
        int count = reader.ReadInt32();
        if (count is < 0 or > Most) throw new InvalidDataException("too many characters in an order");

        var people = new CharacterId[count];
        for (int i = 0; i < count; i++) people[i] = ReadId(reader);
        return (target, people);
    }

    static void Write(BinaryWriter writer, CharacterId id)
    {
        writer.Write(id.Slot);
        writer.Write(id.Generation);
    }

    static CharacterId ReadId(BinaryReader reader) => new(reader.ReadInt32(), reader.ReadInt32());
}

/// <summary>
/// Test aid (console <c>coup-send</c>): what <see cref="ICoupDeGraceApi.Finish"/> does.
/// </summary>
public sealed record RequestFinish(CharacterId Who, CharacterId Victim) : SimCommand;
