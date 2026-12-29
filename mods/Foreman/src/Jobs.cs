using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Save;
using Meitou.Simulation.Production;

namespace Foreman;

/// <summary>
/// The works as entries of the game's job list.
/// </summary>
static class Jobs
{
    /// <summary>
    /// Every type the mod writes. Follow, Bodyguard and other mods' jobs are not among them and stay where the player put them.
    /// </summary>
    static readonly HashSet<TaskType> Written =
    [
        TaskType.OperateMachinery, TaskType.OperateAutomaticMachinery, TaskType.OperateStorage, TaskType.UseTrainingDummy, TaskType.ManATurretPlayerJob,
        TaskType.DeadGuysGoInThePot, TaskType.FindADeadGuy, TaskType.FindAndRescueIfTheresBeds, TaskType.FindBedAndPutIn, TaskType.JobMedic,
        TaskType.SplintJob, TaskType.JobRepairRobot, TaskType.PickupIntruders, TaskType.TakeIntruderOutside, TaskType.PickupIntrudersTown,
        TaskType.TakeIntruderOutsideTown, TaskType.JobBuilder, TaskType.LootAnimalsJob,
    ];

    /// <summary>
    /// The types of one work, in the order the game itself puts them.
    /// </summary>
    static TaskType[] TypesOf(string work) => work switch
    {
        "turrets" => [TaskType.ManATurretPlayerJob],
        "rescue" => [TaskType.FindAndRescueIfTheresBeds, TaskType.FindBedAndPutIn],
        "medic" => [TaskType.JobMedic, TaskType.SplintJob, TaskType.JobRepairRobot],
        "intruders" => [TaskType.PickupIntruders, TaskType.TakeIntruderOutside, TaskType.PickupIntrudersTown, TaskType.TakeIntruderOutsideTown],
        "corpses" => [TaskType.DeadGuysGoInThePot, TaskType.FindADeadGuy],
        "build" => [TaskType.JobBuilder],
        "generators" or "automatic" => [TaskType.OperateAutomaticMachinery, TaskType.OperateStorage],
        "haul" => [TaskType.OperateStorage],
        "animals" => [TaskType.LootAnimalsJob],
        "train" => [TaskType.UseTrainingDummy],
        _ => [TaskType.OperateMachinery],
    };

    public static IEnumerable<PermaJob> Of(string work, string? site) => TypesOf(work).Select(t => new PermaJob(t, site, Hand.Null));

    /// <summary>
    /// Whether the entry is of a kind the mod writes.
    /// </summary>
    public static bool IsWork(PermaJob job) => Written.Contains(job.Type) && job.Character.IsNone;

    /// <summary>
    /// What the game takes for the same job: where a type is listed once, the building does not count.
    /// </summary>
    public static JobKey KeyOf(PermaJob job) => new((int)job.Type, PermaJobs.PerTarget(job.Type) ? job.Site : null);
}
