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
    private const float PanelWidth = 500f;
    private const float PanelHeight = 620f;
    private const float TileWidth = 78f;
    private const float TileHeight = 116f;
    private const float TileCellWidth = 88f;
    private const float TileCellHeight = 124f;
    private const int GridColumns = 5;

    private static CanvasLayer? _layer;
    private static Button? _tabButton;
    private static PanelContainer? _panel;
    private static ScrollContainer? _scroll;
    private static VBoxContainer? _content;
    private static Label _title = null!;
    private static Label _progress = null!;
    private static bool _isOpen;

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
            Text = UndoText.Get("action_history"),
            CustomMinimumSize = new Vector2(108f, 43f),
            FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        ApplyTabStyle(_tabButton);
        _tabButton.AddThemeFontSizeOverride("font_size",19);
        _tabButton.Pressed += Toggle;

        _panel = new PanelContainer
        {
            Name = "UndoAndRestartActionHistoryPanel",
            CustomMinimumSize = new Vector2(PanelWidth, PanelHeight),
            Visible = _isOpen,
        };
        StyleBoxFlat panelStyle = new()
        {
            BgColor = new Color("091b2afc"), BorderColor = new Color("bc9659"),
        };
        panelStyle.SetBorderWidthAll(2); panelStyle.SetCornerRadiusAll(14);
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
        float tabY = Mathf.Clamp(size.Y * 0.11f, 72f, Math.Max(72f, size.Y - 240f));
        _tabButton.Position = new Vector2(Math.Max(16f, size.X - 124f), tabY);
        _panel.Position = new Vector2(Math.Max(16f, size.X - PanelWidth - 24f), Math.Min(tabY, Math.Max(16f, size.Y - PanelHeight - 24f)));
        _panel.Size = new Vector2(PanelWidth, Math.Min(PanelHeight, Math.Max(260f, size.Y - _panel.Position.Y - 24f)));
    }

    private static void Render()
    {
        if (_content == null || _panel == null || _tabButton == null)
        {
            return;
        }

        UpdateLayout();
        if (!ShouldShowOverlay())
        {
            _panel.Visible = false;
            _tabButton.Visible = false;
            _isOpen = false;
            ClearContent();
            return;
        }

        _title.Text=_tabButton.Text=UndoText.ActionHistory;
        _tabButton.Visible = !_isOpen;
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
        var branches=new Button{Text=UndoText.Format("branch_count", Journal.Active+1, Journal.Paths.Count)};
        PlanUi.Style(branches);UiStyle.ApplyGameFont(branches,FontType.Bold);
        branches.AddThemeFontSizeOverride("font_size",18);
        branches.Pressed+=()=>{CloseForJump(); PlanUi.ShowBranches();};
        _content.AddChild(branches);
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
        foreach (ActionHistoryEntry entry in entries)
        {
            if (previousTurn != entry.TurnNumber || currentGrid == null)
            {
                previousTurn = entry.TurnNumber;
                _content.AddChild(CreateTurnSeparator(entry.TurnNumber));
                currentGrid = CreateGrid();
                _content.AddChild(currentGrid);
            }

            currentGrid.AddChild(CreateEntryTile(entry, cursor));
        }

        if (cursor >= entries[^1].SnapshotIndex)
        {
            TaskHelper.RunSafely(ScrollToBottomAfterLayoutAsync());
        }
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

    private static async Task ScrollToBottomAfterLayoutAsync()
    {
        // The container recomputes its scroll range during the next frame's
        // layout pass, so the scroll bar maximum is only meaningful afterwards.
        await GodotFrames.NextProcessFrameAsync();

        // The overlay can be rebuilt or freed while waiting for that frame.
        ScrollContainer? scroll = _scroll;
        if (scroll == null || !GodotObject.IsInstanceValid(scroll))
        {
            return;
        }

        VScrollBar? bar = scroll.GetVScrollBar();
        if (bar != null && GodotObject.IsInstanceValid(bar))
        {
            scroll.ScrollVertical = (int)bar.MaxValue;
        }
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
        button.AddThemeStyleboxOverride("normal", UiStyle.CreateFlatStyle(new Color("10202bd9"),new Color("72684f"),1,10));
        button.AddThemeStyleboxOverride("hover", UiStyle.CreateFlatStyle(new Color("1e323ef2"),new Color("a89166"),1,10));
        button.AddThemeStyleboxOverride("pressed", UiStyle.CreateFlatStyle(new Color("0d1924"),new Color("887450"),1,10));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        button.AddThemeColorOverride("font_color",new Color("c3bca8"));
        button.AddThemeColorOverride("font_hover_color",new Color("ebdbb9"));
        button.AddThemeColorOverride("font_pressed_color",new Color("c4ae84"));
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
            CustomMinimumSize = new Vector2(PanelWidth - 36f, 44f),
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
        label.AddThemeFontSizeOverride("font_size", 12);
        label.AddThemeColorOverride("font_color", current ? new Color(1f, 0.9f, 0.45f) : new Color(0.78f, 0.8f, 0.84f));
        UiStyle.ApplyGameFont(label, FontType.Bold);
        panel.AddChild(label);
        return panel;
    }

    private static Control CreateTurnSeparator(int turnNumber)
    {
        HBoxContainer row = new()
        {
            CustomMinimumSize = new Vector2(PanelWidth - 24f, 24f),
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
        grid.AddThemeConstantOverride("h_separation", 14);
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
        title.AddThemeFontSizeOverride("font_size", 10);
        title.AddThemeColorOverride("font_color", Colors.White);
        UiStyle.ApplyGameFont(title, FontType.Regular);

        Label marker = new()
        {
            Text = current ? $"> {UndoText.Kind(entry.Kind)} <" : (applied ? UndoText.Kind(entry.Kind) : UndoText.Redo),
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(TileWidth - 8f, 16f),
        };
        marker.AddThemeFontSizeOverride("font_size", current ? 13 : 10);
        marker.AddThemeColorOverride("font_color", current ? new Color(1f, 0.9f, 0.45f) : GetKindColor(entry.Kind));
        UiStyle.ApplyGameFont(marker, FontType.Bold);

        box.AddChild(image);
        box.AddChild(title);
        box.AddChild(marker);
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

        UndoRedoManager.TryRestoreSnapshot(snapshotIndex);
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
        if (texture == null)
        {
            Label fallback = new()
            {
                Text = UndoText.Kind(entry.Kind),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                CustomMinimumSize = new Vector2(TileWidth - 10f, 78f),
            };
            fallback.AddThemeFontSizeOverride("font_size", 12);
            fallback.AddThemeColorOverride("font_color", GetKindColor(entry.Kind));
            UiStyle.ApplyGameFont(fallback, FontType.Bold);
            return fallback;
        }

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
