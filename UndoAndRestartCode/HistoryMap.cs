using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.MapDrawing;

namespace UndoAndRestartCode;

internal static partial class Journal
{
    // Ink belongs to the map, independent of the cursor and history branch.
    static readonly Dictionary<int, SerializableMapDrawings> actDrawings = new();

    static void RememberDrawings()
    {
        if (State is not { } run || NMapScreen.Instance?.Drawings is not { } canvas) return;
        actDrawings[run.CurrentActIndex] = canvas.GetSerializableMapDrawings() ?? new();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterAct))]
    static void BeforeLeavingAct(int __0) => Guard(() =>
    {
        if (!Busy && Solo && State is { } run && run.CurrentActIndex != __0)
            RememberDrawings();
    });

    internal static SerializableMapDrawings? DrawingsForRestart(SerializableRun target)
    {
        Guard(RememberDrawings);
        return actDrawings.GetValueOrDefault(target.CurrentActIndex) ?? target.MapDrawings;
    }

    // A restored map has no room beneath it. Vanilla enables Back based
    // on ActFloor, which must stay accurate for route selection.
    static MapRoom? historyMap;
    static int missingFrames;

    internal static MapRoom CreateHistoryMap()
    {
        missingFrames = 0;
        return historyMap = new MapRoom();
    }

    static bool InHistoryMap => historyMap != null && Solo &&
        ReferenceEquals(State?.CurrentRoom, historyMap);

    static void ProtectHistoryMap(NMapScreen screen)
    {
        if (InHistoryMap && AccessTools.Field(typeof(NMapScreen), "_backButton")?.GetValue(screen) is NBackButton button)
            button.Disable();
    }

    internal static void CheckHistoryMap()
    {
        if (!InHistoryMap) return;
        var screen = NMapScreen.Instance;
        if (screen == null || (screen.IsOpen && screen.Visible) || Locked ||
            !screen.IsTravelEnabled || NCapstoneContainer.Instance?.InUse != false ||
            NOverlayStack.Instance?.Peek() != null || NModalContainer.Instance?.OpenModal != null)
        {
            missingFrames = 0;
            return;
        }

        // Allow normal deck/overlay callbacks to finish first. Reopen through
        // the game's own path to restore input, focus and map animations.
        if (++missingFrames < 3) return;
        missingFrames = 0;
        if (screen.IsOpen) screen.Close(false);
        screen.Open(true);
        MainFile.Logger.Info("Reopened hidden history map.");
    }
}
