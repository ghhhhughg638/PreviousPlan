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
    static HBoxContainer bar=null!;
    static PanelContainer panel=null!;
    static VBoxContainer rows=null!;
    static Button back=null!,next=null!,toggle=null!;
    static Label status=null!;
    static int rev=-1;
    internal static void Close()
    {
        if(GodotObject.IsInstanceValid(layer))layer!.QueueFree();
        layer=null;rev=-1;
    }
    static void Build(NRun run)
    {
        Close();
        layer=new CanvasLayer{Layer=82,Name="PreviousPlanTeam"};run.AddChild(layer);
        bar=new();layer.AddChild(bar);
        back=Make(bar,UndoText.Get("input_undo"),()=>Team.Step(-1));
        counter=new StepCounter(bar);
        next=Make(bar,UndoText.Get("input_redo"),()=>Team.Step(1));
        toggle=Make(bar,UndoText.Get("coop"),()=>{
            panel.Visible=!panel.Visible;
            if(panel.Visible){rev=-1;Reveal(panel);}
        },19,true);
        panel=new(){Visible=false};layer.AddChild(panel);
        panel.AddThemeStyleboxOverride("panel",Box("091b2afc","bc9659",15));
        var body=new VBoxContainer();panel.AddChild(body);
        status=new();body.AddChild(status);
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
            b.SizeFlagsHorizontal=Control.SizeFlags.ExpandFill;b.Disabled=!Team.Host || !Team.Connected || Team.Busy;
        }
        foreach(var id in Team.Players){
            var title=(id==Team.Owner?UndoText.Get("host"):Team.Allowed(id)?UndoText.Get("allowed"):UndoText.Get("view"))+"   "+Team.Name(id);
            var b=Make(rows,title,()=>Team.Permit(2,id,true),17,Team.Allowed(id));
            b.ClipText=true;b.Disabled=!Team.Host || !Team.Connected || Team.Policy!=2 || id==Team.Owner || Team.Busy;
        }
        rows.AddChild(new HSeparator());
        for(int i=Team.History.Count-1;i>=0;i--){
            int k=i;
            var b=Make(rows,(k==Team.Cursor?UndoText.Get("current")+"   ":k==0?UndoText.Get("start")+"   ":$"{i}   ")+Team.History[i].Text,()=>Team.Jump(k),17,k==Team.Cursor);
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
        layer!.Visible=NModalContainer.Instance?.OpenModal==null;
        bool fight=CombatManager.Instance.IsInProgress;
        back.Visible=next.Visible=fight && Team.Can;
        counter.View.Visible=fight && Team.Connected;
        counter.Set(Team.Cursor,Team.History.Count-1);
        back.Disabled=Team.Busy || !Team.Idle || Team.Cursor<=0;
        next.Disabled=Team.Busy || !Team.Idle || Team.Cursor+1>=Team.History.Count;
        toggle.TooltipText=toggle.Text=Team.Busy?UndoText.Get("syncing"):panel.Visible?UndoText.Get("close_panel"):Team.Connected?UndoText.Get("experimental"):UndoText.Get("peers");
        bar.Position=new(size.X-bar.Size.X-24,Math.Max(80,size.Y*.115f));
        if(!panel.Visible)return;
        status.Text=!Team.Connected?UndoText.Get("version"):Team.Busy?UndoText.Get("checking"):
            (Team.Host?UndoText.Get("admin"):Team.Can?UndoText.Get("granted"):UndoText.Get("readonly"))+"   ·   "+(fight?UndoText.Get("fight_history"):UndoText.Get("starts"));
        panel.Size=new(Math.Min(490,size.X-48),Math.Min(590,size.Y-bar.Position.Y-82));
        panel.Position=new(size.X-panel.Size.X-24,bar.Position.Y+52);
        if(rev!=Team.Revision)Draw();
    }
}
