using Godot;
namespace UndoAndRestartCode;

// Share identifiers only. All restores use the peer's own in-memory snapshots.
internal static partial class Team
{
    static readonly uint VersionId=BuildId(typeof(Team).Assembly.GetName().Version!);
    static uint BuildId(Version v)=>((uint)v.Major<<24)|((uint)v.Minor<<16)|(uint)v.Build;
    static readonly Dictionary<ulong,PlanPacket> reports=new();
    internal static readonly List<int> Shared=new();
    internal static int SharedCursor=>Shared.IndexOf(Cursor);
    internal static bool Synced { get; private set; }
    static ulong nextReport;
    static ulong Key(Point p)=>((ulong)p.Sequence<<32)|p.Hash;
    static void InvalidateShared()
    {
        Synced=false;nextReport=0;Revision++;
    }
    static void ClearShared(){
        InvalidateShared();reports.Clear();Shared.Clear();
    }
    static bool CurrentReport(PlanPacket p)=>Cursor>=0 && Cursor<History.Count && combat!=null &&
        Stamp()==marker && p.Sequence==Stamp().Item1 && p.Hash==History[Cursor].Hash && p.Mask==LiveStamp();
    static void SetShared(ulong[] keys)
    {
        int[] local=keys.Select(key=>History.FindLastIndex(x=>Key(x)==key)).ToArray();
        if(local.Any(i=>i<0) || !local.Contains(Cursor) || local.Distinct().Count()!=local.Length)return;
        if(Synced && Shared.SequenceEqual(local))return;
        Shared.Clear();Shared.AddRange(local);Synced=true;Revision++;
    }
    static void SyncRecords(ulong now,bool force=false)
    {
        if(!Connected || Busy || Cursor<0 || combat==null || marker!=Stamp() || (!force && now<nextReport))return;
        nextReport=now+2000;
        var report=new PlanPacket{Op=PlanPacket.Code.Records,Serial=VersionId,
            Sequence=Stamp().Item1,Hash=History[Cursor].Hash,Mask=LiveStamp(),Keys=History.Select(Key).ToArray()};
        if(!Host){net!.SendMessage(report);return;}
        foreach(var id in Players){
            if(id==Owner)continue;
            if(!reports.TryGetValue(id,out var other) || other.Sequence!=report.Sequence ||
               other.Hash!=report.Hash || other.Mask!=report.Mask)return;
            report.Keys=report.Keys.Intersect(other.Keys).ToArray();
        }
        if(!report.Keys.Contains(Key(History[Cursor])))return;
        SetShared(report.Keys);
        report.Op=PlanPacket.Code.Shared;
        net!.SendMessage(report);
    }
}
