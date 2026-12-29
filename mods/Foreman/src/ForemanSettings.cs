using Meitou.Modding;

namespace Foreman;

public sealed class ForemanSettings
{
    [Setting("Hours at one job", Hint = "Game hours somebody stays at a job before one with a higher priority calls them away. Turrets under attack, rescue and wounds never wait. 0: at once, as in the original.",
        Min = 0, Max = 6, Step = 0.5)]
    public double HoursAtWork { get; set; } = 1;

    [Setting("Rocks near the base", Hint = "How far from your buildings bare rocks are mined, in meters. 0: only at mining spots.", Min = 0, Max = 650, Step = 50)]
    public int RockDistance { get; set; } = 200;
}
