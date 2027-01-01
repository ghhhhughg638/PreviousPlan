using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace UndoAndRestartCode;

internal static class ActionHistoryOverlay
{
    private const float PanelWidth = 342f;
    private const float PanelHeight = 536f;
    private const float TileWidth = 78f;
    private const float TileHeight = 116f;
    private const float TileCellWidth = 88f;
    private const float TileCellHeight = 124f;
    private const int GridColumns = 3;

    private static CanvasLayer? _layer;
    private static Button? _tabButton;
    private static PanelContainer? _panel;
    private static ScrollContainer? _scroll;
    private static VBoxContainer? _content;
    private static Label _title = null!;
    private static Button _beforeCombat = null!;
    private static Button _branches = null!;
    private static Label _progress = null!;
    private static bool _isOpen;

    private static bool _movingOrb;
    private static Vector2? _pointerStart;
    private static Vector2 _orbStart;
    private static Vector2 ClampOrb(Vector2 pos,Vector2 size) =>
        pos.Clamp(new Vector2(4,86),size-new Vector2(80,80));

    private static void MoveOrb(InputEvent input)
    {
        var orb=_tabButton!;
        var size=orb.GetViewportRect().Size;
        if(input is InputEventMouseButton {ButtonIndex:MouseButton.Left} m)
        {
            if(m.Pressed)
            {
                _pointerStart=m.GlobalPosition;
                _orbStart=orb.Position;
                _movingOrb=false;
            }
            else
            {
                if(_pointerStart!=null && _movingOrb)
                    UndoAndRestartConfig.SaveHistoryOrb(orb.Position/size);
                _pointerStart=null;
            }
        }
        if(input is InputEventMouseMotion motion && _pointerStart is {} start)
        {
            var delta=motion.GlobalPosition-start;
            if(!_movingOrb && delta.Length()<9)return;
            _movingOrb=true;
            orb.Position=ClampOrb(_orbStart+delta,size);
            orb.AcceptEvent();
        }
    }

    internal static void Tick()
    {
        if (!GodotObject.IsInstanceValid(_layer)) return;
        bool show = ShouldShowOverlay() && HudLayout.CombatVisible;
        if (!show) { _pointerStart=null; _movingOrb=false; }
        if (!show && _isOpen) CloseForJump();
        if (show && (!_layer!.Visible || (!_isOpen && !_tabButton!.Visible))) Render();
        _layer!.Visible = show;
        if (show)
        {
            UpdateLayout();
            if (_isOpen)
                _beforeCombat.Disabled = Journal.Locked || !Journal.CanBrowse || Journal.BeforeCombatIndex() < 0;
            _branches.Disabled = !Journal.CanBrowse;
            _tabButton!.Disabled = !Journal.CanBrowse && !HudLayout.ChoiceActive;
        }
    }

    public static void Refresh()
    {
        try
        {
            EnsureCreated();
            Render();
        }
        catch (Exception ex)
        {
            MainFile.Logger.Warn($"Failed to refresh undo stack overlay: {ex.Message}");
        }

        ScreenButtonsOverlay.Refresh();
    }

    private static void EnsureCreated()
    {
        if (NGame.Instance == null)
        {
            return;
        }

        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            UpdateLayout();
            return;
        }

        _layer = new CanvasLayer
        {
            Name = "ActionHistoryOverlay",
            Layer = 80,
        };

        _tabButton = new Button
        {
            Name = "UndoAndRestartActionHistoryTab",
            TooltipText = UndoText.Get("action_history"),
            CustomMinimumSize = new Vector2(76,76),
            Size = new Vector2(76,76),
            FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        ApplyTabStyle(_tabButton);

        _tabButton.AddThemeFontSizeOverride("font_size",19);
        _tabButton.GuiInput += MoveOrb;
        _tabButton.Pressed += () => { if(!_movingOrb)Toggle(); };

        _panel = new PanelContainer
        {
            Name = "UndoAndRestartActionHistoryPanel",
            CustomMinimumSize = new Vector2(PanelWidth, 220),
            Visible = _isOpen,
        };
        StyleBoxFlat panelStyle = new()
        {
            BgColor = new Color("0b1a24f5"), BorderColor = new Color("88734f"),
        };
        panelStyle.SetBorderWidthAll(1); panelStyle.SetCornerRadiusAll(14);
        _panel.AddThemeStyleboxOverride("panel", panelStyle);

        MarginContainer margin = new()
        {
            Name = "UndoAndRestartActionHistoryMargin",
        };
        margin.AddThemeConstantOverride("margin_left", 12);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddThemeConstantOverride("margin_bottom", 10);

        _scroll = new ScrollContainer
        {
            Name = "UndoAndRestartActionHistoryScroll",
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
        };

        _content = new VBoxContainer
        {
            Name = "UndoAndRestartActionHistoryContent",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _content.AddThemeConstantOverride("separation", 8);

        _scroll.AddChild(_content);
        var body = new VBoxContainer();
        body.AddChild(CreateHeader());
        _branches=PlanUi.Make(body,"",()=>{
            if (!Journal.CanBrowse) return;
            CloseForJump();
            PlanUi.ShowBranches();
        },17);
        PlanIcons.Set(_branches,PlanIcons.Mark.Fork,20);
        _branches.CustomMinimumSize=new Vector2(0,36);
        _beforeCombat = PlanUi.Make(body, UndoText.Get("before_combat"), Journal.ReturnBeforeCombat, 17);
        _beforeCombat.Name = "PreviousPlanBeforeCombat";
        _beforeCombat.CustomMinimumSize = new Vector2(0,36);
        PlanIcons.Set(_beforeCombat,PlanIcons.Mark.Door,20);
        body.AddChild(_scroll);
        margin.AddChild(body);
        _panel.AddChild(margin);
        _layer.AddChild(_tabButton);
        _layer.AddChild(_panel);
        NGame.Instance.AddChild(_layer);
        UpdateLayout();
    }

    internal static void CloseForJump()
    {
        _isOpen=false;
        if(GodotObject.IsInstanceValid(_panel))_panel!.Visible=false;
        if(GodotObject.IsInstanceValid(_content))ClearContent();
        if(GodotObject.IsInstanceValid(_tabButton))_tabButton!.Visible=ShouldShowOverlay();
    }

    private static void Toggle()
    {
        _isOpen = !_isOpen;
        _tabButton?.ReleaseFocus();
        Render();
        if (_isOpen && _panel != null) PlanUi.Reveal(_panel);
    }

    private static void UpdateLayout()
    {
        if (_tabButton == null || _panel == null || NGame.Instance == null)
        {
            return;
        }

        Vector2 size = NGame.Instance.GetViewportRect().Size;
        float tabY = HudLayout.Top(size);
        var energy = ScreenButtonsOverlay.EnergyOrbRect();
        float centerY = (energy?.GetCenter().Y ?? size.Y-210) - 364;
        if (_pointerStart==null)
            _tabButton.Position = UndoAndRestartConfig.HistoryOrbPosition is {} saved
                ? ClampOrb(saved*size,size)
                : new Vector2(12,Mathf.Clamp(centerY-38,tabY+60,size.Y-180));
        if (!_isOpen) return;
        var ball = _tabButton.Position;
        const float gap = 10;
        // Follow the orb. Prefer the upper corner so the eye and step buttons stay free.
        bool extendLeft = ball.X + _tabButton.Size.X + gap + PanelWidth > size.X - HudLayout.Edge;
        float x = extendLeft ? ball.X - gap - PanelWidth : ball.X + _tabButton.Size.X + gap;
        float top = extendLeft ? HudLayout.RightTop(size) : tabY;
        float bottom = Math.Min(size.Y - HudLayout.Edge,ball.Y - gap);
        float height = Math.Clamp((_content?.GetCombinedMinimumSize().Y ?? 0)+170,
            304, Math.Max(304,Math.Min(PanelHeight,bottom-top)));
        _panel.Size = new Vector2(PanelWidth,height);
        float y = Math.Max(top,bottom-_panel.Size.Y);
        _panel.Position = new Vector2(Mathf.Clamp(x,HudLayout.Edge,size.X-PanelWidth-HudLayout.Edge),y);
    }

    private static void Render()
    {
        if (_content == null || _panel == null || _tabButton == null)
        {
            return;
        }

        UpdateLayout();
        if (!ShouldShowOverlay() || !HudLayout.CombatVisible)
        {
            _panel.Visible = false;
            _tabButton.Visible = false;
            _isOpen = false;
            ClearContent();
            return;
        }

        _title.Text=_tabButton.TooltipText=UndoText.ActionHistory;
        if(DefeatPanel.Hourglass() is {} glass && _tabButton.Icon!=glass) _tabButton.Icon=glass;
        _tabButton.Visible = true;
        _panel.Visible = _isOpen;

        UiStyle.ApplyGameFont(_tabButton, FontType.Bold);
        ClearContent();
        if (!_isOpen)
        {
            return;
        }

        IReadOnlyList<ActionHistoryEntry> entries = UndoRedoManager.GetActionEntries();
        int cursor = UndoRedoManager.CurrentSnapshotIndex;
        var (current,total) = StepCounter.CombatProgress(entries,cursor);
        _progress.Text = $"{current} / {total}";
        _branches.Text=UndoText.Format("branch_count", Journal.Active+1, Journal.Paths.Count);
        int target = Journal.BeforeCombatIndex();
        _beforeCombat.Text = UndoText.Get("before_combat");
        _beforeCombat.Disabled = target < 0 || Journal.Locked || !Journal.CanBrowse;
        _beforeCombat.TooltipText = target < 0 ? UndoText.Get("no_before_combat")
            : UndoText.Format("jump",Journal.Log[target].Title);
        if (UndoRedoManager.SnapshotCount > 0)
        {
            _content.AddChild(CreateInitialStateRow(cursor));
        }

        if (entries.Count == 0)
        {
            return;
        }

        int? previousTurn = null;
        GridContainer? currentGrid = null;
        Control? selectedTile=null;
        foreach (ActionHistoryEntry entry in entries)
        {
            if (previousTurn != entry.TurnNumber || currentGrid == null)
            {
                previousTurn = entry.TurnNumber;
                _content.AddChild(CreateTurnSeparator(entry.TurnNumber));
                currentGrid = CreateGrid();
                _content.AddChild(currentGrid);
            }

            var tile=CreateEntryTile(entry, cursor);
            currentGrid.AddChild(tile);
            if (cursor==entry.SnapshotIndex) selectedTile=tile;
        }

        TaskHelper.RunSafely(ScrollToSelectionAsync(selectedTile));
    }

    /// <summary>Tiles keep card, relic and potion models alive, so a hidden panel holds none.</summary>
    private static void ClearContent()
    {
        foreach (Node child in _content!.GetChildren().ToList())
        {
            _content.RemoveChild(child);
            child.QueueFreeSafely();
        }
    }

    private static async Task ScrollToSelectionAsync(Control? selectedTile)
    {
        // The container recomputes its scroll range during the next frame's
        // layout pass, so the scroll bar maximum is only meaningful afterwards.
        await GodotFrames.NextProcessFrameAsync();
        await GodotFrames.NextProcessFrameAsync();

        // The overlay can be rebuilt or freed while waiting for that frame.
        ScrollContainer? scroll = _scroll;
        if (scroll == null || !GodotObject.IsInstanceValid(scroll))
        {
            return;
        }

        if(!_isOpen) return;
        if(selectedTile==null) scroll.ScrollVertical=0;
        else if(GodotObject.IsInstanceValid(selectedTile) && scroll.IsAncestorOf(selectedTile))
            scroll.EnsureControlVisible(selectedTile);
    }

    private static bool ShouldShowOverlay()
    {
        try
        {
            return !Journal.Busy && CombatManager.Instance.IsInProgress &&
                   CombatManager.Instance.DebugOnlyGetState() != null &&
                   RunManager.Instance.IsSingleplayerOrFakeMultiplayer &&
                   UndoAndRestartConfig.ShowActionHistoryOverlay;
        }
        catch
        {
            return false;
        }
    }

    private static void ApplyTabStyle(Button button)
    {
        StyleBoxFlat Ring(string fill,string rim)
        {
            var style=UiStyle.CreateFlatStyle(new Color(fill),new Color(rim),3,38);
            style.SetContentMarginAll(4);
            style.ShadowColor=new Color("020911aa");
            style.ShadowSize=5;
            style.ShadowOffset=new Vector2(0,3);
            return style;
        }
        button.AddThemeStyleboxOverride("normal",Ring("112731f5","b59458"));
        button.AddThemeStyleboxOverride("hover",Ring("204151","f4d28c"));
        button.AddThemeStyleboxOverride("pressed",Ring("0c1d26","d3ac64"));
        button.AddThemeStyleboxOverride("disabled",Ring("14242bee","667276"));
        button.AddThemeStyleboxOverride("focus",new StyleBoxEmpty());
        button.Draw+=()=>button.DrawArc(button.Size/2,32,0,Mathf.Tau,64,new Color("799aa77a"),1.5f,true);
        button.Icon=DefeatPanel.Hourglass()??PlanIcons.Native(PlanIcons.Mark.History);
        button.IconAlignment=HorizontalAlignment.Center;
        button.AddThemeConstantOverride("icon_max_width",54);
        button.MouseDefaultCursorShape=Control.CursorShape.PointingHand;
        button.AddThemeColorOverride("icon_hover_color",new Color(1.4f,1.4f,1.4f));
        button.MouseEntered+=()=>{button.PivotOffset=button.Size/2;button.Scale=Vector2.One*1.06f;};
        button.MouseExited+=()=>button.Scale=Vector2.One;
    }

    private static Control CreateHeader()
    {
        // The header stays pinned while the action grid scrolls.
        var header = new Control { CustomMinimumSize = new Vector2(0,52) };
        var title = _title = new Label { Text=UndoText.Get("action_history"), HorizontalAlignment=HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size",20);
        title.AddThemeColorOverride("font_color",new Color("e6d6b0"));
        UiStyle.ApplyGameFont(title,FontType.Bold);
        header.AddChild(title);
        title.AnchorRight=1;
        _progress = new Label { HorizontalAlignment=HorizontalAlignment.Center,Position=new Vector2(0,28) };
        UiStyle.ApplyGameFont(_progress,FontType.Regular);
        _progress.AddThemeFontSizeOverride("font_size",15);
        _progress.AddThemeColorOverride("font_color",new Color("94a6ae"));
        header.AddChild(_progress);
        _progress.AnchorRight=1;
        var close = new Button {
            Name="PreviousPlanCloseHistory", TooltipText=UndoText.Close,
            FocusMode=Control.FocusModeEnum.None, MouseDefaultCursorShape=Control.CursorShape.PointingHand
        };
        var marker=new TextureRect { Texture=PlanIcons.Get(PlanIcons.Mark.History,32),
            Position=new Vector2(5,7),Size=new Vector2(30,30),MouseFilter=Control.MouseFilterEnum.Ignore,
            ExpandMode=TextureRect.ExpandModeEnum.IgnoreSize,StretchMode=TextureRect.StretchModeEnum.KeepAspectCentered };
        header.AddChild(marker);
        header.AddChild(close);
        close.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        close.OffsetLeft=-44; close.OffsetRight=0; close.OffsetTop=0; close.OffsetBottom=44;
        close.AddThemeStyleboxOverride("normal",new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("focus",new StyleBoxEmpty());
        close.AddThemeStyleboxOverride("hover",UiStyle.CreateFlatStyle(new Color("ffffff0d"),Colors.Transparent,0,10));
        close.AddThemeStyleboxOverride("pressed",UiStyle.CreateFlatStyle(new Color("00000038"),Colors.Transparent,0,10));
        close.Draw+=()=>{
            var center=close.Size*.5f;
            var ink=close.IsHovered()?new Color("d2c4a5"):new Color("899ca4");
            float radius=close.IsPressed()?6f:8f;
            foreach(float sign in new[]{-1f,1f}){
                var diagonal=new Vector2(radius,sign*radius);
                close.DrawLine(center-diagonal,center+diagonal,ink,2.6f,true);
            }
        };
        close.Pressed+=Toggle;
        return header;
    }

    private static Control CreateInitialStateRow(int cursor)
    {
        bool current = cursor == 0;
        HBoxContainer row = new()
        {
            CustomMinimumSize = new Vector2(0, 44f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        row.AddThemeConstantOverride("separation", 8);


        row.AddChild(CreateHistoryActionPanel(
            UndoText.InitialState(current),
            UndoText.InitialStateTooltip,
            inputEvent => OnTileInput(inputEvent, 0),
            current));
        return row;
    }

    private static Control CreateHistoryActionPanel(string text, string tooltip, Action<InputEvent> onInput, bool current)
    {
        PanelContainer panel = new()
        {
            CustomMinimumSize = new Vector2((PanelWidth - 44f) * 0.5f, 44f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            PivotOffset = new Vector2((PanelWidth - 44f) * 0.5f, 22f),
            TooltipText = tooltip,
        };
        panel.GuiInput += inputEvent => onInput(inputEvent);
        panel.MouseEntered += () => SetHover(panel, true, 1.025f);
        panel.MouseExited += () => SetHover(panel, false, 1.025f);

        StyleBoxFlat style = UiStyle.CreateFlatStyle(
            current ? new Color(0.2f, 0.17f, 0.08f, 0.95f) : new Color(0.07f, 0.078f, 0.09f, 0.88f),
            current ? new Color(1f, 0.86f, 0.33f) : new Color(0.32f, 0.34f, 0.38f, 0.9f),
            borderWidth: 1,
            cornerRadius: 8);
        panel.AddThemeStyleboxOverride("panel", style);
        if (current) HistoryMotion.Accent(panel);

        Label label = new()
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new Vector2((PanelWidth - 44f) * 0.5f, 44f),
            ClipText = true,
        };
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", current ? new Color(1f, 0.9f, 0.45f) : new Color(0.78f, 0.8f, 0.84f));
        UiStyle.ApplyGameFont(label, FontType.Bold);
        panel.AddChild(label);
        return panel;
    }

    private static Control CreateTurnSeparator(int turnNumber)
    {
        HBoxContainer row = new()
        {
            CustomMinimumSize = new Vector2(0, 24f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };

        HSeparator left = new()
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        Label label = new()
        {
            Text = UndoText.Turn(turnNumber),
            CustomMinimumSize = new Vector2(72f, 22f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        label.AddThemeFontSizeOverride("font_size", 13);
        label.AddThemeColorOverride("font_color", new Color(0.93f, 0.82f, 0.5f));
        UiStyle.ApplyGameFont(label, FontType.Bold);
        HSeparator right = new()
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };

        row.AddChild(left);
        row.AddChild(label);
        row.AddChild(right);
        return row;
    }

    private static GridContainer CreateGrid()
    {
        GridContainer grid = new()
        {
            Columns = GridColumns,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        grid.AddThemeConstantOverride("h_separation", 7);
        grid.AddThemeConstantOverride("v_separation", 8);
        return grid;
    }

    private static Control CreateEntryTile(ActionHistoryEntry entry, int cursor)
    {
        bool applied = entry.SnapshotIndex <= cursor;
        bool current = entry.SnapshotIndex == cursor;

        Control wrapper = new()
        {
            CustomMinimumSize = new Vector2(TileCellWidth, TileCellHeight),
            ClipContents = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };

        PanelContainer panel = new()
        {
            CustomMinimumSize = new Vector2(TileWidth, TileHeight),
            Size = new Vector2(TileWidth, TileHeight),
            Position = new Vector2((TileCellWidth - TileWidth) * 0.5f, (TileCellHeight - TileHeight) * 0.5f),
            Modulate = applied ? Colors.White : new Color(1f, 1f, 1f, 0.38f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            PivotOffset = new Vector2(TileWidth * 0.5f, TileHeight * 0.5f),
            TooltipText = $"{entry.Title}\n{entry.Detail}\n{UndoText.Snapshot(entry.SnapshotIndex)}",
        };
        panel.GuiInput += inputEvent => OnTileInput(inputEvent, entry.SnapshotIndex);
        panel.MouseEntered += () => SetHover(panel, true, 1.03f);
        panel.MouseExited += () => SetHover(panel, false, 1.03f);

        StyleBoxFlat tileStyle = UiStyle.CreateFlatStyle(
            current ? new Color(0.24f, 0.19f, 0.08f, 0.96f) : new Color(0.085f, 0.094f, 0.108f, 0.9f),
            current ? new Color(1f, 0.86f, 0.33f) : GetKindColor(entry.Kind),
            borderWidth: 1,
            cornerRadius: 8);
        panel.AddThemeStyleboxOverride("panel", tileStyle);
        if (current) HistoryMotion.Accent(panel);

        VBoxContainer box = new()
        {
            CustomMinimumSize = new Vector2(TileWidth, TileHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        box.AddThemeConstantOverride("separation", 2);

        Control image = CreateImage(entry);
        Label title = new()
        {
            Text = Shorten(entry.Title, 9),
            HorizontalAlignment = HorizontalAlignment.Center,
            ClipText = true,
            CustomMinimumSize = new Vector2(TileWidth - 8f, 18f),
        };
        title.AddThemeFontSizeOverride("font_size", 13);
        title.AddThemeColorOverride("font_color", Colors.White);
        UiStyle.ApplyGameFont(title, FontType.Regular);

        Label marker = new()
        {
            ClipText = true,
            Text = current ? $"> {UndoText.Kind(entry.Kind)} <" : (applied ? UndoText.Kind(entry.Kind) : UndoText.Redo),
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(TileWidth - 8f, 16f),
        };
        marker.AddThemeFontSizeOverride("font_size", current ? 13 : 12);
        marker.AddThemeColorOverride("font_color", current ? new Color(1f, 0.9f, 0.45f) : GetKindColor(entry.Kind));
        UiStyle.ApplyGameFont(marker, FontType.Bold);

        box.AddChild(image);
        box.AddChild(title);
        var typeIcon=entry.Kind switch {
            ActionHistoryEntryKind.Card or ActionHistoryEntryKind.CardChoice => PlanIcons.Mark.Card,
            ActionHistoryEntryKind.Potion or ActionHistoryEntryKind.DiscardPotion => PlanIcons.Mark.Flask,
            _ => PlanIcons.Mark.Sword
        };
        if(typeIcon==PlanIcons.Mark.Sword) box.AddChild(marker);
        else {
            var footer=new HBoxContainer{Alignment=BoxContainer.AlignmentMode.Center,MouseFilter=Control.MouseFilterEnum.Ignore};
            footer.AddThemeConstantOverride("separation",2);
            marker.Text=current || applied ? UndoText.Kind(entry.Kind) : UndoText.Redo;
            marker.CustomMinimumSize=new Vector2(0,16);
            marker.ClipText=false;
            if(marker.GetCombinedMinimumSize().X>56){
                marker.ClipText=true;
                marker.CustomMinimumSize=new Vector2(56,16);
                marker.TextOverrunBehavior=TextServer.OverrunBehavior.TrimEllipsis;
            }
            footer.AddChild(new TextureRect{Texture=PlanIcons.Get(typeIcon,16),MouseFilter=Control.MouseFilterEnum.Ignore});
            footer.AddChild(marker);
            box.AddChild(footer);
        }
        panel.AddChild(box);
        wrapper.AddChild(panel);
        return wrapper;
    }

    private static void OnTileInput(InputEvent inputEvent, int snapshotIndex)
    {
        if (!IsLeftClick(inputEvent))
        {
            return;
        }

        if (snapshotIndex!=UndoRedoManager.CurrentSnapshotIndex && (Journal.CanBrowse || HudLayout.ChoiceActive))
        {
            // A tile's GuiInput is still dispatching. Defer freeing the tile
            // until the normal history refresh so its input target stays valid.
            _isOpen=false;
            _panel!.Visible=false;
            UndoRedoManager.TryRestoreSnapshot(snapshotIndex);
        }
        NGame.Instance?.GetViewport()?.SetInputAsHandled();
    }

    private static void OnQuickRestartInput(InputEvent inputEvent)
    {
        if (!IsLeftClick(inputEvent))
        {
            return;
        }

        if (FloorRestartService.HandleQuickRestartKey())
        {
            NGame.Instance?.GetViewport()?.SetInputAsHandled();
        }
    }

    private static bool IsLeftClick(InputEvent inputEvent)
    {
        return inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
    }

    private static void SetHover(Control control, bool isHovered, float scale)
    {
        if (!GodotObject.IsInstanceValid(control))
        {
            return;
        }

        control.Scale = isHovered ? new Vector2(scale, scale) : Vector2.One;
        control.ZIndex = isHovered ? 20 : 0;
    }

    private static Control CreateImage(ActionHistoryEntry entry)
    {
        Texture2D? texture = GetTexture(entry);
        var fallback=entry.Kind switch
        {
            ActionHistoryEntryKind.TurnStart => PlanIcons.Mark.Hourglass,
            ActionHistoryEntryKind.Potion or ActionHistoryEntryKind.DiscardPotion => PlanIcons.Mark.Flask,
            ActionHistoryEntryKind.Card or ActionHistoryEntryKind.CardChoice => PlanIcons.Mark.Card,
            _ => PlanIcons.Mark.Sword
        };
        texture ??= PlanIcons.Get(fallback,64)??PlanIcons.Native(fallback);

        TextureRect image = new()
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(TileWidth - 10f, 78f),
        };
        return image;
    }

    private static Texture2D? GetTexture(ActionHistoryEntry entry)
    {
        try
        {
            if(entry.Kind==ActionHistoryEntryKind.TurnStart)return PlanIcons.Get(PlanIcons.Mark.Hourglass,72);
            if (entry.Kind is ActionHistoryEntryKind.Card or ActionHistoryEntryKind.CardChoice)
            {
                if (entry.Kind == ActionHistoryEntryKind.CardChoice)
                {
                    Texture2D? sourceTexture = entry.SourceModel switch
                    {
                        CardModel card => card.Portrait,
                        PowerModel power => power.Icon,
                        RelicModel relic => relic.Icon,
                        PotionModel potion => potion.Image,
                        _ => null,
                    };
                    if (sourceTexture != null)
                    {
                        return sourceTexture;
                    }
                }

                return entry.Card?.Portrait;
            }

            return entry.Potion?.Image;
        }
        catch (Exception ex)
        {
            MainFile.Logger.Debug($"Failed to load stack entry texture: {ex.Message}");
            return null;
        }
    }

    private static string Shorten(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        return text[..Math.Max(1, maxLength - 1)] + ".";
    }

    private static Color GetKindColor(ActionHistoryEntryKind kind)
    {
        return kind switch
        {
            ActionHistoryEntryKind.Card => new Color(0.45f, 0.72f, 1f),
            ActionHistoryEntryKind.CardChoice => new Color(0.55f, 0.82f, 1f),
            ActionHistoryEntryKind.Potion => new Color(0.45f, 1f, 0.68f),
            ActionHistoryEntryKind.DiscardPotion => new Color(1f, 0.58f, 0.35f),
            ActionHistoryEntryKind.TurnStart => new Color(1f, 0.84f, 0.42f),
            _ => Colors.White,
        };
    }
}
