using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;

namespace Foreman;

/// <summary>
/// The window: priorities by role, everybody with their role, and how much of what to keep in store.
/// </summary>
sealed class ForemanWindow(ForemanView view, NameBox naming, Func<long> tick)
{
    enum Tab
    {
        Roles,
        People,
        Stock,
    }

    public const string Id = "foreman";

    const float Row = 26, TabHeight = 34, SkillAt = 210, RolesAt = 316, RoleWidth = 84, CellWidth = 30, CellHeight = 20;
    const int RolesShown = 5;

    /// <summary>
    /// Transparent: a right click reaches only picture buttons, and the number is drawn over it.
    /// </summary>
    public const string Blank = "blank.png";

    static readonly Vector4 Muted = new(0.66f, 0.60f, 0.50f, 1), Cell = new(0, 0, 0, 0.45f), Frame = new(0.45f, 0.65f, 0.85f, 1);
    static readonly Vector4[] Numbers = [Muted, new(0.50f, 0.78f, 0.42f, 1), new(0.88f, 0.74f, 0.32f, 1), new(0.86f, 0.52f, 0.28f, 1), new(0.68f, 0.63f, 0.55f, 1)];

    public static MeitouPanelOptions Options { get; } = new("Job priorities", Width: 780, Height: 660);

    Tab _tab;
    bool _allWork;
    int _firstRole, _role;
    CharacterId? _person;

    public void Draw(MeitouHudContext context, IMeitouCanvas ui, UiRect rect)
    {
        float unit = ui.Scale;
        var data = view.Now;
        rect = new(rect.X + 8 * unit, rect.Y + 4 * unit, rect.Width - 16 * unit, rect.Height - 8 * unit);
        float x = rect.X;
        foreach (var tab in Enum.GetValues<Tab>())
        {
            if (ui.Button($"tab-{tab}", new(x, rect.Y, 76 * unit, 26 * unit), tab.ToString(), selected: _tab == tab)) _tab = tab;
            x += 82 * unit;
        }

        float top = TabHeight * unit;
        if (naming.Asking)
        {
            naming.Draw(ui, new(rect.X, rect.Y + top, rect.Width, 32 * unit));
            top += 40 * unit;
        }

        var body = rect with { Y = rect.Y + top, Height = rect.Height - top };
        if (data.ReadOnly)
        {
            ui.Text("This save is from a later version of the mod, which it needs again.", body.X, body.Y + 8 * unit);
            return;
        }

        switch (_tab)
        {
            case Tab.Roles:
                DrawRoles(context, ui, rect, body, data);
                break;
            case Tab.People:
                DrawPeople(context, ui, body, data);
                break;
            default:
                DrawStock(context, ui, body, data);
                break;
        }
    }

    #region Roles

    void DrawRoles(MeitouHudContext context, IMeitouCanvas ui, UiRect rect, UiRect body, ForemanData data)
    {
        float unit = ui.Scale;
        float right = rect.X + rect.Width;
        if (ui.Button("all-work", new(right - 120 * unit, rect.Y, 120 * unit, 26 * unit), _allWork ? "Hide unused" : "Show all jobs", tooltip: "Jobs your base has no building or rock for"))
            _allWork = !_allWork;
        if (ui.Button("new-role", new(right - 212 * unit, rect.Y, 86 * unit, 26 * unit), "New role")) naming.Ask("Name of the new role", "", name => context.Enqueue(new MakeRole(name) { Tick = tick() }));
        if (data.Roles.Count == 0)
        {
            ui.Text("Make a role, such as Farmer or Smith, and say what matters to it.", body.X, body.Y + 8 * unit);
            ui.Text("Then give it to people in the People tab. Whoever has no role keeps their own job list.", body.X, body.Y + 28 * unit, colour: Muted);
            return;
        }

        _firstRole = Math.Clamp(_firstRole, 0, Math.Max(0, data.Roles.Count - RolesShown));
        if (data.Roles.Count > RolesShown)
        {
            if (ui.Button("roles-left", new(body.X + (RolesAt - 62) * unit, body.Y, 26 * unit, 22 * unit), "<", disabled: _firstRole == 0)) _firstRole--;
            if (ui.Button("roles-right", new(body.X + (RolesAt - 34) * unit, body.Y, 26 * unit, 22 * unit), ">", disabled: _firstRole >= data.Roles.Count - RolesShown)) _firstRole++;
        }

        var shown = data.Roles.Skip(_firstRole).Take(RolesShown).ToList();
        for (int i = 0; i < shown.Count; i++)
        {
            var role = shown[i];
            var at = new UiRect(body.X + (RolesAt + i * RoleWidth) * unit, body.Y, (RoleWidth - 4) * unit, 22 * unit);
            if (ui.Button($"role-{role.Id}", at, ui.FitText(role.Name, at.Width - 10 * unit), selected: _role == role.Id, tooltip: $"{role.Name}: {People(role.People)}. Click to rename, copy or delete it."))
                _role = _role == role.Id ? 0 : role.Id;
        }

        const float Footer = 34;
        List<int> works = [.. Enumerable.Range(0, Works.All.Count).Where(w => _allWork || data.Here[w] || data.Roles.Any(r => r.Priorities[w] > 0))];
        var list = body with { Y = body.Y + 26 * unit, Height = body.Height - (26 + Footer) * unit };
        float scrolled = ui.BeginScrollWell("works", list, works.Count * Row * unit);
        for (int n = 0; n < works.Count; n++)
        {
            var row = new UiRect(list.X, list.Y + n * Row * unit - scrolled, list.Width - 16 * unit, Row * unit);
            if (!Shows(list, row)) continue;

            var work = Works.All[works[n]];
            ui.Text(work.Name, row.X + 6 * unit, row.Y + 6 * unit);
            ui.Text(SkillOf(work), row.X + SkillAt * unit, row.Y + 7 * unit, 11, Muted);
            for (int i = 0; i < shown.Count; i++)
            {
                int now = shown[i].Priorities[works[n]];
                var click = DrawNumber(ui, $"p-{shown[i].Id}-{work.Id}", CellIn(ui, row, RolesAt + i * RoleWidth + (RoleWidth - 4 - CellWidth) / 2), now, own: false);
                if (click != MeitouClick.None) context.Enqueue(new SetRolePriority(shown[i].Id, work.Id, Works.Step(now, click == MeitouClick.Left)) { Tick = tick() });
            }

            ui.Rule(row.X, row.Y + row.Height - 1, row.Width, soft: true);
        }

        ui.EndScrollWell();
        DrawRoleFooter(context, ui, new(body.X, body.Y + body.Height - (Footer - 8) * unit, body.Width, 26 * unit), data);
    }

    void DrawRoleFooter(MeitouHudContext context, IMeitouCanvas ui, UiRect at, ForemanData data)
    {
        float unit = ui.Scale;
        if (data.Roles.FirstOrDefault(r => r.Id == _role) is not { } role)
        {
            ui.Text("1 is done first, 4 last, empty never. Click raises, right click lowers. Click a role's name to rename, copy or delete it.", at.X, at.Y + 6 * unit, 11, Muted);
            return;
        }

        ui.Text(ui.FitText($"{role.Name}, {People(role.People)}", at.Width - 300 * unit, 13), at.X, at.Y + 5 * unit, 13);
        float x = at.X + at.Width - 282 * unit;
        if (ui.Button("rename", new(x, at.Y, 90 * unit, at.Height), "Rename")) naming.Ask($"New name for {role.Name}", role.Name, name => context.Enqueue(new RenameRole(role.Id, name) { Tick = tick() }));
        if (ui.Button("copy", new(x + 96 * unit, at.Y, 90 * unit, at.Height), "Copy")) context.Enqueue(new MakeRole("", role.Id) { Tick = tick() });
        if (ui.Button("delete", new(x + 192 * unit, at.Y, 90 * unit, at.Height), "Delete", danger: true, tooltip: "Whoever has it gets their old job list back")) context.Enqueue(new DeleteRole(role.Id) { Tick = tick() });
    }

    static string People(int count) => count switch { 0 => "nobody has it", 1 => "1 person", _ => $"{count} people" };

    static string SkillOf(Work work) => work.Id == "train" ? "the dummy's" : work.Skill;

    #endregion

    #region People

    void DrawPeople(MeitouHudContext context, IMeitouCanvas ui, UiRect body, ForemanData data)
    {
        float unit = ui.Scale;
        if (data.People.Count == 0)
        {
            ui.Text("Nobody of yours is here.", body.X, body.Y + 8 * unit);
            return;
        }

        _person ??= context.Lead?.Id;
        var picked = data.People.FirstOrDefault(p => p.Id == _person) ?? data.People[0];
        var list = body with { Height = MathF.Min(body.Height * 0.45f, data.People.Count * Row * unit + 2) };
        float scrolled = ui.BeginScrollWell("people", list, data.People.Count * Row * unit);
        for (int n = 0; n < data.People.Count; n++)
        {
            var row = new UiRect(list.X, list.Y + n * Row * unit - scrolled, list.Width - 16 * unit, Row * unit);
            if (Shows(list, row)) DrawPerson(context, ui, row, data, data.People[n], data.People[n].Id == picked.Id);
        }

        ui.EndScrollWell();

        var below = body with { Y = list.Y + list.Height + 8 * unit, Height = body.Height - list.Height - 8 * unit };
        float width = ui.Text(picked.Name, below.X, below.Y, 15);
        string role = picked.Role == 0 ? "no role" : picked.RoleName;
        ui.Text(picked.Exceptions switch { 0 => role, 1 => $"{role}, 1 exception", var e => $"{role}, {e} exceptions" }, below.X + ui.MeasureText(picked.Name, 15) + 12 * unit, below.Y + 3 * unit, 11, Muted);
        ui.Text("A blue frame: set for this one alone.", below.X + below.Width - 300 * unit, below.Y + 3 * unit, 11, Muted);
        DrawPriorities(context, ui, below with { Y = below.Y + 24 * unit, Height = below.Height - 24 * unit }, data, picked);
    }

    /// <summary>
    /// A click on the role takes the next one, a right click the one before.
    /// </summary>
    void DrawPerson(MeitouHudContext context, IMeitouCanvas ui, UiRect row, ForemanData data, PersonLine person, bool picked)
    {
        float unit = ui.Scale;
        if (picked) ui.Fill(row, new(1, 1, 1, 0.06f));
        if (ui.ImageButton($"pick-{person.Id}", row with { Width = 170 * unit }, Blank) == MeitouClick.Left) _person = person.Id;
        ui.Text(ui.FitText(person.Name, (person.InTown ? 126 : 160) * unit), row.X + 6 * unit, row.Y + 6 * unit);
        if (person.InTown) ui.Text("town", row.X + 138 * unit, row.Y + 7 * unit, 11, Muted);

        var box = new UiRect(row.X + 176 * unit, row.Y + 2 * unit, 130 * unit, row.Height - 4 * unit);
        ui.Fill(box, Cell, 3, Muted);
        var click = ui.ImageButton($"role-of-{person.Id}", box, Blank, disabled: data.Roles.Count == 0, tooltip: "Click for the next role, right click for the one before");
        ui.Text(ui.FitText(person.Role == 0 ? "No role" : person.RoleName, box.Width - 16 * unit), box.X + 8 * unit, box.Y + 4 * unit, colour: person.Role == 0 ? Muted : null);
        if (click != MeitouClick.None)
        {
            int[] roles = [0, .. data.Roles.Select(r => r.Id)];
            int next = Math.Max(Array.IndexOf(roles, person.Role), 0) + (click == MeitouClick.Left ? 1 : roles.Length - 1);
            _person = person.Id;
            context.Enqueue(new GiveRole(person.Id, roles[next % roles.Length]) { Tick = tick() });
        }

        var doing = new UiRect(box.X + box.Width + 12 * unit, row.Y, row.X + row.Width - box.X - box.Width - 14 * unit, row.Height);
        ui.Text(ui.FitText(person.Doing, doing.Width, 11), doing.X, doing.Y + 7 * unit, 11, Muted);
        ui.Tooltip(doing, person.Doing);
        ui.Rule(row.X, row.Y + row.Height - 1, row.Width, soft: true);
    }

    void DrawPriorities(MeitouHudContext context, IMeitouCanvas ui, UiRect list, ForemanData data, PersonLine person)
    {
        float unit = ui.Scale;
        List<int> works = [.. Enumerable.Range(0, Works.All.Count).Where(w => data.Here[w] || person.Priorities[w] > 0 || person.Own[w])];
        float scrolled = ui.BeginScrollWell("priorities", list, works.Count * Row * unit);
        for (int n = 0; n < works.Count; n++)
        {
            var row = new UiRect(list.X, list.Y + n * Row * unit - scrolled, list.Width - 16 * unit, Row * unit);
            if (!Shows(list, row)) continue;

            int w = works[n];
            var work = Works.All[w];
            ui.Text(work.Name, row.X + 6 * unit, row.Y + 6 * unit);
            string skill = person.Skills[w] < 0 ? SkillOf(work) : $"{work.Skill} {person.Skills[w]}";
            ui.Text(skill, row.X + 320 * unit, row.Y + 7 * unit, 11, Muted);
            var click = DrawNumber(ui, $"own-{work.Id}", CellIn(ui, row, 480), person.Priorities[w], person.Own[w]);
            if (click != MeitouClick.None) context.Enqueue(new SetOwnPriority(person.Id, work.Id, Works.Step(person.Priorities[w], click == MeitouClick.Left)) { Tick = tick() });
            if (person.Own[w] && ui.Button($"follow-{work.Id}", new(row.X + 530 * unit, row.Y + 3 * unit, 130 * unit, 20 * unit), person.Role == 0 ? "Clear" : "Follow the role"))
                context.Enqueue(new SetOwnPriority(person.Id, work.Id, null) { Tick = tick() });

            ui.Rule(row.X, row.Y + row.Height - 1, row.Width, soft: true);
        }

        ui.EndScrollWell();
    }

    #endregion

    #region Stock

    void DrawStock(MeitouHudContext context, IMeitouCanvas ui, UiRect body, ForemanData data)
    {
        const float StoredAt = 200, StartAt = 290, StopAt = 420, NowAt = 560, SpotsHeight = 150;
        float unit = ui.Scale;
        foreach (var (title, at) in new[] { ("Goods", 6f), ("Stored", StoredAt), ("Start below", StartAt), ("Stop at", StopAt), ("Now", NowAt) }) ui.Text(title, body.X + at * unit, body.Y + 2 * unit, 11, Muted);

        var list = body with { Y = body.Y + 20 * unit, Height = body.Height - (20 + SpotsHeight) * unit };
        float scrolled = ui.BeginScrollWell("stock", list, data.Stock.Count * Row * unit);
        if (data.Stock.Count == 0) ui.Text("Nothing at your bases makes goods yet.", list.X + 6 * unit, list.Y + 6 * unit, colour: Muted);
        for (int n = 0; n < data.Stock.Count; n++)
        {
            var row = new UiRect(list.X, list.Y + n * Row * unit - scrolled, list.Width - 16 * unit, Row * unit);
            if (!Shows(list, row)) continue;

            var line = data.Stock[n];
            ui.Text(ui.FitText(line.Name, (StoredAt - 14) * unit), row.X + 6 * unit, row.Y + 6 * unit);
            ui.Text(line.Stored, row.X + StoredAt * unit, row.Y + 6 * unit);
            if (line.Limit is { } limit)
            {
                if (DrawAmount(ui, $"start-{line.Item}", row, StartAt, limit.Start) is { } start) context.Enqueue(new SetLimit(line.Item, start, Math.Max(limit.Stop, start)) { Tick = tick() });
                if (DrawAmount(ui, $"stop-{line.Item}", row, StopAt, limit.Stop) is { } stop) context.Enqueue(new SetLimit(line.Item, Math.Min(limit.Start, stop), stop) { Tick = tick() });
                ui.Text(ui.FitText(line.Now, row.X + row.Width - row.X - (NowAt + 30) * unit, 11), row.X + NowAt * unit, row.Y + 7 * unit, 11, Muted);
                if (ui.Button($"clear-{line.Item}", new(row.X + row.Width - 24 * unit, row.Y + 3 * unit, 22 * unit, 20 * unit), "x", tooltip: "No limit")) context.Enqueue(new SetLimit(line.Item, 0, 0) { Tick = tick() });
            }
            else
            {
                if (ui.Button($"limit-{line.Item}", new(row.X + StartAt * unit, row.Y + 3 * unit, 110 * unit, 20 * unit), "Set a limit")) context.Enqueue(new SetLimit(line.Item, 50, 100) { Tick = tick() });
                ui.Text(line.Now, row.X + NowAt * unit, row.Y + 7 * unit, 11, Muted);
            }

            ui.Rule(row.X, row.Y + row.Height - 1, row.Width, soft: true);
        }

        ui.EndScrollWell();
        DrawSpots(context, ui, body with { Y = list.Y + list.Height + 8 * unit, Height = (SpotsHeight - 8) * unit }, data);
    }

    void DrawSpots(MeitouHudContext context, IMeitouCanvas ui, UiRect at, ForemanData data)
    {
        float unit = ui.Scale;
        ui.Text("Mining spots", at.X, at.Y, 15);
        var lead = data.People.FirstOrDefault(p => p.Id == context.Lead?.Id);
        if (ui.Button("mine-here", new(at.X + 110 * unit, at.Y - 2 * unit, 100 * unit, 24 * unit), "Mine here", disabled: lead is null) && lead is not null) context.Enqueue(new MineHere(lead.Id) { Tick = tick() });
        ui.Text(lead is null ? "Select one of yours who stands at the rocks." : $"The rocks within 50 m of {lead.Name}", at.X + 222 * unit, at.Y + 4 * unit, 11, Muted);

        var list = at with { Y = at.Y + 28 * unit, Height = at.Height - 28 * unit };
        float scrolled = ui.BeginScrollWell("spots", list, data.Spots.Count * Row * unit);
        for (int n = 0; n < data.Spots.Count; n++)
        {
            var row = new UiRect(list.X, list.Y + n * Row * unit - scrolled, list.Width - 16 * unit, Row * unit);
            if (!Shows(list, row)) continue;

            ui.Text($"{n + 1}. {data.Spots[n].Text}", row.X + 6 * unit, row.Y + 6 * unit);
            if (ui.Button($"spot-{data.Spots[n].Id}", new(row.X + row.Width - 80 * unit, row.Y + 3 * unit, 78 * unit, 20 * unit), "Remove")) context.Enqueue(new RemoveSpot(data.Spots[n].Id) { Tick = tick() });
        }

        ui.EndScrollWell();
    }

    /// <summary>
    /// A number between two buttons; gives the new one after a click.
    /// </summary>
    static int? DrawAmount(IMeitouCanvas ui, string id, UiRect row, float at, int amount)
    {
        float unit = ui.Scale;
        float x = row.X + at * unit, y = row.Y + 3 * unit;
        int down = Limit.Less(amount), up = Limit.More(amount);
        bool less = ui.Button($"{id}-less", new(x, y, 22 * unit, 20 * unit), "-", disabled: down == amount);
        ui.Fill(new(x + 25 * unit, y, 50 * unit, 20 * unit), Cell, 3);
        string text = amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ui.Text(text, x + 50 * unit - ui.MeasureText(text) / 2, y + 4 * unit);
        bool more = ui.Button($"{id}-more", new(x + 78 * unit, y, 22 * unit, 20 * unit), "+", disabled: up == amount);
        return less ? down : more ? up : null;
    }

    #endregion

    static bool Shows(UiRect list, UiRect row) => row.Y + row.Height >= list.Y && row.Y <= list.Y + list.Height;

    static UiRect CellIn(IMeitouCanvas ui, UiRect row, float at) => new(row.X + at * ui.Scale, row.Y + (Row - CellHeight) / 2 * ui.Scale, CellWidth * ui.Scale, CellHeight * ui.Scale);

    static MeitouClick DrawNumber(IMeitouCanvas ui, string id, UiRect cell, int priority, bool own)
    {
        ui.Fill(cell, Cell, 3, own ? Frame : null);
        var click = ui.ImageButton(id, cell, Blank, tooltip: "Click raises, right click lowers");
        if (priority == Works.Never) return click;

        string text = priority.ToString(System.Globalization.CultureInfo.InvariantCulture);
        ui.Text(text, cell.X + (cell.Width - ui.MeasureText(text, 13)) / 2, cell.Y + 3 * ui.Scale, 13, Numbers[priority]);
        return click;
    }
}
