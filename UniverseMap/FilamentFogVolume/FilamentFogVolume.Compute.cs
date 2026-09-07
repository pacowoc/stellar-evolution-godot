using System;
using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UniverseMap;

public partial class FilamentFogVolume
{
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

		Godot.Collections.Array<RDUniform> uniforms = [];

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

}