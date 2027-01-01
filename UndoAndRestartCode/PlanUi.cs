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
        slide?.Kill();ChooseSide();open=true;choose=true;preview=Journal.Active;rev=-1;folded.Clear();scroll.ScrollVertical=0;
        panel.Visible=true;Reveal(panel);
    }
    static Tween? slide;
    static bool open;
    internal static bool HistoryOpen => open;
    static bool left;
    static bool? preferredLeft;
    static void ChooseSide()
    {
        var map = MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen.Instance;
        left = preferredLeft ?? (Journal.OnMap && map?.GetNodeOrNull<Control>("MapLegend")?.IsVisibleInTree()==true);
    }
    static Control? focusRow;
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
        b.AddThemeStyleboxOverride("normal",active?Box("173d46","ac915d"):Box("10232eef","6a6048"));
        b.AddThemeStyleboxOverride("hover",Box("245064","f6d891"));
        b.AddThemeStyleboxOverride("pressed",Box("0c1b28","edb956"));
        b.AddThemeStyleboxOverride("disabled",Box("172631df","47535a"));
        b.AddThemeColorOverride("font_color",new Color(active?"ffdf87":"f5e7c5"));
        b.AddThemeColorOverride("font_hover_color",new Color("fff3c7"));
        b.AddThemeColorOverride("font_disabled_color",new Color("87939a"));
        b.MouseDefaultCursorShape=Control.CursorShape.PointingHand;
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
        if(!HistoryMotion.Enabled){c.Modulate=Colors.White;c.Scale=Vector2.One;return;}
        c.Modulate=new Color(1,1,1,0);c.Scale=new Vector2(.97f,.97f);
        c.PivotOffset=new Vector2(c.Size.X*.5f,0);
        var t=c.CreateTween().SetIgnoreTimeScale(true).SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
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
        bar=new HBoxContainer();bar.AddThemeConstantOverride("separation",0);layer.AddChild(bar);
        prev=Make(bar,UndoText.Get("input_undo"),()=>Journal.Jump(Journal.Cursor-1));
        counter=new StepCounter(bar,joined:true);
        next=Make(bar,UndoText.Get("input_redo"),()=>Journal.Jump(Journal.Cursor+1));
        var gap=new Control{CustomMinimumSize=new Vector2(10,0),MouseFilter=Control.MouseFilterEnum.Ignore};
        bar.AddChild(gap);
        list=Make(bar,UndoText.Get("operations"),()=>{
            if(open){
                if(!HistoryMotion.Enabled){Close();return;}
                open=false;
                slide?.Kill();
                slide=panel.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
                slide.TweenProperty(panel,"modulate:a",0f,.13);
                slide.TweenProperty(panel,"position:x",panel.Position.X+(left?-28:28),.13);
                var closing=panel;
                slide.Finished+=()=>{if(!open && GodotObject.IsInstanceValid(closing)) closing.Visible=false;};
                return;
            }
            slide?.Kill();
            ChooseSide();open=true;choose=false;preview=Journal.Active;folded.Clear();scroll.ScrollVertical=0;expanded=Journal.Log.ElementAtOrDefault(Journal.Cursor)?.Floor;
            rev=-1;panel.Visible=true;Reveal(panel);
        },19,true);
        prev.CustomMinimumSize=next.CustomMinimumSize=new Vector2(110,44);
        list.CustomMinimumSize=new Vector2(136,44);
        // Join the navigation buttons to the counter, leaving the list toggle separate.
        foreach(var state in new[]{"normal","hover","pressed","disabled"}){
            var l=(StyleBoxFlat)prev.GetThemeStylebox(state);
            var r=(StyleBoxFlat)next.GetThemeStylebox(state);
            l.CornerRadiusTopRight=l.CornerRadiusBottomRight=0;
            r.CornerRadiusTopLeft=r.CornerRadiusBottomLeft=0;
            l.ShadowSize=r.ShadowSize=0;
            if(state=="disabled") l.BorderColor=r.BorderColor=new Color("6a6048");
        }
        PlanIcons.Set(prev,PlanIcons.Mark.Undo);
        PlanIcons.Set(next,PlanIcons.Mark.Redo);
        PlanIcons.Set(list,PlanIcons.Mark.History);
        panel=new PanelContainer{Visible=false};
        panel.AddThemeStyleboxOverride("panel",Box("0b1a24f5","88734f",14));layer.AddChild(panel);
        var body=new VBoxContainer();panel.AddChild(body);
        var head=new HBoxContainer();body.AddChild(head);
        HudLayout.DockButton(head,()=>{left=!left;preferredLeft=left;Reveal(panel);});
        caption=new Label{ClipText=true,Text=UndoText.Get("operations"),SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
        UiStyle.ApplyGameFont(caption,FontType.Bold);caption.TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;
        caption.AddThemeColorOverride("font_color",new Color("ffda88"));head.AddChild(caption);
        routes=Make(head,UndoText.Get("branches"),()=>{choose=!choose;rev=-1;scroll.ScrollVertical=0;},16,true);
        var close=Make(head,"×",()=>Close(left?-1:1),23);
        close.CustomMinimumSize=new Vector2(42,42);
        close.TooltipText=UndoText.Close;
        close.AddThemeStyleboxOverride("normal",new StyleBoxEmpty());
        close.AddThemeColorOverride("font_color",new Color("9eb1bb"));
        var tools=new HBoxContainer();body.AddChild(tools);
        restart=Make(tools,UndoText.Get("input_restart"),()=>{Close();_=FloorRestartService.ConfirmAndRestartAsync();},17);
        PlanIcons.Set(restart,PlanIcons.Mark.Restart,19);
        syncState=new Label{HorizontalAlignment=HorizontalAlignment.Left};
        UiStyle.ApplyGameFont(syncState,FontType.Regular);
        syncState.AddThemeFontSizeOverride("font_size",16);
        syncState.AddThemeColorOverride("font_color",new Color("a8c8cc"));
        syncState.ClipText=true;
        syncState.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;
        tools.AddChild(syncState);tools.MoveChild(syncState,0);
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
        rev=Journal.Revision;focusRow=null;
        foreach(Node n in rows.GetChildren()){rows.RemoveChild(n);n.QueueFree();}
        if(preview<0 || preview>=Journal.Paths.Count)preview=Journal.Active;
        int path=preview;
        bool active=path==Journal.Active;
        caption.Text=choose?UndoText.Get("branches"):UndoText.Format("branch", path+1)+(active?" · "+UndoText.Get("current"):" · "+UndoText.Get("preview"));
        caption.TooltipText=caption.Text;
        if(!choose && caption.Text.Length>14) caption.Text=$"#{path+1} · "+UndoText.Get(active?"current":"preview");
        caption.AddThemeFontSizeOverride("font_size",caption.Text.Length>10?17:20);
        PlanIcons.Set(routes,choose?PlanIcons.Mark.Undo:PlanIcons.Mark.Fork,18);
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
                PlanIcons.Set(b,PlanIcons.Mark.Fork);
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
                var actRow=Make(rows,(folded.Contains(chapter)?"+  ":"−  ")+UndoText.Format("act", chapter+1),()=>{
                    if(!folded.Add(chapter))folded.Remove(chapter);rev=-1;
                },19,true);
                PlanIcons.Set(actRow,PlanIcons.Mark.Stairs);
            }
            if(folded.Contains(act))continue;
            var h=Make(rows,f.Name+"    "+group.Count(),()=>{
                expanded=expanded==f?null:f;rev=-1;
            },19,show);
            PlanIcons.Set(h,show?PlanIcons.Mark.Down:PlanIcons.Mark.Right,18);
            h.Alignment=HorizontalAlignment.Left;h.ClipText=true;
            if(!show) continue;
            var items=new VBoxContainer();rows.AddChild(items);
            foreach(var (p,i) in group){
                bool selected=active && i==Journal.Cursor;
                var line=Make(items,p.Title,()=>Journal.Jump(i,path),17,selected);
                PlanIcons.Set(line,p.Kind switch {
                    "room"=>PlanIcons.Mark.Door, "event"=>PlanIcons.Mark.Choice,
                    "buy"=>PlanIcons.Mark.Coin, "map"=>PlanIcons.Mark.Map,
                    "fight"=>PlanIcons.Mark.Sword, _=>PlanIcons.Mark.History
                });
                if(selected){
                    focusRow=line;
                    foreach(var state in new[]{"normal","hover","pressed","disabled"})
                        line.GetThemeStylebox(state).ContentMarginRight=36;
                    var badge=new TextureRect{Texture=PlanIcons.Get(PlanIcons.Mark.Check,21),
                        CustomMinimumSize=new Vector2(22,22),ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered,
                        MouseFilter=Control.MouseFilterEnum.Ignore};
                    line.AddChild(badge);
                    badge.SetAnchorsPreset(Control.LayoutPreset.CenterRight);
                    badge.OffsetLeft=-34;badge.OffsetRight=-10;
                    badge.OffsetTop=-12;badge.OffsetBottom=12;
                }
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
            Journal.CheckHistoryMap();
            ActionHistoryOverlay.Tick();
            if(!GodotObject.IsInstanceValid(layer) || layer!.GetParent()!=__instance) Build(__instance);
            var size=__instance.GetViewportRect().Size;
            TeamUi.Tick(__instance,size);
            bool visible=!HudLayout.Blocked && Journal.Log.Count>0 && (Journal.Visible || (open && Journal.CanBrowse));
            if(!visible && open && panel.Visible)Close();
            if(visible && !bar.Visible)Reveal(bar);
            bar.Visible=visible;
            toast.Visible=(Journal.Busy || (Time.GetTicksMsec()<until && !HudLayout.Blocked)) && !LastChance.Active;
            if(toast.Visible){
                if(toast.Text!=message){toast.Text=message;toast.ResetSize();Reveal(toast);}
                toast.Position=new Vector2((size.X-toast.Size.X)/2,HudLayout.Top(size)+58);
            }
            if(!visible)return;
            bool hasSteps=Journal.Visible && Journal.Log.Count>1;
            prev.Visible=counter.View.Visible=next.Visible=hasSteps;
            if(Journal.Visible)counter.UpdateJournal();
            prev.Disabled=Journal.Locked || Journal.Cursor<=0;
            next.Disabled=Journal.Locked || Journal.Cursor+1>=Journal.Log.Count;
            list.TooltipText=list.Text=open?UndoText.Get("collapse"):UndoText.Get("operations");
            float y=HudLayout.Top(size);
            if(bar.Size!=bar.GetCombinedMinimumSize())bar.ResetSize();
            bar.Position=new Vector2(size.X-bar.Size.X-HudLayout.Edge,y);
            if(!open)return;

            restart.Visible=!choose && preview==Journal.Active && Journal.OnMap && UndoAndRestartConfig.EnableRestartButton && Journal.Start>=0;
            restart.Disabled=Journal.Locked;
            restart.TooltipText=UndoText.Get("restart_hint");
            if(syncState.Text!=Journal.SyncStatus)syncState.TooltipText=syncState.Text=Journal.SyncStatus;
            if(rev!=Journal.Revision)Draw();
            float top=Math.Max(y+bar.Size.Y+10,left?size.Y*.17f:0);
            float limit=Math.Min(630,size.Y*(left ? .664f : .79f)-top);
            panel.Size=new Vector2(Math.Min(left?404:432,size.X-48),Math.Clamp(rows.GetCombinedMinimumSize().Y+130,185,Math.Max(185,limit)));
            panel.Position=new Vector2(left ? HudLayout.Edge : size.X-panel.Size.X-HudLayout.Edge,top);
            if(focusRow!=null && scroll.Size.Y>0 && focusRow.Size.Y>0){
                scroll.EnsureControlVisible(focusRow);
                focusRow=null;
            }
        }catch(Exception e){retry=Time.GetTicksMsec()+5000;MainFile.Logger.Warn("Journal UI: "+e);}
    }
}
