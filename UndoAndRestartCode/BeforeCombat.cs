using MegaCrit.Sts2.Core.Combat;

namespace UndoAndRestartCode;

internal static partial class Journal
{
    // Combat snapshots start after room entry. Resolve the predecessor on the
    // current branch, never by subtracting from the combat snapshot index.
    internal static int BeforeCombatIndex()
    {
        if (!Solo || !CombatManager.Instance.IsInProgress || Current == null) return -1;
        int entry = Cursor;
        while (entry >= 0 && Log[entry].Kind == "fight") entry--;
        if (entry <= 0) return -1;
        if (Log[entry].Kind == "room")
        {
            if (Log[entry - 1].Kind == "map") return entry - 1;
            entry--;
        }

        // Some events start combat without recording a separate room entry.
        // Replaying the triggering option would immediately enter combat again.
        if (entry > 0 && Log[entry].Kind == "event" &&
            ReferenceEquals(Log[entry - 1].Floor, Log[entry].Floor) &&
            Log[entry - 1].Kind is "event" or "room")
            return entry - 1;
        return -1;
    }

    internal static void ReturnBeforeCombat()
    {
        int target = BeforeCombatIndex();
        if (target >= 0 && !Locked && CanBrowse) Jump(target);
    }
}
