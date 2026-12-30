using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace XIVHeadless;

internal static class IdleConditions
{
    internal static bool BetweenAreas(ICondition flags) =>
        flags[ConditionFlag.BetweenAreas] || flags[ConditionFlag.BetweenAreas51];

    internal static bool CanPause3D(ICondition flags) =>
        !BetweenAreas(flags) &&
        !flags[ConditionFlag.OccupiedInCutSceneEvent] && !flags[ConditionFlag.WatchingCutscene] &&
        !flags[ConditionFlag.WatchingCutscene78] && !flags[ConditionFlag.InCombat] &&
        !flags[ConditionFlag.OccupiedInEvent] && !flags[ConditionFlag.OccupiedInQuestEvent];

    internal static bool NormalOnly(ICondition flags)
    {
        // AnyExcept(Normal) only checks for the absence of Normal. Check the
        // other flags directly, including unknown ones, without allocating a set.
        const int normal = (int)ConditionFlag.NormalConditions;
        int count = flags.MaxEntries;
        if (count <= normal || !flags[normal]) return false;
        for (int i = 0; i < count; ++i)
            if (i != normal && flags[i]) return false;
        return true;
    }
}
