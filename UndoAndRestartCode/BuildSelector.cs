using System.Reflection;
using MegaCrit.Sts2.Core.Runs;

namespace UndoAndRestartCode;

internal static class BuildSelector
{
    // The beta loader preloads extra_dlls. Match the API rather than a version
    // string so a later public build with the same API can use it as well.
    internal static bool NeedsBeta(Type manager) =>
        manager.GetProperty("MerchantSynchronizer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) != null ||
        manager.Assembly.GetType("MegaCrit.Sts2.Core.Entities.FoolArrows.ArrowSlot") != null;

    internal static bool StartBetaIfNeeded()
    {
        if (!NeedsBeta(typeof(RunManager))) return false;
        // Both implementations must come from the same build.
        var beta = AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a =>
            a.GetName().Name == "PreviousPlan" && a.GetName().Version == typeof(BuildSelector).Assembly.GetName().Version)
            ?? throw new InvalidOperationException("Missing PreviousPlan.Beta.dll. Reinstall the complete mod.");
        var entry = beta.GetType("UndoAndRestartCode.MainFile", throwOnError: true)!;
        entry.GetMethod("Initialize", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, null);
        return true;
    }
}
