using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;
namespace UndoAndRestartCode;

[HarmonyPatch]
internal static class RoomLifecycle
{
    internal static bool Ended { get; private set; }
    static readonly List<Task> pending = new();
    internal static bool Changing
    {
        get { pending.RemoveAll(t => t.IsCompleted); return pending.Count != 0; }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RunManager), "EnterRoomInternal")]
    static void Track(Task __result)
    {
        pending.RemoveAll(t => t.IsCompleted);
        if (__result is { IsCompleted: false }) pending.Add(__result);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RunManager), "OnEnded")]
    static void End() => Ended = true;

    [HarmonyPrefix, HarmonyPatch(typeof(RunManager), nameof(RunManager.Launch))]
    static void Begin() { Ended = false; pending.Clear(); }
}
