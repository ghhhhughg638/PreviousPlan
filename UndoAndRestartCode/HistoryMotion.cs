using Godot;
using MegaCrit.Sts2.Core.Nodes;

namespace UndoAndRestartCode;

// A single pass on the game image, below our controls. No screenshot/readback.
internal sealed class HistoryMotion : IDisposable
{
    private const string Effect = """
        shader_type canvas_item;
        render_mode unshaded, blend_disabled;
        uniform sampler2D scene : hint_screen_texture, repeat_disable, filter_linear;
        uniform float amount = 0.0;
        uniform float direction = 1.0;
        void fragment() {
            float a = clamp(amount, 0.0, 1.0);
            vec2 uv = (SCREEN_UV - 0.5) * (1.0 - 0.009 * a) + 0.5;
            vec2 drift = vec2(0.0038 * direction * a, 0.0);
            uv -= drift;
            vec2 tap = vec2(0.00145 * a, 0.0);
            vec3 c = texture(scene, uv).rgb * 0.36;
            c += (texture(scene, uv-tap).rgb + texture(scene, uv+tap).rgb) * 0.24;
            c += (texture(scene, uv-2.0*tap).rgb + texture(scene, uv+2.0*tap).rgb) * 0.08;
            float side = direction < 0.0 ? SCREEN_UV.x : 1.0 - SCREEN_UV.x;
            float edge = 1.0 - smoothstep(0.0, 0.28, side);
            vec3 tint = direction < 0.0 ? vec3(0.12,0.46,0.55) : vec3(0.74,0.49,0.20);
            c = mix(c,vec3(0.035,0.085,0.115),0.20*a);
            COLOR = vec4(mix(c,tint,0.24*edge*a),1.0);
        }
        """;

    private static CanvasLayer? layer;
    private static ShaderMaterial material=null!;
    private static ColorRect veil=null!;
    private static Tween? fade;
    private static int generation;
    private static ulong last;
    private readonly int id;
    private readonly bool quick;
    private HistoryMotion(int id,bool quick){this.id=id;this.quick=quick;}
    internal static bool Enabled=>UndoAndRestartConfig.HistoryAnimations;
    internal static bool Highlighting=>Enabled && GodotObject.IsInstanceValid(veil) && veil.Visible;

    internal static HistoryMotion? Begin(int delta)
    {
        if(!Enabled || delta==0 || NGame.Instance==null)return null;
        try
        {
            if(!GodotObject.IsInstanceValid(layer) || layer!.GetParent()!=NGame.Instance)
            {
                layer=new CanvasLayer{Name="PreviousPlanMotion",Layer=78};
                material=new ShaderMaterial{Shader=new Shader{Code=Effect}};
                veil=new ColorRect{Name="HistoryTransition",Material=material,
                    MouseFilter=Control.MouseFilterEnum.Ignore,Visible=false};
                NGame.Instance.AddChild(layer);
                layer.AddChild(veil);
                // Other game effects may already have sampled the screen earlier this frame.
                veil.AddChild(new BackBufferCopy{CopyMode=BackBufferCopy.CopyModeEnum.Viewport,
                    ShowBehindParent=true});
                veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            }
            var now=Time.GetTicksMsec();
            bool quick=now-last<260 && last!=0;
            last=now;
            fade?.Kill();
            material.SetShaderParameter("direction",delta<0?-1f:1f);
            if(!veil.Visible)material.SetShaderParameter("amount",0f);
            veil.Visible=true;
            var move=new HistoryMotion(++generation,quick);
            fade=veil.CreateTween().SetIgnoreTimeScale(true).SetTrans(Tween.TransitionType.Sine);
            fade.TweenProperty(material,"shader_parameter/amount",quick?.56f:1f,quick?.032:.075);
            // Never leave a filter over gameplay if a restore task stalls.
            fade.TweenProperty(material,"shader_parameter/amount",0f,.20).SetDelay(.14);
            fade.Finished+=move.Hide;
            return move;
        }
        catch(Exception ex){Disable(ex);return null;}
    }

    // Only called after acquiring the solo restore lock. Networking never waits on visuals.
    internal async Task LeadIn(CancellationToken token)
    {
        ulong until=Time.GetTicksMsec()+(quick?24UL:68UL);
        for(int i=0;i<12 && id==generation && Time.GetTicksMsec()<until;i++)
            await GodotFrames.NextProcessFrameAsync(token);
        token.ThrowIfCancellationRequested();
    }

    private void Hide()
    {
        if(id==generation && GodotObject.IsInstanceValid(veil))veil.Visible=false;
    }
    private static void Disable(Exception ex)
    {
        if(GodotObject.IsInstanceValid(veil))veil.Visible=false;
        MainFile.Logger.Warn("History transition skipped: "+ex.Message);
    }
    public void Dispose()
    {
        if(id!=generation || !GodotObject.IsInstanceValid(veil) || !veil.Visible)return;
        try
        {
            fade?.Kill();
            // A local network restore can complete within the first rendered frame.
            if(material.GetShaderParameter("amount").AsSingle()<.32f)
                material.SetShaderParameter("amount",.48f);
            fade=veil.CreateTween().SetIgnoreTimeScale(true).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            fade.TweenProperty(material,"shader_parameter/amount",0f,quick?.12:.19);
            fade.Finished+=Hide;
        }
        catch(Exception ex){Disable(ex);}
    }

    internal static void Accent(Control item)
    {
        if(!Highlighting)return;
        if(!item.IsInsideTree())
        {
            item.TreeEntered+=()=>Accent(item);
            return;
        }
        item.SelfModulate=new Color(1.48f,1.36f,1.10f);
        item.CreateTween().SetIgnoreTimeScale(true).SetTrans(Tween.TransitionType.Sine)
            .TweenProperty(item,"self_modulate",Colors.White,.29);
    }
}
