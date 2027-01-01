using Godot;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace UndoAndRestartCode;

internal sealed class DefeatPanel
{
    internal static Texture2D? Hourglass()
    {
        try { return MegaCrit.Sts2.Core.Models.ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.MercuryHourglass>().Icon; }
        catch(Exception){return null;}
    }
    private readonly NVerticalPopup popup;
    private readonly string summary;
    private readonly HBoxContainer hp;
    private bool confirming, ready, failed, locked;

    internal DefeatPanel(CanvasLayer layer,int step,int round,string health,Action rewind,Action end)
    {
        var shade=new ColorRect {Color=new Color("00000091"),MouseFilter=Control.MouseFilterEnum.Stop};
        layer.AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var scene=NGenericPopup.Create()!;
        layer.AddChild(scene);
        popup=scene.GetNode<NVerticalPopup>("VerticalPopup");
        summary=UndoText.Get("last_target")+"\n[gold]"+UndoText.Turn(round)+"  ·  "+
            UndoText.Format("last_step",step)+"[/gold]";
        hp=new HBoxContainer {Alignment=BoxContainer.AlignmentMode.Center,MouseFilter=Control.MouseFilterEnum.Ignore};
        popup.AddChild(hp);
        hp.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        hp.OffsetLeft=-185;hp.OffsetRight=185;hp.OffsetTop=362;hp.OffsetBottom=410;
        hp.AddThemeConstantOverride("separation",10);
        var heart=ResourceLoader.Load<Texture2D>("res://images/atlases/ui_atlas.sprites/top_bar/top_bar_heart.tres");
        hp.AddChild(new TextureRect{Texture=heart,CustomMinimumSize=new Vector2(45,45),
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered});
        var number=new Label{Text=heart==null?UndoText.Get("last_health")+" "+health:health,
            VerticalAlignment=VerticalAlignment.Center};
        UiStyle.ApplyGameFont(number,MegaCrit.Sts2.Core.Localization.Fonts.FontType.Bold);
        number.AddThemeFontSizeOverride("font_size",29);
        number.AddThemeConstantOverride("outline_size",5);
        number.AddThemeColorOverride("font_outline_color",new Color("241618"));
        number.AddThemeColorOverride("font_color",new Color("ff5347"));
        hp.AddChild(number);
        if(Hourglass() is {} texture){
            var icon=new TextureRect {Texture=texture, MouseFilter=Control.MouseFilterEnum.Ignore,
                ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize, StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered};
            popup.AddChild(icon);
            icon.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
            icon.OffsetLeft=-54; icon.OffsetRight=54; icon.OffsetTop=124; icon.OffsetBottom=232;
        }
        popup.YesButton.IsYes=true;
        popup.NoButton.IsYes=false;
        popup.NoButton.Visible=true;
        popup.YesButton.Connect(NClickableControl.SignalName.Released,Callable.From<NButton>(_=>{
            if(locked)return;
            if(confirming){locked=true;end();}
            else if(ready && !failed){locked=true;rewind();}
        }));
        popup.NoButton.Connect(NClickableControl.SignalName.Released,Callable.From<NButton>(_=>{
            if(locked)return;
            confirming=!confirming;
            Render();
        }));
        Render();
    }

    internal void Ready(bool value){
        if(ready==value || locked)return;
        ready=value;
        Render();
    }
    internal void Restoring(){
        popup.YesButton.Disable();
        popup.NoButton.Disable();
        popup.YesButton.SetText(UndoText.Get("restoring"));
    }
    internal void Failed(){
        locked=false;
        failed=true;
        Render();
    }
    void Render(){
        hp.Visible=!confirming && !failed;
        popup.SetText(UndoText.Get(confirming?"last_confirm":"last_title"),
            confirming?UndoText.Get("last_warn"):failed?UndoText.Get("restore_error"):summary);
        if(confirming || (ready && !failed)) popup.YesButton.Enable();
        else popup.YesButton.Disable();
        popup.NoButton.Enable();
        popup.YesButton.SetText(UndoText.Get(confirming?"last_end":!ready?"wait_combat":"last_rewind"));
        popup.NoButton.SetText(UndoText.Get(confirming?"last_cancel":"last_end"));
    }
}
