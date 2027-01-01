using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Data.Gameplay.Combat;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Aggro;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Kidnap;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Ragdolls;

namespace CoupDeGrace;

/// <summary>
/// The orders and their act-out: the walk to the victim, the check whether he is alive (specs/002), the strike, and what comes of it (specs/001).
/// Orders of the game's own queue, so jobs, new orders and Shift treat them as any other.
/// </summary>
sealed partial class CoupSystem(CoupSettings settings, bool checksWork, VictimView view, WishAddends addends, RngPurpose purpose, Action<string> log)
    : ITickSystem, IOrderOwner, IWorldReady, ICombatHitObserver, ICombatDefenceObserver, ICharacterDeathObserver, IKnockoutObserver, IStateHashed, IModSaveData
{
    /// <summary>
    /// The clip the game's captors kill prisoners with.
    /// </summary>
    const string StrikeClip = CaptiveSystem.ChopClip;

    /// <summary>
    /// The clip of first aid.
    /// </summary>
    const string CheckClip = CaptiveSystem.ProcessClip;

    /// <summary>
    /// Ticks between two views for the interface, and between two tries to get a woken victim fighting.
    /// </summary>
    const int ViewEvery = 5, RouseEvery = 3;

    /// <summary>
    /// Keeps the counters of the check's rolls, one row for each state, apart from each other and from the strike's.
    /// </summary>
    const ulong CheckRolls = 1UL << 32;

    /// <summary>
    /// How long after getting up a woken victim is told to fight, should it refuse at first.
    /// </summary>
    const float RouseSeconds = 3;

    /// <summary>
    /// One attacker's order under way.
    /// </summary>
    sealed class Act(CharacterId attacker, CharacterId victim, OrderEntry order)
    {
        public readonly CharacterId Attacker = attacker, Victim = victim;
        public readonly OrderEntry Order = order;
        /// <summary>A check alone, without a strike.</summary>
        public bool OnlyChecks => Order.Row == CoupDeGraceMod.CheckRow;
        /// <summary>At the victim: braking, then checking or striking.</summary>
        public bool Arrived;
        /// <summary>The tick the check began; -1 before.</summary>
        public long Check = -1;
        /// <summary>The tick the strike began; -1 before.</summary>
        public long Strike = -1;
        /// <summary>The strike's victim is one the law protects.</summary>
        public bool Crime;
        /// <summary>The attacker was hit.</summary>
        public bool Hit;
        /// <summary>Where the walk leads.</summary>
        public Vector3 Goal;
    }

    /// <summary>
    /// A victim that woke, who must take up the fight.
    /// </summary>
    readonly record struct Roused(CharacterId Victim, CharacterId Attacker, long Since);

    /// <summary>
    /// "Check all nearby": one order that goes from body to body.
    /// </summary>
    sealed class Round(Vector3 centre)
    {
        public readonly Vector3 Centre = centre;
        /// <summary>Those it went to, so that nobody is tried twice.</summary>
        public readonly List<CharacterId> Tried = [];
        /// <summary>Called off: the checker was attacked.</summary>
        public bool Over;
    }

    readonly List<Act> _acts = [];
    readonly List<Roused> _roused = [];
    readonly List<CharacterId> _knockedOut = [];

    /// <summary>
    /// How often each character was knocked out, by lasting id: with it a victim has one roll for each time down.
    /// </summary>
    readonly SortedDictionary<ulong, int> _timesDown = [];

    /// <summary>
    /// What checks found, by lasting id, until the person gets up.
    /// </summary>
    readonly SortedDictionary<ulong, Verdict> _verdicts = [];

    bool? _force, _forceCheck;

    /// <summary>
    /// Someone died: the interface's view must not wait for its turn.
    /// </summary>
    bool _viewStale;

    /// <summary>
    /// The execution blow under way reached its victim: no other mod's hit filter cancelled it.
    /// </summary>
    bool _blowLanded;

    #region The order

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var command in commands)
        {
            if (command is ForceResist force) _force = force.Resists;
            else if (command is ForceWish wish) _forceWish = wish.Certain;
            else if (command is StayPut stay) StopPatrol(world, stay.Member);
            else if (command is PassHours pass) _passed += Math.Max(pass.Hours, 0);
            else if (command is ForceCheck forceCheck) _forceCheck = forceCheck.Right;
            else if (command is FinishOrder order) Give(world, order);
            else if (command is CheckOrder check) Give(world, check);
            else if (command is RequestFinish asked) Finish("the console", world, asked.Who, asked.Victim, (_, _) => { });
        }
    }

    /// <summary>
    /// Gives the order to the able one with the best Medic skill, the nearest of equals.
    /// </summary>
    void Give(World world, CheckOrder command)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(command.Subject, out int v)) return;

        int best = -1;
        (float Medic, float Nearness) most = default;
        foreach (var id in world.Ordered(command, command.Checkers))
        {
            if (!table.TryResolveNext(id, out int a) || !MayCheck(world, a, v)) continue;

            var rank = (MedicOf(table.Cold(a)!), -Vector3.DistanceSquared(table.Next[a].Position, table.Next[v].Position));
            if (best >= 0 && rank.CompareTo(most) <= 0) continue;
            (best, most) = (a, rank);
        }

        if (best < 0) return;
        var entry = new OrderEntry(CoupDeGraceMod.CheckRow, this)
        {
            Target = command.Subject,
            Detail = command.All ? new Round(table.Next[v].Position) : null,
        };
        PlayerOrders.Give(world, best, entry, command.Queued);
    }

    /// <summary>
    /// Gives the order to the nearest able attacker.
    /// </summary>
    void Give(World world, FinishOrder command)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(command.Victim, out int v)) return;

        int best = -1;
        float nearest = float.MaxValue;
        foreach (var id in world.Ordered(command, command.Attackers))
        {
            if (!table.TryResolveNext(id, out int a) || !May(world, a, v)) continue;

            float distance = Vector3.DistanceSquared(table.Next[a].Position, table.Next[v].Position);
            if (distance >= nearest) continue;
            (best, nearest) = (a, distance);
        }

        if (best < 0) return;
        var entry = new OrderEntry(CoupDeGraceMod.Row, this) { Target = command.Victim };
        PlayerOrders.Give(world, best, entry, command.Queued);
    }

    public OrderCheck CanRun(World world, int slot, OrderEntry order)
    {
        if (order.Detail is Round round) return !round.Over && NextOf(world, slot, round) >= 0 ? OrderCheck.Run : OrderCheck.Gone;
        if (!world.Characters.TryResolveNext(order.Target, out int v)) return OrderCheck.Gone;
        return (order.Row == CoupDeGraceMod.CheckRow ? MayCheck(world, slot, v) : May(world, slot, v)) ? OrderCheck.Run : OrderCheck.Gone;
    }

    /// <summary>
    /// A round stays at the front of the queue for the next body.
    /// </summary>
    public bool Repeats(World world, int slot, OrderEntry order) =>
        order.Detail is Round { Over: false } round && NextOf(world, slot, round) >= 0;

    /// <summary>
    /// The nearest one in the round's range that nobody has checked; -1: none.
    /// </summary>
    int NextOf(World world, int a, Round round)
    {
        var table = world.Characters;
        int best = -1;
        float nearest = float.MaxValue;
        for (int i = 0; i < table.Count; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { Medical: { } medical } || !medical.Dead && !medical.Incapacitated) continue;
            if (Vector3.DistanceSquared(table.Next[i].Position, round.Centre) > Tuning.CheckAllRange * Tuning.CheckAllRange) continue;

            float distance = Vector3.DistanceSquared(table.Next[i].Position, table.Next[a].Position);
            if (distance >= nearest || round.Tried.Contains(table.IdOf(i)) || VerdictOf(world, i) is not null || !MayCheck(world, a, i)) continue;
            (best, nearest) = (i, distance);
        }

        return best;
    }

    public void Start(World world, int slot, OrderEntry order)
    {
        var table = world.Characters;
        int v;
        if (order.Detail is Round round)
        {
            v = NextOf(world, slot, round);
            if (v < 0) return;
            round.Tried.Add(table.IdOf(v));
        }
        else if (!table.TryResolveNext(order.Target, out v)) return;

        var attacker = table.IdOf(slot);
        _acts.RemoveAll(x => x.Attacker == attacker);
        var act = new Act(attacker, table.IdOf(v), order) { Goal = table.Next[v].Position };
        _acts.Add(act);
        if (InReach(world, slot, v)) Arrive(world, act, slot);
        else if (TaskStart.Walk(world, slot, act.Goal, SpeedMode.Free, order.Row, TaskSource.Order) != StartResult.Started) _acts.Remove(act);
    }

    /// <summary>
    /// Not saved: a load drops an order under way.
    /// </summary>
    public int SaveKind(OrderEntry order) => -1;

    #endregion

    #region The act-out

    public void SlowWorld(World world)
    {
        CountKnockouts(world);
        StepFeuds(world);
        StepEnemies(world);
        for (int i = _acts.Count - 1; i >= 0; i--)
        {
            var act = _acts[i];
            if (Step(world, act)) continue;

            _acts.Remove(act);
        }

        EndRequests(world);
        Rouse(world);
        if (world.Tick % ViewEvery == 0) ForgetTheRisen(world);
        if (_viewStale || world.Tick % ViewEvery == 0) Publish(world);
    }

    /// <summary>
    /// One tick of an order; false when it is over.
    /// </summary>
    bool Step(World world, Act act)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(act.Attacker, out int a) || table.Cold(a) is not { } attacker) return false;
        if (!Holds(table, a, attacker, act)) return LetGo(attacker, act);
        if (act.Hit || !table.TryResolveNext(act.Victim, out int v) || !(act.OnlyChecks ? MayCheck(world, a, v) : May(world, a, v))
            || act.Strike >= 0 && table.Cold(v)!.Medical!.Dead || GivesUp(world, act, attacker, v))
        {
            TaskStart.End(world, a, TaskEnd.Done);
            return LetGo(attacker, act);
        }

        if (act.Strike >= 0) return StepStrike(world, act, a, attacker, v);
        if (act.Check >= 0) return StepCheck(world, act, a, attacker, v);

        if (act.Arrived)
        {
            if (FlatSpeed(world, a) >= Tuning.StandingSpeed) return true;

            if (act.OnlyChecks || FactsOf(world, a, v) is var facts && Rules.IsHidden(facts) && Checks.NeededBeforeStrike(facts.Verdict, facts.State))
                act.Check = world.Tick;
            else BeginStrike(world, act, a, v);
        }
        else if (InReach(world, a, v)) Arrive(world, act, a);
        else if (Vector3.DistanceSquared(act.Goal, table.Next[v].Position) > Tuning.StrikeReach * Tuning.StrikeReach)
        {
            act.Goal = table.Next[v].Position;
            TaskStart.StepTo(table, a, act.Goal, SpeedMode.Free);
        }

        return true;
    }

    /// <summary>
    /// Whether the attacker is still on this order: another order, a fight or a knock-out takes its task or its queue.
    /// </summary>
    static bool Holds(CharacterTable table, int a, CharacterCold attacker, Act act) =>
        attacker.OrderQueue.Front == act.Order && act.Order.Started
        && attacker.Running is { } run && run.Row == act.Order.Row && run.Runs((CharacterTask)table.Next[a].Task);

    /// <summary>
    /// Takes back what the check or the strike set on the attacker. Always false: the order is over.
    /// </summary>
    static bool LetGo(CharacterCold attacker, Act act)
    {
        if (act.Strike < 0 && act.Check < 0) return false;

        attacker.ModClip = null;
        if (act.Crime && !attacker.InCombat) attacker.Ordered = false;
        return false;
    }

    /// <summary>
    /// Stops the walk; the attacker brakes to a stand before it strikes.
    /// </summary>
    static void Arrive(World world, Act act, int a)
    {
        var stand = new TaskRequest(CharacterTask.Idle, act.Order.Row, TaskSource.Order) { Target = act.Victim };
        if (TaskStart.Start(world, a, stand) != StartResult.Started) return;

        MovementSystem.Stop(world.Characters, a);
        act.Arrived = true;
    }

    /// <summary>
    /// Holds the kneeling clip; then the checker says the verdict, and the order ends or goes on to the strike.
    /// </summary>
    bool StepCheck(World world, Act act, int a, CharacterCold attacker, int v)
    {
        Face(world, a, v);
        attacker.ModClip = new(CheckClip, world.Tick) { Start = act.Check };
        if ((world.Tick - act.Check) * world.TickSeconds < Tuning.CheckSeconds) return true;

        var found = Judge(world, act, attacker, v);
        bool strikes = !act.OnlyChecks && found.Shown != DownState.Dead;
        if (!strikes) Note(act, world.Characters.Cold(v)!.Medical!.Dead ? FinishResult.AlreadyDead : FinishResult.TakenForDead);
        if (!strikes) world.Bark(act.Attacker, Checks.Line(found.Shown, world.Characters.Cold(v)!.Appearance?.Female == true, !act.OnlyChecks));
        if (strikes)
        {
            act.Check = -1;
            BeginStrike(world, act, a, v);
            return true;
        }

        TaskStart.End(world, a, TaskEnd.Done);
        return LetGo(attacker, act);
    }

    /// <summary>
    /// The verdict of <paramref name="checker"/>, kept until the person gets up.
    /// </summary>
    Verdict Judge(World world, Act act, CharacterCold checker, int v)
    {
        var victim = world.Characters.Cold(v)!;
        ulong id = world.LastingIds.GetOrGive(act.Victim).Value;
        var state = StateOf(victim.Medical!);
        float medic = MedicOf(checker), chance = Checks.Notice(state, medic, checker.IsPlayer ? settings.Difficulty : Checks.ForEnemies(settings.Difficulty));
        float roll = Rng.Float(Rng.Hash(world.Seed, id, purpose, CheckRolls + (ulong)state * CheckRolls + (ulong)_timesDown.GetValueOrDefault(id)));
        if (_forceCheck is { } right) (roll, chance) = right ? (0, 1) : (1, 0);
        Verdict? last = checker.IsPlayer && _forceCheck is null && _verdicts.TryGetValue(id, out var known) ? known : null;
        var found = Checks.Judge(state, roll, chance, last);
        if (checker.IsPlayer)
        {
            _verdicts[id] = found;
            _viewStale = true;
        }
        else if (found.Shown == DownState.Dead)
        {
            _takenForDead.Add(id);
            _viewStale = true;
        }

        log($"{checker.Name} checks {victim.Name} ({state}, medic {medic:0}, chance to notice {chance:0.00}, roll {roll:0.0000}): {found.Shown}");
        return found;
    }

    static void Face(World world, int a, int v)
    {
        var table = world.Characters;
        var to = table.Next[v].Position - table.Next[a].Position;
        if (to.X * to.X + to.Z * to.Z > 1e-4f) table.Next[a].Yaw = MathF.Atan2(to.X, to.Z);
    }

    void BeginStrike(World world, Act act, int a, int v)
    {
        act.Strike = world.Tick;
        act.Crime = world.Characters.Cold(a)!.IsPlayer && Rules.IsCrime(FactsOf(world, a, v));
        if (!act.Crime) return;

        world.SystemOf<CrimeSystem>()?.Assault(world, a, v);
        log($"crime pending: {world.Characters.Cold(a)!.Pending?.Code.ToString() ?? "none"}");
    }

    /// <summary>
    /// Holds the strike's clip; as the blow falls, decides it; at the clip's end, ends the order.
    /// </summary>
    bool StepStrike(World world, Act act, int a, CharacterCold attacker, int v)
    {
        float clip = MathF.Max(world.SystemOf<CaptiveSystem>()?.ChopSeconds ?? 1.5f, 0.1f);
        float blowAt = world.SystemOf<CaptiveSystem>()?.Settings.BlowAt ?? 0.55f;
        float time = (world.Tick - act.Strike) * world.TickSeconds;

        Face(world, a, v);
        attacker.ModClip = new(StrikeClip, world.Tick) { Start = act.Strike };
        Draw(attacker);
        if (time < clip * blowAt) return true;

        // Several strike at once: whoever became the last one alive since this strike began is spared all the same.
        if (IsSpared(world, act, attacker, v)) log($"{world.Characters.Cold(v)!.Name} is the last one alive, and spared");
        else Land(world, act, a, attacker, v);
        TaskStart.End(world, a, TaskEnd.Done);
        return LetGo(attacker, act);
    }

    /// <summary>
    /// The weapon in hand, or the fists.
    /// </summary>
    static void Draw(CharacterCold attacker)
    {
        if (attacker.DrawnWeapon != WeaponKinds.None || attacker.FistsDrawn) return;

        if (attacker.Fighter is { Unarmed: false, Weapon: { } weapon })
        {
            var kind = HandHold.OfCategory(weapon.Data.AnimationCategory).Weapon;
            attacker.DrawnWeapon = kind == WeaponKinds.OneHanded ? kind | WeaponKinds.MeleeMark : kind;
        }
        else
        {
            attacker.FistsDrawn = true;
        }
    }

    /// <summary>
    /// Near enough to stop: the way it takes to brake from this speed ends a pace from the victim.
    /// </summary>
    static bool InReach(World world, int a, int v)
    {
        var d = world.Characters.Next[a].Position - world.Characters.Next[v].Position;
        float speed = FlatSpeed(world, a);
        float reach = Tuning.StrikeReach + speed * speed / (2 * Tuning.Braking);
        return d.X * d.X + d.Z * d.Z <= reach * reach && MathF.Abs(d.Y) < 15;
    }

    static float FlatSpeed(World world, int a)
    {
        var v = world.Characters.Next[a].Velocity;
        return MathF.Sqrt(v.X * v.X + v.Z * v.Z);
    }

    #endregion

    #region The blow

    void Land(World world, Act act, int a, CharacterCold attacker, int v)
    {
        var victim = world.Characters.Cold(v)!;
        var medical = victim.Medical!;
        var state = StateOf(medical);
        float chance = Chances.Resist(state, victim.Stats?.ScaledToughness ?? 0, medical.KoTimer);
        float roll = Roll(world, act.Victim);
        bool resists = chance > 0 && settings.VictimsResist && (_force ?? roll < chance);
        log($"{attacker.Name} strikes {victim.Name} ({state}, chance to resist {chance:0.00}, roll {roll:0.0000}): {(resists ? "resisted" : "not resisted")}");
        if (resists)
        {
            Wake(world, act, attacker, v, victim);
            Note(act, FinishResult.Resisted);
        }
        else if (Kill(world, a, v, medical, attacker.IsPlayer))
        {
            log($"{victim.Name} was finished");
            Note(act, FinishResult.Killed);
            if (attacker.IsPlayer)
            {
                _verdicts[world.LastingIds.GetOrGive(act.Victim).Value] = new(DownState.Dead, DownState.Dead);
                _viewStale = true;
                BearGrudge(world, act.Attacker, victim);
            }
            else world.PostAbout(victim, $"{victim.Name} was finished by {attacker.Name}!");

            if (act.Crime)
            {
                bool pending = world.SystemOf<CrimeSystem>()?.SetPending(world, a, CrimeCode.Murder, victim.Faction, act.Victim, CrimeSystem.WitnessTimer) == true;
                log($"murder {(pending ? "pending" : "not booked")}");
            }
        }
        else log($"{victim.Name} was spared by another mod");
    }

    /// <summary>
    /// The victim's roll, the same however often it is asked while the victim is down, and after a load.
    /// </summary>
    float Roll(World world, CharacterId victim)
    {
        ulong id = world.LastingIds.GetOrGive(victim).Value;
        return Rng.Float(Rng.Hash(world.Seed, id, purpose, (ulong)_timesDown.GetValueOrDefault(id)));
    }

    /// <summary>
    /// The game's execution blow, which gives the blood, the sound and the credit; a victim it leaves alive is killed outright. False when another
    /// mod's hit filter cancelled the blow: that mod wants the victim alive.
    /// </summary>
    bool Kill(World world, int a, int v, MedicalState medical, bool byPlayer)
    {
        var table = world.Characters;
        var (attackerId, victimId) = (table.IdOf(a), table.IdOf(v));
        _blowLanded = false;
        if (world.SystemOf<CombatSystem>() is { } combat && combat.Execute(world, a, v, 1)) return true;
        if (!_blowLanded) return false;

        medical.Kill();
        MovementSystem.Stop(table, v);
        if (world.Uniques.RecordOf(victimId) is { } unique) world.Uniques.Died(unique, byPlayer, table.Cold(v)!.Faction);
        Deaths.Report(world, victimId, attackerId, DeathSite.Execution);
        return true;
    }

    public void HitResolved(World world, in CombatHit hit)
    {
        if (hit.Source == CombatHitSource.Execution)
        {
            _blowLanded = true;
            return;
        }

        if (hit is { Intended: true, VictimWasIncapacitated: false }) NoteBlow(world, hit.Attacker, hit.Victim, landed: true);
        foreach (var act in _acts)
            if (act.Attacker == hit.Victim) act.Hit = true;

        // Between two bodies a round has no act, so the queue is asked.
        if (world.Characters.TryResolveNext(hit.Victim, out int slot) && world.Characters.Cold(slot)?.OrderQueue.Front?.Detail is Round round)
            round.Over = true;
    }

    public void Died(World world, in CharacterDeath death)
    {
        _viewStale = true;
        if (death.Site != DeathSite.Execution) _fallen.Add(death.Victim);
        if (death.Site != DeathSite.Execution || !world.Characters.TryResolveNext(death.Killer, out int k)) return;
        log($"death by {death.Site} credited to {world.Characters.Cold(k)!.Name}");
    }

    #endregion

    #region Waking

    void Wake(World world, Act act, CharacterCold attacker, int v, CharacterCold victim)
    {
        victim.Medical!.WakeUp();
        world.Characters.Next[v].Velocity = Vector3.Zero;
        _roused.Add(new(act.Victim, act.Attacker, world.Tick));
        world.PostAbout(attacker.IsPlayer ? attacker : victim, $"{victim.Name} was not finished yet!");
    }

    /// <summary>
    /// Gets woken victims up fast, then tells them to fight until they do.
    /// </summary>
    void Rouse(World world)
    {
        for (int i = _roused.Count - 1; i >= 0; i--)
            if (!StepRoused(world, _roused[i])) _roused.RemoveAt(i);
    }

    /// <summary>
    /// One tick of a woken victim; false when it fights, is down again or will not.
    /// </summary>
    static bool StepRoused(World world, Roused roused)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(roused.Victim, out int v) || table.Cold(v) is not { } victim) return false;

        long up = roused.Since + (long)MathF.Ceiling(Tuning.GetUpSeconds / world.TickSeconds);
        bool over = victim.InCombat || victim.Medical is not { Incapacitated: false } || !table.TryResolveNext(roused.Attacker, out _)
            || (world.Tick - up) * world.TickSeconds > RouseSeconds;
        if (over) return false;

        HurryUp(world, victim, up);
        if (world.Tick >= up && (world.Tick - up) % RouseEvery == 0)
            world.Defer(new AttackOrder([roused.Victim], roused.Attacker) { Tick = world.Tick + 1, Defensive = true });
        return true;
    }

    /// <summary>
    /// The game holds a waker for its whole get-up clip, about 8 s in which anyone may strike it. This one is up at <paramref name="up"/>: the clip
    /// waits for the body to leave its ragdoll pose, as always, then plays as much faster. An animal gets up as the game has it, only sooner.
    /// </summary>
    static void HurryUp(World world, CharacterCold victim, long up)
    {
        if (victim.StaggeredUntil == victim.GettingUpUntil) victim.StaggeredUntil = Math.Min(victim.StaggeredUntil, up);
        victim.GettingUpUntil = Math.Min(victim.GettingUpUntil, up);
        if (victim.Fighter is { IsAnimal: true } || victim.Animation is not { Action: >= 0, ActionTime: >= 0 } animation) return;

        float usual = world.SystemOf<CombatSystem>()?.GetUpClipSeconds ?? 0;
        float quick = Tuning.GetUpSeconds - RagdollSystem.GetUpBlend;
        animation.ActionTime += MathF.Max(usual / quick - 1, 0) * world.TickSeconds;
    }

    #endregion

    #region Reading the world

    bool May(World world, int a, int v) =>
        a != v && world.Characters.Cold(a) is { } attacker && Rules.CanFinish(FactsOf(attacker)) && Rules.CanBeFinished(FactsOf(world, a, v));

    bool MayCheck(World world, int a, int v) =>
        a != v && world.Characters.Cold(a) is { } checker && Rules.CanFinish(FactsOf(checker)) && Rules.CanBeChecked(FactsOf(world, a, v));

    static float MedicOf(CharacterCold c) => c.Stats?[StatsEnumerated.Medic] ?? 0;

    /// <summary>
    /// A pure read: nobody gets a lasting id here.
    /// </summary>
    Verdict? VerdictOf(World world, int v) =>
        world.Characters.Cold(v) is { LastingId: { IsNone: false } id } && _verdicts.TryGetValue(id.Value, out var verdict) ? verdict : null;

    static AttackerFacts FactsOf(CharacterCold c) => new()
    {
        Down = c.Medical is null or { Incapacitated: true },
        Animal = c.Fighter is null or { IsAnimal: true },
        Hindered = !c.Carrying.IsNone || !c.CarriedBy.IsNone || c.InSomething != HeldState.None || c.ModHold is not null || c.Medical is { Crawling: true },
    };

    VictimFacts FactsOf(World world, int a, int v)
    {
        var attacker = world.Characters.Cold(a)!;
        if (world.Characters.Cold(v) is not { Medical: { } medical } victim) return default;

        var crime = world.SystemOf<CrimeSystem>();
        var stance = IsRequested(world.Characters.IdOf(a), world.Characters.IdOf(v)) ? Stance.Enemy : StanceOf(crime?.Relations, attacker, victim);
        return new VictimFacts(StateOf(medical), stance)
        {
            // An enemy always checks, and what the player's people found is not his to know.
            Checking = attacker.IsPlayer ? checksWork && settings.CheckTheDowned : true,
            Verdict = attacker.IsPlayer ? VerdictOf(world, v) : null,
            Animal = victim.Animal is not null,
            Carried = !victim.CarriedBy.IsNone,
            Held = victim.InSomething != HeldState.None || victim.ModHold is not null,
            Outlaw = victim.NpcClass == FundamentalType.Bandit || victim.Pending is not null || crime?.IsWantedBy(victim, attacker.Faction) == true,
        };
    }

    static Stance StanceOf(FactionRelations? relations, CharacterCold attacker, CharacterCold victim)
    {
        if (victim.Faction == attacker.Faction || victim.IsPlayer && attacker.IsPlayer) return Stance.Own;
        if (relations is null) return Stance.Neutral;
        if (AggroSystem.IsEnemy(relations, attacker.Faction, victim.Faction)) return Stance.Enemy;
        return relations.IsAlly(attacker.Faction, victim.Faction) ? Stance.Ally : Stance.Neutral;
    }

    static DownState StateOf(MedicalState m) =>
        Chances.StateOf(m.Dead, m.Incapacitated, m.PlayingDead, m.ProbablyDying || m.Blood <= 0 && m.Bleeding > 0, m.WakesWithin(float.MaxValue));

    /// <summary>
    /// The view for the menu, the panel and the console: everyone down whom the player's people could finish or check, or whose state the player
    /// does not know, and those of the player's who could do it.
    /// </summary>
    void Publish(World world)
    {
        var table = world.Characters;
        HashSet<CharacterId> attackers = [], people = [];
        int lead = -1, first = -1;
        float medic = 0;
        for (int i = 0; i < table.Count; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: true } c) continue;
            if (first < 0) first = i;
            var able = FactsOf(c);
            if (!able.Animal) people.Add(table.IdOf(i));
            if (!Rules.CanFinish(able)) continue;

            attackers.Add(table.IdOf(i));
            medic = MathF.Max(medic, MedicOf(c));
            if (lead < 0) lead = i;
        }

        if (lead < 0) lead = first;   // nobody can go, but what the panel hides stays hidden
        var victims = new Dictionary<CharacterId, VictimEntry>();
        for (int i = 0; lead >= 0 && i < table.Count; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: false, Medical: { } medical } c || !medical.Dead && !medical.Incapacitated) continue;
            var facts = FactsOf(world, lead, i);
            bool hidden = Rules.IsHidden(facts), finish = Rules.CanBeFinished(facts);
            if (!hidden && !finish) continue;

            float toughness = c.Stats?.ScaledToughness ?? 0;
            float resist = settings.VictimsResist ? Chances.Resist(facts.State, toughness, medical.KoTimer) : 0;
            victims[table.IdOf(i)] = new(c.Name, facts.State, toughness, medical.KoTimer, resist, Rules.IsCrime(facts))
            {
                Position = table.Next[i].Position,
                Hidden = hidden,
                Shown = hidden ? facts.Verdict?.Shown : null,
                Notice = Checks.Notice(facts.State, medic, settings.Difficulty),
                CanFinish = finish,
                CanCheck = Rules.CanBeChecked(facts),
            };
        }

        var own = new Dictionary<CharacterId, OwnEntry>();
        for (int i = 0; i < table.Count; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: true, Medical: { } medical } c || !medical.Dead && !medical.Incapacitated) continue;
            ulong id = c.LastingId.Value;
            own[table.IdOf(i)] = new(c.Name, StateOf(medical), _wishes.TryGetValue(id, out float wish) ? wish : null, _takenForDead.Contains(id),
                !medical.Dead && IsLastLiving(world, i));
        }

        view.Publish(victims, attackers, people, own, DescribeFeuds(world));
        _viewStale = false;
    }

    public void Ready(World world, bool fromSave)
    {
        if (fromSave)
        {
            var kept = world.LastingIds.KeptIds().Select(id => id.Value).ToHashSet();
            foreach (ulong gone in _timesDown.Keys.Where(id => !kept.Contains(id)).ToList()) _timesDown.Remove(gone);
            _takenForDead.RemoveWhere(id => !kept.Contains(id));
            foreach (var feud in _feuds) feud.Members.RemoveWhere(id => !kept.Contains(id));
            _feuds.RemoveAll(f => f.Members.Count == 0);
            foreach (ulong gone in _verdicts.Keys.Where(id => !kept.Contains(id)).ToList()) _verdicts.Remove(gone);
        }

        Publish(world);
    }

    #endregion

    #region Times down, verdicts, state and saves

    /// <summary>
    /// Told after the slow world, where nothing may be changed: counted at the next tick. The view is made at once, so that the panel never shows the
    /// real state of one who just fell.
    /// </summary>
    public void KnockoutChanged(World world, in KnockoutChange change)
    {
        if (!change.Unconscious) return;

        _knockedOut.Add(change.Character);
        _fallen.Add(change.Character);
        Publish(world);
    }

    /// <summary>
    /// Whoever got up is plainly alive, and unknown again the next time down.
    /// </summary>
    void ForgetTheRisen(World world)
    {
        _takenForDead.RemoveWhere(IsUp);
        foreach (ulong up in _notBefore.Keys.Where(IsUp).ToList()) _notBefore.Remove(up);

        List<ulong>? risen = null;
        foreach (ulong id in _verdicts.Keys)
        {
            if (IsUp(id)) (risen ??= []).Add(id);
        }

        if (risen is null) return;
        foreach (ulong id in risen) _verdicts.Remove(id);
        _viewStale = true;

        bool IsUp(ulong id) => world.Characters.TryResolveNext(world.LastingIds.Find(new(id)), out int slot)
            && world.Characters.Cold(slot) is { Medical: { Dead: false, Incapacitated: false } };
    }

    void CountKnockouts(World world)
    {
        foreach (var character in _knockedOut)
        {
            if (!world.Characters.TryResolveNext(character, out int slot) || world.Characters.Cold(slot) is not { } fallen) continue;

            ulong id = world.LastingIds.GetOrGive(character).Value;
            _timesDown[id] = _timesDown.GetValueOrDefault(id) + 1;
            _viewStale |= _verdicts.Remove(id);
            if (fallen.IsPlayer) DownAnew(world, id);
        }

        _knockedOut.Clear();
    }

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(_force is { } force ? force ? 2 : 1 : 0);
        hasher.Add(_forceCheck is { } right ? right ? 2 : 1 : 0);
        hasher.Add(_forceWish);
        hasher.Add(_acts.Count);
        foreach (var act in _acts)
        {
            hasher.Add(act.Attacker);
            hasher.Add(act.Victim);
            hasher.Add(act.Arrived);
            hasher.Add(act.Check);
            hasher.Add(act.Strike);
        }

        foreach (var request in _requests)
        {
            hasher.Add(request.Who);
            hasher.Add(request.Victim);
        }

        hasher.Add(_roused.Count);
        foreach (var roused in _roused) hasher.Add(roused.Victim);
        foreach (var (id, times) in _timesDown)
        {
            hasher.Add(id);
            hasher.Add(times);
        }

        hasher.Add(_verdicts.Count);
        foreach (var (id, verdict) in _verdicts)
        {
            hasher.Add(id);
            hasher.Add((int)verdict.Shown);
            hasher.Add((int)verdict.Real);
        }

        hasher.Add(_takenForDead.Count);
        foreach (ulong id in _takenForDead) hasher.Add(id);
        foreach (var (id, tick) in _notBefore)
        {
            hasher.Add(id);
            hasher.Add(tick);
        }

        HashFeuds(ref hasher);
    }

    public void Write(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(4);   // format
        w.Write(_timesDown.Count);
        foreach (var (id, times) in _timesDown)
        {
            w.Write(id);
            w.Write(times);
        }

        w.Write(_verdicts.Count);
        foreach (var (id, verdict) in _verdicts)
        {
            w.Write(id);
            w.Write((byte)verdict.Shown);
            w.Write((byte)verdict.Real);
        }

        w.Write(_takenForDead.Count);
        foreach (ulong id in _takenForDead) w.Write(id);

        WriteFeuds(w);
    }

    public void Read(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        int format = r.ReadInt32();
        if (format is not (1 or 2 or 3 or 4)) return;

        _timesDown.Clear();
        _verdicts.Clear();
        _takenForDead.Clear();
        _notBefore.Clear();
        _feuds.Clear();
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            ulong id = r.ReadUInt64();
            _timesDown[id] = r.ReadInt32();
        }

        if (format < 2) return;   // before specs/002
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            ulong id = r.ReadUInt64();
            _verdicts[id] = new((DownState)r.ReadByte(), (DownState)r.ReadByte());
        }

        if (format < 3) return;   // before specs/003
        for (int left = r.ReadInt32(); left > 0; left--) _takenForDead.Add(r.ReadUInt64());

        if (format < 4) return;   // before specs/006
        ReadFeuds(r);
    }

    #endregion
}
