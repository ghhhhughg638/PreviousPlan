using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
namespace UndoAndRestartCode;

public sealed class PlanPacket : INetMessage
{
    internal enum Code : byte { Hello, Policy, Request, Prepare, Ready, Apply, Applied, Reject, Abort, Finish, Denied, Records, Shared }
    internal Code Op;
    internal uint Serial, Hash, Sequence, Target, TargetSequence;
    internal ulong Mask;
    internal ulong[] Keys=[];
    public bool ShouldBroadcast=>false;
    public bool ShouldBuffer=>false;
    public NetTransferMode Mode=>NetTransferMode.Reliable;
    public LogLevel LogLevel=>LogLevel.VeryDebug;
    public void Serialize(PacketWriter w)
    {
        w.WriteByte((byte)Op);w.WriteUInt(Serial);w.WriteUInt(Hash);w.WriteUInt(Sequence);
        w.WriteUInt(Target);w.WriteUInt(TargetSequence);w.WriteULong(Mask);
        if(Op is Code.Records or Code.Shared){
            w.WriteByte(checked((byte)Keys.Length));
            foreach(var key in Keys)w.WriteULong(key);
        }
    }
    public void Deserialize(PacketReader r)
    {
        Op=(Code)r.ReadByte();Serial=r.ReadUInt();Hash=r.ReadUInt();Sequence=r.ReadUInt();
        Target=r.ReadUInt();TargetSequence=r.ReadUInt();Mask=r.ReadULong();
        if(Op is Code.Records or Code.Shared){
            int count=r.ReadByte();
            if(count>40)throw new InvalidDataException("Invalid history size");
            Keys=new ulong[count];
            for(int i=0;i<count;i++) Keys[i]=r.ReadULong();
        }
    }
}

internal static partial class UndoRedoManager
{
    internal static IDisposable LockTeam(CombatState state)=>RestoreExecutionScope.Acquire(state);
    internal static bool TeamReady(CombatState s)=>CombatManager.Instance.IsInProgress &&
        !CombatManager.Instance.IsPaused && IsSafePlayPhase(s,out _) &&
        !s.Players.Any(p=>p.Creature.IsDead || CombatManager.Instance.IsPlayerReadyToEndTurn(p)) &&
        CombatRuntimeStateCleanup.FindRuntimeBlocker(out _)==null;
}

// Record the transport peer before the game resolves forwarded logical senders.
[HarmonyPatch(typeof(NetHostGameService),nameof(NetHostGameService.OnPacketReceived))]
internal static class PlanTransport
{
    [ThreadStatic] internal static ulong? Peer;
    static void Prefix(ulong __0,out ulong? __state){__state=Peer;Peer=__0;}
    static void Finalizer(ulong? __state)=>Peer=__state;
}
[HarmonyPatch]
internal static partial class Team
{
    internal record Point(uint Hash,uint Sequence,string Text,CombatSnapshot Snapshot);
    internal static readonly List<Point> History=new();
    internal static int Cursor=-1,Revision,Policy;
    internal static ulong Grants;
    static INetGameService? net;
    static MegaCrit.Sts2.Core.Multiplayer.Game.Lobby.RunLobby? lobby;
    static bool resetPending;
    static RunManager R=>RunManager.Instance;
    internal static bool Active=>net!=null;
    internal static bool Host=>net?.Type==NetGameType.Host;
    internal static ulong Owner=>Host?net!.NetId:((NetClientGameService)net!).HostNetId;
    internal static ulong[] Players=[];
    internal static bool Connected,Idle;
    internal static bool Busy=>op!=null;
    internal static bool Can=>Connected && Allowed(net!.NetId);
    static readonly HashSet<ulong> hello=new(),acks=new();
    static ulong heartbeat,deadline;
    static uint serial,seen;
    static CombatState? combat;
    static string action="";
    static (uint,uint,int)? marker;
    internal static bool Broken {get;private set;}
    sealed class Move(PlanPacket packet,IDisposable scope,Point from,Point to)
    {
        public readonly PlanPacket Packet=packet;
        public readonly IDisposable Scope=scope;
        public readonly Point From=from,To=to;
        public readonly CancellationTokenSource Stop=new();
        public bool Applied,Running,Aborted;
        public readonly Dictionary<ulong,ulong> Results=new();
    }
    static Move? op;
    static ulong Bit(ulong id)=>Array.IndexOf(Players,id) is int i && i>=0 && i<64 ? 1UL<<i : 0;
    internal static bool Allowed(ulong id)=>Bit(id)!=0 && (id==Owner || Policy==1 || Policy==2 && (Grants&Bit(id))!=0);
    internal static string Name(ulong id)
    {
        try {return PlatformUtil.GetPlayerNameRaw(net!.Platform,id);}
        catch{return id.ToString();}
    }

    internal static void EnsureStarted()
    {
        if(!R.IsInProgress || R.IsCleaningUp || R.DebugOnlyGetState() is not {} state ||
           net==R.NetService || R.NetService==null || !R.NetService.IsConnected ||
           R.NetService.Type is not (NetGameType.Host or NetGameType.Client))return;
        End();
        net=R.NetService;
        lobby=R.RunLobby;
        if(lobby!=null)lobby.RemotePlayerDisconnected+=Disconnected;
        Players=state.Players.Select(p=>p.NetId).Order().ToArray();
        net.RegisterMessageHandler<PlanPacket>(Receive);
        hello.Add(net.NetId);heartbeat=0;Revision++;MainFile.Logger.Info("Team initialized: "+net.Type);
    }
    [HarmonyPrefix,HarmonyPatch(typeof(RunManager),nameof(RunManager.CleanUp))]
    static void End()
    {
        if(net==null)return;
        if(lobby!=null)lobby.RemotePlayerDisconnected-=Disconnected;
        lobby=null;resetPending=false;
        net.UnregisterMessageHandler<PlanPacket>(Receive);
        if(op!=null){op.Stop.Cancel();Release(op);}
        net=null;Players=[];Policy=0;Grants=0;hello.Clear();Connected=false;seen=0;
        Reset(null);TeamUi.Close();
    }
    static void Disconnected(ulong id)
    {
        hello.Remove(id);reports.Remove(id);Connected=false;Idle=false;Policy=0;Grants=0;Revision++;
        resetPending=true;
        if(Busy)Abort();
    }
    static void Reset(CombatState? s)
    {
        ClearShared();combat=s;History.Clear();Cursor=-1;marker=null;Idle=Broken=false;action="";Revision++;
    }
    internal static void Permit(int mode,ulong toggle=0,bool flip=false)
    {
        if(!Host || !Connected || !Full() || Busy || mode<0 || mode>2)return;
        Policy=mode;
        if(flip && mode==2 && toggle!=Owner)Grants^=Bit(toggle);
        Publish();
    }
    static bool Full()=>net!.IsConnected && R.RunLobby!=null && Players.Length>1 &&
        R.RunLobby.PlayerIds.Order().SequenceEqual(Players);
    static void Publish()
    {
        Connected=Full() && Players.All(hello.Contains);
        Revision++;
        if(net!.IsConnected)net.SendMessage(new PlanPacket{Op=PlanPacket.Code.Policy,Target=VersionId,Mask=Grants,Serial=(uint)Policy,Hash=Connected?1u:0u});
    }
    internal static void Observe(GameAction a,string why)
    {
        try{action=a is PlayCardAction card?card.NetCombatCard.ToCardModelOrNull()?.Title??UndoText.Get("play"):
            why switch{"UsePotionAction"=>UndoText.Get("use_potion"),"DiscardPotionGameAction"=>UndoText.Get("discard_potion"),_=>UndoText.Get("turn_start")};}
        catch{action=UndoText.Get("action");}
    }
    static ulong LiveStamp()=>((ulong)R.ChecksumTracker.NextId<<32) |
        R.ChecksumTracker.GenerateChecksum(NetFullCombatState.FromRun(R.DebugOnlyGetState()!,null));
    static uint Hash()
    {
        var f=NetFullCombatState.FromRun(R.DebugOnlyGetState()!,null);
        f.nextChoiceIds.Clear();f.nextRewardIds.Clear();
        return unchecked(R.ChecksumTracker.GenerateChecksum(f)*31+(uint)combat!.RoundNumber);
    }
    static (uint,uint,int) Stamp()=>(R.ActionQueueSet.NextActionId,R.ChecksumTracker.NextId,combat!.RoundNumber);
    internal static void Tick()
    {
        if(net==null)return;
        var now=Time.GetTicksMsec();
        var s=CombatManager.Instance.DebugOnlyGetState();
        if(Busy && (op!.Aborted || now>deadline || combat!=s || !Full()))Abort();
        if(Busy)return;
        if(resetPending || s!=combat){resetPending=false;Reset(s);}
        if(now>=heartbeat)
        {
            heartbeat=now+1500;
            if(!Full()){
                if(Connected || hello.Count>1){
                    Connected=false;hello.Clear();Policy=0;Grants=0;Reset(s);
                    if(net.IsConnected){hello.Add(net.NetId);if(Host)Publish();}
                }
            }
            else if(!Host && !Connected)net.SendMessage(new PlanPacket{Op=PlanPacket.Code.Hello,Serial=VersionId});
        }
        Idle=Connected && !Broken && s!=null && UndoRedoManager.TeamReady(s);
        if(!Idle)return;
        try{
            if(marker==Stamp()){SyncRecords(now);return;}
            var hash=Hash();marker=Stamp();InvalidateShared();
            if(Cursor<0 || History[Cursor].Hash!=hash){
                var snap=CombatSnapshot.Capture(s!,"team");
                History.RemoveRange(Cursor+1,History.Count-Cursor-1);
                History.Add(new(hash,marker.Value.Item1,UndoText.Format("turn_action",s!.RoundNumber,action==""?UndoText.Get("ready"):action),snap));
                if(History.Count>40)History.RemoveAt(0);
                Cursor=History.Count-1;Revision++;
            }
            action="";SyncRecords(now);
        }catch(Exception e){Fault(e);}
    }
    static void Fault(Exception e)
    {
        MainFile.Logger.Error("Team history: "+e);Broken=true;Idle=false;Revision++;
        PlanUi.Status(UndoText.Get("team_fault"));
    }
    internal static bool Step(int dir){
        var index=SharedCursor+dir;
        return Jump(Synced && index>=0 && index<Shared.Count ? Shared[index] : -1);
    }
    internal static bool Jump(int index)
    {
        if(!Can || Busy || !Idle || !Synced || !Shared.Contains(index) || index<0 || index>=History.Count || index==Cursor){
            PlanUi.Status(!Connected?UndoText.Get("waiting"):!Can?UndoText.Get("permission"):UndoText.Get("not_ready"));return true;
        }
        var p=new PlanPacket{Op=PlanPacket.Code.Request,Hash=History[Cursor].Hash,Sequence=Stamp().Item1,
            Mask=LiveStamp(),Target=History[index].Hash,TargetSequence=History[index].Sequence};
        if(Host)Begin(p);else net!.SendMessage(p);
        return true;
    }
    static bool TryLock(PlanPacket p)
    {
        if(Busy || !Connected || !Full() || !Idle || combat==null || Cursor<0 ||
           !UndoRedoManager.TeamReady(combat) || Stamp()!=marker || Stamp().Item1!=p.Sequence ||
           History[Cursor].Hash!=p.Hash || Hash()!=p.Hash || LiveStamp()!=p.Mask)return false;
        var target=History.FindLast(x=>x.Hash==p.Target && x.Sequence==p.TargetSequence);
        if(target==null || target==History[Cursor] || !Synced || !Shared.Contains(History.IndexOf(target)))return false;
        op=new(p,UndoRedoManager.LockTeam(combat),History[Cursor],target);
        deadline=Time.GetTicksMsec()+12000;acks.Clear();Revision++;
        return true;
    }
    static void Begin(PlanPacket p)
    {
        p.Serial=++serial;p.Op=PlanPacket.Code.Prepare;
        if(!TryLock(p)){PlanUi.Status(UndoText.Get("no_common"));net!.SendMessage(new PlanPacket{Op=PlanPacket.Code.Denied});return;}
        net!.SendMessage(p);
    }
    static void Send(PlanPacket.Code code)=>net!.SendMessage(new PlanPacket{Op=code,Serial=op!.Packet.Serial,Mask=code==PlanPacket.Code.Applied?LiveStamp():0});
    static void Receive(PlanPacket p,ulong sender)
    {
        try{
            if(net==null || !net.IsConnected || sender==net.NetId || Bit(sender)==0)return;
            if(Host){
                if(PlanTransport.Peer!=sender)return;
                if(p.Op==PlanPacket.Code.Hello && p.Serial==VersionId){
                    hello.Add(sender);
                    Publish();return;
                }
                if(p.Op==PlanPacket.Code.Records && Connected && !Busy && p.Serial==VersionId){
                    reports[sender]=p;
                    if(Idle)SyncRecords(Time.GetTicksMsec(),true);
                    return;
                }
                if(p.Op==PlanPacket.Code.Request){
                    if(!Busy && Connected && Allowed(sender))Begin(p);
                    else net.SendMessage(new PlanPacket{Op=PlanPacket.Code.Denied},sender);
                    return;
                }
                if(op==null || op.Packet.Serial!=p.Serial || op.Aborted)return;
                if(p.Op==PlanPacket.Code.Reject){Abort();return;}
                if(p.Op==(op.Applied?PlanPacket.Code.Applied:PlanPacket.Code.Ready)){
                    if(op.Applied)op.Results[sender]=p.Mask;
                    acks.Add(sender);Advance();
                }
                return;
            }
            if(sender!=Owner)return;
            if(p.Op==PlanPacket.Code.Policy && p.Serial<=2 && p.Target==VersionId){
                Policy=(int)p.Serial;Grants=p.Mask;Connected=p.Hash==1 && Full();Revision++;return;
            }
            if(p.Op==PlanPacket.Code.Shared && p.Serial==VersionId && Connected && !Busy){
                if(CurrentReport(p))SetShared(p.Keys);
                return;
            }
            if(p.Op==PlanPacket.Code.Denied){PlanUi.Status(UndoText.Get("denied"));return;}
            if(p.Op==PlanPacket.Code.Prepare && p.Serial>seen){
                seen=p.Serial;
                if(TryLock(p))Send(PlanPacket.Code.Ready);
                else net.SendMessage(new PlanPacket{Op=PlanPacket.Code.Reject,Serial=p.Serial});
                return;
            }
            if(op==null || op.Packet.Serial!=p.Serial || op.Aborted)return;
            if(p.Op==PlanPacket.Code.Apply && !op.Applied){
                if(!R.ActionQueueSet.IsEmpty || LiveStamp()!=op.Packet.Mask)Abort();
                else _=Apply(op);
                return;
            }
            if(p.Op==PlanPacket.Code.Abort)Abort(false);
            if(p.Op==PlanPacket.Code.Finish && op.Applied && !op.Running)Finish();
        }catch(Exception e){MainFile.Logger.Error("Team packet: "+e);Abort();}
    }
    static void Advance()
    {
        if(op==null || op.Running || op.Aborted || acks.Count!=Players.Length-1)return;
        if(!Full() || !R.ActionQueueSet.IsEmpty || (!op.Applied && LiveStamp()!=op.Packet.Mask)){Abort();return;}
        acks.Clear();
        if(!op.Applied){Send(PlanPacket.Code.Apply);_=Apply(op);}
        else{
            var after=LiveStamp();
            if(op.Results.Count!=Players.Length-1 || op.Results.Values.Any(v=>v!=after)){Abort();return;}
            Send(PlanPacket.Code.Finish);Finish();
        }
    }
    static async Task Restore(Move m,Point point)
    {
        if(!R.ActionQueueSet.IsEmpty || combat==null || !point.Snapshot.BelongsTo(combat))throw new InvalidOperationException("Combat changed");
        await point.Snapshot.RestoreAsync(m.Stop.Token);
        m.Stop.Token.ThrowIfCancellationRequested();
        SnapshotValidator.ValidatePlayableStateDuringRestore(combat);
        if(Hash()!=point.Hash)throw new InvalidOperationException("Team state checksum mismatch");
    }
    static async Task Apply(Move m)
    {
        m.Running=m.Applied=true;
        try{
            using var motion=HistoryMotion.Begin(History.IndexOf(m.To)-Cursor);
            await Restore(m,m.To);
            m.Running=false;
            if(m!=op)return;
            if(m.Aborted){_=Rollback(m);return;}
            if(Host)Advance();else Send(PlanPacket.Code.Applied);
        }catch(Exception e){
            m.Running=false;if(m!=op)return;
            MainFile.Logger.Warn("Team apply: "+e);
            if(m.Aborted)_=Rollback(m);else Abort();
        }
    }
    static void Finish()
    {
        Cursor=History.IndexOf(op!.To);marker=Stamp();action="";
        InvalidateShared();Release(op);PlanUi.Status(UndoText.Format("team_done",History[Cursor].Text));
    }
    static void Abort(bool notify=true)
    {
        var m=op;if(m==null || m.Aborted)return;
        m.Aborted=true;
        try{if(notify && net!.IsConnected)Send(Host?PlanPacket.Code.Abort:PlanPacket.Code.Reject);}
        catch(Exception e){MainFile.Logger.Warn(e.Message);}
        if(!m.Running)_=Rollback(m);
    }
    static async Task Rollback(Move m)
    {
        try{
            if(m.Applied && combat==CombatManager.Instance.DebugOnlyGetState())await Restore(m,m.From);
            PlanUi.Status(UndoText.Get("team_abort"));
        }catch(Exception e){Fault(e);}
        finally{if(m==op){InvalidateShared();Release(m);}}
    }
    static void Release(Move m)
    {
        op=null;acks.Clear();Revision++;m.Scope.Dispose();m.Stop.Dispose();
    }
}
