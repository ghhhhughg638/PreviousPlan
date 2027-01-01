using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using static UndoAndRestartCode.PlanUi;
namespace UndoAndRestartCode;

internal static class TeamUi
{
    internal static void LanguageChanged()
    {
        rev=-1;
        if(!GodotObject.IsInstanceValid(layer))return;
        back.Text=back.TooltipText=UndoText.InputUndo;
        next.Text=next.TooltipText=UndoText.InputRedo;
    }
    static CanvasLayer? layer;
    static StepCounter counter=null!;
    static Control bar=null!;
    static PanelContainer panel=null!;
    static VBoxContainer rows=null!;
    static Button back=null!,next=null!,toggle=null!;
    static Label status=null!;
    static int rev=-1;
    static bool left;
    internal static void Close()
    {
        if(GodotObject.IsInstanceValid(layer))layer!.QueueFree();
        layer=null;rev=-1;
    }
    static void Build(NRun run)
    {
        Close();
        layer=new CanvasLayer{Layer=82,Name="PreviousPlanTeam"};run.AddChild(layer);
        bar=new Control{MouseFilter=Control.MouseFilterEnum.Ignore};layer.AddChild(bar);
        back=Make(bar,UndoText.Get("input_undo"),()=>Team.Step(-1));
        counter=new StepCounter(bar);
        next=Make(bar,UndoText.Get("input_redo"),()=>Team.Step(1));
        ScreenButtonsOverlay.StyleStep(back,true);
        ScreenButtonsOverlay.StyleStep(next,false);
        var menu=new HBoxContainer {Name="TeamMenu"};
        layer.AddChild(menu);
        toggle=Make(menu,UndoText.Get("coop"),()=>{
            panel.Visible=!panel.Visible;
            if(panel.Visible){rev=-1;Reveal(panel);}
        },19,true);
        PlanIcons.Set(toggle,PlanIcons.Mark.History);
        panel=new(){Visible=false};layer.AddChild(panel);
        panel.AddThemeStyleboxOverride("panel",Box("091b2afc","bc9659",15));
        var body=new VBoxContainer();panel.AddChild(body);
        var head=new HBoxContainer();body.AddChild(head);
        HudLayout.DockButton(head,()=>{left=!left;Reveal(panel);});
        status=new(){ClipText=true,SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};
        head.AddChild(status);
        var close=Make(head,"×",()=>panel.Visible=false,23);
        close.TooltipText=UndoText.Close;
        close.AddThemeStyleboxOverride("normal",new StyleBoxEmpty());
        UiStyle.ApplyGameFont(status,FontType.Bold);status.AddThemeFontSizeOverride("font_size",18);
        status.AddThemeColorOverride("font_color",new Color("ffda88"));
        var scroll=new ScrollContainer{SizeFlagsVertical=Control.SizeFlags.ExpandFill,HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled};
        body.AddChild(scroll);
        rows=new(){SizeFlagsHorizontal=Control.SizeFlags.ExpandFill};scroll.AddChild(rows);
        Reveal(bar);
    }
    static void Draw()
    {
        foreach(var child in rows.GetChildren()){rows.RemoveChild(child);child.QueueFree();}
        var modes=new HBoxContainer();rows.AddChild(modes);
        string[] labels=[UndoText.Get("host_only"),UndoText.Get("everyone"),UndoText.Get("specific")];
        for(int i=0;i<3;i++){
            int k=i;
            var b=Make(modes,(k==Team.Policy?"● ":"")+labels[k],()=>Team.Permit(k),17,k==Team.Policy);
            b.ClipText=true;b.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;b.Disabled=!Team.Host || !Team.Connected || Team.Busy;
        }
        foreach(var id in Team.Players){
            var title=(id==Team.Owner?UndoText.Get("host"):Team.Allowed(id)?UndoText.Get("allowed"):UndoText.Get("view"))+"   "+Team.Name(id);
            var b=Make(rows,title,()=>Team.Permit(2,id,true),17,Team.Allowed(id));
            b.ClipText=true;b.Disabled=!Team.Host || !Team.Connected || Team.Policy!=2 || id==Team.Owner || Team.Busy;
        }
        rows.AddChild(new HSeparator());
        for(int i=Team.Shared.Count-1;Team.Synced && i>=0;i--){
            int k=Team.Shared[i];
            var b=Make(rows,(k==Team.Cursor?UndoText.Get("current")+"   ":i==0?UndoText.Get("start")+"   ":$"{i}   ")+Team.History[k].Text,()=>Team.Jump(k),17,k==Team.Cursor);
            PlanIcons.Set(b,k==Team.Cursor?PlanIcons.Mark.Check:PlanIcons.Mark.History,20);
            b.ClipText=true;b.Disabled=!Team.Can || Team.Busy || k==Team.Cursor;
        }
        rev=Team.Revision;
    }
    internal static void Tick(NRun run,Vector2 size)
    {
        Team.EnsureStarted();
        if(!Team.Active)return;
        Team.Tick();
        if(!GodotObject.IsInstanceValid(layer) || layer!.GetParent()!=run)Build(run);
        layer!.Visible=!HudLayout.Blocked && !(CombatManager.Instance.IsInProgress && MegaCrit.Sts2.Core.Nodes.Screens.Map.NMapScreen.Instance?.IsOpen==true);
        if(!layer.Visible){panel.Visible=false;return;}
        bool fight=CombatManager.Instance.IsInProgress;
        bar.Visible=fight && Team.Connected && Team.Synced;
        back.Visible=next.Visible=Team.Can;
        counter.View.Visible=true;
        counter.Set(Team.SharedCursor,Team.Shared.Count-1);
        back.Disabled=Team.Busy || !Team.Idle || !Team.Synced || Team.SharedCursor<=0;
        next.Disabled=Team.Busy || !Team.Idle || !Team.Synced || Team.SharedCursor+1>=Team.Shared.Count;
        toggle.TooltipText=toggle.Text=Team.Busy?UndoText.Get("syncing"):panel.Visible?UndoText.Get("close_panel"):Team.Connected?UndoText.Get("coop"):UndoText.Get("peers");
        var orb=ScreenButtonsOverlay.EnergyOrbRect() ?? new Rect2(100,828,128,128);
        if(bar.Visible)ScreenButtonsOverlay.PlaceSteps(back,next,counter,size,orb);
        var menu=(HBoxContainer)toggle.GetParent();
        if(menu.Size!=menu.GetCombinedMinimumSize())menu.ResetSize();
        menu.Position=new(size.X-menu.Size.X-HudLayout.Edge,HudLayout.RightTop(size));
        if(!panel.Visible)return;
        status.Text=Team.Broken?UndoText.Get("team_fault"):!Team.Connected?UndoText.Get("peer_version"):Team.Busy || (fight && !Team.Synced)?UndoText.Get("checking"):
            (Team.Host?UndoText.Get("admin"):Team.Can?UndoText.Get("granted"):UndoText.Get("readonly"))+"   ·   "+(fight?UndoText.Get("fight_history"):UndoText.Get("starts"));
        status.TooltipText=status.Text;
        if(rev!=Team.Revision)Draw();
        float y=menu.Position.Y+menu.Size.Y+10;
        float limit=Math.Max(182,Math.Min(514,Math.Min(size.Y*.67f,orb.Position.Y-80)-y));
        panel.Size=new(Math.Min(424,size.X-48),Math.Clamp(rows.GetCombinedMinimumSize().Y+70,182,limit));
        panel.Position=new(left?HudLayout.Edge:size.X-panel.Size.X-HudLayout.Edge,y);
    }
}
