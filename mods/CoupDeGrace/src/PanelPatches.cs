using HarmonyLib;
using Meitou.Game;
using Meitou.Game.Ui;
using Meitou.Simulation;

namespace CoupDeGrace;

/// <summary>
/// The character panel shows what a check found, or "Unknown", in place of the real state (specs/002). The game has no hook for one character's
/// state, so these patch two of its internals: check them again when the pinned game version changes.
/// </summary>
static class PanelPatches
{
    static VictimView? s_view;

    /// <summary>
    /// False when the game's panel cannot be patched. It would then show who is alive, so nothing is hidden and there is nothing to check.
    /// </summary>
    public static bool Apply(Harmony harmony, VictimView view, Action<string> log)
    {
        s_view = view;
        try
        {
            Patch(harmony);
            return true;
        }
        catch (Exception e)
        {
            log($"the character panel could not be changed, so the downed need no check: {e.Message}");
            return false;
        }
    }

    // On its own, so that a game without these members fails here, inside the try.
    static void Patch(Harmony harmony)
    {
        var word = AccessTools.Method(typeof(HudPanels), nameof(HudPanels.HealthWord), [typeof(CharacterSnapshot), typeof(bool)])
            ?? throw new MissingMethodException(nameof(HudPanels), nameof(HudPanels.HealthWord));
        var lines = AccessTools.Method(typeof(HudPanels), nameof(HudPanels.StateLines))
            ?? throw new MissingMethodException(nameof(HudPanels), nameof(HudPanels.StateLines));
        harmony.Patch(word, postfix: new HarmonyMethod(typeof(PanelPatches), nameof(ShowWord)));
        harmony.Patch(lines, postfix: new HarmonyMethod(typeof(PanelPatches), nameof(ShowLines)));
    }

    /// <summary>
    /// The entry of someone whose real state is hidden. The view is a few ticks old, so the snapshot says whether the person is still down.
    /// </summary>
    static VictimEntry? Hidden(CharacterSnapshot lead) =>
        lead.Body is { Dead: true } or { Unconscious: true } && s_view?.Victim(lead.Id) is { Hidden: true } entry ? entry : null;

    static string? Colour(DownState? shown) => shown switch
    {
        DownState.Dead or DownState.Dying or DownState.Unconscious => PlayerInterface.BadColour,
        DownState.PlayingDead => PlayerInterface.MainColour,
        _ => null,
    };

    static void ShowWord(CharacterSnapshot lead, ref (string Text, string? Colour, string Tip) __result)
    {
        if (Hidden(lead) is { } entry) __result = (Checks.Word(entry.Shown), Colour(entry.Shown), Checks.Tip(entry.Shown));
    }

    /// <summary>
    /// The lines are State, Goal and Encumbrance, and Current Skill for the living only.
    /// </summary>
    static void ShowLines(CharacterSnapshot lead, ref PlayerInterface.HudLine[] __result)
    {
        if (Hidden(lead) is not { } entry || __result.Length < 3) return;

        var state = new PlayerInterface.HudLine(__result[0].Label, Checks.Word(entry.Shown), ValueColour: Colour(entry.Shown), Tooltip: Checks.Tip(entry.Shown));
        var goal = new PlayerInterface.HudLine(__result[1].Label, "", Tooltip: __result[1].Tooltip);
        __result = [state, goal, __result[2]];
    }
}
