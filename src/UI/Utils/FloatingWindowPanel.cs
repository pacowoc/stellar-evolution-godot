using System;
using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Reusable OS-window-like <see cref="PanelContainer"/> supporting 8-direction edge/corner
/// resizing, header dragging, double-click vertical maximize/restore, magnetic edge/window/sidebar
/// snapping, viewport clamping, and passive click-to-focus z-order management.
/// </summary>
public partial class FloatingWindowPanel : PanelContainer
{
    public enum DockPreset
    {
        TopLeft,
        TopRight,
        TopCenter
    }

    [Flags]
    private enum ResizeEdge
    {
        None = 0,
        Left = 1,
        Right = 2,
        Top = 4,
        Bottom = 8
    }

    public Vector2 MinWindowSize
    {
        get => _minWindowSize;
        set
        {
            _minWindowSize = value;
            CustomMinimumSize = _minWindowSize;
        }
    }

    public bool HasUserMoved { get; private set; }
    public bool HasUserResized { get; private set; }
    public bool IsActiveWindow => _isActive;
    public bool IsDraggingWindow => _isDragging;
    public bool IsResizingWindow => _activeResizeEdges != ResizeEdge.None;

    public event Action? WindowInteractionStarted;
    public event Action? WindowMovedOrResized;

    private Vector2 _minWindowSize = new(ExponentialTheme.MinPanelWidth, ExponentialTheme.MinPanelHeight);
    private bool _hasInitialPlacement;
    private DockPreset _dockPreset = DockPreset.TopRight;
    private float _initialWidth = ExponentialTheme.DefaultPanelWidth;
    private float _initialHeight;
    private float _initialMargin = ExponentialTheme.DefaultPanelMargin;
    private Vector2 _cascadeOffset = Vector2.Zero;

    private bool _isActive = true;
    private bool _isDragging;
    private Vector2 _dragOffset = Vector2.Zero;

    private ResizeEdge _hoveredResizeEdges = ResizeEdge.None;
    private ResizeEdge _activeResizeEdges = ResizeEdge.None;
    private Vector2 _resizeStartMouse = Vector2.Zero;
    private Rect2 _resizeStartRect;

    private bool _isVerticallyMaximized;
    private float _preMaxY;
    private float _preMaxHeight;

    private Viewport? _connectedViewport;
    private bool _viewportSizeConnected;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
        ClipContents = false;
        CustomMinimumSize = _minWindowSize;

        ExponentialTheme.ApplyPanelStyle(this, active: _isActive);

        MouseExited += OnMouseExited;

        _connectedViewport = GetViewport();
        if (_connectedViewport != null)
        {
            _connectedViewport.SizeChanged += OnViewportSizeChanged;
            _viewportSizeConnected = true;
        }

        if (_hasInitialPlacement)
        {
            ApplyInitialPlacement();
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

    public void ConfigureInitialPlacement(
        DockPreset preset,
        float width,
        float height = 0.0f,
        float margin = ExponentialTheme.DefaultPanelMargin,
        Vector2? cascadeOffset = null)
    {
        _hasInitialPlacement = true;
        _dockPreset = preset;
        _initialWidth = width;
        _initialHeight = height;
        _initialMargin = margin;
        _cascadeOffset = cascadeOffset ?? Vector2.Zero;

        AnchorLeft = 0.0f;
        AnchorRight = 0.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 0.0f;
        GrowHorizontal = GrowDirection.End;
        GrowVertical = GrowDirection.End;

        if (IsInsideTree())
        {
            ApplyInitialPlacement();
        }
    }

    public void SetPreferredSize(float width, float height, bool respectUserResize = true)
    {
        if (respectUserResize && HasUserResized)
        {
            ClampToViewport();
            return;
        }

        Vector2 vpSize = GetViewportSizeSafe();
        float maxW = MathF.Max(_minWindowSize.X, vpSize.X - _initialMargin * 2.0f);
        float maxH = MathF.Max(_minWindowSize.Y, vpSize.Y - _initialMargin * 2.0f);
        float targetW = Math.Clamp(width, _minWindowSize.X, maxW);
        float targetH = Math.Clamp(height, _minWindowSize.Y, maxH);

        Size = new Vector2(targetW, targetH);

        if (!HasUserMoved && _hasInitialPlacement)
        {
            float targetX = ComputeInitialX(vpSize.X, targetW) + _cascadeOffset.X;
            Position = new Vector2(targetX, Position.Y);
        }

        ClampToViewport();
    }

    public void ClampToViewport()
    {
        Vector2 vpSize = GetViewportSizeSafe();
        if (vpSize.X <= 0.0f || vpSize.Y <= 0.0f)
            return;

        float maxW = MathF.Max(1.0f, vpSize.X);
        float maxH = MathF.Max(1.0f, vpSize.Y);
        float clampedW = Math.Clamp(Size.X, MathF.Min(_minWindowSize.X, maxW), maxW);
        float clampedH = Math.Clamp(Size.Y, MathF.Min(_minWindowSize.Y, maxH), maxH);
        Size = new Vector2(clampedW, clampedH);

        float maxX = MathF.Max(0.0f, vpSize.X - Size.X);
        float maxY = MathF.Max(0.0f, vpSize.Y - Size.Y);
        Position = new Vector2(
            Math.Clamp(Position.X, 0.0f, maxX),
            Math.Clamp(Position.Y, 0.0f, maxY)
        );
    }

    public void RegisterDragHandle(Control dragHandle)
    {
        dragHandle.MouseFilter = MouseFilterEnum.Stop;
        dragHandle.MouseDefaultCursorShape = CursorShape.Move;
        dragHandle.GuiInput += OnDragHandleGuiInput;
    }

    public void FocusWindow()
    {
        Node? parent = GetParent();
        if (parent != null)
        {
            int lastWindowIdx = -1;
            var siblings = new List<FloatingWindowPanel>();
            UiSidebar? sidebar = null;
            for (int i = 0; i < parent.GetChildCount(); i++)
            {
                Node child = parent.GetChild(i);
                if (child is FloatingWindowPanel win)
                {
                    siblings.Add(win);
                    lastWindowIdx = i;
                }
                else if (child is UiSidebar sb)
                {
                    sidebar = sb;
                }
            }

            if (lastWindowIdx >= 0 && GetIndex() != lastWindowIdx)
            {
                parent.MoveChild(this, lastWindowIdx);
            }

            foreach (FloatingWindowPanel win in siblings)
            {
                win.SetActiveState(win == this);
            }

            sidebar?.RefreshEntryStates();
        }
        else
        {
            SetActiveState(true);
        }
    }

    public void ClearActiveState() => SetActiveState(false);

    private void SetActiveState(bool active)
    {
        if (_isActive == active)
            return;
        _isActive = active;
        ExponentialTheme.ApplyPanelStyle(this, active: _isActive);
        QueueRedraw();
    }

    private void ApplyInitialPlacement()
    {
        Vector2 vpSize = GetViewportSizeSafe();
        float maxW = MathF.Max(_minWindowSize.X, vpSize.X - _initialMargin * 2.0f);
        float maxH = MathF.Max(_minWindowSize.Y, vpSize.Y - _initialMargin * 2.0f);

        float targetW = Math.Clamp(_initialWidth, _minWindowSize.X, maxW);
        float targetH = _initialHeight > 0.0f
            ? Math.Clamp(_initialHeight, _minWindowSize.Y, maxH)
            : Math.Clamp(MathF.Max(Size.Y, _minWindowSize.Y), _minWindowSize.Y, maxH);

        float targetX = ComputeInitialX(vpSize.X, targetW) + _cascadeOffset.X;
        float targetY = _initialMargin + _cascadeOffset.Y;
        targetX = Math.Clamp(targetX, 0.0f, MathF.Max(0.0f, vpSize.X - targetW));
        targetY = Math.Clamp(targetY, 0.0f, MathF.Max(0.0f, vpSize.Y - targetH));

        Position = new Vector2(targetX, targetY);
        Size = new Vector2(targetW, targetH);
        ClampToViewport();
    }

    private float ComputeInitialX(float vpW, float targetW)
    {
        float sidebarReserved = GetSidebarReservedWidth();
        float x = _dockPreset switch
        {
            DockPreset.TopLeft => _initialMargin,
            DockPreset.TopRight => vpW - sidebarReserved - _initialMargin - targetW,
            DockPreset.TopCenter => (vpW - sidebarReserved - targetW) * 0.5f,
            _ => _initialMargin
        };
        return Math.Clamp(x, 0.0f, MathF.Max(0.0f, vpW - targetW));
    }

    private void OnViewportSizeChanged()
    {
        if (!HasUserMoved && !HasUserResized && _hasInitialPlacement)
        {
            ApplyInitialPlacement();
        }
        else
        {
            ClampToViewport();
        }
    }

    private void OnMouseExited()
    {
        if (_activeResizeEdges == ResizeEdge.None && _hoveredResizeEdges != ResizeEdge.None)
        {
            _hoveredResizeEdges = ResizeEdge.None;
            MouseDefaultCursorShape = CursorShape.Arrow;
            QueueRedraw();
        }
    }

    private void OnDragHandleGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                if (mb.DoubleClick)
                {
                    FocusWindow();
                    WindowInteractionStarted?.Invoke();
                    ToggleVerticalMaximize();
                    AcceptEvent();
                    return;
                }

                FocusWindow();
                WindowInteractionStarted?.Invoke();
                _isDragging = true;
                _dragOffset = mb.GlobalPosition - GlobalPosition;
                AcceptEvent();
            }
            else if (_isDragging)
            {
                _isDragging = false;
                AcceptEvent();
            }
        }
        else if (@event is InputEventMouseMotion mm && _isDragging)
        {
            Vector2 vpSize = GetViewportSizeSafe();
            Vector2 nextPos = mm.GlobalPosition - _dragOffset;

            if (!Keybinds.IsPressed(KeyAction.BypassWindowSnap))
            {
                nextPos = SnapDragPosition(nextPos, vpSize);
            }

            float maxX = MathF.Max(0.0f, vpSize.X - Size.X);
            float maxY = MathF.Max(0.0f, vpSize.Y - Size.Y);
            nextPos.X = Math.Clamp(nextPos.X, 0.0f, maxX);
            nextPos.Y = Math.Clamp(nextPos.Y, 0.0f, maxY);

            GlobalPosition = nextPos;
            HasUserMoved = true;
            _isVerticallyMaximized = false;
            WindowMovedOrResized?.Invoke();
            AcceptEvent();
        }
    }

    private void ToggleVerticalMaximize()
    {
        Vector2 vpSize = GetViewportSizeSafe();
        float margin = ExponentialTheme.DefaultPanelMargin;

        if (!_isVerticallyMaximized)
        {
            _preMaxY = Position.Y;
            _preMaxHeight = Size.Y;
            float targetH = MathF.Max(_minWindowSize.Y, vpSize.Y - margin * 2.0f);
            Position = new Vector2(Position.X, Math.Clamp(margin, 0.0f, MathF.Max(0.0f, vpSize.Y - targetH)));
            Size = new Vector2(Size.X, targetH);
            _isVerticallyMaximized = true;
        }
        else
        {
            float targetH = Math.Clamp(_preMaxHeight, _minWindowSize.Y, MathF.Max(_minWindowSize.Y, vpSize.Y));
            Position = new Vector2(Position.X, Math.Clamp(_preMaxY, 0.0f, MathF.Max(0.0f, vpSize.Y - targetH)));
            Size = new Vector2(Size.X, targetH);
            _isVerticallyMaximized = false;
        }

        HasUserMoved = true;
        HasUserResized = true;
        ClampToViewport();
        WindowMovedOrResized?.Invoke();
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible || @event is not InputEventMouseButton mb || mb.ButtonIndex != MouseButton.Left || !mb.Pressed)
            return;

        Vector2 pt = mb.GlobalPosition;
        if (!GetGlobalRect().HasPoint(pt))
            return;

        Node? parent = GetParent();
        if (parent != null)
        {
            int myIndex = GetIndex();
            for (int i = 0; i < parent.GetChildCount(); i++)
            {
                Node child = parent.GetChild(i);
                if (child is UiSidebar sidebar && sidebar.Visible && sidebar.GetGlobalRect().HasPoint(pt))
                    return;

                if (i > myIndex && child is FloatingWindowPanel sibling && sibling.Visible && sibling.GetGlobalRect().HasPoint(pt))
                    return;
            }
        }

        FocusWindow();
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion mm)
        {
            if (_activeResizeEdges != ResizeEdge.None)
            {
                ApplyResizeDrag(mm.GlobalPosition);
                AcceptEvent();
                return;
            }

            ResizeEdge edges = HitTestResizeEdges(mm.Position);
            if (edges != _hoveredResizeEdges)
            {
                _hoveredResizeEdges = edges;
                MouseDefaultCursorShape = GetCursorForEdges(edges);
                QueueRedraw();
            }
        }
        else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                ResizeEdge edges = HitTestResizeEdges(mb.Position);
                if (edges != ResizeEdge.None)
                {
                    FocusWindow();
                    WindowInteractionStarted?.Invoke();
                    _activeResizeEdges = edges;
                    _resizeStartMouse = mb.GlobalPosition;
                    _resizeStartRect = new Rect2(Position, Size);
                    _isVerticallyMaximized = false;
                    MouseDefaultCursorShape = GetCursorForEdges(edges);
                    QueueRedraw();
                    AcceptEvent();
                }
            }
            else if (_activeResizeEdges != ResizeEdge.None)
            {
                _activeResizeEdges = ResizeEdge.None;
                _hoveredResizeEdges = HitTestResizeEdges(mb.Position);
                MouseDefaultCursorShape = GetCursorForEdges(_hoveredResizeEdges);
                QueueRedraw();
                AcceptEvent();
            }
        }
    }

    private void ApplyResizeDrag(Vector2 globalMousePos)
    {
        Vector2 delta = globalMousePos - _resizeStartMouse;
        Vector2 vpSize = GetViewportSizeSafe();

        float left = _resizeStartRect.Position.X;
        float top = _resizeStartRect.Position.Y;
        float right = _resizeStartRect.End.X;
        float bottom = _resizeStartRect.End.Y;

        bool snap = !Keybinds.IsPressed(KeyAction.BypassWindowSnap);
        float thresh = ExponentialTheme.WindowSnapThreshold;
        float margin = ExponentialTheme.DefaultPanelMargin;
        float gap = ExponentialTheme.WindowSnapGap;
        float sidebarReserved = GetSidebarReservedWidth();

        if ((_activeResizeEdges & ResizeEdge.Left) != 0)
        {
            float candidate = left + delta.X;
            if (snap)
            {
                candidate = SnapScalar(candidate, CollectLeftSnapTargets(margin, gap), thresh);
            }
            left = Math.Clamp(candidate, 0.0f, right - _minWindowSize.X);
        }

        if ((_activeResizeEdges & ResizeEdge.Right) != 0)
        {
            float candidate = right + delta.X;
            if (snap)
            {
                candidate = SnapScalar(candidate, CollectRightSnapTargets(vpSize.X, margin, gap, sidebarReserved), thresh);
            }
            right = Math.Clamp(candidate, left + _minWindowSize.X, vpSize.X);
        }

        if ((_activeResizeEdges & ResizeEdge.Top) != 0)
        {
            float candidate = top + delta.Y;
            if (snap)
            {
                candidate = SnapScalar(candidate, CollectTopSnapTargets(margin, gap), thresh);
            }
            top = Math.Clamp(candidate, 0.0f, bottom - _minWindowSize.Y);
        }

        if ((_activeResizeEdges & ResizeEdge.Bottom) != 0)
        {
            float candidate = bottom + delta.Y;
            if (snap)
            {
                candidate = SnapScalar(candidate, CollectBottomSnapTargets(vpSize.Y, margin, gap), thresh);
            }
            bottom = Math.Clamp(candidate, top + _minWindowSize.Y, vpSize.Y);
        }

        Position = new Vector2(left, top);
        Size = new Vector2(right - left, bottom - top);
        if ((_activeResizeEdges & (ResizeEdge.Left | ResizeEdge.Top)) != 0)
        {
            HasUserMoved = true;
        }
        HasUserResized = true;
        WindowMovedOrResized?.Invoke();
    }

    private Vector2 SnapDragPosition(Vector2 candidatePos, Vector2 vpSize)
    {
        float thresh = ExponentialTheme.WindowSnapThreshold;
        float margin = ExponentialTheme.DefaultPanelMargin;
        float gap = ExponentialTheme.WindowSnapGap;
        float sidebarReserved = GetSidebarReservedWidth();

        float left = candidatePos.X;
        float right = candidatePos.X + Size.X;
        float top = candidatePos.Y;
        float bottom = candidatePos.Y + Size.Y;

        float bestDx = float.MaxValue;
        foreach (float t in CollectLeftSnapTargets(margin, gap))
        {
            float d = t - left;
            if (MathF.Abs(d) <= thresh && MathF.Abs(d) < MathF.Abs(bestDx))
                bestDx = d;
        }
        foreach (float t in CollectRightSnapTargets(vpSize.X, margin, gap, sidebarReserved))
        {
            float d = t - right;
            if (MathF.Abs(d) <= thresh && MathF.Abs(d) < MathF.Abs(bestDx))
                bestDx = d;
        }
        if (MathF.Abs(bestDx) <= thresh)
        {
            candidatePos.X += bestDx;
        }

        float bestDy = float.MaxValue;
        foreach (float t in CollectTopSnapTargets(margin, gap))
        {
            float d = t - top;
            if (MathF.Abs(d) <= thresh && MathF.Abs(d) < MathF.Abs(bestDy))
                bestDy = d;
        }
        foreach (float t in CollectBottomSnapTargets(vpSize.Y, margin, gap))
        {
            float d = t - bottom;
            if (MathF.Abs(d) <= thresh && MathF.Abs(d) < MathF.Abs(bestDy))
                bestDy = d;
        }
        if (MathF.Abs(bestDy) <= thresh)
        {
            candidatePos.Y += bestDy;
        }

        return candidatePos;
    }

    private List<float> CollectLeftSnapTargets(float margin, float gap)
    {
        var targets = new List<float> { 0.0f, margin };
        foreach (FloatingWindowPanel sibling in GetVisibleSiblingWindows())
        {
            targets.Add(sibling.Position.X);
            targets.Add(sibling.Position.X + sibling.Size.X + gap);
        }
        return targets;
    }

    private List<float> CollectRightSnapTargets(float vpW, float margin, float gap, float sidebarReserved)
    {
        var targets = new List<float> { vpW, vpW - margin };
        if (sidebarReserved > 0.0f)
        {
            targets.Add(vpW - sidebarReserved);
            targets.Add(vpW - sidebarReserved - gap);
            targets.Add(vpW - sidebarReserved - margin);
        }
        foreach (FloatingWindowPanel sibling in GetVisibleSiblingWindows())
        {
            targets.Add(sibling.Position.X + sibling.Size.X);
            targets.Add(sibling.Position.X - gap);
        }
        return targets;
    }

    private List<float> CollectTopSnapTargets(float margin, float gap)
    {
        var targets = new List<float> { 0.0f, margin };
        foreach (FloatingWindowPanel sibling in GetVisibleSiblingWindows())
        {
            targets.Add(sibling.Position.Y);
            targets.Add(sibling.Position.Y + sibling.Size.Y + gap);
        }
        return targets;
    }

    private List<float> CollectBottomSnapTargets(float vpH, float margin, float gap)
    {
        var targets = new List<float> { vpH, vpH - margin };
        foreach (FloatingWindowPanel sibling in GetVisibleSiblingWindows())
        {
            targets.Add(sibling.Position.Y + sibling.Size.Y);
            targets.Add(sibling.Position.Y - gap);
        }
        return targets;
    }

    private static float SnapScalar(float value, List<float> targets, float threshold)
    {
        float best = value;
        float bestDist = threshold + 0.001f;
        for (int i = 0; i < targets.Count; i++)
        {
            float dist = MathF.Abs(targets[i] - value);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = targets[i];
            }
        }
        return best;
    }

    private List<FloatingWindowPanel> GetVisibleSiblingWindows()
    {
        var result = new List<FloatingWindowPanel>();
        Node? parent = GetParent();
        if (parent == null)
            return result;

        for (int i = 0; i < parent.GetChildCount(); i++)
        {
            if (parent.GetChild(i) is FloatingWindowPanel win && win != this && win.Visible)
            {
                result.Add(win);
            }
        }
        return result;
    }

    private float GetSidebarReservedWidth()
    {
        Node? parent = GetParent();
        if (parent == null)
            return 0.0f;

        for (int i = 0; i < parent.GetChildCount(); i++)
        {
            if (parent.GetChild(i) is UiSidebar sidebar && sidebar.Visible)
            {
                return sidebar.ActiveWidth;
            }
        }
        return 0.0f;
    }

    private Vector2 GetViewportSizeSafe() =>
        GetViewport()?.GetVisibleRect().Size ?? new Vector2(1280.0f, 720.0f);

    private ResizeEdge HitTestResizeEdges(Vector2 localPos)
    {
        float w = Size.X;
        float h = Size.Y;
        float border = ExponentialTheme.ResizeBorderThickness;
        float corner = ExponentialTheme.ResizeCornerSize;

        bool inLeftBand = localPos.X >= 0.0f && localPos.X <= border;
        bool inRightBand = localPos.X <= w && localPos.X >= w - border;
        bool inTopBand = localPos.Y >= 0.0f && localPos.Y <= border;
        bool inBottomBand = localPos.Y <= h && localPos.Y >= h - border;

        bool nearLeft = localPos.X >= 0.0f && localPos.X <= corner;
        bool nearRight = localPos.X <= w && localPos.X >= w - corner;
        bool nearTop = localPos.Y >= 0.0f && localPos.Y <= corner;
        bool nearBottom = localPos.Y <= h && localPos.Y >= h - corner;

        ResizeEdge edges = ResizeEdge.None;
        if (inLeftBand || (nearLeft && (inTopBand || inBottomBand)))
            edges |= ResizeEdge.Left;
        if (inRightBand || (nearRight && (inTopBand || inBottomBand)))
            edges |= ResizeEdge.Right;
        if (inTopBand || (nearTop && (inLeftBand || inRightBand)))
            edges |= ResizeEdge.Top;
        if (inBottomBand || (nearBottom && (inLeftBand || inRightBand)))
            edges |= ResizeEdge.Bottom;

        return edges;
    }

    private static CursorShape GetCursorForEdges(ResizeEdge edges) => edges switch
    {
        ResizeEdge.Left or ResizeEdge.Right => CursorShape.Hsize,
        ResizeEdge.Top or ResizeEdge.Bottom => CursorShape.Vsize,
        ResizeEdge.Left | ResizeEdge.Top or ResizeEdge.Right | ResizeEdge.Bottom => CursorShape.Fdiagsize,
        ResizeEdge.Right | ResizeEdge.Top or ResizeEdge.Left | ResizeEdge.Bottom => CursorShape.Bdiagsize,
        _ => CursorShape.Arrow
    };

    public override void _Draw()
    {
        float w = Size.X;
        float h = Size.Y;
        ResizeEdge shown = _activeResizeEdges | _hoveredResizeEdges;

        // Subtle 3-line diagonal grip in bottom-right corner
        bool brHighlight = (shown & (ResizeEdge.Right | ResizeEdge.Bottom)) == (ResizeEdge.Right | ResizeEdge.Bottom);
        Color gripColor = brHighlight ? ExponentialTheme.ResizeGripHoverColor : ExponentialTheme.ResizeGripColor;
        for (int i = 0; i < 3; i++)
        {
            float inset = 3.0f + i * 3.5f;
            DrawLine(new Vector2(w - inset, h - 2.0f), new Vector2(w - 2.0f, h - inset), gripColor, 1.0f, true);
        }

        // Crisp 2px highlight along hovered or active resize edges
        if (shown != ResizeEdge.None)
        {
            Color hl = ExponentialTheme.PanelBorderResizeHighlight;
            if ((shown & ResizeEdge.Left) != 0)
                DrawLine(new Vector2(1.0f, 0.0f), new Vector2(1.0f, h), hl, 2.0f);
            if ((shown & ResizeEdge.Right) != 0)
                DrawLine(new Vector2(w - 1.0f, 0.0f), new Vector2(w - 1.0f, h), hl, 2.0f);
            if ((shown & ResizeEdge.Top) != 0)
                DrawLine(new Vector2(0.0f, 1.0f), new Vector2(w, 1.0f), hl, 2.0f);
            if ((shown & ResizeEdge.Bottom) != 0)
                DrawLine(new Vector2(0.0f, h - 1.0f), new Vector2(w, h - 1.0f), hl, 2.0f);
        }
    }
}
