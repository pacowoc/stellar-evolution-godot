using Godot;

namespace StellarEvolution.UniverseMap;

public partial class OrbitCamera : Camera3D
{
	[Export] public float OrbitDistance { get; set; } = 1.5f;
	[Export] public float RotationSpeed { get; set; } = 1.5f;

	[Export] private Control _viewportControl = null!;

	private float _yaw = 0.0f;
	private float _pitch = 0.0f;


	public override void _Ready()
	{
		UpdateCamera();
	}


	public override void _Process(double delta)
	{
		if(!_viewportControl.HasFocus()) return;

		Vector2 rotationInput = Vector2.Zero;

		if (Input.IsKeyPressed(Key.A))
			rotationInput.X -= 1.0f;

		if (Input.IsKeyPressed(Key.D))
			rotationInput.X += 1.0f;

		if (Input.IsKeyPressed(Key.W))
			rotationInput.Y += 1.0f;

		if (Input.IsKeyPressed(Key.S))
			rotationInput.Y -= 1.0f;

		float deltaFloat = (float)delta;

		_yaw +=
			rotationInput.X *
			RotationSpeed *
			deltaFloat;

		_pitch +=
			rotationInput.Y *
			RotationSpeed *
			deltaFloat;

		_pitch = Mathf.Clamp(
			_pitch,
			-Mathf.Pi / 2.0f + 0.01f,
			Mathf.Pi / 2.0f - 0.01f
		);

		UpdateCamera();
	}


	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton mouseEvent)
		{
			if ( mouseEvent.ButtonIndex == MouseButton.WheelUp )
			{
				OrbitDistance -= 0.1f;
				if (OrbitDistance < 0.1f) OrbitDistance = 0.1f;
			}
			else if ( mouseEvent.ButtonIndex == MouseButton.WheelDown )
			{
				OrbitDistance += 0.1f;
			}
		}
	}


	private void UpdateCamera()
	{
		Position = new Vector3(
			Mathf.Cos(_pitch) *
			Mathf.Sin(_yaw),

			Mathf.Sin(_pitch),

			Mathf.Cos(_pitch) *
			Mathf.Cos(_yaw)
		) * OrbitDistance;

		GlobalPosition = Position;

		LookAt(
			Vector3.Zero,
			Vector3.Up
		);
	}
}
