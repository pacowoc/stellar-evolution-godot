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

    [ExportGroup("Movement")]
    [Export] public Vector3 TargetPosition { get; set; } = Vector3.Zero;
    [Export] public float MoveSpeed { get; set; } = 5.0f;
    [Export] public float FastMoveMultiplier { get; set; } = 3.0f;
    [Export] public float SlowMoveMultiplier { get; set; } = 0.3f;

    [ExportGroup("References")]
    [Export] private Control? _viewportControl;

    private bool _isMiddleMouseDown = false;
    private bool _isLeftMouseDown = false;
    private Vector2 _mouseDownPos = Vector2.Zero;
    private const float DragThreshold = 5.0f;

    public override void _Ready()
    {
        _viewportControl?.GrabFocus();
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

            // Track mouse buttons for dragging
            if (mouseButton.ButtonIndex == MouseButton.Middle)
            {
                _isMiddleMouseDown = mouseButton.Pressed;
            }
            else if (mouseButton.ButtonIndex == MouseButton.Left)
            {
                _isLeftMouseDown = mouseButton.Pressed;
                if (mouseButton.Pressed)
                {
                    _mouseDownPos = mouseButton.Position;
                }
            }
        }
        else if (@event is InputEventMouseMotion mouseMotion)
        {
            // Orbit rotation via Middle Mouse drag or Right Mouse drag
            bool isRotating = _isMiddleMouseDown ||
                              (_isLeftMouseDown && mouseMotion.Position.DistanceTo(_mouseDownPos) > DragThreshold);

            if (isRotating)
            {
                RotateY(mouseMotion.Relative.X * MouseSensitivity);
                RotateX(mouseMotion.Relative.Y * MouseSensitivity);
            }
        }
    }
}
