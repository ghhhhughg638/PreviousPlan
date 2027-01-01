using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;

namespace UndoAndRestartCode;

internal static class HudLayout
{
    internal const float Edge = 18;
    internal static float Top(Vector2 size) => Mathf.Clamp(size.Y * .105f, 96, 134);
    internal static bool Blocked => LastChance.Active || Journal.Busy ||
        NGame.Instance?.Transition.InTransition != false || RunManager.Instance.IsChangingRooms ||
        NMapScreen.Instance?.IsTraveling == true || NModalContainer.Instance?.OpenModal != null ||
        NCapstoneContainer.Instance?.InUse == true || NOverlayStack.Instance?.Peek() != null ||
        NPlayerHand.Instance?.IsInCardSelection == true;

    internal static bool CombatVisible => !Blocked && NMapScreen.Instance?.IsOpen != true &&
        CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsOverOrEnding &&
        !PlanUi.HistoryOpen && UndoRedoManager.SnapshotCount > 0;

    internal static Button DockButton(Control parent, Action swap)
    {
        var button = new Button {
            Name="PreviousPlanDock", CustomMinimumSize=new Vector2(40,40),
            FocusMode=Control.FocusModeEnum.None, MouseDefaultCursorShape=Control.CursorShape.PointingHand,
            TooltipText=UndoText.Get("dock_side")
        };
        parent.AddChild(button);
        button.AddThemeStyleboxOverride("normal",new StyleBoxEmpty());
        button.AddThemeStyleboxOverride("hover",UiStyle.CreateFlatStyle(new Color("ffffff12"),Colors.Transparent,0,8));
        button.AddThemeStyleboxOverride("pressed",new StyleBoxEmpty());
        button.Draw+=()=>{
            var p=button.Size*.5f;
            var ink=new Color("acc3ca");
            button.DrawLine(p+new Vector2(-9,0),p+new Vector2(9,0),ink,2,true);
            foreach(int i in new[]{-1,1})
                foreach(int j in new[]{-1,1})
                    button.DrawLine(p+new Vector2(i*10,0),p+new Vector2(i*4,j*6),ink,2,true);
        };
        button.Pressed+=()=>{button.GetViewport().SetInputAsHandled();swap();};
        return button;
    }
}
