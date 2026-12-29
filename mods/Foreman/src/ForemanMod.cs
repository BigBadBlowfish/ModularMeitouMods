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
        c.AddSystem("foreman", b => new ForemanSystem(settings, view, b.Data, c.Log), SystemAnchor.End);
        AddWindow(c, view);
        ForemanConsole.Add(c, view);
        c.Log("loaded");
    }

    static void AddWindow(ModContext c, ForemanView view)
    {
        var naming = new NameBox(() => c.Interface.IsWindowOpen(ForemanWindow.Id), () => c.Interface.OpenWindow(ForemanWindow.Id));
        var window = new ForemanWindow(view, naming, () => c.Tick);
        c.AddUi(naming);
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
