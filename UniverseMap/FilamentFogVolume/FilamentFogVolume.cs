using Godot;

namespace StellarEvolution.UniverseMap;

public partial class FilamentFogVolume : FogVolume
{
	[Export] public int TextureSize { get; set; } = 128;
	[Export] public int Octaves { get; set; } = 3;

	[Export] public Vector3 VolumeSize { get; set; } = Vector3.One;

	[Export] public float DefaultZoom { get; set; } = 1.0f;

	[Export] public float LuminosityMultiplier { get; set; } = 1.0f;

	[Export] public bool Desaturated { get; set; } = false;

	[Export] public int MaxDisplayedLayer { get; set; } = 3;

	[Export] public bool UpdateOnStart { get; set; } = true;

	[Export] public bool AutoUpdate { get; set; } = false;

	private UniverseMapState? _universeMapState;

	private RenderingDevice? _rd;

	private Rid _computeShader;
	private Rid _pipeline;

	private Rid _densityTexture;
	private Rid _paramsBuffer;
	private Rid _uniformSet;

	private Texture3Drd? _texture3DRd;

	private ShaderMaterial? _fogMaterial;

	private bool _isInitialized = false;

	public override void _Ready()
	{
		_universeMapState =
			GetParent()
				?.GetParent()
				?.GetNodeOrNull<UniverseMapState>(
                    "UniverseMapState"
				);

		if (_universeMapState == null)
		{
			GD.PushError(
                "FilamentFogVolume: UniverseMapState not found."
			);
			return;
		}

		_universeMapState.UniverseOriginChanged += OnUniverseMapStateUniverseOriginChanged;
		_universeMapState.UniverseLayerChanged += OnUniverseMapStateUniverseLayerChanged;


		SetupFogVolume();
		SetupFogMaterial();

		_rd =
			RenderingServer.GetRenderingDevice();

		if (_rd == null)
		{
			GD.PushError(
                "FilamentFogVolume: RenderingDevice unavailable."
			);
			return;
		}

		GD.Print(
			"RenderingDevice: ",
			_rd.GetDeviceName()
		);

		SetupComputeShader();

		if (_isInitialized && UpdateOnStart)
			UpdateDensityField();
	}


	public override void _Process(double delta)
	{
		if (
			AutoUpdate &&
			_isInitialized
		)
		{
			UpdateDensityField();
		}
	}


	public override void _ExitTree()
	{
		Cleanup();
	}

	private void OnUniverseMapStateUniverseOriginChanged()
	{
		UpdateDensityField();
	}


	private void OnUniverseMapStateUniverseLayerChanged()
	{
		if (_universeMapState == null)
			return;

		if (
			_universeMapState.CoordLayers.Count
			<= MaxDisplayedLayer
		)
		{
			Visible = true;
			UpdateDensityField();
		}
		else
		{
			Visible = false;
		}
	}

	private void Cleanup()
	{

		if(_universeMapState != null)
		{
			_universeMapState.UniverseOriginChanged -= OnUniverseMapStateUniverseOriginChanged;
			_universeMapState.UniverseLayerChanged -= OnUniverseMapStateUniverseLayerChanged;
		}

		if (_rd == null)
			return;

		if (_uniformSet.IsValid)
			_rd.FreeRid(_uniformSet);

		_uniformSet = new Rid();


		if (_paramsBuffer.IsValid)
			_rd.FreeRid(_paramsBuffer);

		_paramsBuffer = new Rid();


		if (_densityTexture.IsValid)
			_rd.FreeRid(_densityTexture);

		_densityTexture = new Rid();


		if (_pipeline.IsValid)
			_rd.FreeRid(_pipeline);

		_pipeline = new Rid();


		if (_computeShader.IsValid)
			_rd.FreeRid(_computeShader);

		_computeShader = new Rid();


		_isInitialized = false;
	}
}
