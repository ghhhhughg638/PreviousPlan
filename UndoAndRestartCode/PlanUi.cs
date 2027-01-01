using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Localization.Fonts;
namespace UndoAndRestartCode;

[HarmonyPatch(typeof(NRun),nameof(NRun._Process))]
internal static class PlanUi
{
    internal static void LanguageChanged()
    {
        rev=-1;
        if(!GodotObject.IsInstanceValid(layer))return;
        prev.Text=prev.TooltipText=UndoText.InputUndo;
        next.Text=next.TooltipText=UndoText.InputRedo;
        restart.Text=UndoText.InputRestart;
        list.TooltipText=UndoText.Get("operations");
        routes.TooltipText=UndoText.Get("branches");
    }
    static CanvasLayer? layer;
    static StepCounter counter=null!;
    static HBoxContainer bar=null!;
    static Button prev=null!,next=null!,list=null!,restart=null!;
    static PanelContainer panel=null!;
    static VBoxContainer rows=null!;
    static Label toast=null!,syncState=null!;
    static Journal.Floor? expanded;
    static int preview=-1;
    static bool choose;
    static Button routes=null!;
    static Label caption=null!;
    static ScrollContainer scroll=null!;
    static readonly HashSet<int> folded=new();
    static int rev=-1;
    internal static void ShowBranches()
    {
        if(!GodotObject.IsInstanceValid(panel))return;
        slide?.Kill();open=true;choose=true;preview=Journal.Active;rev=-1;folded.Clear();scroll.ScrollVertical=0;
        panel.Visible=true;Reveal(panel);
    }
    static Tween? slide;
    static bool open;
    static string message="";
    static ulong until, retry;
    internal static StyleBoxFlat Box(string bg,string edge,int radius=10)
    {
        var box=UiStyle.CreateFlatStyle(new Color(bg),new Color(edge),2,radius);
        box.ContentMarginLeft=10;box.ContentMarginRight=10;
        box.ContentMarginTop=6;box.ContentMarginBottom=6;
        box.ShadowColor=new Color("050c1477");box.ShadowSize=4;
        return box;
    }
    internal static void Style(Button b,bool active=false)
    {
        b.AddThemeStyleboxOverride("normal",active?Box("184c56","efcf87"):Box("102638f5","967944"));
        b.AddThemeStyleboxOverride("hover",Box("245064","f6d891"));
        b.AddThemeStyleboxOverride("pressed",Box("0c1b28","edb956"));
        b.AddThemeStyleboxOverride("disabled",Box("172631df","47535a"));
        b.AddThemeColorOverride("font_color",new Color(active?"ffdf87":"f5e7c5"));
        b.AddThemeColorOverride("font_hover_color",new Color("fff3c7"));
        b.AddThemeColorOverride("font_disabled_color",new Color("87939a"));
        b.FocusMode=Control.FocusModeEnum.None;
        Tween? t=null;
        void Fade(float n)
        {
            t?.Kill();t=b.CreateTween();
            t.TweenProperty(b,"modulate",new Color(n,n,n),0.13);
        }
        b.MouseEntered+=()=>{if(!b.Disabled)Fade(1.18f);};
        b.MouseExited+=()=>Fade(1);
    }
    internal static void Reveal(Control c)
    {
        c.Modulate=new Color(1,1,1,0);c.Scale=new Vector2(.97f,.97f);
        var t=c.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        t.TweenProperty(c,"modulate:a",1f,.16);
        t.TweenProperty(c,"scale",Vector2.One,.21);
    }
    internal static Button Make(Control parent,string text,Action click,int size=19,bool active=false)
    {
        var b=new Button{Text=text,CustomMinimumSize=new Vector2(0,43),TooltipText=text};
        UiStyle.ApplyGameFont(b,FontType.Bold);b.AddThemeFontSizeOverride("font_size",size);
        Style(b,active);parent.AddChild(b);
        b.Pressed+=()=>{b.GetViewport().SetInputAsHandled();click();};
        return b;
    }
    static void Build(NRun run)
    {
        layer=new CanvasLayer{Layer=83,Name="PreviousPlanJournal"};
        run.AddChild(layer);
        bar=new HBoxContainer();bar.AddThemeConstantOverride("separation",6);layer.AddChild(bar);
        prev=Make(bar,UndoText.Get("input_undo"),()=>Journal.Jump(Journal.Cursor-1));
        counter=new StepCounter(bar);
        next=Make(bar,UndoText.Get("input_redo"),()=>Journal.Jump(Journal.Cursor+1));
        list=Make(bar,UndoText.Get("operations"),()=>{
            if(open){
                open=false;
                slide?.Kill();
                slide=panel.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
                slide.TweenProperty(panel,"modulate:a",0f,.13);
                slide.TweenProperty(panel,"position:x",panel.Position.X+34,.13);
                var closing=panel;
                slide.Finished+=()=>{if(!open && GodotObject.IsInstanceValid(closing)) closing.Visible=false;};
                return;
            }
            slide?.Kill();
            open=true;choose=false;preview=Journal.Active;folded.Clear();scroll.ScrollVertical=0;expanded=Journal.Log.ElementAtOrDefault(Journal.Cursor)?.Floor;
            rev=-1;panel.Visible=true;Reveal(panel);
        },19,true);
        panel=new PanelContainer{Visible=false};
        panel.AddThemeStyleboxOverride("panel",Box("091b2afc","bc9659",15));layer.AddChild(panel);
        var body=new VBoxContainer();panel.AddChild(body);
        var head=new HBoxContainer();body.AddChild(head);
        caption=new Label{Text=UndoText.Get("operations"),SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
        UiStyle.ApplyGameFont(caption,FontType.Bold);caption.AddThemeFontSizeOverride("font_size",24);
        caption.AddThemeColorOverride("font_color",new Color("ffda88"));head.AddChild(caption);
        routes=Make(head,UndoText.Get("branches"),()=>{choose=!choose;rev=-1;scroll.ScrollVertical=0;},16,true);
        restart=Make(head,UndoText.Get("input_restart"),()=>{Close();_=FloorRestartService.ConfirmAndRestartAsync();},17);
        syncState=new Label{HorizontalAlignment=HorizontalAlignment.Left};
        UiStyle.ApplyGameFont(syncState,FontType.Regular);
        syncState.AddThemeFontSizeOverride("font_size",16);
        syncState.AddThemeColorOverride("font_color",new Color("a8c8cc"));
        body.AddChild(syncState);
        scroll=new ScrollContainer{HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,SizeFlagsVertical=Control.SizeFlags.ExpandFill};
        body.AddChild(scroll);
        rows=new VBoxContainer{SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};scroll.AddChild(rows);
        rows.AddThemeConstantOverride("separation",6);
        toast=new Label{HorizontalAlignment=HorizontalAlignment.Center,MouseFilter=Control.MouseFilterEnum.Ignore};
        UiStyle.ApplyGameFont(toast,FontType.Bold);toast.AddThemeFontSizeOverride("font_size",20);
        toast.AddThemeStyleboxOverride("normal",Box("112536f5","ae9158"));
        toast.AddThemeColorOverride("font_color",new Color("ffdfa3"));layer.AddChild(toast);
        slide=null;open=false;rev=-1;
    }
    static string ForkLabel(int id)
    {
        if(id==0)return UndoText.Get("origin");
        var route=Journal.Paths[id];
        int best=-1,parent=0;
        for(int j=0;j<id;j++){
            var other=Journal.Paths[j];int i=0;
            while(i<other.Count && i<route.Count && ReferenceEquals(route[i],other[i]))i++;
            if(i>best){best=i;parent=j;}
        }
        if(best>=route.Count)return UndoText.Format("parent", parent+1);
        var point=route[best];
        return UndoText.Format("parent",parent+1)+$" · {point.Floor.Name} · {point.Title}";
    }
    static void Draw()
    {
        rev=Journal.Revision;
        foreach(Node n in rows.GetChildren()){rows.RemoveChild(n);n.QueueFree();}
        if(preview<0 || preview>=Journal.Paths.Count)preview=Journal.Active;
        int path=preview;
        bool active=path==Journal.Active;
        caption.Text=choose?UndoText.Get("branches"):UndoText.Format("branch", path+1)+(active?" · "+UndoText.Get("current"):" · "+UndoText.Get("preview"));
        routes.Text=choose?UndoText.Get("back"):UndoText.Get("branches")+$" ({Journal.Paths.Count})";
        if(choose){
            if(Journal.Bookmark>=0 && Journal.BookmarkPath>=0) {
                int saved=Journal.BookmarkPath,pos=Journal.Bookmark;
                var point=Journal.Paths[saved][pos];
                var resume=Make(rows,UndoText.Format("resume", saved+1, point.Title),()=>Journal.Jump(pos,saved),17,true);
                resume.ClipText=true;
            }
            for(int j=Journal.Paths.Count-1;j>=0;j--){
                int id=j;var line=Journal.Paths[id];if(line.Count==0)continue;
                var end=line[^1];
                var b=Make(rows,UndoText.Format("branch", id+1)+(id==Journal.Active?"  ◆ "+UndoText.Get("current"):"")+"    "+UndoText.Format("summary",end.Floor.Act+1,line.Count)+(char)10+end.Floor.Name+"  /  "+end.Title+(char)10+ForkLabel(id),()=>{
                    preview=id;choose=false;expanded=end.Floor;folded.Clear();rev=-1;scroll.ScrollVertical=0;
                },17,id==Journal.Active);
                b.ClipText=true;b.Alignment=HorizontalAlignment.Left;b.CustomMinimumSize=new Vector2(0,93);
                b.TooltipText=ForkLabel(id)+"\n"+UndoText.Get("hint");
            }
            return;
        }
        var points=Journal.Paths[path];
        if(points.Count>0 && (!active || Journal.Cursor<points.Count-1))Make(rows,UndoText.Get("tip"),()=>Journal.Jump(points.Count-1,path),18,true);
        int act=-1;
        foreach(var group in points.Select((p,i)=>(p,i)).GroupBy(x=>x.p.Floor).Reverse())
        {
            var f=group.Key;bool show=f==expanded;
            if(act!=f.Act){
                act=f.Act;int chapter=act;
                Make(rows,(folded.Contains(chapter)?"+  ":"−  ")+UndoText.Format("act", chapter+1),()=>{
                    if(!folded.Add(chapter))folded.Remove(chapter);rev=-1;
                },19,true);
            }
            if(folded.Contains(act))continue;
            var h=Make(rows,(show?"−  ":"+  ")+f.Name+"    "+group.Count(),()=>{
                expanded=expanded==f?null:f;rev=-1;
            },19,show);
            h.Alignment=HorizontalAlignment.Left;h.ClipText=true;
            if(!show) continue;
            var items=new VBoxContainer();rows.AddChild(items);
            foreach(var (p,i) in group){
                bool selected=active && i==Journal.Cursor;
                var line=Make(items,(selected?"  ◆  ":"      ")+p.Title,()=>Journal.Jump(i,path),17,selected);
                line.TooltipText=selected?UndoText.Format("selected",p.Title):UndoText.Format("jump",p.Title);
                line.Alignment=HorizontalAlignment.Left;line.ClipText=true;
                line.TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;
                if(active && i>Journal.Cursor)line.AddThemeColorOverride("font_color",new Color("a4bbcf"));
            }
            Reveal(items);
        }
    }
    internal static void Close(int direction=0)
    {
        open=false;
        if(!GodotObject.IsInstanceValid(panel) || !panel.Visible)return;
        slide?.Kill();
        if(!HistoryMotion.Enabled || direction==0){panel.Visible=false;return;}
        var closing=panel;
        slide=closing.CreateTween().SetIgnoreTimeScale(true).SetParallel()
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        slide.TweenProperty(closing,"modulate:a",0f,.15);
        slide.TweenProperty(closing,"position:x",closing.Position.X+Math.Sign(direction)*26,.15);
        slide.Finished+=()=>{if(!open && GodotObject.IsInstanceValid(closing))closing.Visible=false;};
    }
    internal static void Status(string msg){message=msg;until=Time.GetTicksMsec()+3400;}
    static void Postfix(NRun __instance)
    {
        Journal.PollCloud();
        if(Time.GetTicksMsec()<retry || NRun.Instance!=__instance) return;
        try {
            if(!GodotObject.IsInstanceValid(layer) || layer!.GetParent()!=__instance) Build(__instance);
            var size=__instance.GetViewportRect().Size;
            TeamUi.Tick(__instance,size);
            bool visible=!Journal.Busy && (Journal.Visible || (open && Journal.CanBrowse)) && NModalContainer.Instance?.OpenModal==null;
            if(!visible && open && panel.Visible)Close();
            if(visible && !bar.Visible)Reveal(bar);
            bar.Visible=visible;
            toast.Visible=(Journal.Busy || Time.GetTicksMsec()<until) && !LastChance.Active;
            if(toast.Visible){
                if(toast.Text!=message){toast.Text=message;toast.ResetSize();Reveal(toast);}
                toast.Position=new Vector2((size.X-toast.Size.X)/2,size.Y*.1f);
            }
            if(!visible)return;
            prev.Visible=counter.View.Visible=next.Visible=Journal.Visible;
            if(Journal.Visible)counter.UpdateJournal();
            prev.Disabled=Journal.Locked || Journal.Cursor<=0;
            next.Disabled=Journal.Locked || Journal.Cursor+1>=Journal.Log.Count;
            list.TooltipText=list.Text=open?UndoText.Get("collapse"):UndoText.Get("operations");
            float y=Math.Clamp(size.Y*.11f,76,150);
            bar.Position=new Vector2(size.X-bar.Size.X-(Journal.Visible?24:150),y);
            if(!open)return;
            panel.Size=new Vector2(Math.Min(550,size.X-48),Math.Min(660,size.Y-y-90));
            panel.Position=new Vector2(size.X-panel.Size.X-24,y+54);
            restart.Visible=!choose && preview==Journal.Active && Journal.OnMap && UndoAndRestartConfig.EnableRestartButton && Journal.Start>=0;
            restart.Disabled=Journal.Locked;
            restart.TooltipText=UndoText.Get("restart_hint");
            if(syncState.Text!=Journal.SyncStatus)syncState.Text=Journal.SyncStatus;
            if(rev!=Journal.Revision)Draw();
        }catch(Exception e){retry=Time.GetTicksMsec()+5000;MainFile.Logger.Warn("Journal UI: "+e);}
    }
}
