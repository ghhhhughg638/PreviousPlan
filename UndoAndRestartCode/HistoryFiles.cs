using MegaCrit.Sts2.Core.GameActions;
using Godot;
using HarmonyLib;
using System.IO.Compression;
using System.Text.Json;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Nodes.Combat;
namespace UndoAndRestartCode;

internal static partial class Journal
{
    internal static readonly List<List<Point>> Paths = new(){new()};
    internal static int Active {get;private set;}
    internal static int Bookmark {get;private set;}=-1;
    internal static int BookmarkPath {get;private set;}=-1;
    internal static bool CanBrowse => Visible || (Solo && CombatManager.Instance.IsInProgress &&
        !CombatManager.Instance.IsOverOrEnding && ReadyForJump());
    static bool ReadyForJump()=>!LastChance.Active && !UndoRedoManager.IsNavigationInProgress &&
        !CardChoiceCheckpointService.HasActiveChoice && NPlayerHand.Instance?.IsInCardSelection!=true &&
        NPlayerHand.Instance?.InCardPlay!=true && !CombatManager.Instance.PlayerActionsDisabled &&
        CombatManager.Instance.DebugOnlyGetState()?.CurrentSide==CombatSide.Player &&
        R.ActionExecutor.CurrentlyRunningAction==null && R.ActionQueueSet.IsEmpty;
    static string? folder;
    static bool matching;
    static bool warned;
    static readonly Dictionary<string,string> blobs=new(ReferenceEqualityComparer.Instance);
    static string Location()=> $"{State!.CurrentActIndex}/{string.Join(";",State.VisitedMapCoords.Select(c=>$"{c.col},{c.row}"))}";
    record RoomData(string Name,string File,int Act,string Location);
    record Entry(int Parent,int Floor,string Title,string Kind,int Slot,string Key,int Gold,int Price,string? Code,byte[]? Payload);
    record IndexData(int Format,string Game,List<RoomData> Floors,List<Entry> Nodes,List<int> Tips,int Active,int Cursor,long Stamp=0);

    static void ResetPaths(){
        actDrawings.Clear();
        ResetSync();Paths.Clear();Paths.Add(new());Active=0;Cursor=-1;
        Bookmark=BookmarkPath=-1;matching=false;folder=null;blobs.Clear();warned=false;
    }
    // v0.115 writes can_modify only for true, yet initializes it to true
    // when absent. Recover false for our own captures, never edit vanilla files.
    static void RestoreMapFlags(string raw, SerializableRun run)
    {
        using var document=JsonDocument.Parse(raw);
        var acts=document.RootElement.GetProperty("acts");
        for(int i=0;i<run.Acts.Count;i++){
            var map=run.Acts[i].SavedMap;
            if(map==null)continue;
            var src=acts[i].GetProperty("saved_map");
            static bool Enabled(JsonElement node)=>node.TryGetProperty("can_modify",out var f) && f.GetBoolean();
            var points=src.GetProperty("points");
            for(int j=0;j<map.Points.Count;j++)map.Points[j].CanBeModified=Enabled(points[j]);
            map.StartingPoint.CanBeModified=Enabled(src.GetProperty("start"));
            map.BossPoint.CanBeModified=Enabled(src.GetProperty("boss"));
            if(map.SecondBossPoint!=null)map.SecondBossPoint.CanBeModified=Enabled(src.GetProperty("second_boss"));
        }
    }
    static void Report(Exception e)
    {
        MainFile.Logger.Warn("History file: "+e);
        if(!warned)PlanUi.Status(UndoText.Get("io_error"));
        warned=true;
    }
    [HarmonyPostfix,HarmonyPatch(typeof(RunManager),nameof(RunManager.Launch))]
    static void OpenHistory()
    {
        if(Busy || !Solo) return;
        ResetPaths();floor=null;beforeRoll=null;queued=null;Revision++;
        try {
            if(!R.ShouldSave)return;
            int slot=SaveManager.Instance.CurrentProfileId;
            var start=ReflectionUtil.GetRequiredField<long>(R,"_startTime");
            folder=Path.Combine(ProfileRoot(slot),
                $"{start}-{State!.Rng.Seed}-{NGame.GetGameVersion().Replace('/','_').Replace((char)92,'_')}");
            Directory.CreateDirectory(folder);
            BeginSync(slot);
            string path=Path.Combine(folder,"index.json");
            if(!File.Exists(path) && !File.Exists(path+".bak")) return;
            try {ReadIndex(path);}
            catch(Exception ex){
                MainFile.Logger.Warn("Primary history index unavailable: "+ex.Message);
                ReadIndex(path+".bak");
                MainFile.Logger.Info("Recovered previous history index from backup.");
                if(File.Exists(path))File.Move(path,path+".bad-"+Guid.NewGuid().ToString("N"));
            }
            matching=true;
            MainFile.Logger.Info($"Loaded history: {Paths.Count} branches; saved position {Active+1}/{Bookmark}.");
        } catch(Exception e){ResetPaths();Report(e);}
    }
    // Continue initially restores the vanilla room, not a mid-fight checkpoint.
    // Keep the last recorded cursor separately, accessible from the branch panel.
    static bool Rejoin(string kind){
        if(!matching)return false;
        matching=false;
        var loc=Location();
        foreach(int id in Enumerable.Range(0,Paths.Count).OrderByDescending(i=>i==Active)){
            int at=Paths[id].FindLastIndex(p=>p.Kind==kind && p.Floor.Location==loc);
            if(at<0)continue;
            Active=id; Cursor=at;floor=Current!.Floor;Revision++;
            PlanUi.Status(UndoText.Format("loaded", Paths.Count));
            return true;
        }
        Cursor=-1;
        return false;
    }
    static void Atomic(string file,Action<Stream> write,bool backup=false)
    {
        string temp=file+".tmp";
        using(var stream=new FileStream(temp,FileMode.Create,System.IO.FileAccess.Write,FileShare.None)){
            write(stream);stream.Flush(true);
        }
        if(backup && File.Exists(file)) File.Replace(temp,file,file+".bak");
        else File.Move(temp,file,true);
    }
    static string StoreBlob(string json){
        if(blobs.TryGetValue(json,out var id))return id;
        id=Guid.NewGuid().ToString("N");
        Atomic(Path.Combine(folder!,id+".json.gz"),stream=>{
            using var zip=new GZipStream(stream,CompressionLevel.Fastest,true);
            using var w=new StreamWriter(zip);w.Write(json);
        });
        blobs[json]=id;return id;
    }
    static INetAction? Decode(Entry e){
        if(e.Kind!="fight")return null;
        if(e.Payload is not {Length:>0 and <=4096})throw new InvalidDataException("Invalid action");
        var r=new PacketReader();r.Reset(e.Payload);
        return e.Code switch{
            nameof(NetPlayCardAction)=>r.Read<NetPlayCardAction>(),
            nameof(NetEndPlayerTurnAction)=>r.Read<NetEndPlayerTurnAction>(),
            nameof(NetUsePotionAction)=>r.Read<NetUsePotionAction>(),
            nameof(NetDiscardPotionGameAction)=>r.Read<NetDiscardPotionGameAction>(),
            _=>throw new InvalidDataException("Unknown action")
        };
    }
    static void Persist()
    {
        if(folder==null || Busy || Cursor<0)return;
        try{
            var data=new IndexData(1,NGame.GetGameVersion(),new(),new(),new(),Active,Cursor,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            var points=new Dictionary<Point,int>(ReferenceEqualityComparer.Instance);
            var floors=new Dictionary<Floor,int>(ReferenceEqualityComparer.Instance);
            var w=new PacketWriter();
            foreach(var path in Paths){
                int parent=-1;
                foreach(var p in path){
                    if(points.TryGetValue(p,out var previous)){parent=previous;continue;}
                    if(!floors.TryGetValue(p.Floor,out var fid)){
                        fid=data.Floors.Count;floors[p.Floor]=fid;
                        data.Floors.Add(new(p.Floor.Name,StoreBlob(p.Floor.Json),p.Floor.Act,p.Floor.Location));
                    }
                    byte[]? payload=null;
                    if(p.Action!=null){w.Reset();w.Write(p.Action);payload=w.Buffer.AsSpan(0,w.BytePosition).ToArray();}
                    var e=new Entry(parent,fid,p.Title,p.Kind,p.Slot,p.Kind=="map"?StoreBlob(p.Key):p.Key,p.Gold,p.Price,p.Action?.GetType().Name,payload);
                    parent=data.Nodes.Count;points[p]=parent;data.Nodes.Add(e);
                }
                data.Tips.Add(parent);
            }
            Atomic(Path.Combine(folder,"index.json"),s=>JsonSerializer.Serialize(s,data),true);
            MarkDirty();
        }catch(Exception e){Report(e);}
    }
    static void ReadIndex(string path){
        var data=JsonSerializer.Deserialize<IndexData>(File.ReadAllBytes(path))!;
        if(data.Format!=1 || data.Game!=NGame.GetGameVersion())throw new InvalidDataException("Unsupported history file");
        var cache=new Dictionary<string,string>();
        string Read(string id){
            if(cache.TryGetValue(id,out string? json))return json;
            if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException("Invalid file id");
            using var file=File.OpenRead(Path.Combine(folder!,id+".json.gz"));
            using var reader=new StreamReader(new GZipStream(file,CompressionMode.Decompress));
            json=ReadBounded(reader);blobs[json]=id;return cache[id]=json;
        }
        var floors=data.Floors.Select(f=>new Floor(f.Name,Read(f.File),f.Act,f.Location)).ToArray();
        var points=data.Nodes.Select(e=>new Point(floors[e.Floor],e.Title,e.Kind,e.Slot,e.Kind=="map"?Read(e.Key):e.Key,Decode(e),e.Gold,e.Price)).ToArray();
        var paths=new List<List<Point>>();
        foreach(int tip in data.Tips){
            var line=new List<Point>();
            for(int i=tip;i>=0;i=data.Nodes[i].Parent){
                if(data.Nodes[i].Parent>=i)throw new InvalidDataException("Invalid history link");
                line.Add(points[i]);
            }
            line.Reverse();paths.Add(line);
        }
        if(data.Cursor<0 || data.Cursor>=paths[data.Active].Count) throw new InvalidDataException("Invalid cursor");
        Paths.Clear();Paths.AddRange(paths);Active=BookmarkPath=data.Active;Bookmark=data.Cursor;
    }
}
