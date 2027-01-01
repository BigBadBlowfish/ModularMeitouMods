using System.Globalization;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Game.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace CoupDeGrace;

public sealed class CoupDeGraceMod : IMod, ICoupDeGraceApi, IModDependents
{
    /// <summary>
    /// The mod's order rows: task numbers of its own, far from the 1000 other mods start at.
    /// </summary>
    internal const TaskType Row = (TaskType)47100, CheckRow = (TaskType)47101;

    WishAddends? _addends;

    /// <summary>
    /// The running world's; a new one for each world.
    /// </summary>
    CoupSystem? _system;

    public void Initialize(ModContext c)
    {
        var settings = new CoupSettings();
        var view = new VictimView();
        var addends = _addends = new WishAddends(c.Log);
        c.AddSettings(settings);
        c.AddJobType(Row, "Coup de grace");
        c.AddJobType(CheckRow, "Check status");
        c.RegisterCommand("finish", new FinishOrderCodec());
        c.RegisterCommand("check", new CheckOrderCodec());
        bool checksWork = PanelPatches.Apply(c.Harmony, view, c.Log);
        c.AddSystem("coup", _ => _system = new CoupSystem(settings, checksWork, view, addends, c.RngPurpose, c.Log), SystemAnchor.End);
        c.AddUi(new CoupMenu(view));
        AddConsoleCommands(c, view);
        c.Log("loaded");
    }

    public void AddWish(string modId, Func<World, CharacterId, CharacterId, float> addend) => _addends?.Add(modId, addend);

    public void Finish(string modId, World world, CharacterId who, CharacterId victim, Action<World, FinishResult> ended) =>
        _system?.Finish(modId, world, who, victim, ended);

    public void DependentFailed(string modId) => _addends?.Remove(modId);

    /// <summary>
    /// For testing and tuning; scenarios use them.
    /// </summary>
    static void AddConsoleCommands(ModContext c, VictimView view)
    {
        c.AddConsoleCommand("coup", "coup <c:slot.gen> [--queue]", "the selected characters are ordered to finish the character", ctx =>
        {
            if (Id(ctx.Arguments) is not { } victim) return "usage: coup <c:slot.gen> [--queue]";

            ctx.Enqueue(new FinishOrder(ctx.Selected, victim) { Tick = ctx.Tick, Queued = ctx.Arguments.Contains("--queue") });
            return "ordered";
        });
        c.AddConsoleCommand("coup-info", "coup-info <c:slot.gen>", "whether the character can be finished, its state and its chance to resist", ctx =>
        {
            if (Id(ctx.Arguments) is not { } victim) return "usage: coup-info <c:slot.gen>";
            if (view.Victim(victim) is not { CanFinish: true } v) return "cannot be finished";

            return string.Create(CultureInfo.InvariantCulture,
                $"{v.Name}: {v.State}, toughness {v.Toughness:0}, {v.SecondsLeft:0} s left, resists {v.Resist:P0}{(v.Crime ? ", a crime" : "")}");
        });
        c.AddConsoleCommand("coup-send", "coup-send <c:slot.gen> <c:slot.gen>", "test aid: the first is sent to finish the second, as by another mod; the log says how it ended", ctx =>
        {
            if (Id(ctx.Arguments) is not { } who || Id([.. ctx.Arguments.Skip(1)]) is not { } victim) return "usage: coup-send <c:slot.gen> <c:slot.gen>";

            ctx.Enqueue(new RequestFinish(who, victim) { Tick = ctx.Tick });
            return "ordered";
        });
        c.AddConsoleCommand("coup-force", "coup-force resist|die|off", "test aid: every victim resists, none does, or they roll again", ctx =>
        {
            (bool known, bool? force) = ctx.Arguments.FirstOrDefault() switch
            {
                "resist" => (true, true),
                "die" => (true, false),
                "off" => (true, (bool?)null),
                _ => (false, null),
            };
            if (!known) return "usage: coup-force resist|die|off";

            ctx.Enqueue(new ForceResist(force) { Tick = ctx.Tick });
            return "ok";
        });
        c.AddConsoleCommand("check", "check <c:slot.gen> [--queue]", "the best medic selected is ordered to check whether the character is alive",
            ctx => Check(ctx, all: false));
        c.AddConsoleCommand("check-all", "check-all <c:slot.gen> [--queue]", "the same for everyone unknown within 30 m of the character",
            ctx => Check(ctx, all: true));
        c.AddConsoleCommand("check-info", "check-info <c:slot.gen>", "what the player is told of a downed character, the real state and the best medic's chance", ctx =>
        {
            if (Id(ctx.Arguments) is not { } subject) return "usage: check-info <c:slot.gen>";
            if (view.Victim(subject) is not { Hidden: true } v) return "nothing to check";

            return string.Create(CultureInfo.InvariantCulture, $"{v.Name}: shown {Checks.Word(v.Shown)}, really {v.State}, noticed {v.Notice:P0}"
                + $"{(v.CanFinish ? ", may be finished" : "")}{(v.CanCheck ? ", may be checked" : "")}");
        });
        c.AddConsoleCommand("check-force", "check-force right|dead|off", "test aid: every check is right, or finds everyone dead, or they roll again", ctx =>
        {
            (bool known, bool? right) = ctx.Arguments.FirstOrDefault() switch
            {
                "right" => (true, true),
                "dead" => (true, false),
                "off" => (true, (bool?)null),
                _ => (false, null),
            };
            if (!known) return "usage: check-force right|dead|off";

            ctx.Enqueue(new ForceCheck(right) { Tick = ctx.Tick });
            return "ok";
        });
        c.AddConsoleCommand("wish-info", "wish-info <c:slot.gen>", "one of yours who is down: the real state and how much the enemies about want to finish them", ctx =>
        {
            if (Id(ctx.Arguments) is not { } own) return "usage: wish-info <c:slot.gen>";
            if (view.Own(own) is not { } v) return "not one of yours who is down";

            return string.Create(CultureInfo.InvariantCulture,
                $"{v.Name}: {v.State}, wish {(v.Wish is { } wish ? wish.ToString("0.00", CultureInfo.InvariantCulture) : "none")}{(v.TakenForDead ? ", taken for dead" : "")}{(v.Last ? ", the last one alive" : "")}");
        });
        c.AddConsoleCommand("provoke-info", "provoke-info <c:slot.gen>", "what the character's squad remembers of its fights with yours", ctx =>
            Id(ctx.Arguments) is not { } member ? "usage: provoke-info <c:slot.gen>" : view.Feud(member) ?? "nothing");
        c.AddConsoleCommand("provoke-who", "provoke-who", "one of a squad that remembers a fight with yours: ids are new after a load", _ =>
            view.AnyFeud() is { } any ? $"c:{any.Slot}.{any.Generation}" : "nobody");
        c.AddConsoleCommand("provoke-spawn", "provoke-spawn <x> <z> <count> <character record id> <faction>", "test aid: so many of one record in one squad, standing idle", ctx =>
        {
            var given = ctx.Arguments;
            if (given.Count < 5 || !float.TryParse(given[0], CultureInfo.InvariantCulture, out float x) || !float.TryParse(given[1], CultureInfo.InvariantCulture, out float z)
                || !int.TryParse(given[2], out int count)) return "usage: provoke-spawn <x> <z> <count> <character record id> <faction>";

            ctx.Enqueue(new DebugSpawnSquad(given[3], new Vector2(x, z), string.Join(' ', given.Skip(4)), count) { Tick = ctx.Tick });
            return "ok";
        });
        c.AddConsoleCommand("provoke-stay", "provoke-stay <c:slot.gen>", "test aid: the squad of a character from provoke-spawn stays where it is", ctx =>
        {
            if (Id(ctx.Arguments) is not { } member) return "usage: provoke-stay <c:slot.gen>";

            ctx.Enqueue(new StayPut(member) { Tick = ctx.Tick });
            return "ok";
        });
        c.AddConsoleCommand("provoke-hours", "provoke-hours <hours>", "test aid: for what squads remember, so many game hours more have passed", ctx =>
        {
            if (!double.TryParse(ctx.Arguments.FirstOrDefault(), CultureInfo.InvariantCulture, out double hours) || !(hours >= 0)) return "usage: provoke-hours <hours>";

            ctx.Enqueue(new PassHours(hours) { Tick = ctx.Tick });
            return "ok";
        });
        c.AddConsoleCommand("wish-force", "wish-force on|off", "test aid: every enemy or squad with any chance to want to finish yours does, or they roll again", ctx =>
        {
            if (ctx.Arguments.FirstOrDefault() is not ("on" or "off")) return "usage: wish-force on|off";

            ctx.Enqueue(new ForceWish(ctx.Arguments[0] == "on") { Tick = ctx.Tick });
            return "ok";
        });
    }

    static string Check(ConsoleCommandContext ctx, bool all)
    {
        if (Id(ctx.Arguments) is not { } subject) return "usage: check <c:slot.gen> [--queue]";

        ctx.Enqueue(new CheckOrder(ctx.Selected, subject, all) { Tick = ctx.Tick, Queued = ctx.Arguments.Contains("--queue") });
        return "ordered";
    }

    static CharacterId? Id(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0 || !arguments[0].StartsWith("c:", StringComparison.Ordinal)) return null;

        var parts = arguments[0][2..].Split('.');
        return parts.Length == 2 && int.TryParse(parts[0], out int slot) && int.TryParse(parts[1], out int generation)
            ? new CharacterId(slot, generation)
            : null;
    }
}

public sealed class CoupSettings
{
    [Setting("Victims can resist", Hint = "A downed character about to wake, or playing dead, may wake and fight as the strike falls.")]
    public bool VictimsResist { get; set; } = true;

    [Setting("Check the downed", Hint = "Nobody knows whether a downed enemy or neutral is alive until one of your people checks. A poor medic may be fooled.")]
    public bool CheckTheDowned { get; set; } = true;

    [Setting("Difficulty", Hint = "How easily someone alive is taken for dead. Easy: your people see more, and enemies who come to finish them see less. Hard: the other way round.")]
    public CheckDifficulty Difficulty { get; set; } = CheckDifficulty.Normal;

    [Setting("Enemies finish the downed", Hint = "Enemies who truly hate you may finish your people after a fight. Rare: 10% at worst each time someone goes down. Often: 35%. "
        + "A squad you keep attacking, or have beaten, may kill all who are down, more likely each time: 10%, 25%, 40% and on; Often: 20%, 50%, 75%. Off: neither.")]
    public EnemiesFinish EnemiesFinish { get; set; } = EnemiesFinish.Rare;
}

/// <summary>
/// The right-click menu rows.
/// </summary>
sealed class CoupMenu(VictimView view) : IUiExtension
{
    static readonly Vector4 CrimeColour = new(0.85f, 0.25f, 0.2f, 1);

    public string Id => "mmm.coupdegrace";

    public void Register(UiRegistration registration)
    {
        registration.AddCharacterMenuVerbs(Rows);
        registration.AddMenuRowOverrides(HideFirstAid);
    }

    UiMenuRowOverride? HideFirstAid(UiMenuRowContext row) =>
        row.Caption is "First Aid" or "Repairs" or "Splint Injuries" && row.Target?.Character is { } target
        && view.Victim(target.Id) is { } entry && Rules.HidesFirstAid(entry.Hidden, entry.Shown)
            ? new UiMenuRowOverride { Visible = false }
            : null;

    IEnumerable<UiMenuVerb> Rows(UiMenuContext menu)
    {
        var victim = menu.Target.Id;
        if (view.Victim(victim) is not { } entry || !view.AnyPerson(menu.Selected)) yield break;

        // Shown greyed when those selected cannot go, as the downed: a missing row would look like a fault.
        bool nobodyAble = !view.AnyAttacker(menu.Selected);

        if (entry.CanCheck)
        {
            yield return new UiMenuVerb("Check status", () => Check(all: false)) { Unavailable = nobodyAble };
            if (view.OthersUnknownNear(victim))
                yield return new UiMenuVerb("Check all nearby", () => Check(all: true)) { Unavailable = nobodyAble };
        }

        if (entry.CanFinish)
        {
            yield return new UiMenuVerb("Coup de grace",
                () => menu.Enqueue(new FinishOrder([.. menu.Selected], victim) { Tick = menu.Tick, Queued = menu.Shift }))
            {
                Colour = entry.Crime ? CrimeColour : null,
                Unavailable = nobodyAble,
            };
        }

        void Check(bool all) => menu.Enqueue(new CheckOrder([.. menu.Selected], victim, all) { Tick = menu.Tick, Queued = menu.Shift });
    }
}
