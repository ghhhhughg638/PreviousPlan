using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Saves;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.IO.Compression;

namespace UndoAndRestartCode;

internal static partial class Journal
{
    // One Steam Remote Storage file per game profile. It never aliases current_run.save.
    sealed record Bundle(string Run,IndexData Index,Dictionary<string,byte[]> Files);
    static string ProfileRoot(int slot) => Path.Combine(OS.GetUserDataDir(),"PreviousPlan","history",
        UserDataPathProvider.GetProfileScopedBasePath(slot).Substring("user://".Length));
    static string RemoteKey(int slot) => "previousplan/"+UserDataPathProvider.GetProfileDir(slot).Replace((char)92,'/')+"/current.json";
    static ISaveStore? Cloud(SaveManager saves)
    {
        var pair=ReflectionUtil.GetField<object>(saves,"_saveStore") as CloudSaveStore;
        if(pair?.CloudStore is { } store && store.HasUserEnabledCloudSync())return store;
        return null;
    }
    static int syncSlot=-1;
    static long due;
    static bool dirty,connected;
    private static string syncKey="local", syncTime="";
    internal static string SyncStatus => syncKey=="synced" ? UndoText.Format(syncKey,syncTime) : UndoText.Get(syncKey);
    const int MaxBytes=32*1024*1024;
    static void ResetSync(){
        syncSlot=-1;dirty=false;connected=false;due=0;syncKey="local";
    }
    static string ReadBounded(StreamReader r){
        var sb=new StringBuilder();char[] chars=new char[8192];int n;
        while((n=r.Read(chars,0,chars.Length))!=0){
            if(sb.Length+n>MaxBytes)throw new InvalidDataException("Snapshot too large");
            sb.Append(chars,0,n);
        }
        return sb.ToString();
    }
    static void CloudError(Exception ex){
        syncKey="cloud_error";
        MainFile.Logger.Warn("PreviousPlan Cloud: "+ex.Message);
    }
    static bool Link(string path)=>(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;
    static void Prune(int slot,string? keep)
    {
        string root=Path.GetFullPath(ProfileRoot(slot));
        if(!Directory.Exists(root))return;
        var baseDir=Path.GetFullPath(OS.GetUserDataDir());
        for(var check=new DirectoryInfo(root);check!=null && !check.FullName.Equals(baseDir,StringComparison.OrdinalIgnoreCase);check=check.Parent)
            if(Link(check.FullName))return;
        foreach(string dir in Directory.EnumerateDirectories(root)){
            string id=Path.GetFileName(dir);
            if(id==keep || !Regex.IsMatch(id,@"^[0-9]+-[0-9]+-[A-Za-z0-9_.+-]+$") || Link(dir))continue;
            // Do not recurse or touch files added by the player.
            foreach(string file in Directory.EnumerateFiles(dir)){
                if(!Link(file) && Regex.IsMatch(Path.GetFileName(file),
                    @"^(?:index\.json(?:\.bak|\.bad-[0-9a-f]{32})?|[0-9a-f]{32}\.json\.gz)(?:\.tmp)?$"))
                    File.Delete(file);
            }
            if(!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir,false);
        }
    }
    static void EraseRemote(ISaveStore store,int slot){
        string key=RemoteKey(slot);
        if(!store.FileExists(key))return;
        store.DeleteFile(key);
        if(store.FileExists(key))throw new IOException("Steam retained the history file");
    }
    static void Retire(SaveManager saves,int slot){
        if(slot==syncSlot){ResetPaths();floor=null;queued=null;beforeRoll=null;Revision++;}
        Guard(()=>Prune(slot,null));
        try {if(Cloud(saves) is {} store)EraseRemote(store,slot);}
        catch(Exception e){CloudError(e);}
    }
    [HarmonyPostfix,HarmonyPatch(typeof(SaveManager),nameof(SaveManager.DeleteCurrentRun))]
    static void EndHistory(SaveManager __instance){
        Guard(()=>{if(!Busy && !__instance.HasRunSave)Retire(__instance,__instance.CurrentProfileId);});
    }
    [HarmonyPostfix,HarmonyPatch(typeof(SaveManager),nameof(SaveManager.DeleteProfile))]
    static void EndProfile(SaveManager __instance,int profileId)=>Guard(()=>Retire(__instance,profileId));

    // Called after the game's normal Steam-to-local profile synchronization.
    [HarmonyPostfix,HarmonyPatch(typeof(SaveManager),nameof(SaveManager.InitProfileId))]
    static void AfterProfileInit(SaveManager __instance)=>Sweep(__instance);
    [HarmonyPostfix,HarmonyPatch(typeof(SaveManager),nameof(SaveManager.SwitchProfileId))]
    static void Sweep(SaveManager __instance)=>Guard(()=>{
        if(Busy || __instance.HasRunSave)return;
        int slot=__instance.CurrentProfileId;
        var cloud=Cloud(__instance);
        string path=UserDataPathProvider.GetProfileDir(slot)+"/saves/current_run.save";
        if(cloud!=null && (cloud.FileExists(path)||cloud.FileExists(path+".backup")))return;
        Retire(__instance,slot);
    });
    [HarmonyPrefix,HarmonyPatch(typeof(NGame),nameof(NGame._ExitTree))]
    static void BeforeSteamShutdown()=>FlushCloud();

    static IEnumerable<string> Referenced(IndexData index)=>index.Floors.Select(f=>f.File)
        .Concat(index.Nodes.Where(n=>n.Kind=="map").Select(n=>n.Key)).Distinct();
    static string BlobPath(string id){
        if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException("Bad history id");
        return Path.Combine(folder!,id+".json.gz");
    }
    static void Validate(IndexData d){
        if(d.Format!=1 || d.Game!=NGame.GetGameVersion() || d.Active<0 || d.Active>=d.Tips.Count ||
            d.Tips.Count>10000 || d.Nodes.Count>250000)throw new InvalidDataException("Incompatible index");
        int[] depth=new int[d.Nodes.Count];
        for(int i=0;i<d.Nodes.Count;i++){
            Entry e=d.Nodes[i];
            if(e.Parent< -1 || e.Parent>=i || e.Floor<0 || e.Floor>=d.Floors.Count ||
                e.Kind is not ("map" or "room" or "buy" or "event" or "fight"))throw new InvalidDataException("Bad history node");
            depth[i]=e.Parent<0?1:depth[e.Parent]+1;
            if(e.Kind=="fight")_=Decode(e);
        }
        if(d.Tips.Any(i=>i<0 || i>=depth.Length) || d.Cursor<0 || d.Cursor>=depth[d.Tips[d.Active]])
            throw new InvalidDataException("Bad history cursor");
    }
    static IndexData? LocalIndex(){
        foreach(string name in new[]{"index.json","index.json.bak"}){
            string p=Path.Combine(folder!,name);
            if(!File.Exists(p))continue;
            try{
                var index=JsonSerializer.Deserialize<IndexData>(File.ReadAllBytes(p))!;
                Validate(index);
                if(Referenced(index).All(id=>File.Exists(BlobPath(id))))return index;
            }catch(Exception e){MainFile.Logger.Warn("Local history: "+e.Message);}
        }
        return null;
    }
    // The primary index determines the selected branch. Preserve paths created
    // independently while offline, sharing common prefixes by action and floor.
    static IndexData Merge(IndexData primary,IndexData other){
        var floors=primary.Floors.ToList();var nodes=primary.Nodes.ToList();var tips=primary.Tips.ToList();
        int[] fid=other.Floors.Select(f=>{
            int i=floors.IndexOf(f);if(i>=0)return i;floors.Add(f);return floors.Count-1;
        }).ToArray();
        var known=new Dictionary<string,int>();
        for(int i=0;i<nodes.Count;i++)known[JsonSerializer.Serialize(nodes[i])]=i;
        int[] remap=new int[other.Nodes.Count];
        for(int i=0;i<remap.Length;i++){
            var op=other.Nodes[i];
            var mapped=op with{Parent=op.Parent<0?-1:remap[op.Parent],Floor=fid[op.Floor]};
            string signature=JsonSerializer.Serialize(mapped);
            if(!known.TryGetValue(signature,out int pos)){known[signature]=pos=nodes.Count;nodes.Add(mapped);}
            remap[i]=pos;
        }
        var parents=nodes.Select(n=>n.Parent).ToHashSet();
        foreach(int end in other.Tips.Select(t=>remap[t])){
            if(!tips.Contains(end) && !parents.Contains(end))tips.Add(end);
        }
        return primary with {Floors=floors,Nodes=nodes,Tips=tips};
    }
    static void BeginSync(int slot){
        string id=Path.GetFileName(folder!)!;
        Guard(()=>Prune(slot,id));
        syncSlot=slot;
        try{
            var store=Cloud(SaveManager.Instance);
            if(store==null){syncKey="offline";return;}
            string key=RemoteKey(slot);
            var local=LocalIndex();
            if(store.FileExists(key)){
                if(store.GetFileSize(key)>MaxBytes)throw new IOException("Cloud history exceeds size limit");
                var remote=JsonSerializer.Deserialize<Bundle>(store.ReadFile(key)!)!;
                if(remote.Run==id){
                    Validate(remote.Index);
                    long total=0;
                    foreach(string name in Referenced(remote.Index)){
                        string target=BlobPath(name);byte[] content=remote.Files[name];
                        using var input=new MemoryStream(content);
                        using var sr=new StreamReader(new GZipStream(input,CompressionMode.Decompress));
                        string raw=ReadBounded(sr);
                        if((total+=raw.Length)>256L*1024*1024)throw new InvalidDataException("History too large");
                        using var doc=JsonDocument.Parse(raw);
                        if(!doc.RootElement.TryGetProperty("acts",out _))throw new InvalidDataException("Bad snapshot");
                        if(!File.Exists(target) || !File.ReadAllBytes(target).AsSpan().SequenceEqual(content))
                            Atomic(target,s=>s.Write(content));
                    }
                    var chosen=local==null?remote.Index:local.Stamp>remote.Index.Stamp?
                        Merge(local,remote.Index):Merge(remote.Index,local);
                    var json=JsonSerializer.Serialize(chosen);
                    if(local==null || json!=JsonSerializer.Serialize(local))
                        Atomic(Path.Combine(folder!,"index.json"),s=>JsonSerializer.Serialize(s,chosen),true);
                    dirty=json!=JsonSerializer.Serialize(remote.Index);
                    MainFile.Logger.Info($"Steam history read: {chosen.Tips.Count} branches.");
                }else{
                    // Do not overwrite a newer run from a different machine.
                    if(!long.TryParse(remote.Run.Split('-')[0],out var otherStart) ||
                        otherStart>long.Parse(id.Split('-')[0]))throw new IOException("Steam history belongs to a newer run");
                    EraseRemote(store,slot);
                    dirty=local!=null;
                }
            }else dirty=local!=null;
            connected=true;due=System.Environment.TickCount64+15000;
            syncKey=dirty?"pending":"online";
        }catch(Exception e){CloudError(e);}
    }
    static void MarkDirty(){
        if(!connected)return;
        if(!dirty)due=System.Environment.TickCount64+15000;
        dirty=true;syncKey="pending";
    }
    internal static void PollCloud(){
        if(dirty && connected && System.Environment.TickCount64>=due && !Busy)FlushCloud();
    }
    static void FlushCloud(){
        if(!connected || folder==null || !dirty)return;
        due=System.Environment.TickCount64+30000;
        try{
            if(syncSlot!=SaveManager.Instance.CurrentProfileId)return;
            var store=Cloud(SaveManager.Instance);
            if(store==null){syncKey="offline";return;}
            var data=LocalIndex() ?? throw new InvalidDataException("No readable history");
            var files=Referenced(data).ToDictionary(id=>id,id=>File.ReadAllBytes(BlobPath(id)));
            var content=JsonSerializer.SerializeToUtf8Bytes(new Bundle(Path.GetFileName(folder),data,files));
            if(content.Length>MaxBytes)throw new IOException("History exceeds size limit");
            store.WriteFile(RemoteKey(syncSlot),content);
            dirty=false;syncKey="synced";syncTime=DateTime.Now.ToString("HH:mm");
        }catch(Exception e){CloudError(e);}
    }
}
