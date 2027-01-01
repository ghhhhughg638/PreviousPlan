using Godot;
using HarmonyLib;
using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Audio;
using MegaCrit.Sts2.Core.Audio.Debug;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace UndoAndRestartCode;

internal static partial class UndoRedoManager
{
    internal static int SafePoint(CombatState state)
    {
        if (_isRestoring || _navigationInProgress || state != _sessionState) return -1;
        for (int i = _cursor; i >= 0; --i)
            if (Checkpoints[i].CardChoice == null && Checkpoints[i].Snapshot.BelongsTo(state)) return i;
        return -1;
    }

    internal static async Task Revive(CombatState state, int index)
    {
        var target = Checkpoints[index];
        using var scope = RestoreExecutionScope.Acquire(state);
        _isRestoring = true;
        try
        {
            ++_readyCaptureRequestId;
            ++_timelineGeneration;
            _forceNextPlayerControlReadySnapshot = false;
            ActionGenerations.Clear();
            ClearPendingActionMetadata();
            ClearQueuedNavigation();
            CardChoiceCheckpointService.Reset();
            await target.Snapshot.RestoreAsync(CancellationToken.None);
            SnapshotValidator.ValidatePlayableStateDuringRestore(state);
            _cursor = index;
            Journal.Restored(target.Snapshot);
            TruncateTimelineAfterCursor();
            MainFile.Logger.Info($"PreviousPlan restored lethal action to point {index}");
        }
        finally { _isRestoring = false; }
    }
}

// Replace only the game-over guard inside the final Kill overload. Vanilla
// prevention hooks (Fairy, etc.) have already run when this guard is reached.
[HarmonyPatch]
internal static class LastChance
{
    private static object? pending;
    public static bool Active => pending != null;
    static MethodBase TargetMethod() => typeof(CreatureCmd).GetMethod("Kill",
        new[]{typeof(IReadOnlyCollection<Creature>),typeof(CardModel),typeof(bool)})!
        .GetCustomAttribute<AsyncStateMachineAttribute>()!.StateMachineType
        .GetMethod("MoveNext",BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance)!;

    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var guard = AccessTools.PropertyGetter(typeof(TestMode), "IsOff");
        var sites = code.Where(x => x.Calls(guard)).ToList();
        if (sites.Count == 1 && code.TakeWhile(x=>x!=sites[0]).Any(x=>x.Calls(AccessTools.Method(typeof(CombatManager),"LoseCombat"))))
            sites[0].operand = AccessTools.Method(typeof(LastChance),nameof(EndNow));
        else MainFile.Logger.Warn("PreviousPlan: unsupported death path, keeping vanilla game over.");
        return code;
    }

    static bool EndNow()
    {
        if (!TestMode.IsOff) return false;
        var cm = CombatManager.Instance;
        var state = cm.DebugOnlyGetState();
        var run = RunManager.Instance;
        if (state == null || !cm.IsAboutToLose || !run.IsSingleplayerOrFakeMultiplayer ||
            state.Players.Count != 1 || run.IsAbandoned || run.HasRunEnded || run.IsCleaningUp || NRun.Instance == null) return true;
        var turn = CombatRuntimeStateCleanup.GetCurrentTurnState(state);
        if (turn == null) return true;
        if (pending == turn) return false;
        int index = UndoRedoManager.SafePoint(state);
        if (index < 0 || Active) return true;
        pending = turn;
        _ = Choose(state,turn,index);
        return false;
    }

    public static bool AllowLoss(object turn)
    {
        if (pending != turn) return true;
        // Let enemy/action continuations exit before changing the model.
        ReflectionUtil.SetRequiredField(turn,"<IsInProgress>k__BackingField",false);
        return false;
    }

    // Enemy-side defeat unwinds StartCombatInternal. A lethal card, on the
    // other hand, can leave its original waiter alive. Never start two drivers.
    static void ResumeTurnLoop(CombatState state, object turn)
    {
        var manager=CombatManager.Instance;
        var prior=ReflectionUtil.GetField<Task>(manager,"_turnLoopTask");
        if(prior is {IsCompleted:false}) return;
        foreach(string prop in new[]{"EndTurnSignalSource","BeginEnemyTurnSignalSource"})
        {
            var field=ReflectionUtil.Field(turn.GetType(),"<"+prop+">k__BackingField")!;
            field.SetValue(turn,Activator.CreateInstance(field.FieldType));
        }
        var wait=ReflectionUtil.Method(typeof(CombatManager),"AwaitTurnEndAndSwitchSides")!;
        var start=ReflectionUtil.Method(typeof(CombatManager),"StartTurn")!;
        bool Live()=>manager.IsInProgress && ReferenceEquals(CombatRuntimeStateCleanup.GetCurrentTurnState(state),turn);
        async Task Drive()
        {
            try
            {
                // The restored player already drew cards. Resume at the wait,
                // then let the game's own turn methods handle each later side.
                while(Live())
                {
                    var hook=await (Task<Func<Task>?>)wait.Invoke(manager,new[]{turn})!;
                    if(!Live())return;
                    if(state.CurrentSide==CombatSide.Enemy)
                        await (Task)start.Invoke(manager,new object?[]{turn,hook})!;
                    if(!Live())return;
                    if(state.CurrentSide!=CombatSide.Player)throw new InvalidOperationException("Unexpected combat side after enemy turn");
                    await (Task)start.Invoke(manager,new object?[]{turn,null})!;
                }
            }
            catch(OperationCanceledException) when(!Live()){}
            catch(Exception e){ MainFile.Logger.Error("Resumed turn loop failed: "+e); }
        }
        ReflectionUtil.SetRequiredField(manager,"_turnLoopTask",Drive());
        MainFile.Logger.Info("Resumed end-turn listener after defeat.");
    }

    static async Task Choose(CombatState state, object turn, int index)
    {
        CanvasLayer? layer = null;
        var run = RunManager.Instance;
        bool Current() => CombatRuntimeStateCleanup.GetCurrentTurnState(state)==turn &&
            !run.IsAbandoned && !run.HasRunEnded && !run.IsCleaningUp && NRun.Instance != null;
        bool accept = false;
        try
        {
            await GodotFrames.NextProcessFrameAsync();
            if (!Current()) return;
            layer = new CanvasLayer { Layer=110, Name="PreviousPlanChoice" };
            NRun.Instance!.AddChild(layer);
            var shade = new ColorRect {Color=new Color(0.025f,0.04f,0.07f,0.82f),MouseFilter=Control.MouseFilterEnum.Stop};
            layer.AddChild(shade);
            shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            var box = new VBoxContainer();
            shade.AddChild(box);
            box.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
            box.GrowHorizontal = box.GrowVertical = Control.GrowDirection.Both;
            box.AddThemeConstantOverride("separation",18);
            var title = new Label {Text=UndoText.Get("mod_title"),HorizontalAlignment=HorizontalAlignment.Center};
            UiStyle.ApplyGameFont(title,FontType.Bold);
            title.AddThemeFontSizeOverride("font_size",42);
            title.AddThemeColorOverride("font_color",new Color("ffda89"));
            box.AddChild(title);
            Button Add(string text, bool primary=false) {
                var b = new Button {Text=text,CustomMinimumSize=new Vector2(460,66),FocusMode=Control.FocusModeEnum.None};
                UiStyle.ApplyGameFont(b,FontType.Bold);
                b.AddThemeFontSizeOverride("font_size",24);
                PlanUi.Style(b,primary); box.AddChild(b); return b;
            }
            var back = Add(UndoText.Get("wait_combat"),true);
            back.Disabled=true;
            var end = Add(UndoText.Get("accept_death"));
            PlanUi.Reveal(box);
            bool undo=false;
            back.Pressed += ()=>undo=true;
            end.Pressed += ()=>accept=true;
            int idle=0;
            run.ActionQueueSet.CancelNonExecutingActionsForPlayer(state.Players[0].NetId);
            while (!accept && !undo && Current())
            {
                await GodotFrames.NextProcessFrameAsync();
                if (!Current()) return;
                if (!CombatManager.Instance.IsInProgress && run.ActionExecutor.CurrentlyRunningAction == null && run.ActionQueueSet.IsEmpty)
                    idle++;
                else idle=0;
                back.Disabled = idle<5;
                back.Text=back.Disabled ? UndoText.Get("wait_combat") : UndoText.Get("revive");
            }
            if (!Current()) return;
            if (undo && !accept)
            {
                end.Disabled=back.Disabled=true;
                back.Text=UndoText.Get("restoring");
                ReflectionUtil.SetRequiredField(turn,"<IsInProgress>k__BackingField",true);
                try {
                    await UndoRedoManager.Revive(state,index);
                    ResumeTurnLoop(state,turn);
                    return;
                } catch(Exception ex) {
                    MainFile.Logger.Error($"PreviousPlan restore failed: {ex}");
                    back.Text=UndoText.Get("restore_error");
                    end.Disabled=false;
                    while (!accept && Current()) await GodotFrames.NextProcessFrameAsync();
                }
            }
        }
        catch(Exception ex) { MainFile.Logger.Error($"PreviousPlan prompt failed: {ex}"); accept=true; }
        finally {
            if (GodotObject.IsInstanceValid(layer)) layer!.QueueFree();
            pending=null;
            if (Current() && !accept) ActionHistoryOverlay.Refresh();
        }
        if (!Current()) return;
        var manager=CombatManager.Instance;
        if (!manager.IsAboutToLose) manager.LoseCombat();
        NRun.Instance!.RunMusicController.StopMusic();
        NDebugAudioManager.Instance?.StopAll();
        NAudioManager.Instance?.PlayMusic("event:/temp/sfx/game_over");
        NRun.Instance.ShowGameOverScreen(run.OnEnded(false));
        await manager.CheckWinCondition();
    }
}

[HarmonyPatch(typeof(CombatManager),"ProcessPendingLoss")]
internal static class DelayLoss
{
    static bool Prefix(object __0) => LastChance.AllowLoss(__0);
}
