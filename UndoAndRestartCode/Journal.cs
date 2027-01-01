using MegaCrit.Sts2.Core.Entities.Actions;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using System.Runtime.CompilerServices;
namespace UndoAndRestartCode;

// A floor owns an immutable save taken before the room roll. Store input
// descriptors, never live cards, scene nodes or combat snapshots across rooms.
[HarmonyPatch]
internal static partial class Journal
{
    internal record Floor(string Name,string Json,int Act,string Location);
    internal record Point(Floor Floor,string Title,string Kind,int Slot=0,string Key="",INetAction? Action=null,int Gold=-1,int Price=-1);
    internal static List<Point> Log => Paths[Active];
    static readonly ConditionalWeakTable<CombatSnapshot,Point> Links = new();
    static RunManager R => RunManager.Instance;
    static RunState? State => R.DebugOnlyGetState();
    static bool Solo => R.IsInProgress && R.NetService.Type == NetGameType.Singleplayer && !RoomLifecycle.Ended && !R.IsAbandoned;
    internal static bool Busy {get;private set;}
    internal static int Cursor {get;private set;} = -1;
    internal static int Revision;
    internal static bool OnMap => NMapScreen.Instance?.IsOpen == true && !CombatManager.Instance.IsInProgress;
    internal static bool Visible => Solo && !LastChance.Active && !CombatManager.Instance.IsInProgress &&
        (OnMap || State?.CurrentRoom is EventRoom or MerchantRoom);
    internal static bool Locked => Busy || working>0 || NMapScreen.Instance?.IsTraveling==true || RoomLifecycle.Changing || FloorRestartService.IsRestarting ||
        NGame.Instance?.Transition.InTransition != false || LastChance.Active;
    static Floor? floor;
    static string? beforeRoll;
    static int working;
    static Point? queued;
    static Point? Current => Cursor>=0 && Cursor<Log.Count ? Log[Cursor] : null;
    // Historical saves are transient. Writing an in-between map snapshot as a
    // vanilla room entry would repeat that room on the next Continue.
    [HarmonyPrefix,HarmonyPatch(typeof(SaveManager),nameof(SaveManager.IncrementNumReloads))]
    static bool TransientReload(SerializableRun save,ref Task __result)
    {
        if(!Busy || !ReferenceEquals(save,Loading)) return true;
        __result=Task.CompletedTask; return false;
    }
    internal static SerializableRun? Loading;
    static void Guard(Action f) {try{f();}catch(Exception ex){MainFile.Logger.Warn("Journal: "+ex);}}
    static void Add(Point p)
    {
        if(Busy || !Solo) return;
        if(Cursor+1<Log.Count)
        {
            Paths.Add(Log.Take(Cursor+1).ToList());
            Active=Paths.Count-1;
            PlanUi.Status(UndoText.Format("forked", Active+1));
        }
        Log.Add(p); Cursor=Log.Count-1; Revision++; Persist();
        MainFile.Logger.Info($"History {Cursor}: {p.Floor.Name} / {p.Title}");
    }
    [HarmonyPrefix,HarmonyPatch(typeof(RunManager),nameof(RunManager.CleanUp))]
    static void Clear()
    {
        historyMap=null;
        if(Busy) return;
        FlushCloud();
        ResetPaths(); Cursor=-1; queued=null; floor=null; beforeRoll=null; working=0; Revision++;
    }
    [HarmonyPrefix,HarmonyPatch(typeof(RunManager),"RollRoomTypeFor")]
    static void SaveBase() => Guard(()=>{
        beforeRoll=null;
        if(!Busy && Solo) beforeRoll=JsonSerializationUtility.ToJson(R.ToSave(null));
    });
    [HarmonyPrefix,HarmonyPatch(typeof(RunManager),nameof(RunManager.EnterRoom))]
    static void Enter(AbstractRoom room) => Guard(()=>{
        if(!ReferenceEquals(room,historyMap)) historyMap=null;
        if(Busy || !Solo || room is MapRoom) return;
        var json=beforeRoll; beforeRoll=null; queued=null; floor=null;
        if(json==null || room.IsPreFinished){if(matching) Rejoin("room"); return;}
        var name=room switch {
            MerchantRoom=>UndoText.Get("shop"), EventRoom e=>e.CanonicalEvent.Title.GetFormattedText(),
            CombatRoom=>room.RoomType.ToString() switch {"Boss"=>UndoText.Get("boss"),"Elite"=>UndoText.Get("elite"),_=>UndoText.Get("combat")},
            _=>room.RoomType.ToString() switch {"RestSite"=>UndoText.Get("rest"),"Treasure"=>UndoText.Get("treasure"),_=>UndoText.Get("room")}
        };
        if(Rejoin("room")) return;
        floor=new Floor(UndoText.Format("floor", State!.TotalFloor, name),json,State.CurrentActIndex,Location());
        Add(new(floor,UndoText.Format("enter",name),"room"));
    });
    static void SaveMap()
    {
        if(Busy || !Solo || CombatManager.Instance.IsInProgress) return;
        if(floor?.Act!=State!.CurrentActIndex) floor=null;
        if(Rejoin("map")) return;
        if(Current?.Kind=="map" && Current.Floor.Act==State.CurrentActIndex) return;
        queued=null;
        var json=JsonSerializationUtility.ToJson(R.ToSave(null));
        Add(new(floor ?? new Floor(UndoText.Get("start_map"),json,State.CurrentActIndex,Location()),UndoText.Get("map_route"),"map",Key:json));
    }
    [HarmonyPostfix,HarmonyPatch(typeof(NMapScreen),nameof(NMapScreen.Open))]
    static void OpenMap(NMapScreen __instance,bool isOpenedFromTopBar) => Guard(()=>{
        ProtectHistoryMap(__instance);
        if(!isOpenedFromTopBar && __instance.IsTravelEnabled && !RoomLifecycle.Changing) SaveMap();
    });
    [HarmonyPrefix,HarmonyPatch(typeof(NMapScreen),nameof(NMapScreen.TravelToMapCoord))]
    static void Travel() => Guard(SaveMap);
    [HarmonyPostfix,HarmonyPatch(typeof(NMapScreen),nameof(NMapScreen.SetTravelEnabled))]
    static void AllowMap(NMapScreen __instance) => Guard(()=>{if(__instance.IsTravelEnabled && __instance.IsOpen && State?.CurrentRoom is MapRoom)SaveMap();});
    [HarmonyPrefix,HarmonyPatch(typeof(EventSynchronizer),nameof(EventSynchronizer.ChooseLocalOption))]
    static void EventChoice(EventSynchronizer __instance,int index) => Guard(()=>{
        if(Busy || !Solo || floor==null || State?.CurrentRoom is not EventRoom) return;
        var opt=__instance.GetLocalEvent().CurrentOptions[index];
        if(opt.IsLocked || opt.IsProceed) return;
        Add(new(floor,UndoText.Format("option", index+1, opt.Title.GetFormattedText()),"event",index,opt.TextKey));
        _=WaitOption(__instance);
    });
    static async Task WaitOption(EventSynchronizer sync)
    {
        working++;
        try {await GodotFrames.NextProcessFrameAsync();await sync.AwaitPendingOptionTasks();}
        catch(Exception e){MainFile.Logger.Warn(e.Message);}
        finally {working=Math.Max(0,working-1);}
    }
    // New purchases use stable model IDs. Older histories match the original label.
    static string ItemKey(MerchantEntry e)=>e switch {
        MerchantCardEntry c when c.CreationResult?.Card is {} card=>"card:"+card.Id,
        MerchantRelicEntry r when r.Model is {} relic=>"relic:"+relic.Id,
        MerchantPotionEntry p when p.Model is {} potion=>"potion:"+potion.Id,
        MerchantCardRemovalEntry=>"service:remove",
        _=>Item(e)
    };
    static string Item(MerchantEntry e)=>e switch {
        MerchantCardEntry c=>c.CreationResult?.Card.Title ?? UndoText.Get("card"),
        MerchantRelicEntry r=>r.Model?.Title.GetFormattedText() ?? UndoText.Get("relic"),
        MerchantPotionEntry p=>p.Model?.Title.GetFormattedText() ?? UndoText.Get("potion"),
        MerchantCardRemovalEntry=>UndoText.Get("remove"),_=>e.GetType().Name
    };
    [HarmonyPrefix,HarmonyPatch(typeof(MerchantEntry),nameof(MerchantEntry.OnTryPurchaseWrapper))]
    static void Purchase(MerchantEntry __instance,MerchantInventory inventory,bool ignoreCost,out Point? __state)
    {
        __state=null;
        try {
            if(Busy || !Solo || ignoreCost || floor==null || State?.CurrentRoom is not MerchantRoom room || !ReferenceEquals(room.GetLocalInventory(),inventory))return;
            var entry=__instance;
            int slot=inventory.AllEntries.ToList().IndexOf(entry);
            if(slot<0)return;
            string label=Item(entry);
            __state=new(floor,UndoText.Format("purchase", label, entry.Cost),"buy",slot,ItemKey(entry),Price:entry.Cost);
            working++;
        }catch(Exception e){MainFile.Logger.Warn(e.Message);}
    }
    [HarmonyPostfix,HarmonyPatch(typeof(MerchantEntry),nameof(MerchantEntry.OnTryPurchaseWrapper))]
    static void Purchased(Point? __state,ref Task<bool> __result)
    {
        if(__state!=null) __result=CompletePurchase(__result,__state);
    }
    static async Task<bool> CompletePurchase(Task<bool> original,Point point)
    {
        try {
            bool success=await original;
            if(success && ReferenceEquals(point.Floor,floor)) Guard(()=>Add(point with {Gold=State!.Players[0].Gold}));
            return success;
        }finally {working=Math.Max(0,working-1);}
    }

    internal static void BeforeAction(GameAction action)=>Guard(()=>{
        if(Busy || !Solo || floor==null || LastChance.Active) return;
        queued=null;
        string? text=action switch {
            PlayCardAction a=>UndoText.Format("played",a.NetCombatCard.ToCardModelOrNull()?.Title ?? a.CardModelId.Entry),
            UsePotionAction=>UndoText.Get("use_potion"), DiscardPotionGameAction=>UndoText.Get("discard_potion"),
            EndPlayerTurnAction=>UndoText.Get("end_turn"), _=>null
        };
        if(text!=null) queued=new(floor,UndoText.Format("turn_action", UndoRedoManager.CurrentPlayerTurnNumber(), text),"fight",Action:action.ToNetAction());
    });
    internal static void Captured(CombatSnapshot snap)=>Guard(()=>{
        if(!Busy && queued!=null && queued.Floor==floor) {Add(queued);queued=null;}
        if(Current!=null) {Links.Remove(snap);Links.Add(snap,Current);}
    });
    internal static void Restored(CombatSnapshot snap)
    {
        queued=null;
        if(Links.TryGetValue(snap,out var p)){
            int i=Log.FindIndex(x=>ReferenceEquals(x,p));
            if(i>=0){Cursor=i;Revision++;Persist();}
        }
    }
    internal static bool? Route(int d)
    {
        if(Busy) return true;
        if(!Visible) return null;
        return Jump(Cursor+d);
    }
    internal static int Start => Log.FindIndex(x=>ReferenceEquals(x.Floor,floor) && x.Kind=="room");
    internal static bool Restart()=>Start>=0 && Jump(Start);
    internal static bool Jump(int target,int branch=-1)
    {
        if(branch<0)branch=Active;
        if(!CanBrowse || Locked || branch>=Paths.Count || target<0 || target>=Paths[branch].Count) {
            PlanUi.Status(UndoText.Get("wait")); return false;
        }
        PlanUi.Close(target>Cursor && branch==Active?1:-1);
        ActionHistoryOverlay.CloseForJump();
        _=Go(target,branch); return true;
    }
    static async Task Until(Func<bool> ready)
    {
        ulong end=Time.GetTicksMsec()+30000;
        while(!ready()){
            if(!Solo || Time.GetTicksMsec()>end) throw new TimeoutException(UndoText.Get("timeout"));
            await GodotFrames.NextProcessFrameAsync();
        }
    }
    static async Task Go(int target,int branch)
    {
        Busy=true; queued=null;
        int old=Cursor,oldActive=Active; var oldFloor=floor; bool started=false;
        Active=branch;
        try {
            var p=Log[target];
            bool map=p.Kind=="map";
            int start=map?target:Log.FindIndex(x=>ReferenceEquals(x.Floor,p.Floor) && x.Kind=="room");
            if(start<0) throw new InvalidOperationException(UndoText.Get("missing_start"));
            var data=JsonSerializationUtility.FromJson<SerializableRun>(map?p.Key:p.Floor.Json);
            if(!data.Success || data.SaveData==null) throw new InvalidOperationException(UndoText.Get("read_error"));
            RestoreMapFlags(map?p.Key:p.Floor.Json,data.SaveData);
            PlanUi.Status(UndoText.Format("return_act", p.Floor.Act+1, p.Floor.Name));
            floor=p.Floor; Cursor=start; queued=null; beforeRoll=null; matching=false; started=true;
            Loading=data.SaveData;
            try {await FloorRestartService.DoQuickRestart(data.SaveData,map);} finally {Loading=null;}
            if(!Solo) throw new InvalidOperationException(UndoText.Get("left_run"));
            if(!map && State?.CurrentRoom is MerchantRoom) NMerchantRoom.Instance?.OpenInventory();
            await GodotFrames.NextProcessFrameAsync();
            if(!map && State?.CurrentRoom is CombatRoom) await Until(Ready);
            LinkLive();
            for(int i=start+1;i<=target;i++){
                var op=Log[i];
                PlanUi.Status(UndoText.Format("replay", i-start, target-start, op.Title));
                if(op.Kind=="map")continue;
                if(op.Kind=="event"){
                    var sync=R.EventSynchronizer;
                    var options=sync.GetLocalEvent().CurrentOptions;
                    if(op.Slot>=options.Count || options[op.Slot].TextKey!=op.Key || options[op.Slot].IsLocked)
                        throw new InvalidOperationException(UndoText.Get("event_changed"));
                    sync.ChooseLocalOption(op.Slot);
                    await sync.AwaitPendingOptionTasks();
                }else if(op.Kind=="buy"){
                    var shop=((MerchantRoom)State!.CurrentRoom!).GetLocalInventory();
                    var item=shop.AllEntries.ElementAtOrDefault(op.Slot);
                    if(item==null || !item.IsStocked || (ItemKey(item)!=op.Key && Item(item)!=op.Key) || !item.EnoughGold || item.Cost!=op.Price)
                        throw new InvalidOperationException(UndoText.Get("item_changed"));
                    if(!await item.OnTryPurchaseWrapper(shop,false)) throw new InvalidOperationException(UndoText.Get("buy_failed"));
                    if(State!.Players[0].Gold!=op.Gold) throw new InvalidOperationException(UndoText.Get("gold_changed"));
                }else if(op.Action!=null){
                    await Until(Ready);
                    var action=op.Action.ToGameAction(State!.Players[0]);
                    int turn=UndoRedoManager.CurrentPlayerTurnNumber();
                    R.ActionQueueSynchronizer.RequestEnqueue(action);
                    await Until(()=>action.State is GameActionState.Finished or GameActionState.Canceled || LastChance.Active);
                    if(action.State!=GameActionState.Finished || action.Exception!=null || LastChance.Active) throw new InvalidOperationException(UndoText.Get("canceled"));
                    await Until(()=>Ready() && (action is not EndPlayerTurnAction || UndoRedoManager.CurrentPlayerTurnNumber()!=turn));
                }else throw new InvalidOperationException(UndoText.Get("unsupported"));
                await GodotFrames.NextProcessFrameAsync();
                Cursor=i; LinkLive();
            }
            PlanUi.Status(UndoText.Format("returned",p.Title));
        }catch(Exception e){
            if(!started){Active=oldActive;Cursor=old;floor=oldFloor;}
            else if(!Solo){ResetPaths();floor=null;Cursor=-1;}
            else if(Current==null) Cursor=old;
            PlanUi.Status(UndoText.Format("stopped",e.Message)); MainFile.Logger.Error("Journal restore: "+e);
        }finally{
            Busy=false;Revision++; if(started && Solo)Persist(); ActionHistoryOverlay.Refresh();
        }
    }
    static void LinkLive()
    {
        if(CombatManager.Instance.IsInProgress && UndoRedoManager.LiveSnapshot is {} s) Captured(s);
    }
    static bool Ready()
    {
        if(LastChance.Active) throw new InvalidOperationException(UndoText.Get("lethal"));
        return CombatManager.Instance.IsInProgress && !CombatManager.Instance.PlayerActionsDisabled &&
            CombatManager.Instance.DebugOnlyGetState()?.CurrentSide==CombatSide.Player &&
            R.ActionExecutor.CurrentlyRunningAction==null && R.ActionQueueSet.IsEmpty && UndoRedoManager.CurrentSnapshotIndex>=0;
    }
}
