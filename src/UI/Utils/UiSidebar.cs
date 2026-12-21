using System;
using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Compact Exponential Idle-styled sidebar docked at the top-right edge of the viewport
/// holding minimized UI panel tabs so users can clear the view and restore panels on demand.
/// </summary>
public partial class UiSidebar : PanelContainer
{
    private sealed class MinimizedEntry
    {
        public required string Id { get; init; }
        public required Control Panel { get; init; }
        public required Button TabButton { get; init; }
        public Action? OnRestored { get; set; }
    }

    private readonly Dictionary<string, MinimizedEntry> _entries = [];
    private readonly List<string> _order = [];
    private VBoxContainer _tabsBox = null!;
    private Button _restoreAllButton = null!;

    public bool HasMinimizedPanels => _entries.Count > 0;

    public override void _Ready()
    {
        AnchorLeft = 1.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 0.0f;
        OffsetLeft = -ExponentialTheme.SidebarMarginRight;
        OffsetRight = -ExponentialTheme.SidebarMarginRight;
        OffsetTop = ExponentialTheme.DefaultPanelMargin;
        OffsetBottom = ExponentialTheme.DefaultPanelMargin;
        GrowHorizontal = GrowDirection.Begin;

        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
        Visible = false;

        AddThemeStyleboxOverride("panel", ExponentialTheme.CreateSidebarStyleBox());

        var root = new VBoxContainer();
        root.AddThemeConstantOverride("separation", ExponentialTheme.SidebarSeparation);
        AddChild(root);

        root.AddChild(ExponentialTheme.CreateLabel(
            "SIDEBAR",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted,
            alignment: HorizontalAlignment.Center
        ));
        root.AddChild(ExponentialTheme.CreateHairlineSeparator());

        _tabsBox = new VBoxContainer();
        _tabsBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
        root.AddChild(_tabsBox);

        _restoreAllButton = ExponentialTheme.CreateSidebarTabButton(
            "Restore All",
            RestoreAll,
            "Restore all minimized panels"
        );
        _restoreAllButton.Alignment = HorizontalAlignment.Center;
        _restoreAllButton.AddThemeFontSizeOverride("font_size", ExponentialTheme.FontSizeCaption);
        _restoreAllButton.AddThemeColorOverride("font_color", ExponentialTheme.TextSecondary);
        _restoreAllButton.Visible = false;
        root.AddChild(_restoreAllButton);
    }

    public bool IsMinimized(string id) => _entries.ContainsKey(id);

    public void MinimizePanel(string id, string title, Control panel, Action? onRestored = null)
    {
        EnsureReady();
        panel.Visible = false;

        if (_entries.TryGetValue(id, out MinimizedEntry? existing))
        {
            existing.TabButton.Text = FormatTabTitle(title);
            existing.OnRestored = onRestored;
            RefreshVisibility();
            return;
        }

        string capturedId = id;
        Button tab = ExponentialTheme.CreateSidebarTabButton(
            FormatTabTitle(title),
            () => RestorePanel(capturedId),
            $"Restore {title}"
        );
        _tabsBox.AddChild(tab);

        _entries[id] = new MinimizedEntry
        {
            Id = id,
            Panel = panel,
            TabButton = tab,
            OnRestored = onRestored
        };
        _order.Add(id);

        RefreshVisibility();
    }

    public void RestorePanel(string id)
    {
        if (!_entries.Remove(id, out MinimizedEntry? entry))
            return;

        _order.Remove(id);
        if (IsInstanceValid(entry.TabButton))
        {
            _tabsBox.RemoveChild(entry.TabButton);
            entry.TabButton.QueueFree();
        }

        if (IsInstanceValid(entry.Panel))
        {
            entry.Panel.Visible = true;
            entry.OnRestored?.Invoke();
        }

        RefreshVisibility();
    }

    public void RestoreAll()
    {
        string[] ids = [.. _order];
        foreach (string id in ids)
        {
            RestorePanel(id);
        }
    }

    public void RemoveMinimized(string id)
    {
        if (!_entries.Remove(id, out MinimizedEntry? entry))
            return;

        _order.Remove(id);
        if (IsInstanceValid(entry.TabButton))
        {
            _tabsBox.RemoveChild(entry.TabButton);
            entry.TabButton.QueueFree();
        }

        RefreshVisibility();
    }

    public void UpdateMinimizedTitle(string id, string newTitle)
    {
        if (_entries.TryGetValue(id, out MinimizedEntry? entry) && IsInstanceValid(entry.TabButton))
        {
            entry.TabButton.Text = FormatTabTitle(newTitle);
            entry.TabButton.TooltipText = $"Restore {newTitle}";
        }
    }

    private void EnsureReady()
    {
        if (_tabsBox == null)
        {
            _Ready();
        }
    }

    private void RefreshVisibility()
    {
        Visible = _entries.Count > 0;
        if (_restoreAllButton != null && IsInstanceValid(_restoreAllButton))
        {
            _restoreAllButton.Visible = _entries.Count >= 2;
        }
    }

    private static string FormatTabTitle(string title) => $"\u25c2  {title}";
}
