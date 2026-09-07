using Godot;
using System;
using System.Collections.Generic;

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

	private void SetupFogVolume()
	{
		Shape = Shape = RenderingServer.FogVolumeShape.Box;
		Size = VolumeSize;
	}

	private void SetupFogMaterial()
	{
		Shader shader = new();

		if (Desaturated)
		{
			shader.Code = """
				shader_type fog;
				uniform sampler3D volume_texture;
				uniform float brightness = 1.0;

				void fog() {
					vec4 data = texture(volume_texture, UVW);

					float density = data.a;

					DENSITY = density;
					EMISSION = data.rgb * density * brightness;
				}
			""";
		}
		else
		{
			shader.Code = """
				shader_type fog;
				uniform sampler3D volume_texture;
				uniform float brightness = 1.0;

				void fog() {
				vec4 data = texture(volume_texture, UVW);
				float density = data.a;
				data.b *= 0.7;
				data.g *= 0.9;

				DENSITY = density;
				EMISSION = data.rgb * density * brightness;
				}
				""";
		}

		_fogMaterial = new ShaderMaterial
		{
			Shader = shader
		};

		_fogMaterial.SetShaderParameter(
			"brightness",
			LuminosityMultiplier
		);

		Material = _fogMaterial;
	}

	private void SetupComputeShader()
	{
		if (_rd == null)
			return;

		RDShaderFile? shaderFile =
			GD.Load<RDShaderFile>(
                "res://shaders/compute_filament.glsl"
			);

		if (shaderFile == null)
		{
			GD.PushError(
                "FilamentFogVolume: Failed to load compute_filament.glsl."
			);
			return;
		}

		RDShaderSpirV? shaderSpirv =
			shaderFile.GetSpirV();

		if (shaderSpirv == null)
		{
			GD.PushError(
                "FilamentFogVolume: Failed to compile compute shader."
			);
			return;
		}

		_computeShader =
			_rd.ShaderCreateFromSpirV(
				shaderSpirv
			);

		if (!_computeShader.IsValid)
		{
			GD.PushError(
                "FilamentFogVolume: Failed to create compute shader."
			);
			return;
		}

		_pipeline =
			_rd.ComputePipelineCreate(
				_computeShader
			);

		if (!_pipeline.IsValid)
		{
			GD.PushError(
                "FilamentFogVolume: Failed to create compute pipeline."
			);
			return;
		}

		SetupTexture();
		SetupParamsBuffer();
		SetupUniformSet();

		_isInitialized = true;
	}

	private void SetupTexture()
	{
		if (_rd == null || _fogMaterial == null)
			return;

		RDTextureFormat textureFormat = new()
		{
			TextureType =
				RenderingDevice.TextureType.Type3D,

			Width = (uint)TextureSize,
			Height = (uint)TextureSize,
			Depth = (uint)TextureSize,

			Format =
				RenderingDevice.DataFormat.R16G16B16A16Sfloat,

			UsageBits =
				RenderingDevice.TextureUsageBits.StorageBit |
				RenderingDevice.TextureUsageBits.SamplingBit
		};

		_densityTexture =
			_rd.TextureCreate(
				textureFormat,
				new RDTextureView()
			);

		if (!_densityTexture.IsValid)
		{
			GD.PushError(
                "FilamentFogVolume: Failed to create density texture."
			);
			return;
		}

		_texture3DRd = new Texture3Drd
		{
			TextureRdRid = _densityTexture
		};

		_fogMaterial.SetShaderParameter(
			"volume_texture",
			_texture3DRd
		);
	}

	private void SetupParamsBuffer()
	{
		if (_rd == null)
			return;

		byte[] buffer =
			CreateComputeParams();

		_paramsBuffer =
			_rd.StorageBufferCreate(
				(uint)buffer.Length,
				buffer
			);

		if (!_paramsBuffer.IsValid)
		{
			GD.PushError(
                "FilamentFogVolume: Failed to create parameter buffer."
			);
		}
	}

	private byte[] CreateComputeParams()
	{
		if (_universeMapState == null)
			return [];

		int depth = _universeMapState.CoordLayers.Count;

		float scale = Mathf.Pow(3.0f, depth - 1);

		Vector3 physicalSize =
			VolumeSize /
			scale *
			DefaultZoom;

		Vector3 origin = Vector3.Zero;

		for (int i = 0; i < depth; i++)
		{
			float factor = Mathf.Pow(3.0f, -i);

			origin +=
				factor *
				(Vector3)_universeMapState.CoordLayers[i] *
				DefaultZoom;
		}

		var buffer = new List<byte>();

		void AddInt(int value)
		{
			buffer.AddRange(BitConverter.GetBytes(value));
		}

		void AddFloat(float value)
		{
			buffer.AddRange(BitConverter.GetBytes(value));
		}

		AddInt(_universeMapState.UniverseSeed);
		AddInt(Octaves);

		AddFloat(physicalSize.X);
		AddFloat(physicalSize.Y);
		AddFloat(physicalSize.Z);

		AddFloat(origin.X);
		AddFloat(origin.Y);
		AddFloat(origin.Z);

		return buffer.ToArray();
	}

	private void SetupUniformSet()
	{
		if (_rd == null)
			return;

		Godot.Collections.Array<RDUniform> uniforms = new();

		// Binding 0: image3D

		RDUniform textureUniform = new()
		{
			UniformType =
				RenderingDevice.UniformType.Image,
			Binding = 0
		};

		textureUniform.AddId(
			_densityTexture
		);

		uniforms.Add(textureUniform);


		// Binding 1: parameter SSBO

		RDUniform bufferUniform = new()
		{
			UniformType =
				RenderingDevice.UniformType.StorageBuffer,
			Binding = 1
		};

		bufferUniform.AddId(
			_paramsBuffer
		);

		uniforms.Add(bufferUniform);


		_uniformSet =
			_rd.UniformSetCreate(
				uniforms,
				_computeShader,
				0
			);

		if (!_uniformSet.IsValid)
		{
			GD.PushError(
                "FilamentFogVolume: Failed to create uniform set."
			);
		}
	}

	private void UpdateDensityField()
	{
		if (
			!_isInitialized ||
			!Visible ||
			_rd == null
		)
		{
			return;
		}

		UpdateParamsBuffer();

		long computeList =
			_rd.ComputeListBegin();

		_rd.ComputeListBindComputePipeline(
			computeList,
			_pipeline
		);

		_rd.ComputeListBindUniformSet(
			computeList,
			_uniformSet,
			0
		);

		const int workgroupSize = 8;

		int groups =
			Mathf.Max(
				1,
				Mathf.CeilToInt(
					(float)TextureSize /
					workgroupSize
				)
			);

		_rd.ComputeListDispatch(
			computeList,
			(uint)groups,
			(uint)groups,
			(uint)groups
		);

		_rd.ComputeListEnd();
	}


	private void UpdateParamsBuffer()
	{
		if (
			_rd == null ||
			!_paramsBuffer.IsValid
		)
		{
			return;
		}

		byte[] buffer =
			CreateComputeParams();

		_rd.BufferUpdate(
			_paramsBuffer,
			0,
			(uint)buffer.Length,
			buffer
		);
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
