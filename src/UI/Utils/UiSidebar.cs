using System;
using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UI.Utils;

public enum SidebarWindowCategory
{
    Galaxy = 0,
    Clusters = 1,
    Galaxies = 2,
    Tools = 3,
    BlackHoles = 4,
    Stars = 5,
    Nebulae = 6,
    Other = 99
}

public enum CameraSpeedMode
{
    Normal,
    Fast,
    Slow
}

/// <summary>
/// Full-height OS-style dock sidebar pinned flush to the extreme right edge of the viewport.
/// Every created/opened window receives a permanent entry grouped under collapsible window-type
/// categories (active, open/unfocused, or minimized) and is only removed when explicitly closed.
/// Supports horizontal resizing from its left edge and collapsing to a slim edge rail.
/// </summary>
public partial class UiSidebar : PanelContainer
{
    private sealed partial class SpeedGaugeIcon : Control
    {
        private float _normalizedLevel;
        private CameraSpeedMode _mode = CameraSpeedMode.Normal;

        public float NormalizedLevel
        {
            get => _normalizedLevel;
            set
            {
                float clamped = Math.Clamp(value, 0.0f, 1.0f);
                if (MathF.Abs(clamped - _normalizedLevel) <= 0.005f)
                    return;
                _normalizedLevel = clamped;
                QueueRedraw();
            }
        }

        public CameraSpeedMode Mode
        {
            get => _mode;
            set
            {
                if (value == _mode)
                    return;
                _mode = value;
                QueueRedraw();
            }
        }

        public SpeedGaugeIcon()
        {
            CustomMinimumSize = new Vector2(18.0f, 16.0f);
            MouseFilter = MouseFilterEnum.Ignore;
        }

        public override void _Draw()
        {
            float w = Size.X;
            float h = Size.Y;
            var center = new Vector2(w * 0.5f, h * 0.64f);
            float radius = MathF.Min(w, h) * 0.42f;
            float startAngle = Mathf.DegToRad(160.0f);
            float sweep = Mathf.DegToRad(220.0f);

            Color accent = _mode switch
            {
                CameraSpeedMode.Fast => ExponentialTheme.StageSubgiant,
                CameraSpeedMode.Slow => ExponentialTheme.StagePostAgb,
                _ => ExponentialTheme.FilterChipActiveBorder
            };

            DrawArc(center, radius, startAngle, startAngle + sweep, 20, ExponentialTheme.PanelBorder, 1.6f, true);
            if (_normalizedLevel > 0.01f)
            {
                DrawArc(center, radius, startAngle, startAngle + sweep * _normalizedLevel, 20, accent, 2.0f, true);
            }

            float needleAngle = startAngle + sweep * _normalizedLevel;
            var tip = center + new Vector2(MathF.Cos(needleAngle), MathF.Sin(needleAngle)) * (radius * 0.78f);
            DrawLine(center, tip, ExponentialTheme.TextPrimary, 1.4f, true);
            DrawCircle(center, 1.6f, ExponentialTheme.TextPrimary);
        }
    }

    private sealed class DockEntry
    {
        public required string Id { get; init; }
        public required string Title { get; init; }
        public required SidebarWindowCategory Category { get; init; }
        public required Control Panel { get; init; }
        public required Button TabButton { get; init; }
        public required Control RowControl { get; init; }
        public Action? OnRestored { get; set; }
        public Action? OnGoTo { get; set; }
    }

    private sealed class CategorySection
    {
        public required SidebarWindowCategory Category { get; init; }
        public required VBoxContainer RootBox { get; init; }
        public required Button HeaderButton { get; init; }
        public required VBoxContainer ItemsBox { get; init; }
        public List<string> EntryIds { get; } = [];
        public bool IsCollapsed { get; set; }
    }

    private readonly Dictionary<string, DockEntry> _entries = [];
    private readonly Dictionary<SidebarWindowCategory, CategorySection> _sections = [];
    private readonly List<string> _order = [];

    private VBoxContainer _expandedRoot = null!;
    private VBoxContainer _collapsedRoot = null!;
    private VBoxContainer _tabsBox = null!;
    private Button _bulkActionButton = null!;
    private Button _expandButton = null!;

    private PanelContainer _speedInset = null!;
    private SpeedGaugeIcon _speedIcon = null!;
    private SpeedGaugeIcon _collapsedSpeedIcon = null!;
    private Label _speedValueLabel = null!;
    private Label _speedModeLabel = null!;
    private bool _alwaysVisible;

    public bool AlwaysVisible
    {
        get => _alwaysVisible;
        set
        {
            if (_alwaysVisible == value)
                return;
            _alwaysVisible = value;
            if (_tabsBox != null)
            {
                RefreshVisibility();
            }
        }
    }

    private StyleBoxFlat _activeTabNormal = null!;
    private StyleBoxFlat _activeTabHover = null!;
    private StyleBoxFlat _openTabNormal = null!;
    private StyleBoxFlat _openTabHover = null!;
    private StyleBoxFlat _minimizedTabNormal = null!;
    private StyleBoxFlat _minimizedTabHover = null!;

    private float _expandedWidth = ExponentialTheme.SidebarDefaultWidth;
    private bool _isCollapsed;
    private bool _isResizing;
    private bool _isHoveringResizeEdge;
    private float _resizeStartMouseX;
    private float _resizeStartWidth;
    private StyleBoxFlat _expandedStyleBox = null!;
    private StyleBoxFlat _collapsedStyleBox = null!;

    private Viewport? _connectedViewport;
    private bool _viewportSizeConnected;

    public int EntryCount => _entries.Count;
    public int CategoryCount => _sections.Count;
    public bool HasEntries => _entries.Count > 0;
    public bool IsCollapsed => _isCollapsed;

    public int GetCategoryEntryCount(SidebarWindowCategory category) =>
        _sections.TryGetValue(category, out CategorySection? section) ? section.EntryIds.Count : 0;

    public bool IsCategoryCollapsed(SidebarWindowCategory category) =>
        _sections.TryGetValue(category, out CategorySection? section) && section.IsCollapsed;

    public void ToggleCategoryCollapsed(SidebarWindowCategory category)
    {
        if (!_sections.TryGetValue(category, out CategorySection? section))
            return;

        section.IsCollapsed = !section.IsCollapsed;
        section.ItemsBox.Visible = !section.IsCollapsed;
        RefreshSectionHeader(section);
    }

    public bool HasMinimizedPanels
    {
        get
        {
            foreach (DockEntry entry in _entries.Values)
            {
                if (IsInstanceValid(entry.Panel) && !entry.Panel.Visible)
                    return true;
            }
            return false;
        }
    }

    public bool HasVisiblePanels
    {
        get
        {
            foreach (DockEntry entry in _entries.Values)
            {
                if (IsInstanceValid(entry.Panel) && entry.Panel.Visible)
                    return true;
            }
            return false;
        }
    }

    public float ActiveWidth => Visible
        ? (_isCollapsed ? ExponentialTheme.SidebarCollapsedWidth : _expandedWidth)
        : 0.0f;

    public bool ContainsPanel(Control panel)
    {
        foreach (DockEntry entry in _entries.Values)
        {
            if (entry.Panel == panel)
                return true;
        }
        return false;
    }

    public bool IsRegistered(string id) => _entries.ContainsKey(id);

    public bool IsMinimized(string id) =>
        _entries.TryGetValue(id, out DockEntry? entry) &&
        IsInstanceValid(entry.Panel) &&
        !entry.Panel.Visible;

    public override void _Ready()
    {
        if (_tabsBox != null)
            return;

        AnchorLeft = 1.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 1.0f;
        OffsetTop = 0.0f;
        OffsetBottom = 0.0f;
        OffsetRight = -ExponentialTheme.SidebarMarginRight;
        OffsetLeft = -(_expandedWidth + ExponentialTheme.SidebarMarginRight);
        GrowHorizontal = GrowDirection.Begin;
        GrowVertical = GrowDirection.Both;
        ZIndex = 50;

        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
        Visible = _alwaysVisible;

        _expandedStyleBox = ExponentialTheme.CreateSidebarStyleBox();
        _collapsedStyleBox = ExponentialTheme.CreateSidebarStyleBox();
        _collapsedStyleBox.ContentMarginLeft = 2;
        _collapsedStyleBox.ContentMarginRight = 2;
        _collapsedStyleBox.ContentMarginTop = 8;
        _collapsedStyleBox.ContentMarginBottom = 8;

        _activeTabNormal = ExponentialTheme.CreateSidebarTabStyleBox(
            ExponentialTheme.FilterChipActiveBackground,
            ExponentialTheme.FilterChipActiveBorder
        );
        _activeTabHover = ExponentialTheme.CreateSidebarTabStyleBox(
            ExponentialTheme.FilterChipActiveBackground,
            ExponentialTheme.PanelBorderActive
        );
        _openTabNormal = ExponentialTheme.CreateSidebarTabStyleBox(
            ExponentialTheme.InsetBackground,
            ExponentialTheme.PanelBorder
        );
        _openTabHover = ExponentialTheme.CreateSidebarTabStyleBox(
            ExponentialTheme.ButtonHoverBackground,
            ExponentialTheme.PanelBorderActive
        );
        _minimizedTabNormal = ExponentialTheme.CreateSidebarTabStyleBox(
            ExponentialTheme.InsetBackground,
            ExponentialTheme.InsetBorder
        );
        _minimizedTabHover = ExponentialTheme.CreateSidebarTabStyleBox(
            ExponentialTheme.ButtonHoverBackground,
            ExponentialTheme.PanelBorder
        );

        AddThemeStyleboxOverride("panel", _expandedStyleBox);

        // Expanded dock layout
        _expandedRoot = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _expandedRoot.AddThemeConstantOverride("separation", ExponentialTheme.SidebarSeparation);
        AddChild(_expandedRoot);

        var headerRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        headerRow.AddThemeConstantOverride("separation", 4);
        _expandedRoot.AddChild(headerRow);

        Label dockLabel = ExponentialTheme.CreateLabel(
            "DOCK",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted
        );
        dockLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        dockLabel.VerticalAlignment = VerticalAlignment.Center;
        headerRow.AddChild(dockLabel);

        headerRow.AddChild(ExponentialTheme.CreateHeaderIconButton(
            "\u203a",
            ToggleCollapsed,
            "Collapse sidebar to edge"
        ));

        // Camera speed telemetry strip (top of dock)
        _speedInset = new PanelContainer
        {
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Pass
        };
        StyleBoxFlat speedStyle = ExponentialTheme.CreateInsetStyleBox();
        speedStyle.ContentMarginLeft = 6;
        speedStyle.ContentMarginRight = 6;
        speedStyle.ContentMarginTop = 4;
        speedStyle.ContentMarginBottom = 4;
        _speedInset.AddThemeStyleboxOverride("panel", speedStyle);
        _expandedRoot.AddChild(_speedInset);

        var speedRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        speedRow.AddThemeConstantOverride("separation", 6);
        _speedInset.AddChild(speedRow);

        _speedIcon = new SpeedGaugeIcon
        {
            SizeFlagsVertical = SizeFlags.ShrinkCenter
        };
        speedRow.AddChild(_speedIcon);

        var speedTextCol = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        speedTextCol.AddThemeConstantOverride("separation", 1);
        speedRow.AddChild(speedTextCol);

        var speedHeaderRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        speedHeaderRow.AddThemeConstantOverride("separation", 4);
        speedTextCol.AddChild(speedHeaderRow);

        Label speedCaption = ExponentialTheme.CreateLabel(
            "SPEED",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted
        );
        speedCaption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        speedCaption.MouseFilter = MouseFilterEnum.Ignore;
        speedHeaderRow.AddChild(speedCaption);

        _speedModeLabel = ExponentialTheme.CreateLabel(
            "",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextSecondary,
            alignment: HorizontalAlignment.Right
        );
        _speedModeLabel.MouseFilter = MouseFilterEnum.Ignore;
        speedHeaderRow.AddChild(_speedModeLabel);

        _speedValueLabel = ExponentialTheme.CreateLabel(
            "--",
            ExponentialTheme.FontSizeBody,
            ExponentialTheme.TextPrimary
        );
        _speedValueLabel.ClipText = true;
        _speedValueLabel.MouseFilter = MouseFilterEnum.Ignore;
        speedTextCol.AddChild(_speedValueLabel);

        _expandedRoot.AddChild(ExponentialTheme.CreateHairlineSeparator());

        var tabsScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto
        };
        ExponentialTheme.ApplyScrollbarTheme(tabsScroll);
        _expandedRoot.AddChild(tabsScroll);

        _tabsBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _tabsBox.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
        tabsScroll.AddChild(_tabsBox);

        _bulkActionButton = ExponentialTheme.CreateSidebarTabButton(
            "Minimize All",
            OnBulkActionPressed,
            "Minimize all open windows"
        );
        _bulkActionButton.CustomMinimumSize = Vector2.Zero;
        _bulkActionButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _bulkActionButton.ClipText = true;
        _bulkActionButton.Alignment = HorizontalAlignment.Center;
        _bulkActionButton.AddThemeFontSizeOverride("font_size", ExponentialTheme.FontSizeCaption);
        _bulkActionButton.AddThemeColorOverride("font_color", ExponentialTheme.TextSecondary);
        _bulkActionButton.Visible = false;
        _expandedRoot.AddChild(_bulkActionButton);

        // Collapsed slim edge rail layout
        _collapsedRoot = new VBoxContainer
        {
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _collapsedRoot.AddThemeConstantOverride("separation", 4);
        AddChild(_collapsedRoot);

        _collapsedSpeedIcon = new SpeedGaugeIcon
        {
            Visible = false,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Pass
        };
        _collapsedRoot.AddChild(_collapsedSpeedIcon);

        _expandButton = new Button
        {
            Text = "\u2039\n0",
            TooltipText = "Expand dock",
            Alignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        var emptyStyle = new StyleBoxEmpty();
        _expandButton.AddThemeFontOverride("font", ExponentialTheme.RegularFont);
        _expandButton.AddThemeFontSizeOverride("font_size", ExponentialTheme.FontSizeBody);
        _expandButton.AddThemeColorOverride("font_color", ExponentialTheme.TextSecondary);
        _expandButton.AddThemeColorOverride("font_hover_color", ExponentialTheme.TextPrimary);
        _expandButton.AddThemeColorOverride("font_pressed_color", ExponentialTheme.TextPrimary);
        _expandButton.AddThemeStyleboxOverride("normal", emptyStyle);
        _expandButton.AddThemeStyleboxOverride("focus", emptyStyle);
        _expandButton.AddThemeStyleboxOverride("hover", ExponentialTheme.CreateFlatButtonStyleBox(ExponentialTheme.ButtonHoverBackground));
        _expandButton.AddThemeStyleboxOverride("pressed", ExponentialTheme.CreateFlatButtonStyleBox(ExponentialTheme.ButtonPressedBackground));
        _expandButton.Pressed += ToggleCollapsed;
        _collapsedRoot.AddChild(_expandButton);

        MouseExited += OnMouseExited;

        _connectedViewport = GetViewport();
        if (_connectedViewport != null)
        {
            _connectedViewport.SizeChanged += OnViewportSizeChanged;
            _viewportSizeConnected = true;
        }
    }

    public override void _ExitTree()
    {
        MouseExited -= OnMouseExited;

        if (_viewportSizeConnected && _connectedViewport != null && IsInstanceValid(_connectedViewport))
        {
            _connectedViewport.SizeChanged -= OnViewportSizeChanged;
        }
        _connectedViewport = null;
        _viewportSizeConnected = false;
    }

    public void ToggleCollapsed()
    {
        EnsureReady();
        _isCollapsed = !_isCollapsed;
        _isResizing = false;
        _isHoveringResizeEdge = false;
        MouseDefaultCursorShape = CursorShape.Arrow;
        ApplyWidthAndMode();
        QueueRedraw();
    }

    public void RegisterWindow(
        string id,
        string title,
        Control panel,
        Action? onRestored = null,
        SidebarWindowCategory category = SidebarWindowCategory.Other,
        Action? onGoTo = null)
    {
        EnsureReady();

        if (_entries.TryGetValue(id, out DockEntry? existing))
        {
            if (existing.Panel == panel)
            {
                if (onRestored != null)
                {
                    existing.OnRestored = onRestored;
                }
                if (onGoTo != null)
                {
                    existing.OnGoTo = onGoTo;
                }
                RefreshVisibility();
                return;
            }

            // Never override an existing docked window with a different panel instance.
            string baseId = $"{id}#{panel.GetInstanceId()}";
            string uniqueId = baseId;
            int suffix = 2;
            while (_entries.ContainsKey(uniqueId))
            {
                if (_entries[uniqueId].Panel == panel)
                {
                    if (onRestored != null)
                    {
                        _entries[uniqueId].OnRestored = onRestored;
                    }
                    if (onGoTo != null)
                    {
                        _entries[uniqueId].OnGoTo = onGoTo;
                    }
                    RefreshVisibility();
                    return;
                }
                uniqueId = $"{baseId}_{suffix++}";
            }
            id = uniqueId;
        }
        else
        {
            foreach (DockEntry entry in _entries.Values)
            {
                if (entry.Panel == panel)
                {
                    if (onRestored != null)
                    {
                        entry.OnRestored = onRestored;
                    }
                    if (onGoTo != null)
                    {
                        entry.OnGoTo = onGoTo;
                    }
                    RefreshVisibility();
                    return;
                }
            }
        }

        CategorySection section = GetOrCreateSection(category);

        string capturedId = id;
        Button tab = ExponentialTheme.CreateSidebarTabButton(
            title,
            () => OnTabPressed(capturedId),
            title
        );
        tab.CustomMinimumSize = Vector2.Zero;
        tab.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        tab.ClipText = true;

        Control rowControl;
        if (onGoTo != null)
        {
            var row = new HBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            row.AddThemeConstantOverride("separation", 3);
            row.AddChild(tab);

            Button goBtn = ExponentialTheme.CreateGoButton(
                () => OnGoToPressed(capturedId),
                $"Go to {title}",
                compact: true
            );
            goBtn.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            goBtn.SizeFlagsVertical = SizeFlags.Fill;
            row.AddChild(goBtn);

            section.ItemsBox.AddChild(row);
            rowControl = row;
        }
        else
        {
            section.ItemsBox.AddChild(tab);
            rowControl = tab;
        }

        _entries[id] = new DockEntry
        {
            Id = id,
            Title = title,
            Category = category,
            Panel = panel,
            TabButton = tab,
            RowControl = rowControl,
            OnRestored = onRestored,
            OnGoTo = onGoTo
        };
        section.EntryIds.Add(id);
        _order.Add(id);

        RefreshVisibility();
    }

    public void MinimizePanel(
        string id,
        string title,
        Control panel,
        Action? onRestored = null,
        SidebarWindowCategory category = SidebarWindowCategory.Other,
        Action? onGoTo = null)
    {
        RegisterWindow(id, title, panel, onRestored, category, onGoTo);
        panel.Visible = false;
        if (panel is FloatingWindowPanel win)
        {
            win.ClearActiveState();
            FocusNextVisibleSibling(win);
        }
        RefreshVisibility();
    }

    public void RestorePanel(string id)
    {
        if (!_entries.TryGetValue(id, out DockEntry? entry))
            return;

        if (!IsInstanceValid(entry.Panel))
        {
            UnregisterWindow(id);
            return;
        }

        entry.Panel.Visible = true;
        entry.OnRestored?.Invoke();
        if (entry.Panel is FloatingWindowPanel win)
        {
            win.ClampToViewport();
            win.FocusWindow();
        }

        RefreshVisibility();
    }

    public void MinimizeAll()
    {
        string[] ids = [.. _order];
        foreach (string id in ids)
        {
            if (!_entries.TryGetValue(id, out DockEntry? entry) || !IsInstanceValid(entry.Panel) || !entry.Panel.Visible)
                continue;

            entry.Panel.Visible = false;
            if (entry.Panel is FloatingWindowPanel win)
            {
                win.ClearActiveState();
            }
        }

        RefreshVisibility();
    }

    public void RestoreAll()
    {
        string[] ids = [.. _order];
        foreach (string id in ids)
        {
            if (!_entries.TryGetValue(id, out DockEntry? entry) || !IsInstanceValid(entry.Panel) || entry.Panel.Visible)
                continue;

            RestorePanel(id);
        }
    }

    public void UnregisterWindow(string id)
    {
        if (!_entries.Remove(id, out DockEntry? entry))
            return;

        _order.Remove(id);
        if (_sections.TryGetValue(entry.Category, out CategorySection? section))
        {
            section.EntryIds.Remove(id);
            if (IsInstanceValid(entry.RowControl))
            {
                section.ItemsBox.RemoveChild(entry.RowControl);
                entry.RowControl.QueueFree();
            }

            if (section.EntryIds.Count == 0)
            {
                _sections.Remove(entry.Category);
                if (IsInstanceValid(section.RootBox))
                {
                    _tabsBox.RemoveChild(section.RootBox);
                    section.RootBox.QueueFree();
                }
            }
            else
            {
                RefreshSectionHeader(section);
            }
        }
        else if (IsInstanceValid(entry.RowControl))
        {
            entry.RowControl.QueueFree();
        }

        RefreshVisibility();
    }

    public void RemoveMinimized(string id) => UnregisterWindow(id);

    private void OnGoToPressed(string id)
    {
        if (_entries.TryGetValue(id, out DockEntry? entry))
        {
            entry.OnGoTo?.Invoke();
        }
    }

    private void OnTabPressed(string id)
    {
        if (!_entries.TryGetValue(id, out DockEntry? entry) || !IsInstanceValid(entry.Panel))
        {
            UnregisterWindow(id);
            return;
        }

        if (!entry.Panel.Visible)
        {
            RestorePanel(id);
        }
        else if (entry.Panel is FloatingWindowPanel win && !win.IsActiveWindow)
        {
            win.FocusWindow();
        }
        else
        {
            entry.Panel.Visible = false;
            if (entry.Panel is FloatingWindowPanel activeWin)
            {
                activeWin.ClearActiveState();
                FocusNextVisibleSibling(activeWin);
            }
            RefreshVisibility();
        }
    }

    private void OnBulkActionPressed()
    {
        if (HasMinimizedPanels)
        {
            RestoreAll();
        }
        else
        {
            MinimizeAll();
        }
    }

    public void RefreshEntryStates()
    {
        foreach (CategorySection section in _sections.Values)
        {
            if (IsInstanceValid(section.ItemsBox))
            {
                section.ItemsBox.Visible = !section.IsCollapsed;
            }
            RefreshSectionHeader(section);
        }

        foreach (DockEntry entry in _entries.Values)
        {
            if (!IsInstanceValid(entry.TabButton) || !IsInstanceValid(entry.Panel))
                continue;

            if (!entry.Panel.Visible)
            {
                entry.TabButton.Text = $"\u25c2  {entry.Title}";
                entry.TabButton.TooltipText = $"Restore {entry.Title}";
                entry.TabButton.AddThemeStyleboxOverride("normal", _minimizedTabNormal);
                entry.TabButton.AddThemeStyleboxOverride("hover", _minimizedTabHover);
                entry.TabButton.AddThemeColorOverride("font_color", ExponentialTheme.TextMuted);
            }
            else if (entry.Panel is FloatingWindowPanel win && !win.IsActiveWindow)
            {
                entry.TabButton.Text = $"\u25ab  {entry.Title}";
                entry.TabButton.TooltipText = $"Focus {entry.Title}";
                entry.TabButton.AddThemeStyleboxOverride("normal", _openTabNormal);
                entry.TabButton.AddThemeStyleboxOverride("hover", _openTabHover);
                entry.TabButton.AddThemeColorOverride("font_color", ExponentialTheme.TextPrimary);
            }
            else
            {
                entry.TabButton.Text = $"\u25aa  {entry.Title}";
                entry.TabButton.TooltipText = $"Minimize {entry.Title}";
                entry.TabButton.AddThemeStyleboxOverride("normal", _activeTabNormal);
                entry.TabButton.AddThemeStyleboxOverride("hover", _activeTabHover);
                entry.TabButton.AddThemeColorOverride("font_color", ExponentialTheme.TextPrimary);
            }
        }

        if (_bulkActionButton != null && IsInstanceValid(_bulkActionButton))
        {
            _bulkActionButton.Visible = _entries.Count >= 1;
            if (HasMinimizedPanels)
            {
                _bulkActionButton.Text = "Restore All";
                _bulkActionButton.TooltipText = "Restore all minimized windows";
            }
            else
            {
                _bulkActionButton.Text = "Minimize All";
                _bulkActionButton.TooltipText = "Minimize all open windows";
            }
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_isCollapsed)
            return;

        if (@event is InputEventMouseMotion mm)
        {
            if (_isResizing)
            {
                float deltaX = mm.GlobalPosition.X - _resizeStartMouseX;
                float vpW = GetViewport()?.GetVisibleRect().Size.X ?? 1280.0f;
                float maxWidth = MathF.Max(
                    ExponentialTheme.SidebarMinWidth,
                    MathF.Min(ExponentialTheme.SidebarMaxWidth, vpW * 0.45f)
                );
                _expandedWidth = Math.Clamp(_resizeStartWidth - deltaX, ExponentialTheme.SidebarMinWidth, maxWidth);
                ApplyWidthAndMode();
                AcceptEvent();
                return;
            }

            bool hover = mm.Position.X >= 0.0f && mm.Position.X <= ExponentialTheme.ResizeBorderThickness;
            if (hover != _isHoveringResizeEdge)
            {
                _isHoveringResizeEdge = hover;
                MouseDefaultCursorShape = hover ? CursorShape.Hsize : CursorShape.Arrow;
                QueueRedraw();
            }
        }
        else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                bool onLeftEdge = mb.Position.X >= 0.0f && mb.Position.X <= ExponentialTheme.ResizeBorderThickness;
                if (onLeftEdge)
                {
                    _isResizing = true;
                    _resizeStartMouseX = mb.GlobalPosition.X;
                    _resizeStartWidth = _expandedWidth;
                    MouseDefaultCursorShape = CursorShape.Hsize;
                    QueueRedraw();
                    AcceptEvent();
                }
            }
            else if (_isResizing)
            {
                _isResizing = false;
                bool hover = mb.Position.X >= 0.0f && mb.Position.X <= ExponentialTheme.ResizeBorderThickness;
                _isHoveringResizeEdge = hover;
                MouseDefaultCursorShape = hover ? CursorShape.Hsize : CursorShape.Arrow;
                QueueRedraw();
                AcceptEvent();
            }
        }
    }

    public override void _Draw()
    {
        if (!_isCollapsed && (_isResizing || _isHoveringResizeEdge))
        {
            DrawLine(
                new Vector2(1.0f, 0.0f),
                new Vector2(1.0f, Size.Y),
                ExponentialTheme.PanelBorderResizeHighlight,
                2.0f
            );
        }
    }

    private void OnMouseExited()
    {
        if (!_isResizing && _isHoveringResizeEdge)
        {
            _isHoveringResizeEdge = false;
            MouseDefaultCursorShape = CursorShape.Arrow;
            QueueRedraw();
        }
    }

    private void OnViewportSizeChanged()
    {
        float vpW = GetViewport()?.GetVisibleRect().Size.X ?? 1280.0f;
        float maxWidth = MathF.Max(
            ExponentialTheme.SidebarMinWidth,
            MathF.Min(ExponentialTheme.SidebarMaxWidth, vpW * 0.45f)
        );
        if (_expandedWidth > maxWidth)
        {
            _expandedWidth = maxWidth;
        }
        ApplyWidthAndMode();
    }

    private void ApplyWidthAndMode()
    {
        float targetWidth = _isCollapsed ? ExponentialTheme.SidebarCollapsedWidth : _expandedWidth;
        OffsetRight = -ExponentialTheme.SidebarMarginRight;
        OffsetLeft = -(targetWidth + ExponentialTheme.SidebarMarginRight);

        if (_expandedRoot != null) _expandedRoot.Visible = !_isCollapsed;
        if (_collapsedRoot != null) _collapsedRoot.Visible = _isCollapsed;
        AddThemeStyleboxOverride("panel", _isCollapsed ? _collapsedStyleBox : _expandedStyleBox);
    }

    private void EnsureReady()
    {
        if (_tabsBox == null)
        {
            _Ready();
        }
    }

    public void UpdateCameraSpeed(string speedText, float normalizedLevel, CameraSpeedMode mode = CameraSpeedMode.Normal)
    {
        EnsureReady();

        if (!_speedInset.Visible) _speedInset.Visible = true;
        if (!_collapsedSpeedIcon.Visible) _collapsedSpeedIcon.Visible = true;

        _speedValueLabel.Text = speedText;

        string modeLabel = mode switch
        {
            CameraSpeedMode.Fast => "FAST",
            CameraSpeedMode.Slow => "SLOW",
            _ => ""
        };
        Color modeColor = mode switch
        {
            CameraSpeedMode.Fast => ExponentialTheme.StageSubgiant,
            CameraSpeedMode.Slow => ExponentialTheme.StagePostAgb,
            _ => ExponentialTheme.TextSecondary
        };
        _speedModeLabel.Text = modeLabel;
        _speedModeLabel.AddThemeColorOverride("font_color", modeColor);

        string tip = string.IsNullOrEmpty(modeLabel)
            ? $"Camera speed: {speedText}"
            : $"Camera speed: {speedText} ({modeLabel})";
        _speedInset.TooltipText = tip;
        _collapsedSpeedIcon.TooltipText = tip;

        _speedIcon.NormalizedLevel = normalizedLevel;
        _speedIcon.Mode = mode;
        _collapsedSpeedIcon.NormalizedLevel = normalizedLevel;
        _collapsedSpeedIcon.Mode = mode;
    }

    private void RefreshVisibility()
    {
        bool shouldShow = _alwaysVisible || _entries.Count > 0;
        if (!shouldShow)
        {
            _isCollapsed = false;
            Visible = false;
            ApplyWidthAndMode();
        }
        else
        {
            Visible = true;
            ApplyWidthAndMode();
        }

        if (_expandButton != null && IsInstanceValid(_expandButton))
        {
            _expandButton.Text = $"\u2039\n{_entries.Count}";
        }

        RefreshEntryStates();
    }

    private CategorySection GetOrCreateSection(SidebarWindowCategory category)
    {
        if (_sections.TryGetValue(category, out CategorySection? existing))
            return existing;

        var rootBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        rootBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);

        SidebarWindowCategory capturedCategory = category;
        var emptyStyle = new StyleBoxEmpty();
        var headerButton = new Button
        {
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        headerButton.AddThemeFontOverride("font", ExponentialTheme.RegularFont);
        headerButton.AddThemeFontSizeOverride("font_size", ExponentialTheme.FontSizeCaption);
        headerButton.AddThemeColorOverride("font_color", ExponentialTheme.TextMuted);
        headerButton.AddThemeColorOverride("font_hover_color", ExponentialTheme.TextSecondary);
        headerButton.AddThemeColorOverride("font_pressed_color", ExponentialTheme.TextPrimary);
        headerButton.AddThemeStyleboxOverride("normal", emptyStyle);
        headerButton.AddThemeStyleboxOverride("focus", emptyStyle);
        headerButton.AddThemeStyleboxOverride("hover", ExponentialTheme.CreateFlatButtonStyleBox(ExponentialTheme.ButtonHoverBackground));
        headerButton.AddThemeStyleboxOverride("pressed", ExponentialTheme.CreateFlatButtonStyleBox(ExponentialTheme.ButtonPressedBackground));
        headerButton.Pressed += () => ToggleCategoryCollapsed(capturedCategory);
        rootBox.AddChild(headerButton);

        var itemsBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        itemsBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
        rootBox.AddChild(itemsBox);

        int insertIdx = 0;
        foreach (CategorySection other in _sections.Values)
        {
            if ((int)other.Category < (int)category)
            {
                insertIdx++;
            }
        }

        _tabsBox.AddChild(rootBox);
        _tabsBox.MoveChild(rootBox, insertIdx);

        var section = new CategorySection
        {
            Category = category,
            RootBox = rootBox,
            HeaderButton = headerButton,
            ItemsBox = itemsBox
        };
        _sections[category] = section;
        RefreshSectionHeader(section);
        return section;
    }

    private static void RefreshSectionHeader(CategorySection section)
    {
        if (!IsInstanceValid(section.HeaderButton))
            return;

        string glyph = section.IsCollapsed ? "\u25b8" : "\u25be";
        string label = GetCategoryLabel(section.Category);
        section.HeaderButton.Text = $"{glyph}  {label}  ({section.EntryIds.Count})";
        section.HeaderButton.TooltipText = section.IsCollapsed ? $"Expand {label}" : $"Collapse {label}";
    }

    private static string GetCategoryLabel(SidebarWindowCategory category) => category switch
    {
        SidebarWindowCategory.Galaxy => "GALAXY",
        SidebarWindowCategory.Clusters => "CLUSTERS",
        SidebarWindowCategory.Galaxies => "GALAXIES",
        SidebarWindowCategory.Tools => "TOOLS",
        SidebarWindowCategory.BlackHoles => "BLACK HOLES",
        SidebarWindowCategory.Stars => "STARS",
        SidebarWindowCategory.Nebulae => "NEBULAE",
        _ => "WINDOWS"
    };

    private static void FocusNextVisibleSibling(FloatingWindowPanel minimized)
    {
        Node? parent = minimized.GetParent();
        if (parent == null)
            return;

        FloatingWindowPanel? topWin = null;
        int topIdx = -1;
        for (int i = 0; i < parent.GetChildCount(); i++)
        {
            if (parent.GetChild(i) is FloatingWindowPanel win && win != minimized && win.Visible && i > topIdx)
            {
                topIdx = i;
                topWin = win;
            }
        }
        topWin?.FocusWindow();
    }
}
