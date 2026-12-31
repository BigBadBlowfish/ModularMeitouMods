using Meitou.Modding;
using Meitou.Simulation;

namespace Foreman;

public sealed class ForemanMod : IMod
{
    public void Initialize(ModContext c)
    {
        var settings = new ForemanSettings();
        var view = new ForemanView();
        c.AddSettings(settings);
        // Also without Fiefdom, or a save would lose it from the job lists.
        c.AddJobType(ForemanSystem.TownRow, "Foreman");
        c.AddSystem("foreman", b => new ForemanSystem(settings, view, b.Data, c.Log), SystemAnchor.End);
        AddWindow(c, view);
        ForemanConsole.Add(c, view);
        FiefdomLink.Connect(c);
        c.Log("loaded");
    }

    static void AddWindow(ModContext c, ForemanView view)
    {
        var naming = new NameBox(() => c.Interface.IsWindowOpen(ForemanWindow.Id), () => c.Interface.OpenWindow(ForemanWindow.Id));
        var window = new ForemanWindow(view, naming, () => c.Tick);
        c.AddUi(naming);
        // Never opened. The game gives the X of the first panel of all mods the same number as the Squads tab's Add Squad button: a click on the X added a
        // squad, too, or did nothing (0.52.0 to 0.60.0). Any later panel has a number of its own.
        c.MeitouUi.AddPanel("first", new("", 1, 1), static (_, _, _) => { });
        c.MeitouUi.AddPanel(ForemanWindow.Id, ForemanWindow.Options, window.Draw);
        c.MeitouUi.AddOverviewTabButton(MeitouOverviewTab.Squads, ForemanWindow.Id, "Job priorities", _ => c.Interface.IsWindowOpen(ForemanWindow.Id), _ => Toggle(),
            "Roles, who has which, and how much of what to keep in store");
        c.AddKeyAction("window", "Job priorities", _ => Toggle());

        void Toggle()
        {
            if (c.Interface.IsWindowOpen(ForemanWindow.Id)) c.Interface.CloseWindow(ForemanWindow.Id);
            else c.Interface.OpenWindow(ForemanWindow.Id);
        }
    }
}
