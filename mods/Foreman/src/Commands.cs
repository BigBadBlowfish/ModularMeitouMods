using System.Numerics;
using Meitou.Simulation;

namespace Foreman;

// What the player decides is taken while the game is paused as well; the test aids wait for the next step.

/// <summary>
/// A new role; <paramref name="CopyOf"/> a role's id, or 0 for an empty one.
/// </summary>
public sealed record MakeRole(string Name, int CopyOf = 0) : SimCommand, IPausedCommand;

public sealed record RenameRole(int Role, string Name) : SimCommand, IPausedCommand;

/// <summary>
/// Whoever has it is without a role afterwards.
/// </summary>
public sealed record DeleteRole(int Role) : SimCommand, IPausedCommand;

public sealed record SetRolePriority(int Role, string Work, int Priority) : SimCommand, IPausedCommand;

/// <summary>
/// Gives somebody a role; 0 takes it away.
/// </summary>
public sealed record GiveRole(CharacterId Who, int Role) : SimCommand, IPausedCommand;

/// <summary>
/// A priority for one person alone; null follows the role again.
/// </summary>
public sealed record SetOwnPriority(CharacterId Who, string Work, int? Priority) : SimCommand, IPausedCommand;

/// <summary>
/// Start making the goods below <paramref name="Start"/>, stop at <paramref name="Stop"/>; a stop of 0 takes the limit away.
/// </summary>
public sealed record SetLimit(string Item, int Start, int Stop) : SimCommand, IPausedCommand;

/// <summary>
/// The rocks around this one of the player's people are to be mined.
/// </summary>
public sealed record MineHere(CharacterId Who) : SimCommand, IPausedCommand;

public sealed record RemoveSpot(int Spot) : SimCommand, IPausedCommand;

/// <summary>
/// Test aid (console <c>fm-hours</c>): game hours pass for this mod alone.
/// </summary>
public sealed record PassHours(double Hours) : SimCommand;

/// <summary>
/// Test aid (console <c>fm-led</c>): the player leads this one's squad, or no longer does.
/// </summary>
public sealed record LeadSquad(CharacterId Who, bool On) : SimCommand;

/// <summary>
/// Test aid (console <c>fm-shift</c>): what Fiefdom does with the job list when a shift begins and ends.
/// </summary>
public sealed record TownShift(CharacterId Who, bool On) : SimCommand;

/// <summary>
/// Test aid (console <c>fm-build</c>): a finished building of the player's, this far from the first of their people.
/// </summary>
public sealed record BuildAt(string Record, Vector2 Offset) : SimCommand;

/// <summary>
/// Test aid (console <c>fm-store</c>): the player's storages hold this many of the goods, no more and no less.
/// </summary>
public sealed record StoreGoods(string Item, int Count) : SimCommand;

/// <summary>
/// Test aid (console <c>fm-ripe</c>): the player's crops are ripe.
/// </summary>
public sealed record RipenCrops : SimCommand;

/// <summary>
/// Test aid (console <c>fm-raze</c>): the player's first building of this name is gone.
/// </summary>
public sealed record Raze(string Name) : SimCommand;
