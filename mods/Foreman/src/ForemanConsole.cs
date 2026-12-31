using System.Globalization;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace Foreman;

/// <summary>
/// For testing and tuning; scenarios use them.
/// </summary>
static class ForemanConsole
{
    public static void Add(ModContext c, ForemanView view)
    {
        c.AddConsoleCommand("fm-role", "fm-role new|copy|delete|rename <role> [new name]", "makes, copies, renames or deletes a role", ctx =>
        {
            var arguments = ctx.Arguments;
            if (arguments is ["new", var fresh]) return Send(ctx, new MakeRole(fresh) { Tick = ctx.Tick });
            if (arguments is not ([_, _] or ["rename", _, _])) return "usage: fm-role new|copy|delete|rename <role> [new name]";
            if (view.Now.RoleNamed(arguments[1]) is not { } role) return "no such role";

            return arguments[0] switch
            {
                "copy" => Send(ctx, new MakeRole("", role.Id) { Tick = ctx.Tick }),
                "delete" => Send(ctx, new DeleteRole(role.Id) { Tick = ctx.Tick }),
                "rename" when arguments.Count == 3 => Send(ctx, new RenameRole(role.Id, arguments[2]) { Tick = ctx.Tick }),
                _ => "usage: fm-role new|copy|delete|rename <role> [new name]",
            };
        });
        c.AddConsoleCommand("fm-give", "fm-give <character> <role>|none", "gives somebody a role or takes it away", ctx =>
        {
            if (ctx.Arguments.Count != 2) return "usage: fm-give <character> <role>|none";
            if (PersonNamed(view, ctx.Arguments[0]) is not { } person) return "nobody of yours has that name";
            if (ctx.Arguments[1] == "none") return Send(ctx, new GiveRole(person.Id, 0) { Tick = ctx.Tick });

            return view.Now.RoleNamed(ctx.Arguments[1]) is { } role ? Send(ctx, new GiveRole(person.Id, role.Id) { Tick = ctx.Tick }) : "no such role";
        });
        c.AddConsoleCommand("fm-set", "fm-set <role or character> <job> <0 to 4>|role", "sets a priority; 0 is never, role follows the role again", ctx =>
        {
            if (ctx.Arguments.Count != 3) return "usage: fm-set <role or character> <job> <0 to 4>|role";

            string work = ctx.Arguments[1];
            if (Works.IndexOf(work) < 0) return $"no such job; there are: {string.Join(", ", Works.All.Select(w => w.Id))}";

            int? priority = Number(ctx.Arguments[2], out float number) && number is >= 0 and <= 4 ? (int)number : null;
            if (priority is null && ctx.Arguments[2] != "role") return "usage: fm-set <role or character> <job> <0 to 4>|role";
            if (view.Now.RoleNamed(ctx.Arguments[0]) is { } role) return priority is { } p ? Send(ctx, new SetRolePriority(role.Id, work, p) { Tick = ctx.Tick }) : "a role follows nothing";

            return PersonNamed(view, ctx.Arguments[0]) is { } person ? Send(ctx, new SetOwnPriority(person.Id, work, priority) { Tick = ctx.Tick }) : "no such role or character";
        });
        c.AddConsoleCommand("fm-list", "fm-list [<character>]", "what they do, their priorities and their job list; alone: everybody", ctx =>
        {
            if (ctx.Arguments.Count == 0) return string.Join("; ", view.Now.People.Select(p => $"{p.Name} (c:{p.Id}), {(p.Role == 0 ? "no role" : p.RoleName)}{(p.InTown ? ", town" : "")}: {p.Doing}"));
            if (ctx.Arguments.Count != 1) return "usage: fm-list [<character>]";
            if (PersonNamed(view, ctx.Arguments[0]) is not { } person) return "nobody of yours has that name";

            string priorities = string.Join(" ", Works.All.Select((w, i) => (w.Id, Priority: person.Priorities[i], Own: person.Own[i])).Where(w => w.Priority > 0 || w.Own)
                .Select(w => $"{w.Id}={w.Priority}{(w.Own ? "*" : "")}"));
            return $"{person.Name}, {(person.Role == 0 ? "no role" : person.RoleName)}{(person.InTown ? ", town" : "")}. Now: {person.Doing}. Priorities: {priorities}. List: {view.Lists.GetValueOrDefault(person.Id, "none")}";
        });
        c.AddConsoleCommand("fm-places", "fm-places", "the buildings and rocks the mod knows, with their job", _ =>
            view.Places.Count == 0 ? "none" : string.Join("; ", view.Places));
        c.AddConsoleCommand("fm-sort", "fm-sort <job>|nobody", "the buildings that count as that job, other mods' included", ctx =>
        {
            if (ctx.Arguments.Count != 1) return "usage: fm-sort <job>|nobody";

            string start = $"{ctx.Arguments[0]}: ";
            return string.Join("; ", view.Buildings.Where(b => b.StartsWith(start, StringComparison.Ordinal)).Select(b => b[start.Length..])) is { Length: > 0 } found ? found : "none";
        });
        c.AddConsoleCommand("fm-stock", "fm-stock [<item id> <start below> <stop at>]", "how much to keep in store; a stop of 0 takes the limit away; alone: how it stands", ctx =>
        {
            if (ctx.Arguments.Count == 0)
                return view.Now.Stock.Count == 0 ? "none" : string.Join("; ", view.Now.Stock.Select(s => $"{s.Name}: {s.Stored} stored, {(s.Limit is { } l ? $"{l.Start} to {l.Stop}" : "any")}, {s.Now}"));
            if (ctx.Arguments.Count != 3 || !Number(ctx.Arguments[1], out float start) || !Number(ctx.Arguments[2], out float stop))
                return "usage: fm-stock [<item id> <start below> <stop at>]";

            return Send(ctx, new SetLimit(ctx.Arguments[0], (int)start, (int)stop) { Tick = ctx.Tick });
        });
        c.AddConsoleCommand("fm-spot", "fm-spot [here <character>|remove <number>]", "mining spots; alone: the list", ctx => ctx.Arguments switch
        {
            [] => view.Now.Spots.Count == 0 ? "none" : string.Join("; ", view.Now.Spots.Select(s => $"{s.Id}: {s.Text}")),
            ["here", var name] => PersonNamed(view, name) is { } person ? Send(ctx, new MineHere(person.Id) { Tick = ctx.Tick }) : "nobody of yours has that name",
            ["remove", var number] when Number(number, out float spot) => Send(ctx, new RemoveSpot((int)spot) { Tick = ctx.Tick }),
            _ => "usage: fm-spot [here <character>|remove <number>]",
        });
        c.AddConsoleCommand("fm-hours", "fm-hours <hours>", "test aid: game hours pass for the time people stay at a job only", ctx =>
            ctx.Arguments.Count == 1 && Number(ctx.Arguments[0], out float hours) && hours > 0 ? Send(ctx, new PassHours(hours) { Tick = ctx.Tick }) : "usage: fm-hours <hours>");
        c.AddConsoleCommand("fm-jobs", "fm-jobs c:<number>.<number>", "test aid: the job list of anybody of your faction, also of those you do not lead", ctx =>
            ctx.Arguments.Count == 1 && view.Lists.FirstOrDefault(l => $"c:{l.Key}" == ctx.Arguments[0]).Value is { } list ? list : "usage: fm-jobs c:<number>.<number>");
        c.AddConsoleCommand("fm-led", "fm-led c:<number>.<number> yes|no", "test aid: you lead this one's squad, or no longer do, as when another mod runs it", ctx =>
            ctx.Arguments is [var who, "yes" or "no"] && IdOf(who) is { } id
                ? Send(ctx, new LeadSquad(id, ctx.Arguments[1] == "yes") { Tick = ctx.Tick }) : "usage: fm-led c:<number>.<number> yes|no");
        c.AddConsoleCommand("fm-shift", "fm-shift c:<number>.<number> on|off", "test aid: a town has this one on shift as a Foreman worker, or no longer", ctx =>
            ctx.Arguments is [var who, "on" or "off"] && IdOf(who) is { } id
                ? Send(ctx, new TownShift(id, ctx.Arguments[1] == "on") { Tick = ctx.Tick }) : "usage: fm-shift c:<number>.<number> on|off");
        c.AddConsoleCommand("fm-build", "fm-build <building id> <meters east> <meters south>", "test aid: a finished building of yours, seen from the first of your people", ctx =>
            ctx.Arguments.Count == 3 && Number(ctx.Arguments[1], out float x) && Number(ctx.Arguments[2], out float z)
                ? Send(ctx, new BuildAt(ctx.Arguments[0], new Vector2(x, z) * Tuning.UnitsPerMetre) { Tick = ctx.Tick }) : "usage: fm-build <building id> <meters east> <meters south>");
        c.AddConsoleCommand("fm-ripe", "fm-ripe", "test aid: your crops are ripe", ctx => Send(ctx, new RipenCrops { Tick = ctx.Tick }));
        c.AddConsoleCommand("fm-raze", "fm-raze <building name>", "test aid: your first building of that name is gone", ctx =>
            ctx.Arguments.Count == 1 ? Send(ctx, new Raze(ctx.Arguments[0]) { Tick = ctx.Tick }) : "usage: fm-raze <building name>");
        c.AddConsoleCommand("fm-job", "fm-job <character> <job type number> <building or character>", "test aid: a job given by hand, as Shift and a click do", ctx =>
        {
            if (ctx.Arguments.Count != 3 || !Number(ctx.Arguments[1], out float type)) return "usage: fm-job <character> <job type number> <building or character>";
            if (PersonNamed(view, ctx.Arguments[0]) is not { } person) return "nobody of yours has that name";
            if (view.Sites.TryGetValue(ctx.Arguments[2], out string? site)) return Send(ctx, new AddJob([person.Id], (TaskType)type, site) { Tick = ctx.Tick });

            return PersonNamed(view, ctx.Arguments[2]) is { } target ? Send(ctx, new AddOrderJob([person.Id], (TaskType)type, target.Id) { Tick = ctx.Tick }) : "no such building or character";
        });
        c.AddConsoleCommand("fm-store", "fm-store <item id> <number>", "test aid: your storages hold this many of the goods, no more and no less", ctx =>
            ctx.Arguments.Count == 2 && Number(ctx.Arguments[1], out float count) && count >= 0 ? Send(ctx, new StoreGoods(ctx.Arguments[0], (int)count) { Tick = ctx.Tick }) : "usage: fm-store <item id> <number>");
    }

    static string Send(ConsoleCommandContext ctx, SimCommand command)
    {
        ctx.Enqueue(command);
        return "ok";
    }

    /// <summary>
    /// By name, or by the id the game's own commands show.
    /// </summary>
    static PersonLine? PersonNamed(ForemanView view, string name) =>
        view.Now.People.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || $"c:{p.Id}" == name);

    static CharacterId? IdOf(string text) =>
        text.StartsWith("c:", StringComparison.Ordinal) && text[2..].Split('.') is [var slot, var generation] && int.TryParse(slot, out int s) && int.TryParse(generation, out int g)
            ? new(s, g) : null;

    static bool Number(string text, out float value) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
}
