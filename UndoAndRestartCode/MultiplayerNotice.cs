using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Multiplayer.Connection;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace UndoAndRestartCode;

[HarmonyPatch]
internal static class MultiplayerNotice
{
    private static bool pending;
    private static bool resumingInvite;
    private const string Table = "main_menu_ui";
    private const string Title = "PREVIOUS_PLAN_EXPERIMENTAL.title";
    private const string Body = "PREVIOUS_PLAN_EXPERIMENTAL.body";
    private const string Continue = "PREVIOUS_PLAN_EXPERIMENTAL.continue";

    // Only intercept entry from the main menu. Returning from a lobby should
    // not prompt a second time, and the original first-run warning still runs.
    [HarmonyPrefix, HarmonyPatch(typeof(NMainMenu),nameof(NMainMenu.OpenMultiplayerSubmenu),new[]{typeof(NButton)})]
    private static bool OnMenu(NMainMenu __instance)
    {
        if(!pending) _=Open(__instance);
        return false;
    }

    private static async Task Open(NMainMenu menu)
    {
        try
        {
            if(await Confirm(menu)) menu.OpenMultiplayerSubmenu();
        }
        catch(Exception ex){MainFile.Logger.Warn("Multiplayer menu: "+ex);}
    }

    [HarmonyPrefix,HarmonyPatch(typeof(NMainMenu),nameof(NMainMenu.JoinGame))]
    private static bool OnInvite(NMainMenu __instance,IClientConnectionInitializer __0,ref Task __result)
    {
        if(resumingInvite)return true;
        __result=pending?Task.CompletedTask:Join(__instance,__0);
        return false;
    }

    private static async Task Join(NMainMenu menu,IClientConnectionInitializer connection)
    {
        if(!await Confirm(menu))return;
        Task original;
        resumingInvite=true;
        try{original=menu.JoinGame(connection);}
        finally{resumingInvite=false;}
        await original;
    }

    private static async Task<bool> Confirm(NMainMenu menu)
    {
        pending=true;
        NGenericPopup? popup=null;
        try
        {
            var modals=NModalContainer.Instance;
            if(modals==null || modals.OpenModal!=null)return false;
            LocManager.Instance.GetTable(Table).MergeWith(new Dictionary<string,string>{
                [Title]="上一步计划 · 实验性功能",
                [Body]="多人回溯可能导致不同步或掉线。\n建议先用新对局体验。\n\n全员需启用同一版本的模组。\n默认仅房主可操作，也可授权队友。\n每次回溯都会影响全队。",
                ["PREVIOUS_PLAN_EXPERIMENTAL.cancel"]="取消",
                [Continue]="继续联机"
            });
            popup=NGenericPopup.Create();
            if(popup==null)return false;
            modals.Add(popup);
            var closed=new TaskCompletionSource<bool>();
            popup.TreeExited+=()=>closed.TrySetResult(false);
            var answer=popup.WaitForConfirmation(new LocString(Table,Body),new LocString(Table,Title),
                new LocString(Table,"PREVIOUS_PLAN_EXPERIMENTAL.cancel"),new LocString(Table,Continue));
            var result=await Task.WhenAny(answer,closed.Task);
            bool accepted=await result;
            if(ReferenceEquals(modals.OpenModal,popup))modals.Clear();
            if(accepted)await GodotFrames.NextProcessFrameAsync();
            return accepted && GodotObject.IsInstanceValid(menu) && menu.IsInsideTree();
        }
        catch(Exception ex)
        {
            if(NModalContainer.Instance is {} container && popup!=null && ReferenceEquals(container.OpenModal,popup))
                container.Clear();
            else if(GodotObject.IsInstanceValid(popup))popup!.QueueFree();
            MainFile.Logger.Warn("Multiplayer notice: "+ex);
            return false;
        }
        finally{pending=false;}
    }
}
