using Meitou.Simulation;

namespace CoupDeGrace;

/// <summary>
/// What other mods add to an enemy's wish (specs/004), in load order.
/// </summary>
sealed class WishAddends(Action<string> log)
{
    readonly List<(string Mod, Func<World, CharacterId, CharacterId, float> Addend)> _all = [];

    public void Add(string modId, Func<World, CharacterId, CharacterId, float> addend)
    {
        Remove(modId);
        _all.Add((modId, addend));
    }

    public void Remove(string modId) => _all.RemoveAll(x => x.Mod == modId);

    public float Sum(World world, CharacterId enemy, CharacterId victim)
    {
        float sum = 0;
        for (int i = 0; i < _all.Count; i++)
        {
            float? added = Ask(_all[i].Mod, _all[i].Addend, world, enemy, victim);
            if (added is null) _all.RemoveAt(i--);
            else sum += added.Value;
        }

        return sum;
    }

    /// <summary>
    /// Null: the mod is at fault, and is asked no more.
    /// </summary>
    float? Ask(string mod, Func<World, CharacterId, CharacterId, float> addend, World world, CharacterId enemy, CharacterId victim)
    {
        try
        {
            float added = addend(world, enemy, victim);
            if (float.IsFinite(added)) return added;

            log($"{mod} gave {added} for a wish: not asked any more");
        }
        catch (Exception e)
        {
            log($"{mod} failed at a wish, and is not asked any more: {e}");
        }

        return null;
    }
}
