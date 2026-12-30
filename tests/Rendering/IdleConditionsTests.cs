#if TEST_CONDITIONS
using System.Reflection;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using XIVHeadless;

internal static class IdleConditionsTests
{
    // Use the SDK's interface and enum. Expose only the raw flags so the test
    // doesn't reproduce helper semantics from a particular version of Dalamud.
    public class Conditions : DispatchProxy
    {
        internal readonly bool[] Flags = new bool[128];
        protected override object Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            "get_MaxEntries" => Flags.Length,
            "get_Item" => Flags[Convert.ToInt32(args![0])],
            _ => throw new NotSupportedException(method?.Name)
        };
    }

    internal static void Verify(Action<bool, string> check)
    {
        var condition = DispatchProxy.Create<ICondition, Conditions>();
        var flags = ((Conditions)condition).Flags;
        int normal = (int)ConditionFlag.NormalConditions;
        check(!IdleConditions.NormalOnly(condition), "no conditions cannot count as idle");
        flags[normal] = true;
        check(IdleConditions.NormalOnly(condition), "normal alone is eligible");
        check(IdleConditions.CanPause3D(condition), "normal gameplay allows a 3D pause");
        foreach (var flag in new[] { ConditionFlag.InCombat, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51,
                     ConditionFlag.OccupiedInEvent, ConditionFlag.OccupiedInQuestEvent, ConditionFlag.OccupiedInCutSceneEvent,
                     ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78 })
        {
            flags[(int)flag] = true;
            check(IdleConditions.BetweenAreas(condition) == (flag is ConditionFlag.BetweenAreas or ConditionFlag.BetweenAreas51),
                $"loading status with {flag}");
            check(!IdleConditions.CanPause3D(condition) && !IdleConditions.NormalOnly(condition), $"{flag} blocks pause and pacing");
            flags[(int)flag] = false;
        }
        flags[^1] = true;
        check(!IdleConditions.NormalOnly(condition), "unknown flags block idle pacing");
    }
}
#endif
