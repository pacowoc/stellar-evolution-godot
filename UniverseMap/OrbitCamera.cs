using Godot;

namespace StellarEvolution.UniverseMap;

/// <summary>
/// Orbit and free-look camera with full 3D movement (panning/translating the target),
/// mouse-drag orbiting, keyboard navigation, and smooth distance zooming.
/// </summary>
public partial class OrbitCamera : Camera3D
{
    [ExportGroup("Orbit")]
    [Export] public float OrbitDistance { get; set; } = 4.0f;
    [Export] public float MinOrbitDistance { get; set; } = 0.1f;
    [Export] public float MaxOrbitDistance { get; set; } = 100.0f;
    [Export] public float RotationSpeed { get; set; } = 2.0f;
    [Export] public float MouseSensitivity { get; set; } = 0.005f;

    [ExportGroup("Movement")]
    [Export] public Vector3 TargetPosition { get; set; } = Vector3.Zero;
    [Export] public float MoveSpeed { get; set; } = 5.0f;
    [Export] public float FastMoveMultiplier { get; set; } = 3.0f;
    [Export] public float SlowMoveMultiplier { get; set; } = 0.3f;

    [ExportGroup("References")]
    [Export] private Control? _viewportControl;

    private float _yaw = 0.0f;
    private float _pitch = 0.0f;

    private bool _isMiddleMouseDown = false;
    private bool _isRightMouseDown = false;
    private Vector2 _rightMouseDownPos = Vector2.Zero;
    private const float DragThreshold = 5.0f;

    public override void _Ready()
    {
        _viewportControl?.GrabFocus();
        UpdateCamera();
    }

    public override void _Process(double delta)
    {
        if (_viewportControl != null && !_viewportControl.HasFocus())
            return;

        float deltaFloat = (float)delta;

        // Determine movement speed modifiers
        float currentSpeed = MoveSpeed;
        if (Input.IsKeyPressed(Key.Shift))
            currentSpeed *= FastMoveMultiplier;
        else if (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt))
            currentSpeed *= SlowMoveMultiplier;

        // Camera basis vectors for view-relative movement
        Vector3 forward = -GlobalTransform.Basis.Z.Normalized();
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
            TargetPosition += moveInput.Normalized() * currentSpeed * deltaFloat;
            UpdateCamera();
        }

        // Reset target to origin
        if (Input.IsKeyPressed(Key.R) || Input.IsKeyPressed(Key.Home))
        {
            TargetPosition = Vector3.Zero;
            UpdateCamera();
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

            // Zoom in / out
            if (mouseButton.ButtonIndex == MouseButton.WheelUp && mouseButton.Pressed)
            {
                OrbitDistance = Mathf.Clamp(OrbitDistance * 0.9f, MinOrbitDistance, MaxOrbitDistance);
                UpdateCamera();
            }
            else if (mouseButton.ButtonIndex == MouseButton.WheelDown && mouseButton.Pressed)
            {
                OrbitDistance = Mathf.Clamp(OrbitDistance * 1.1f, MinOrbitDistance, MaxOrbitDistance);
                UpdateCamera();
            }

            // Track mouse buttons for dragging
            if (mouseButton.ButtonIndex == MouseButton.Middle)
            {
                _isMiddleMouseDown = mouseButton.Pressed;
            }
            else if (mouseButton.ButtonIndex == MouseButton.Right)
            {
                _isRightMouseDown = mouseButton.Pressed;
                if (mouseButton.Pressed)
                {
                    _rightMouseDownPos = mouseButton.Position;
                }
            }
        }
        else if (@event is InputEventMouseMotion mouseMotion)
        {
            // Orbit rotation via Middle Mouse drag or Right Mouse drag
            bool isRotating = _isMiddleMouseDown ||
                              (_isRightMouseDown && mouseMotion.Position.DistanceTo(_rightMouseDownPos) > DragThreshold);

            if (isRotating)
            {
                // Shift + Middle Mouse pans the target directly
                if (_isMiddleMouseDown && Input.IsKeyPressed(Key.Shift))
                {
                    Vector3 right = GlobalTransform.Basis.X.Normalized();
                    Vector3 up = GlobalTransform.Basis.Y.Normalized();
                    float panFactor = OrbitDistance * 0.002f;

                    TargetPosition += (-right * mouseMotion.Relative.X + up * mouseMotion.Relative.Y) * panFactor;
                }
                else
                {
                    _yaw -= mouseMotion.Relative.X * MouseSensitivity;
                    _pitch -= mouseMotion.Relative.Y * MouseSensitivity;

                    _pitch = Mathf.Clamp(
                        _pitch,
                        -Mathf.Pi / 2.0f + 0.01f,
                        Mathf.Pi / 2.0f - 0.01f
                    );
                }

                UpdateCamera();
            }
        }
    }

    public void UpdateCamera()
    {
        Vector3 orbitOffset = new(
            Mathf.Cos(_pitch) * Mathf.Sin(_yaw),
            Mathf.Sin(_pitch),
            Mathf.Cos(_pitch) * Mathf.Cos(_yaw)
        );

        Position = TargetPosition + orbitOffset * OrbitDistance;
        GlobalPosition = Position;

        LookAt(TargetPosition, Vector3.Up);
    }
}
