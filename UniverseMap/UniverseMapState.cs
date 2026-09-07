using Godot;

namespace StellarEvolution.UniverseMap;

public partial class UniverseMapState : Node
{
	[Export]
	public Godot.Collections.Array<Vector3I> CoordLayers { get; set; }
		= [Vector3I.Zero];

	[Export]
	public int UniverseSeed { get; set; } = 42;

	[Export]
	public int MaximumLayer { get; set; } = 4;


	[Signal]
	public delegate void UniverseOriginChangedEventHandler();

	[Signal]
	public delegate void UniverseLayerChangedEventHandler();


	public void SetOrigin(Vector3I origin)
	{
		if (CoordLayers.Count >= MaximumLayer)
			return;

		CoordLayers[^1] = origin;

		RenormalizeCoordLayers();

		GD.Print(
			"Changed Origin to: ",
			CoordLayers
		);

		EmitSignal(
			SignalName.UniverseOriginChanged
		);
	}


	public void GoToPreviousLayer()
	{
		if (CoordLayers.Count <= 1)
			return;

		CoordLayers.RemoveAt(
			CoordLayers.Count - 1
		);

		EmitSignal(
			SignalName.UniverseLayerChanged
		);
	}


	public void GoToNextLayer()
	{
		if (CoordLayers.Count >= MaximumLayer)
			return;

		CoordLayers.Add(
			Vector3I.Zero
		);

		EmitSignal(
			SignalName.UniverseLayerChanged
		);
	}


	public void RenormalizeCoordLayers()
	{
		if (CoordLayers.Count == 0)
			return;

		Vector3I carry = Vector3I.Zero;

		for (
			int i = CoordLayers.Count - 1;
			i > 0;
			i--
		)
		{
			Vector3I value =
				CoordLayers[i] + carry;

			for (int axis = 0; axis < 3; axis++)
			{
				int component =
					value[axis];

				if (component > 1)
				{
					value[axis] = -1;
					carry[axis] = 1;
				}
				else if (component < -1)
				{
					value[axis] = 1;
					carry[axis] = -1;
				}
				else
				{
					carry[axis] = 0;
				}
			}

			CoordLayers[i] = value;
		}

		CoordLayers[0] += carry;
	}
}
