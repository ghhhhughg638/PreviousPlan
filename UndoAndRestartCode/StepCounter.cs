using Godot;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace UndoAndRestartCode;

internal sealed class StepCounter
{
    internal readonly Label View = new()
    {
        Name = "PreviousPlanStepCount",
        MouseFilter = Control.MouseFilterEnum.Ignore,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        CustomMinimumSize = new Vector2(86, 34)
    };
    private Tween? pulse;
    private (int current,int total) value = (-1,-1);

    internal StepCounter(Node parent,bool joined=false)
    {
        UiStyle.ApplyGameFont(View,FontType.Bold);
        View.AddThemeFontSizeOverride("font_size",19);
        View.AddThemeColorOverride("font_color",new Color("ffdf94"));

        var background=PlanUi.Box("0b1923","6a6048",joined?0:10);
        background.ShadowSize=0;
        background.ContentMarginTop=background.ContentMarginBottom=2;
        if(joined){
            background.BorderWidthLeft=background.BorderWidthRight=0;
            View.CustomMinimumSize=new Vector2(82,44);
            View.SizeFlagsVertical=Control.SizeFlags.Fill;
        }
        View.AddThemeStyleboxOverride("normal",background);
        View.AddThemeConstantOverride("outline_size",2);
        View.AddThemeColorOverride("font_outline_color",new Color("161113"));
        parent.AddChild(View);
        Set(0,0);
    }

    internal void Set(int current,int total)
    {
        total = Math.Max(0,total);
        current = Math.Clamp(current,0,total);
        if(value == (current,total))return;
        int previous = value.current;
        value = (current,total);
        View.Text = $"{current} / {total}";
        View.ResetSize();
        if(previous<0 || previous==current || !HistoryMotion.Enabled || !View.IsVisibleInTree())return;
        pulse?.Kill();
        View.PivotOffset = View.Size * .5f;
        View.SelfModulate = current<previous ? new Color(.63f,1.3f,1.6f) : new Color(1.42f,1.2f,.93f);
        View.Scale = new Vector2(.94f,.94f);
        pulse = View.CreateTween().SetIgnoreTimeScale(true).SetParallel().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        pulse.TweenProperty(View,"self_modulate",Colors.White,.26);
        pulse.TweenProperty(View,"scale",new Vector2(1.065f,1.065f),.095);
        pulse.Chain().TweenProperty(View,"scale",Vector2.One,.15);
    }

    internal static (int current,int total) CombatProgress(IReadOnlyList<ActionHistoryEntry> entries,int cursor)
    {
        // The first playable turn is the origin. Later turn starts represent end-turn actions.
        int start = entries.Count>0 && entries[0].Kind==ActionHistoryEntryKind.TurnStart ? 1 : 0;
        int current = 0;
        for(int i=start;i<entries.Count;i++)
            if(entries[i].SnapshotIndex<=cursor)current++;
        return (current,entries.Count-start);
    }

    private int journalRevision = -1;
    internal void UpdateJournal()
    {
        if(journalRevision==Journal.Revision)return;
        int current=0,total=0;
        var points=Journal.Log;
        for(int i=0;i<points.Count;i++)
        {
            // Combat details stay available in the expanded room, but do not count as map operations.
            if(points[i].Kind=="fight")continue;
            total++;
            if(i<=Journal.Cursor)current++;
        }
        Set(current,total);
        journalRevision=Journal.Revision;
    }
}
