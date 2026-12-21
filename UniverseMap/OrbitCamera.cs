using Godot;

namespace StellarEvolution.UniverseMap;

/// <summary>
/// Orbit and free-look camera with full 3D movement (panning/translating the target),
/// mouse-drag orbiting, keyboard navigation, and smooth distance zooming.
/// </summary>
public partial class OrbitCamera : Camera3D
{
    [ExportGroup("Rotation")]
    [Export] public float RotationSpeed { get; set; } = 2.0f;
    [Export] public float MouseSensitivity { get; set; } = 0.005f;
    [Export] public float MaxPitchDegrees { get; set; } = 89.0f;
    [Export] public float FocusTurnSpeed { get; set; } = 7.0f;

    [ExportGroup("Movement")]
    [Export] public Vector3 TargetPosition { get; set; } = Vector3.Zero;
    [Export] public float MoveSpeed { get; set; } = 5.0f;
    [Export] public float FastMoveMultiplier { get; set; } = 3.0f;
    [Export] public float SlowMoveMultiplier { get; set; } = 0.3f;
    [Export] public float FocusMoveSpeed { get; set; } = 4.5f;
    [Export] public float SelectedMoveMultiplier { get; set; } = 0.06f;
    [Export] public float FocusDistanceMultiplier { get; set; } = 5.0f;
    [Export] public float MinFocusDistance { get; set; } = 0.05f;

    [ExportGroup("Scroll")]
    [Export] public float ScrollSpeed { get; set; } = 0.6f;
    [Export] public float TrackpadScrollSensitivity { get; set; } = 0.35f;
    [Export] public float PinchZoomSensitivity { get; set; } = 4.0f;
    [Export] public float ScrollDamping { get; set; } = 12.0f;
    [Export] public float TargetZoomRate { get; set; } = 0.35f;
    [Export] public float MinTargetZoomDistance { get; set; } = 0.0f;
    [Export] public float MaxTargetZoomDistance { get; set; } = 4.0f;
    [Export] public bool InvertScroll { get; set; } = false;

    [ExportGroup("References")]
    [Export] private Control? _viewportControl;

    private const float DefaultNearClip = 0.005f;
    private const float MinDynamicNearClip = 0.002f;

    private float _yaw;
    private float _pitch;
    private bool _hasTarget = false;
    private bool _allowTargetZoom = false;
    private Vector3 _targetWorldPosition = Vector3.Zero;
    private float _activeTargetMinZoomDistance = 0.0f;
    private Vector3 _targetRadialDir = Vector3.Back;
    private float _targetDistance = 0.0f;
    private bool _isFocusingTarget = false;
    private float _targetYaw;
    private float _targetPitch;
    private bool _isMovingToTarget = false;
    private Vector3 _targetCameraPosition;
    private bool _isSlowMovementMode = false;

    private bool _isMiddleMouseDown = false;
    private bool _isLeftMouseDown = false;
    private bool _isLeftDragging = false;
    private Vector2 _mouseDownPos = Vector2.Zero;
    private const float DragThreshold = 5.0f;
    private float _scrollVelocity = 0.0f;
    private float _targetZoomLogVelocity = 0.0f;

    public bool HasTarget => _hasTarget;
    public float Yaw => _yaw;
    public float Pitch => _pitch;
    public bool IsSlowMovementMode => _isSlowMovementMode;

    public override void _Ready()
    {
        _viewportControl?.GrabFocus();
        Near = Mathf.Min(Near, DefaultNearClip);

        if (UniverseMapState.HasSavedClusterState)
        {
            Transform = UniverseMapState.SavedCameraTransform;
            _yaw = UniverseMapState.SavedCameraYaw;
            _pitch = UniverseMapState.SavedCameraPitch;
            _isSlowMovementMode = UniverseMapState.SavedCameraSlowMode;
            ApplyRotation();
            return;
        }

        Vector3 euler = Transform.Basis.GetEuler(EulerOrder.Yxz);
        float maxPitch = Mathf.DegToRad(Mathf.Clamp(MaxPitchDegrees, 1.0f, 89.9f));
        _pitch = Mathf.Clamp(euler.X, -maxPitch, maxPitch);
        _yaw = euler.Y;
        ApplyRotation();
    }

    public void FocusOn(
        Vector3 targetWorldPosition,
        float targetWorldRadius = 0.0f,
        float? distanceMultiplierOverride = null,
        float? minDistanceOverride = null,
        float? minZoomDistanceOverride = null,
        bool allowTargetZoom = true)
    {
        SetTarget(targetWorldPosition, minZoomDistanceOverride, allowTargetZoom);

        Vector3 toTarget = targetWorldPosition - GlobalPosition;
        Vector3 dir = toTarget.LengthSquared() >= 1e-8f
            ? toTarget.Normalized()
            : -GlobalTransform.Basis.Z.Normalized();

        AimAtCurrentTarget();

        float distMult = distanceMultiplierOverride ?? FocusDistanceMultiplier;
        float minDist = minDistanceOverride ?? MinFocusDistance;
        float standoff = Mathf.Max(minDist, targetWorldRadius * distMult);
        Vector3 desiredWorldPos = targetWorldPosition - dir * standoff;
        _targetCameraPosition = WorldToParentLocal(desiredWorldPos);
        _isMovingToTarget = true;
        _isSlowMovementMode = true;
        _isLeftMouseDown = false;
        _isLeftDragging = false;
        _scrollVelocity = 0.0f;
        _targetZoomLogVelocity = 0.0f;
    }

    public void SetTarget(
        Vector3 targetWorldPosition,
        float? minZoomDistanceOverride = null,
        bool allowTargetZoom = true)
    {
        _hasTarget = true;
        _allowTargetZoom = allowTargetZoom;
        _targetWorldPosition = targetWorldPosition;
        TargetPosition = targetWorldPosition;
        _activeTargetMinZoomDistance = Mathf.Max(0.0f, minZoomDistanceOverride ?? MinTargetZoomDistance);
        if (!allowTargetZoom)
        {
            _targetZoomLogVelocity = 0.0f;
        }

        Vector3 offset = Position - WorldToParentLocal(targetWorldPosition);
        float len = offset.Length();
        if (len >= 1e-6f)
        {
            _targetRadialDir = offset / len;
            _targetDistance = len;
        }
        else
        {
            _targetRadialDir = Transform.Basis.Z.Normalized();
            _targetDistance = 0.0f;
        }
    }

    public void ClearTarget()
    {
        _hasTarget = false;
        _allowTargetZoom = false;
        _isFocusingTarget = false;
        _isMovingToTarget = false;
        _isSlowMovementMode = false;
        _targetZoomLogVelocity = 0.0f;
        Near = DefaultNearClip;
    }

    public void SetSlowMovementMode(bool enabled)
    {
        _isSlowMovementMode = enabled;
    }

    private Vector3 WorldToParentLocal(Vector3 worldPos) =>
        GetParent() is Node3D parent3D ? parent3D.ToLocal(worldPos) : worldPos;

    private void AimAtCurrentTarget()
    {
        Vector3 toTarget = _targetWorldPosition - GlobalPosition;
        Vector3 dir;
        if (toTarget.LengthSquared() >= 1e-10f)
        {
            dir = toTarget.Normalized();
        }
        else
        {
            Vector3 worldBack = GetParent() is Node3D parent3D
                ? (parent3D.GlobalTransform.Basis * _targetRadialDir).Normalized()
                : _targetRadialDir;
            dir = worldBack.LengthSquared() >= 1e-8f ? -worldBack : -GlobalTransform.Basis.Z.Normalized();
        }

        float maxPitch = Mathf.DegToRad(Mathf.Clamp(MaxPitchDegrees, 1.0f, 89.9f));
        _targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
        _targetPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.Y, -1.0f, 1.0f)), -maxPitch, maxPitch);
        _isFocusingTarget = true;
    }

    public override void _Process(double delta)
    {
        float deltaFloat = (float)delta;

        if (_isFocusingTarget)
        {
            float t = 1.0f - Mathf.Exp(-Mathf.Max(FocusTurnSpeed, 0.01f) * deltaFloat);
            float yawDelta = Mathf.Wrap(_targetYaw - _yaw, -Mathf.Pi, Mathf.Pi);
            float pitchDelta = _targetPitch - _pitch;

            if (Mathf.Abs(yawDelta) < 0.0005f && Mathf.Abs(pitchDelta) < 0.0005f)
            {
                _yaw = Mathf.Wrap(_targetYaw, -Mathf.Pi, Mathf.Pi);
                _pitch = _targetPitch;
                _isFocusingTarget = false;
            }
            else
            {
                _yaw = Mathf.Wrap(_yaw + yawDelta * t, -Mathf.Pi, Mathf.Pi);
                _pitch += pitchDelta * t;
            }

            ApplyRotation();
        }

        if (_isMovingToTarget)
        {
            Vector3 posDelta = _targetCameraPosition - Position;
            if (posDelta.LengthSquared() < 1e-6f)
            {
                Position = _targetCameraPosition;
                _isMovingToTarget = false;
            }
            else
            {
                float moveT = 1.0f - Mathf.Exp(-Mathf.Max(FocusMoveSpeed, 0.01f) * deltaFloat);
                Position += posDelta * moveT;
            }
        }

        Vector3 forward = -GlobalTransform.Basis.Z.Normalized();

        if (_hasTarget)
        {
            Vector3 targetLocalPos = WorldToParentLocal(_targetWorldPosition);
            Vector3 offset = Position - targetLocalPos;
            float offsetLen = offset.Length();
            if (offsetLen >= 1e-5f)
            {
                _targetRadialDir = offset / offsetLen;
                _targetDistance = offsetLen;
            }

            if (_allowTargetZoom && Mathf.Abs(_targetZoomLogVelocity) > 1e-5f)
            {
                float logStep = Mathf.Clamp(
                    _targetZoomLogVelocity * (1.0f - Mathf.Exp(-Mathf.Max(ScrollDamping, 0.01f) * deltaFloat)),
                    -2.0f,
                    2.0f
                );
                _targetZoomLogVelocity -= logStep;

                float minDist = Mathf.Max(0.0f, _activeTargetMinZoomDistance);
                float maxDist = Mathf.Max(MaxTargetZoomDistance, minDist + 0.01f);
                if (minDist <= 0.0f)
                {
                    if (logStep >= 0.0f)
                    {
                        _targetDistance *= Mathf.Exp(-logStep);
                        if (_targetDistance < 1e-7f)
                        {
                            _targetDistance = 0.0f;
                            _targetZoomLogVelocity = 0.0f;
                        }
                    }
                    else
                    {
                        _targetDistance = Mathf.Min(maxDist, Mathf.Max(_targetDistance, 1e-5f) * Mathf.Exp(-logStep));
                        if (_targetDistance >= maxDist)
                        {
                            _targetZoomLogVelocity = 0.0f;
                        }
                    }
                }
                else
                {
                    float excess = _targetDistance - minDist;
                    if (logStep >= 0.0f)
                    {
                        // Zooming in: smooth exponential decay toward asymptote
                        _targetDistance = minDist + Mathf.Max(0.0f, excess) * Mathf.Exp(-logStep);
                        if (_targetDistance <= minDist * 1.001f)
                        {
                            _targetZoomLogVelocity = 0.0f;
                        }
                    }
                    else
                    {
                        // Zooming out: exponential growth away from asymptote (with minimum kick so it never stalls)
                        float effectiveExcess = Mathf.Max(excess, minDist * 0.25f);
                        _targetDistance = Mathf.Min(maxDist, minDist + effectiveExcess * Mathf.Exp(-logStep));
                        if (_targetDistance >= maxDist)
                        {
                            _targetZoomLogVelocity = 0.0f;
                        }
                    }
                }

                Position = targetLocalPos + _targetRadialDir * _targetDistance;
            }
            else
            {
                _targetZoomLogVelocity = 0.0f;
            }
            _scrollVelocity = 0.0f;

            float effectiveDist = Mathf.Max(_targetDistance, offsetLen);
            Near = Mathf.Clamp(effectiveDist * 0.1f, MinDynamicNearClip, DefaultNearClip);
        }
        else
        {
            _scrollVelocity = 0.0f;
        }

        if (_viewportControl != null && !_viewportControl.HasFocus())
            return;

        // Determine movement speed modifiers
        float currentSpeed = MoveSpeed * GetSpeedMultiplier();

        // Camera basis vectors for view-relative movement
        Vector3 right = GlobalTransform.Basis.X.Normalized();
        Vector3 up = Vector3.Up;

        Vector3 moveInput = Vector3.Zero;

        // Forward / Backward
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))
            moveInput += forward;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))
            moveInput -= forward;

        // Strafe Left / Right
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right))
            moveInput += right;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left))
            moveInput -= right;

        // Elevation Up / Down
        if (Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Space))
            moveInput += up;
        if (Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.C))
            moveInput -= up;

        if (moveInput.LengthSquared() > 0.0001f)
        {
            _isMovingToTarget = false;
            _targetZoomLogVelocity = 0.0f;
            Position += moveInput.Normalized() * currentSpeed * deltaFloat;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton)
        {
            // Focus viewport on click
            if (mouseButton.Pressed && _viewportControl != null && !_viewportControl.HasFocus())
            {
                _viewportControl.GrabFocus();
            }

            // Track mouse buttons for dragging and mouse-wheel scroll
            if (mouseButton.ButtonIndex == MouseButton.WheelUp && mouseButton.Pressed)
            {
                float factor = mouseButton.Factor > 0.0f ? mouseButton.Factor : 1.0f;
                AddScrollDelta(ScrollSpeed * factor);
            }
            else if (mouseButton.ButtonIndex == MouseButton.WheelDown && mouseButton.Pressed)
            {
                float factor = mouseButton.Factor > 0.0f ? mouseButton.Factor : 1.0f;
                AddScrollDelta(-ScrollSpeed * factor);
            }
            else if (mouseButton.ButtonIndex == MouseButton.Middle)
            {
                _isMiddleMouseDown = mouseButton.Pressed;
            }
            else if (mouseButton.ButtonIndex == MouseButton.Left)
            {
                _isLeftMouseDown = mouseButton.Pressed;
                _isLeftDragging = false;
                if (mouseButton.Pressed)
                {
                    _mouseDownPos = mouseButton.Position;
                }
            }
        }
        else if (@event is InputEventMouseMotion mouseMotion)
        {
            if (_isLeftMouseDown && !Input.IsMouseButtonPressed(MouseButton.Left))
            {
                _isLeftMouseDown = false;
                _isLeftDragging = false;
            }
            if (_isMiddleMouseDown && !Input.IsMouseButtonPressed(MouseButton.Middle))
            {
                _isMiddleMouseDown = false;
            }

            if (_isLeftMouseDown && !_isLeftDragging &&
                mouseMotion.Position.DistanceTo(_mouseDownPos) > DragThreshold)
            {
                _isLeftDragging = true;
            }

            // Orbit rotation via Middle Mouse drag or Left Mouse drag
            bool isRotating = _isMiddleMouseDown || _isLeftDragging;

            if (isRotating)
            {
                _isFocusingTarget = false;
                _isMovingToTarget = false;
                _targetZoomLogVelocity = 0.0f;
                float maxPitch = Mathf.DegToRad(Mathf.Clamp(MaxPitchDegrees, 1.0f, 89.9f));
                _yaw = Mathf.Wrap(_yaw + mouseMotion.Relative.X * MouseSensitivity, -Mathf.Pi, Mathf.Pi);
                _pitch = Mathf.Clamp(_pitch + mouseMotion.Relative.Y * MouseSensitivity, -maxPitch, maxPitch);
                ApplyRotation();
            }
        }
        else if (@event is InputEventPanGesture panGesture)
        {
            if (Mathf.Abs(panGesture.Delta.Y) > 0.0001f)
            {
                AddScrollDelta(-panGesture.Delta.Y * TrackpadScrollSensitivity);
            }
        }
        else if (@event is InputEventMagnifyGesture magnifyGesture)
        {
            float zoomDelta = magnifyGesture.Factor - 1.0f;
            if (Mathf.Abs(zoomDelta) > 0.0001f)
            {
                AddScrollDelta(zoomDelta * PinchZoomSensitivity);
            }
        }
    }

    private float GetSpeedMultiplier()
    {
        float modeMult = _isSlowMovementMode ? SelectedMoveMultiplier : 1.0f;
        if (Input.IsKeyPressed(Key.Shift))
            return modeMult * FastMoveMultiplier;
        if (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt))
            return modeMult * SlowMoveMultiplier;
        return modeMult;
    }

    private float GetZoomModifierMultiplier()
    {
        if (Input.IsKeyPressed(Key.Shift))
            return FastMoveMultiplier;
        if (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt))
            return SlowMoveMultiplier;
        return 1.0f;
    }

    private void AddScrollDelta(float amount)
    {
        if (!_hasTarget || !_allowTargetZoom)
            return;

        float sign = InvertScroll ? -1.0f : 1.0f;
        float signedAmount = amount * sign;
        float minDist = Mathf.Max(0.0f, _activeTargetMinZoomDistance);
        float maxDist = Mathf.Max(MaxTargetZoomDistance, minDist + 0.01f);
        if (signedAmount < 0.0f && _targetDistance >= maxDist)
        {
            _targetZoomLogVelocity = 0.0f;
            return;
        }

        _isMovingToTarget = false;
        AimAtCurrentTarget();
        _scrollVelocity = 0.0f;
        _targetZoomLogVelocity += signedAmount * TargetZoomRate * GetZoomModifierMultiplier();
    }

    private void ApplyRotation()
    {
        // YXZ order applies world-up yaw first, then local-right pitch, keeping roll strictly zero.
        Transform3D transform = Transform;
        transform.Basis = Basis.FromEuler(new Vector3(_pitch, _yaw, 0.0f), EulerOrder.Yxz);
        Transform = transform;
    }
}
