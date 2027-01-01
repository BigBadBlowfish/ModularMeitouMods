using System.Globalization;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Dialogue;
using Meitou.Simulation.Factions;

namespace CoupDeGrace;

/// <summary>
/// Squads that remember their fights with the player's people (specs/006): they warn, and in the end they kill everyone who is down. This part keeps
/// the memory and says the lines; who goes to whom, the check and the strike are those of specs/003.
/// </summary>
sealed partial class CoupSystem
{
    /// <summary>
    /// Keeps the rolls of provoked squads apart from the others, and the choice of a line from the roll.
    /// </summary>
    const ulong ProvokedRolls = 1UL << 49, LinePicks = 1UL << 50;

    readonly List<Feud> _feuds = [];

    /// <summary>
    /// What the observers saw since the last serial step, in order. They may not change the world, and a lasting id is a change.
    /// </summary>
    readonly List<(CharacterId Attacker, CharacterId Victim)> _blows = [];
    readonly List<CharacterId> _fallen = [];

    /// <summary>
    /// Who struck someone last, until they fall or all is forgotten.
    /// </summary>
    readonly Dictionary<CharacterId, CharacterId> _lastStriker = [];

    /// <summary>
    /// Hours the console added (<see cref="PassHours"/>).
    /// </summary>
    double _passed;

    double Now(World world) => world.GameHours + _passed;

    public void Defended(World world, in CombatDefence defence)
    {
        if (defence.Intended) NoteBlow(world, defence.Attacker, defence.Defender, landed: false);
    }

    void NoteBlow(World world, CharacterId attacker, CharacterId victim, bool landed)
    {
        if (settings.EnemiesFinish == EnemiesFinish.Off || !world.Characters.TryResolveNext(victim, out int v)) return;

        bool attacks = world.Characters.TryResolveNext(attacker, out int a) && world.Characters.Cold(a)!.IsPlayer;
        bool isPlayers = world.Characters.Cold(v)!.IsPlayer;
        if (landed && (attacks || isPlayers || _lastStriker.ContainsKey(victim))) _lastStriker[victim] = attacker;
        if (attacks != isPlayers) _blows.Add((attacker, victim));
    }

    void StepFeuds(World world)
    {
        if (settings.EnemiesFinish == EnemiesFinish.Off)
        {
            _feuds.Clear();
            _blows.Clear();
            _fallen.Clear();
            _lastStriker.Clear();
            return;
        }

        foreach (var (attacker, victim) in _blows) TakeBlow(world, attacker, victim);
        _blows.Clear();
        foreach (var who in _fallen) TakeFall(world, who);
        _fallen.Clear();

        foreach (var feud in _feuds)
            if (feud.Fighting) EndIfOver(world, feud);
        NoteOrders(world);

        if (world.Tick % (long)MathF.Ceiling(Tuning.WishEverySeconds / world.TickSeconds) != 0) return;
        foreach (var feud in _feuds)
        {
            Locate(world, feud);
            if (feud is not { Kills: true, Fighting: false } || Now(world) - feud.LastEnd <= Tuning.KillHours && AnyLeftToKill(world, feud)) continue;
            log($"squad {feud.Squad} is done killing");
            feud.StopKilling();
        }

        _feuds.RemoveAll(f => f.IsOver(Now(world)));
        if (_feuds.Count == 0) _lastStriker.Clear();
    }

    void TakeBlow(World world, CharacterId attacker, CharacterId victim)
    {
        var table = world.Characters;
        if (!table.TryResolveNext(attacker, out int a) || !table.TryResolveNext(victim, out int v)) return;

        bool byPlayer = table.Cold(a)!.IsPlayer;
        var (own, other) = byPlayer ? (a, v) : (v, a);
        if (table.Cold(other) is not { IsPlayer: false, SlaveState: 0 } c || SquadRegistry.IsAnimal(c)
            || world.Players.Of(table.Cold(own)!.Faction)?.Ordinal is not { } player) return;

        var feud = FeudOf(world, c, player);
        if (feud is not null && feud.IsOver(Now(world)))
        {
            _feuds.Remove(feud);
            feud = null;
        }

        if (feud is null) _feuds.Add(feud = new Feud { Player = player });
        if (!feud.Fighting)
        {
            Muster(world, feud, other, c);
            log($"squad {feud.Squad} and {table.Cold(own)!.Name} fight, {(byPlayer ? "yours" : "they")} struck first{(feud.Ordered ? ", on your order" : "")}");
        }

        feud.Opponents.Add(world.LastingIds.GetOrGive(table.IdOf(own)).Value);
        int row = feud.Blow(world.Tick);
        if (row == 0) return;

        double hours = Now(world) - feud.LastEnd;
        log(string.Create(CultureInfo.InvariantCulture, $"{table.Cold(own)!.Name} attacks squad {feud.Squad} again after {hours:0.0} h: return {feud.Returns}, grievances {feud.Grievances}"));
        Warn(world, feud, row, hours, own, other);
    }

    /// <summary>
    /// Whom the player has ordered an attack on. A character that only defends itself has no such order.
    /// </summary>
    void NoteOrders(World world)
    {
        bool any = false;
        foreach (var feud in _feuds)
        {
            feud.Ordered = false;
            any |= feud is { TheyWon: true, Fighting: false };
        }

        if (!any) return;
        var table = world.Characters;
        for (int i = 0; i < table.Count; i++)
        {
            if (!table.Next[i].Alive || table.Cold(i) is not { IsPlayer: true } own
                || own.OrderQueue.Front is not { Row: TaskType.FocusedMeleeAttack or TaskType.UnprovokedFocusedMeleeAttack or TaskType.ShootAtTarget } order
                || !table.TryResolveNext(order.Target, out int target) || table.Cold(target) is not { IsPlayer: false } enemy
                || world.Players.Of(own.Faction)?.Ordinal is not { } player) continue;
            if (FeudOf(world, enemy, player) is { } feud) feud.Ordered = true;
        }
    }

    /// <summary>
    /// Takes down who is in the squad as a fight begins: by them it is found again after a load.
    /// </summary>
    static void Muster(World world, Feud feud, int slot, CharacterCold c)
    {
        feud.Squad = c.SquadId;
        feud.Members.Clear();
        feud.Opponents.Clear();
        feud.Members.Add(world.LastingIds.GetOrGive(world.Characters.IdOf(slot)).Value);
        foreach (int i in SlotsOf(world, feud)) feud.Members.Add(world.LastingIds.GetOrGive(IdNow(world, i)).Value);
    }

    void Warn(World world, Feud feud, int row, double hours, int own, int struck)
    {
        var table = world.Characters;
        if (Provocations.Warning(row, hours, IsAlone(world, feud)) is not { } line) return;
        if (WishOf(world, struck, own) is { HasOtherUse: true } or { WouldArrest: true }) return;

        Say(world, SpeakerOf(world, feud, struck), table.IdOf(own), line);
    }

    void Say(World world, int speaker, CharacterId to, string line)
    {
        if (!IsUp(world, speaker)) return;

        world.SystemOf<DialogueSystem>()?.Say(world, world.Characters.IdOf(speaker), line, new SpeechOptions { Facing = to, Logged = true });
        log($"{world.Characters.Cold(speaker)!.Name} says: {line}");
    }

    /// <summary>
    /// The squad's leader, if up and near, or else <paramref name="near"/>.
    /// </summary>
    static int SpeakerOf(World world, Feud feud, int near)
    {
        var table = world.Characters;
        return world.Squads.Find(feud.Squad) is { } squad && table.TryResolveNext(squad.Leader, out int leader) && IsUp(world, leader)
            && Vector3.DistanceSquared(table.Next[leader].Position, table.Next[near].Position) <= Tuning.EnemyRange * Tuning.EnemyRange ? leader : near;
    }

    /// <summary>
    /// Whoever struck them last brought them down. Nobody did: then the squad they are fighting, or, for one of a squad, its opponents.
    /// </summary>
    void TakeFall(World world, CharacterId who)
    {
        var table = world.Characters;
        bool struck = _lastStriker.Remove(who, out var striker);
        if (!table.TryResolveNext(who, out int f) || table.Cold(f) is not { } fallen) return;

        Feud? feud;
        if (!struck)
        {
            feud = _feuds.Find(x => x.Fighting && (fallen.IsPlayer
                ? !fallen.LastingId.IsNone && x.Opponents.Contains(fallen.LastingId.Value) : FeudOf(world, fallen, x.Player) == x));
        }
        else
        {
            if (!table.TryResolveNext(striker, out int s) || table.Cold(s) is not { } by || fallen.IsPlayer == by.IsPlayer) return;
            feud = world.Players.Of((fallen.IsPlayer ? fallen : by).Faction)?.Ordinal is { } player ? FeudOf(world, fallen.IsPlayer ? by : fallen, player) : null;
        }

        if (feud is not { Fighting: true }) return;
        if (!fallen.IsPlayer) feud.Felled = true;
        else if (fallen.Animal is null) feud.Lost(world.LastingIds.GetOrGive(who).Value);
    }

    void EndIfOver(World world, Feud feud)
    {
        float quiet = (world.Tick - feud.LastBlow) * world.TickSeconds;
        if (quiet < Tuning.FightWonSeconds) return;

        var slots = SlotsOf(world, feud);
        bool onFeet = slots.Exists(i => IsUp(world, i));
        bool opposed = feud.Opponents.Any(id => world.Characters.TryResolveNext(world.LastingIds.Find(new(id)), out int slot) && IsUp(world, slot))
            || IsHelpComing(world, feud, slots);
        if (onFeet && opposed && quiet < Tuning.FightOverSeconds) return;

        int before = feud.Grievances;
        bool rolls = feud.End(Now(world), new FightEnd(onFeet, slots.Exists(i => world.Characters.Cold(i)!.Medical is { Dead: false }), slots.Count > 0));
        if (feud.Grievances > before) log($"squad {feud.Squad} was beaten: grievances {feud.Grievances}");
        else if (feud.FirstDown != 0) log($"squad {feud.Squad} won: grievances {feud.Grievances}");
        if (!rolls) return;

        float roll = _forceWish ? 0 : Rng.Float(Rng.Hash(world.Seed, feud.FirstDown, purpose, ProvokedRolls + (ulong)_timesDown.GetValueOrDefault(feud.FirstDown)));
        feud.Decide(roll, settings.EnemiesFinish);
        log(string.Create(CultureInfo.InvariantCulture, $"squad {feud.Squad}: chance to kill {Provocations.Chance(feud.Grievances, settings.EnemiesFinish):0.00}, "
            + $"the last one too {Provocations.ChanceOfLast(feud.Grievances, settings.EnemiesFinish):0.00}, roll {roll:0.0000}: "
            + $"{(feud.KillsLast ? "kills all" : feud.Kills ? "kills all but the last" : "lets them live")}"));
        if (!feud.KillsLast) SayMercy(world, feud, slots);
    }

    /// <summary>
    /// They let those who are down live, and say so to the first of them who is alive and near. Not if one of them will kill out of hatred all the same.
    /// </summary>
    void SayMercy(World world, Feud feud, List<int> slots)
    {
        var table = world.Characters;
        var up = slots.FindAll(i => IsUp(world, i));
        bool IsNear(int a, int b) => Vector3.DistanceSquared(table.Next[a].Position, table.Next[b].Position) <= Tuning.EnemyRange * Tuning.EnemyRange;

        int to = -1, near = -1;
        foreach (ulong id in feud.Opponents.OrderBy(x => x != feud.FirstDown))
        {
            if (!table.TryResolveNext(world.LastingIds.Find(new(id)), out to) || table.Cold(to)!.Medical is not { Dead: false }) continue;
            near = up.FindIndex(i => IsNear(i, to));
            if (near >= 0) break;
        }

        if (near < 0 || feud.Kills && !IsLastLiving(world, to)) return;
        if (WishOf(world, up[near], to) is { HasOtherUse: true } or { WouldArrest: true }) return;
        for (int v = 0; v < table.Count; v++)
        {
            if (!table.Next[v].Alive || table.Cold(v) is not { IsPlayer: true, Animal: null, Medical: { Dead: false, Incapacitated: true } } c || !IsOf(world, c, feud)
                || IsLastLiving(world, v)) continue;
            float roll = WishRoll(world, world.LastingIds.GetOrGive(table.IdOf(v)).Value);
            if (up.Exists(i => IsNear(i, v) && roll < Wishes.Chance(WishOf(world, i, v), settings.EnemiesFinish))) return;
        }

        if (Provocations.Mercy(feud.Grievances, IsAlone(world, feud)) is { } line) Say(world, SpeakerOf(world, feud, up[near]), table.IdOf(to), line);
    }

    /// <summary>
    /// Whether one of the player's who has yet to strike is fighting near: joining a fight is no new attack.
    /// </summary>
    static bool IsHelpComing(World world, Feud feud, List<int> slots)
    {
        var table = world.Characters;
        for (int i = 0; i < table.Count; i++)
        {
            if (table.Next[i].Alive && table.Cold(i) is { IsPlayer: true, InCombat: true } c && IsUp(world, i) && IsOf(world, c, feud)
                && slots.Exists(s => Vector3.DistanceSquared(table.Next[s].Position, table.Next[i].Position) <= Tuning.KillRange * Tuning.KillRange)) return true;
        }

        return false;
    }

    /// <summary>
    /// Whether anyone of the player's is about whom the squad has yet to finish: down and not taken for dead, or up and fighting on.
    /// </summary>
    bool AnyLeftToKill(World world, Feud feud)
    {
        var table = world.Characters;
        var slots = SlotsOf(world, feud).FindAll(i => IsUp(world, i));
        for (int v = 0; v < table.Count; v++)
        {
            if (!table.Next[v].Alive || table.Cold(v) is not { IsPlayer: true, Animal: null, Medical: { Dead: false } medical } c || !IsOf(world, c, feud)) continue;
            var id = table.IdOf(v);
            if (medical.Incapacitated ? _takenForDead.Contains(c.LastingId.Value) : !c.InCombat && !_roused.Exists(r => r.Victim == id)) continue;
            if (!feud.KillsLast && IsLastLiving(world, v)) continue;
            if (slots.Exists(i => Vector3.DistanceSquared(table.Next[i].Position, table.Next[v].Position) <= Tuning.KillRange * Tuning.KillRange)) return true;
        }

        return false;
    }

    /// <summary>
    /// The feud over which this enemy is out to kill the victim, or null.
    /// </summary>
    Feud? KillsOver(World world, CharacterCold enemy, CharacterCold victim, bool isLast)
    {
        if (_feuds.Count == 0 || world.Players.Of(victim.Faction)?.Ordinal is not { } player) return null;
        return FeudOf(world, enemy, player) is { Kills: true } feud && (!isLast || feud.KillsLast) ? feud : null;
    }

    /// <summary>
    /// The line as the first of the squad sets out.
    /// </summary>
    void SayVerdict(World world, Feud feud, int enemy, int victim)
    {
        var id = world.Characters.IdOf(victim);
        log($"squad {feud.Squad} sets out to kill: {feud.Line}");
        ulong pick = Rng.Hash(world.Seed, world.LastingIds.GetOrGive(id).Value, purpose, LinePicks + (ulong)feud.Grievances);
        if (Provocations.Verdict(feud.Line, IsAlone(world, feud), pick) is { } line)
            Say(world, feud.Line == KillLine.Revenge ? SpeakerOf(world, feud, enemy) : enemy, id, line);
        feud.Line = KillLine.None;
    }

    /// <summary>
    /// The squad's memory of this player, by the squad's number, or after a load by the member. One who left a squad that is still about has no part in it.
    /// </summary>
    Feud? FeudOf(World world, CharacterCold c, int player)
    {
        if (c.SquadId >= 0 && _feuds.Find(f => f.Player == player && f.Squad == c.SquadId) is { } known) return known;
        if (c.LastingId.IsNone) return null;
        return _feuds.Find(f => f.Player == player && f.Members.Contains(c.LastingId.Value) && !IsAbout(world, f.Squad));
    }

    static bool IsAbout(World world, int squad) => squad >= 0 && world.Squads.Find(squad) is { Members.Count: > 0 };

    /// <summary>
    /// Finds the squad's new number after a load, or after it was off screen.
    /// </summary>
    void Locate(World world, Feud feud)
    {
        if (IsAbout(world, feud.Squad)) return;

        feud.Squad = -1;
        foreach (ulong id in feud.Members)
        {
            if (!world.Characters.TryResolveNext(world.LastingIds.Find(new(id)), out int slot) || world.Characters.Cold(slot) is not { IsPlayer: false, SquadId: >= 0 } c) continue;
            feud.Squad = c.SquadId;
            log($"squad {feud.Squad} is back, found by {c.Name} c:{slot}, {world.Squads.Find(c.SquadId)?.Members.Count ?? 0} in it");
            return;
        }
    }

    /// <summary>
    /// Those of the squad who are in the world, dead or alive.
    /// </summary>
    static List<int> SlotsOf(World world, Feud feud)
    {
        var table = world.Characters;
        List<int> slots = [];
        var ids = world.Squads.Find(feud.Squad) is { } squad ? squad.Members.ToList() : feud.Members.Select(id => world.LastingIds.Find(new(id))).ToList();
        foreach (var id in ids)
            if (table.TryResolveNext(id, out int slot) && table.Cold(slot) is { IsPlayer: false }) slots.Add(slot);

        return slots;
    }

    /// <summary>
    /// The game's <c>IdOf</c> is that of the last tick: wrong for one who came into the world in this one, as a squad does whose town loads.
    /// </summary>
    static CharacterId IdNow(World world, int slot) => new(slot, world.Characters.Next[slot].Generation);

    static bool IsAlone(World world, Feud feud) => SlotsOf(world, feud).Count(i => world.Characters.Cold(i)!.Medical is { Dead: false }) <= 1;

    static bool IsUp(World world, int slot) => world.Characters.Cold(slot) is { Medical: { Dead: false, Incapacitated: false } };

    static bool IsOf(World world, CharacterCold own, Feud feud) => world.Players.Of(own.Faction)?.Ordinal == feud.Player;

    static void StopPatrol(World world, CharacterId member)
    {
        if (!world.Characters.TryResolveNext(member, out int slot) || world.Squads.Find(world.Characters.Cold(slot)!.SquadId) is not { } squad) return;
        (squad.DebugPatrol, squad.PatrolPoint, squad.HomeRadius) = (false, null, 0);
    }

    /// <summary>
    /// For the console: what each squad about remembers, by its members.
    /// </summary>
    Dictionary<CharacterId, string> DescribeFeuds(World world)
    {
        Dictionary<CharacterId, string> said = [];
        foreach (var f in _feuds)
        {
            string text = string.Create(CultureInfo.InvariantCulture, $"squad {f.Squad}, grievances {f.Grievances}, returns {f.Returns}, "
                + $"{(f.Fighting ? "fighting" : f.TheyWon ? "they won" : f.OwesRevenge ? "they were beaten" : "undecided")}, "
                + $"chance {Provocations.Chance(f.Grievances, settings.EnemiesFinish):0.00}, last {Provocations.ChanceOfLast(f.Grievances, settings.EnemiesFinish):0.00}"
                + $"{(f.KillsLast ? ", kills all" : f.Kills ? ", kills all but the last" : "")}");
            foreach (int slot in SlotsOf(world, f)) said[IdNow(world, slot)] = text;
        }

        return said;
    }

    void HashFeuds(ref StateHasher hasher)
    {
        hasher.Add(_passed);
        hasher.Add(_feuds.Count);
        foreach (var f in _feuds)
        {
            hasher.Add(f.Player);
            hasher.Add(f.Squad);
            hasher.Add(f.Grievances);
            hasher.Add(f.Returns);
            hasher.Add(Flags(f));
            hasher.Add((int)f.Line);
            hasher.Add(f.LastEnd);
            hasher.Add(f.Fighting);
            hasher.Add(f.Ordered);
            hasher.Add(f.IsReturn);
            hasher.Add(f.Felled);
            hasher.Add(f.LastBlow);
            hasher.Add(f.FirstDown);
            foreach (ulong id in f.Members) hasher.Add(id);
            foreach (ulong id in f.Opponents) hasher.Add(id);
        }
    }

    static int Flags(Feud f) => (f.TheyWon ? 1 : 0) | (f.OwesRevenge ? 2 : 0) | (f.Kills ? 8 : 0) | (f.KillsLast ? 16 : 0);

    void WriteFeuds(BinaryWriter w)
    {
        w.Write(_feuds.Count);
        foreach (var f in _feuds)
        {
            w.Write(f.Player);
            w.Write(f.Grievances);
            w.Write(f.Returns);
            w.Write(Flags(f));
            w.Write((int)f.Line);
            w.Write(f.LastEnd - _passed);
            w.Write(f.Members.Count);
            foreach (ulong id in f.Members) w.Write(id);
        }
    }

    void ReadFeuds(BinaryReader r)
    {
        for (int left = r.ReadInt32(); left > 0; left--)
        {
            var f = new Feud { Player = r.ReadInt32(), Grievances = r.ReadInt32(), Returns = r.ReadInt32() };
            int flags = r.ReadInt32();
            (f.TheyWon, f.OwesRevenge, f.Kills, f.KillsLast) = ((flags & 1) != 0, (flags & 2) != 0, (flags & 8) != 0, (flags & 16) != 0);  // 4: unused
            f.Line = (KillLine)r.ReadInt32();
            f.LastEnd = r.ReadDouble();
            for (int members = r.ReadInt32(); members > 0; members--) f.Members.Add(r.ReadUInt64());
            _feuds.Add(f);
        }
    }
}
