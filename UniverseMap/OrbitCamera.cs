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
    [Export] public bool InvertScroll { get; set; } = false;

    [ExportGroup("References")]
    [Export] private Control? _viewportControl;

    private float _yaw;
    private float _pitch;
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

    public override void _Ready()
    {
        _viewportControl?.GrabFocus();
        Near = Mathf.Min(Near, 0.005f);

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
        float? minDistanceOverride = null)
    {
        Vector3 toTarget = targetWorldPosition - GlobalPosition;
        Vector3 dir = toTarget.LengthSquared() >= 1e-8f
            ? toTarget.Normalized()
            : -GlobalTransform.Basis.Z.Normalized();

        float maxPitch = Mathf.DegToRad(Mathf.Clamp(MaxPitchDegrees, 1.0f, 89.9f));
        _targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
        _targetPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.Y, -1.0f, 1.0f)), -maxPitch, maxPitch);
        _isFocusingTarget = true;

        float distMult = distanceMultiplierOverride ?? FocusDistanceMultiplier;
        float minDist = minDistanceOverride ?? MinFocusDistance;
        float standoff = Mathf.Max(minDist, targetWorldRadius * distMult);
        Vector3 desiredWorldPos = targetWorldPosition - dir * standoff;
        _targetCameraPosition = GetParent() is Node3D parent3D
            ? parent3D.ToLocal(desiredWorldPos)
            : desiredWorldPos;
        _isMovingToTarget = true;
        _isSlowMovementMode = true;
        _isLeftMouseDown = false;
        _isLeftDragging = false;
        _scrollVelocity = 0.0f;
    }

    public void SetSlowMovementMode(bool enabled)
    {
        _isSlowMovementMode = enabled;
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

        if (Mathf.Abs(_scrollVelocity) > 0.0001f)
        {
            float step = _scrollVelocity * (1.0f - Mathf.Exp(-Mathf.Max(ScrollDamping, 0.01f) * deltaFloat));
            Position += forward * step;
            _scrollVelocity -= step;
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

    private void AddScrollDelta(float amount)
    {
        _isMovingToTarget = false;
        float sign = InvertScroll ? -1.0f : 1.0f;
        _scrollVelocity += amount * sign * GetSpeedMultiplier();
    }

    private void ApplyRotation()
    {
        // YXZ order applies world-up yaw first, then local-right pitch, keeping roll strictly zero.
        Transform3D transform = Transform;
        transform.Basis = Basis.FromEuler(new Vector3(_pitch, _yaw, 0.0f), EulerOrder.Yxz);
        Transform = transform;
    }
}
