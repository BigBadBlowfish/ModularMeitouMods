using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Player;

namespace CoupDeGrace;

/// <summary>
/// Enemies who finish the player's people (specs/003). An enemy who wants to gets the same order the player gives, so the walk, the check and the
/// strike are the same; this part only decides who gets it, and calls it off.
/// </summary>
sealed partial class CoupSystem
{
    /// <summary>
    /// Keeps the wish's rolls apart from the strike's and the checks'.
    /// </summary>
    const ulong WishRolls = 1UL << 48;

    /// <summary>
    /// The Cannibals: on a raid their goals say nothing of eating.
    /// </summary>
    const string Cannibals = "518-gamedata.base";

    /// <summary>
    /// Goals of those who eat people, or keep them to worship.
    /// </summary>
    static readonly TaskType[] EatingGoals =
        [TaskType.EatARandomKoBody, TaskType.EatARandomDeadBody, TaskType.EatARandomCageOccupant, TaskType.EatARandomCageOccupantMeasuredRate,
        TaskType.FogmanWorshipVictim];

    /// <summary>
    /// The player's people whom an enemy took for dead, by lasting id, until they get up: nobody tries again.
    /// </summary>
    readonly SortedSet<ulong> _takenForDead = [];

    /// <summary>
    /// The tick before which no enemy sets out for someone, by lasting id. Not saved.
    /// </summary>
    readonly SortedDictionary<ulong, long> _notBefore = [];

    /// <summary>
    /// The highest wish of the enemies about someone who is down, as last seen, by lasting id. For the log and the console only.
    /// </summary>
    readonly Dictionary<ulong, float> _wishes = [];

    /// <summary>
    /// A test aid: every wish above no chance at all comes true.
    /// </summary>
    bool _forceWish;

    /// <summary>
    /// An enemy who would go to one who is down.
    /// </summary>
    readonly record struct Errand(int Enemy, int Victim, float Distance, float Wish, Feud? Over = null);

    /// <summary>
    /// Sends the willing out, the shortest way first: each goes to the nearest of those who are down, and nobody is gone to by two.
    /// </summary>
    void StepEnemies(World world)
    {
        if (settings.EnemiesFinish == EnemiesFinish.Off || world.Tick % (long)MathF.Ceiling(Tuning.WishEverySeconds / world.TickSeconds) != 0) return;

        var table = world.Characters;
        List<Errand> errands = [];
        for (int v = 0; v < table.Count; v++)
        {
            if (!table.Next[v].Alive || table.Cold(v) is not { IsPlayer: true, Animal: null, Medical: { Dead: false, Incapacitated: true } } victim) continue;

            var victimId = table.IdOf(v);
            ulong id = world.LastingIds.GetOrGive(victimId).Value;
            if (_takenForDead.Contains(id) || world.Tick < _notBefore.GetValueOrDefault(id) || _acts.Exists(x => x.Victim == victimId)
                || !AllQuiet(world, v)) continue;

            FindWilling(world, v, victim, id, errands);
        }

        // A stable order: errands of one length stay in the order of the table.
        HashSet<int> sent = [], awaited = [];
        foreach (var errand in errands.OrderBy(x => x.Distance))
        {
            if (sent.Contains(errand.Enemy) || !awaited.Add(errand.Victim)) continue;

            sent.Add(errand.Enemy);
            Send(world, errand);
        }
    }

    /// <summary>
    /// Holds the victim's roll against the wish of each free enemy about; those of a provoked squad out to kill need none. The last one alive is only for
    /// a squad that rolled for that too.
    /// </summary>
    void FindWilling(World world, int v, CharacterCold victim, ulong id, List<Errand> errands)
    {
        var table = world.Characters;
        float roll = WishRoll(world, id);
        float highest = -1;
        bool isLast = IsLastLiving(world, v);
        for (int a = 0; a < table.Count; a++)
        {
            float distance = Vector3.DistanceSquared(table.Next[a].Position, table.Next[v].Position);
            if (distance > Tuning.EnemyRange * Tuning.EnemyRange || table.Cold(a) is not { } enemy) continue;

            var over = KillsOver(world, enemy, victim, isLast);
            if (over is null && isLast || !IsFree(world, a, v, knows: over is not null)) continue;

            var facts = WishOf(world, a, v);
            if (over is not null && facts is { HasOtherUse: false, WouldArrest: false })
            {
                errands.Add(new(a, v, distance, 1, over));
                continue;
            }

            if (isLast) continue;
            float wish = Wishes.Chance(facts, settings.EnemiesFinish);
            highest = MathF.Max(highest, wish);
            if (roll < wish) errands.Add(new(a, v, distance, wish));
        }

        if (highest < 0 || _wishes.TryGetValue(id, out float known) && known == highest) return;
        _wishes[id] = highest;
        _viewStale = true;
        log($"{victim.Name} is down among enemies: highest wish to finish {highest:0.00}, roll {roll:0.0000}");
    }

    float WishRoll(World world, ulong id) =>
        _forceWish ? 0 : Rng.Float(Rng.Hash(world.Seed, id, purpose, WishRolls + (ulong)_timesDown.GetValueOrDefault(id)));

    void Send(World world, Errand errand)
    {
        var table = world.Characters;
        var victim = table.IdOf(errand.Victim);
        _notBefore[world.LastingIds.GetOrGive(victim).Value] = world.Tick + (long)MathF.Ceiling(Tuning.TryAgainSeconds / world.TickSeconds);
        log($"{table.Cold(errand.Enemy)!.Name} sets out to finish {table.Cold(errand.Victim)!.Name} (wish {errand.Wish:0.00})");
        if (errand.Over is { Line: not KillLine.None } feud) SayVerdict(world, feud, errand.Enemy, errand.Victim);
        PlayerOrders.Give(world, errand.Enemy, new OrderEntry(CoupDeGraceMod.Row, this) { Target = victim }, queued: false, show: false);
    }

    /// <summary>
    /// Whether the character is no one of the player's, could go and has nothing more pressing to do, and knows of the victim.
    /// </summary>
    /// <param name="knows">He need not have the victim in sight: his squad fought them.</param>
    bool IsFree(World world, int a, int v, bool knows)
    {
        var table = world.Characters;
        if (!table.Next[a].Alive || table.Cold(a) is not { IsPlayer: false, InCombat: false, Fleeing: false, SlaveState: 0 } c) return false;
        if (c.OrderQueue.Count > 0 || !DecisionSystem.TakesOrders(c) || !May(world, a, v)) return false;
        if (world.SystemOf<DialogueSystem>()?.Talking(table.IdOf(a)) == true) return false;
        return knows || CharacterFacts.Senses(world, a) is not { } senses || Knows(senses, table.IdOf(v));
    }

    static bool Knows(Meitou.Simulation.Perception.SenseBlock senses, CharacterId who)
    {
        foreach (var entry in senses.Entries)
            if (entry.Target == who.Slot && entry.Generation == who.Generation) return true;

        return false;
    }

    WishFacts WishOf(World world, int a, int v)
    {
        var table = world.Characters;
        var (enemy, victim) = (table.Cold(a)!, table.Cold(v)!);
        var crime = world.SystemOf<CrimeSystem>();
        var faction = crime?.Relations is { } known && known.Knows(enemy.Faction) ? known.Record(enemy.Faction) : null;
        var memory = world.SystemOf<CombatSystem>()?.Memory;
        var facts = new WishFacts
        {
            Relation = crime?.Relations is { } relations && relations.Knows(enemy.Faction) && relations.Knows(victim.Faction)
                ? relations.Get(enemy.Faction, victim.Faction) : 0,
            Grudge = memory?.Find(world, enemy.SquadId, table.IdOf(v)) is { } entry && (entry.Long >> MemoryTag.KilledMyFriend & 1) != 0,
            HasOtherUse = enemy.NpcClass == FundamentalType.Slaver || faction is { FundamentalType: FundamentalType.Slaver } or { Id: Cannibals } || EatsPeople(enemy),
            WouldArrest = crime?.IsWantedBy(victim, enemy.Faction) == true,
        };
        return facts.HasOtherUse || facts.WouldArrest ? facts : facts with { Added = addends.Sum(world, table.IdOf(a), table.IdOf(v)) };
    }

    /// <summary>
    /// Whether anyone in the enemy's squad has it among his goals to eat people, at whatever hour.
    /// </summary>
    static bool EatsPeople(CharacterCold enemy)
    {
        if (enemy.Ai is not { } mind) return false;
        if (Lists(mind.RaceGoals)) return true;
        return mind.Squad.Ai?.Roles is { } roles && roles.Any(Lists);

        static bool Lists(IReadOnlyList<AiGoal>? goals) => goals?.Any(g => EatingGoals.Contains(g.Task.Type)) == true;
    }

    /// <summary>
    /// Whether no fight goes on around the one who is down, and none of his side is on his feet there.
    /// </summary>
    static bool AllQuiet(World world, int v)
    {
        var table = world.Characters;
        var victim = table.Cold(v)!;
        for (int i = 0; i < table.Count; i++)
        {
            if (i == v || !table.Next[i].Alive || table.Cold(i) is not { Medical: { Dead: false, Incapacitated: false } medical } c) continue;
            if (!c.InCombat && (!c.IsPlayer && c.Faction != victim.Faction || medical.Crawling || !c.CarriedBy.IsNone || c.InSomething != HeldState.None)) continue;
            if (Vector3.DistanceSquared(table.Next[i].Position, table.Next[v].Position) <= Tuning.EnemyRange * Tuning.EnemyRange) return false;
        }

        return true;
    }

    /// <summary>
    /// Whether nobody else of the player's faction is alive, animals aside: the last one is spared, or the game would be over.
    /// </summary>
    static bool IsLastLiving(World world, int v)
    {
        var table = world.Characters;
        int faction = table.Cold(v)!.Faction;
        for (int i = 0; i < table.Count; i++)
        {
            if (i != v && table.Next[i].Alive && table.Cold(i) is { IsPlayer: true, Animal: null, Medical: { Dead: false } } c && c.Faction == faction) return false;
        }

        return true;
    }

    /// <summary>
    /// An enemy on the way, or checking, gives up when help comes, when his victim is the last left or when the setting is turned off.
    /// </summary>
    bool GivesUp(World world, Act act, CharacterCold attacker, int v) =>
        !attacker.IsPlayer && act.Strike < 0 && !IsRequested(act.Attacker, act.Victim)
        && (settings.EnemiesFinish == EnemiesFinish.Off || IsSpared(world, act, attacker, v) || world.Characters.Cold(v)!.IsPlayer && !AllQuiet(world, v));

    /// <summary>
    /// Whether the victim is the last of the player's alive, and the enemy not one of a squad that rolled for that one too.
    /// </summary>
    bool IsSpared(World world, Act act, CharacterCold attacker, int v) =>
        !attacker.IsPlayer && !IsRequested(act.Attacker, act.Victim) && world.Characters.Cold(v) is { IsPlayer: true } victim
        && IsLastLiving(world, v) && KillsOver(world, attacker, victim, isLast: true) is null;

    /// <summary>
    /// Someone of the player's went down anew: a moment of grace, and a new roll.
    /// </summary>
    void DownAnew(World world, ulong id)
    {
        _takenForDead.Remove(id);
        _wishes.Remove(id);
        _notBefore[id] = world.Tick + (long)MathF.Ceiling(Tuning.GraceSeconds / world.TickSeconds);
    }

    /// <summary>
    /// The squad of someone the player's people finished remembers it, as it does any killing blow of the game's.
    /// </summary>
    static void BearGrudge(World world, CharacterId killer, CharacterCold victim)
    {
        if (victim.SquadId >= 0) world.SystemOf<CombatSystem>()?.Memory?.Remember(world, victim.SquadId, killer, MemoryTag.KilledMyFriend);
    }
}
