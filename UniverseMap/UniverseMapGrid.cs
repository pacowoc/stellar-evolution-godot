using Godot;

namespace StellarEvolution.UniverseMap;

public partial class UniverseMapGrid : MeshInstance3D
{
	[Export] public int GridSize { get; set; } = 3;
	[Export] public float CellSize { get; set; } = 1.0f;
	[Export] public float Offset { get; set; } = 0.0f;
	[Export] public Color LineColor { get; set; } = new Color(0.4f, 0.4f, 0.4f, 0.05f);
	[Export] public MeshInstance3D? Highlight { get; set; }

	[Export] public UniverseMapState _universeMapState = null!;
	[Export] private Control _viewportControl = null!;

	private Vector3I? _currentCell;


	public override void _Ready()
	{
		_universeMapState = GetParent().GetNode<UniverseMapState>("UniverseMapState");

		GenerateGrid();
	}

	public override void _Process(double delta)
	{
		UpdateHighlight();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_universeMapState == null) return;
		if (!_viewportControl.HasFocus()) return;

		if (@event is InputEventMouseButton mouseButton)
		{
			if (
				mouseButton.Pressed &&
				mouseButton.ButtonIndex == MouseButton.Left &&
				_currentCell.HasValue
			)
			{
				Vector3I origin =
					_universeMapState.CoordLayers[^1];

				_universeMapState.SetOrigin(
					origin + _currentCell.Value
				);
			}
		}

		if (@event is InputEventKey keyEvent)
		{
			if (keyEvent.Pressed && !keyEvent.Echo)
			{
				if (keyEvent.Keycode == Key.Q)
					_universeMapState.GoToPreviousLayer();

				else if (keyEvent.Keycode == Key.E)
					_universeMapState.GoToNextLayer();
			}
		}
	}


	private void UpdateHighlight()
	{
		if (_universeMapState == null || Highlight == null)
			return;

		Camera3D? camera = GetViewport().GetCamera3D();

		if (camera == null)
			return;

		Vector2 mousePos = GetViewport().GetMousePosition();

		Vector3 from = camera.ProjectRayOrigin(mousePos);
		Vector3 direction = camera.ProjectRayNormal(mousePos);

		Vector3I? hit = GetCellFromRay(from, direction);

		if (
			hit == null ||
			_universeMapState.CoordLayers.Count >
			_universeMapState.MaximumLayer
		)
		{
			Highlight.Visible = false;
			_currentCell = null;
			return;
		}

		Vector3I cell = hit.Value;

		if (_currentCell != cell)
		{
			_currentCell = cell;

			Vector3 origin = CellToOrigin(cell);

			Highlight.GlobalPosition = origin;
			Highlight.Visible = true;
		}
	}


	private Vector3I? GetCellFromRay(Vector3 from, Vector3 direction)
	{
		float totalSize = GridSize * CellSize;

		float start = -totalSize / 2.0f + Offset;
		float end = start + totalSize;

		float bestT = float.PositiveInfinity;

		bool success = false;
		Vector3 bestPoint = default;

		Plane[] planes =
		{
			new(Vector3.Up, start),
			new(Vector3.Down, -end),
			new(Vector3.Right, start),
			new(Vector3.Left, -end),
			new(Vector3.Forward, start),
			new(Vector3.Back, -end)
		};

		foreach (Plane plane in planes)
		{
			float denominator = direction.Dot(plane.Normal);

			if (Mathf.Abs(denominator) < 0.0001f)
				continue;

			float t =
				-(from.Dot(plane.Normal) + plane.D) /
				denominator;

			if (t < 0.0f || t > bestT)
				continue;

			Vector3 hitPoint = from + direction * t;

			if (
				hitPoint.X >= start - 0.01f &&
				hitPoint.X <= end + 0.01f &&
				hitPoint.Y >= start - 0.01f &&
				hitPoint.Y <= end + 0.01f &&
				hitPoint.Z >= start - 0.01f &&
				hitPoint.Z <= end + 0.01f
			)
			{
				bestT = t;
				bestPoint = hitPoint;
				success = true;
			}
		}

		return success
			? WorldToCell(bestPoint)
			: null;
	}


	private Vector3I WorldToCell(Vector3 worldPos)
	{
		float totalSize = GridSize * CellSize;

		float start = -totalSize / 2.0f + Offset;

		Vector3 local = worldPos - new Vector3(start, start, start);

		Vector3I gridCell = new(
			Mathf.FloorToInt(local.X / CellSize),
			Mathf.FloorToInt(local.Y / CellSize),
			Mathf.FloorToInt(local.Z / CellSize)
		);

		int center = GridSize / 2;

		Vector3I logicalCell =
			gridCell - new Vector3I(center, center, center);

		int minCell = -center;
		int maxCell = GridSize - center - 1;

		logicalCell.X = Mathf.Clamp(
			logicalCell.X,
			minCell,
			maxCell
		);

		logicalCell.Y = Mathf.Clamp(
			logicalCell.Y,
			minCell,
			maxCell
		);

		logicalCell.Z = Mathf.Clamp(
			logicalCell.Z,
			minCell,
			maxCell
		);

		return logicalCell;
	}


	private Vector3 CellToOrigin(Vector3I cell)
	{
		return new Vector3(
			cell.X * CellSize,
			cell.Y * CellSize,
			cell.Z * CellSize
		) + Vector3.One * Offset;
	}


	private void GenerateGrid()
	{
		SurfaceTool surfaceTool = new();

		surfaceTool.Begin(Mesh.PrimitiveType.Lines);
		surfaceTool.SetColor(LineColor);

		float totalSize = GridSize * CellSize;
		float start = -totalSize / 2.0f + Offset;

		for (int y = 0; y <= GridSize; y++)
		{
			for (int z = 0; z <= GridSize; z++)
			{
				float yPos = start + y * CellSize;
				float zPos = start + z * CellSize;

				surfaceTool.AddVertex(
					new Vector3(
						start,
						yPos,
						zPos
					)
				);

				surfaceTool.AddVertex(
					new Vector3(
						start + totalSize,
						yPos,
						zPos
					)
				);
			}
		}

		for (int x = 0; x <= GridSize; x++)
		{
			for (int z = 0; z <= GridSize; z++)
			{
				float xPos = start + x * CellSize;
				float zPos = start + z * CellSize;

				surfaceTool.AddVertex(
					new Vector3(
						xPos,
						start,
						zPos
					)
				);

				surfaceTool.AddVertex(
					new Vector3(
						xPos,
						start + totalSize,
						zPos
					)
				);
			}
		}

		for (int x = 0; x <= GridSize; x++)
		{
			for (int y = 0; y <= GridSize; y++)
			{
				float xPos = start + x * CellSize;
				float yPos = start + y * CellSize;

				surfaceTool.AddVertex(
					new Vector3(
						xPos,
						yPos,
						start
					)
				);

				surfaceTool.AddVertex(
					new Vector3(
						xPos,
						yPos,
						start + totalSize
					)
				);
			}
		}

		Mesh = surfaceTool.Commit();

		StandardMaterial3D material = new()
		{
			VertexColorUseAsAlbedo = true,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled
		};

		MaterialOverride = material;
	}
}
