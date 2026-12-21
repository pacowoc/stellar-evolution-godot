using System;
using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

public partial class GalaxyClusterChunkFactory : Node3D
{
    public const int WorkgroupSize = 8;
    public const int ClusterGpuStride = 64;
    public const int ClusterCountSize = 4;

    private RenderingDevice? _rd = null;

    private Rid _computeShader;
    private Rid _pipeline;
    private Rid _clusterBuffer;
    private Rid _clusterCountBuffer;
    private Rid _paramsBuffer;
    private Rid _uniformSet;

    private int _allocatedCellsPerAxis = -1;
    private bool _isInitialized = false;

    public override void _Ready()
    {
        EnsureInitialized();
    }

    public override void _ExitTree()
    {
        Cleanup();
    }

    /// <summary>
    /// Ensures that the GPU compute device, shader pipeline, and buffers are ready
    /// for the requested <paramref name="cellsPerAxis"/> resolution.
    /// Can be safely called before or after node is added to the scene tree.
    /// </summary>
    public bool EnsureInitialized(int cellsPerAxis = 27)
    {
        int clampedCells = Math.Clamp(cellsPerAxis, 1, 64);

        if (_isInitialized && _rd != null && _pipeline.IsValid)
        {
            if (_allocatedCellsPerAxis != clampedCells || !_uniformSet.IsValid)
            {
                EnsureClusterBuffers(clampedCells);
            }
            return _uniformSet.IsValid;
        }

        _rd = RenderingServer.CreateLocalRenderingDevice();
        if (_rd == null)
        {
            GD.PushError("GalaxyClusterChunkFactory: RenderingDevice unavailable.");
            return false;
        }

        RDShaderFile? shaderFile = GD.Load<RDShaderFile>("res://src/shaders/compute_clusters.glsl");
        if (shaderFile == null)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to load compute_clusters.glsl.");
            return false;
        }

        RDShaderSpirV? spirv = shaderFile.GetSpirV();
        if (spirv == null)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to get SPIR-V for compute shader.");
            return false;
        }

        _computeShader = _rd.ShaderCreateFromSpirV(spirv);
        if (!_computeShader.IsValid)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to create compute shader.");
            return false;
        }

        _pipeline = _rd.ComputePipelineCreate(_computeShader);
        if (!_pipeline.IsValid)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to create compute pipeline.");
            return false;
        }

        SetupParamsBuffer();
        EnsureClusterBuffers(clampedCells);

        _isInitialized = _uniformSet.IsValid;
        return _isInitialized;
    }

    private void EnsureClusterBuffers(int cellsPerAxis)
    {
        if (_rd == null)
            return;

        if (_allocatedCellsPerAxis == cellsPerAxis && _clusterBuffer.IsValid && _clusterCountBuffer.IsValid && _uniformSet.IsValid)
            return;

        if (_uniformSet.IsValid)
        {
            _rd.FreeRid(_uniformSet);
            _uniformSet = new Rid();
        }

        if (_clusterBuffer.IsValid)
        {
            _rd.FreeRid(_clusterBuffer);
            _clusterBuffer = new Rid();
        }

        int maxClusters = cellsPerAxis * cellsPerAxis * cellsPerAxis;
        _clusterBuffer = _rd.StorageBufferCreate((uint)(maxClusters * ClusterGpuStride));

        if (!_clusterCountBuffer.IsValid)
        {
            byte[] countData = BitConverter.GetBytes(0);
            _clusterCountBuffer = _rd.StorageBufferCreate(ClusterCountSize, countData);
        }

        _allocatedCellsPerAxis = cellsPerAxis;
        SetupUniformSet();
    }

    private void SetupParamsBuffer()
    {
        if (_rd == null)
            return;

        byte[] data = CreateComputeParams(Vector3I.Zero, GenerationContext.Default);
        _paramsBuffer = _rd.StorageBufferCreate((uint)data.Length, data);
    }

    private static byte[] CreateComputeParams(Vector3I chunkCoordinate, GenerationContext context)
    {
        var buffer = new List<byte>(144);

        void AddInt(int value)
        {
            buffer.AddRange(BitConverter.GetBytes(value));
        }

        void AddFloat(float value)
        {
            buffer.AddRange(BitConverter.GetBytes(value));
        }

        int cellsPerAxis = context.GetClampedCellsPerAxis();
        int octaves = context.GetSafeOctaves();
        float minRadius = Mathf.Max(context.MinClusterRadius, 0.001f);
        float maxRadius = Mathf.Max(minRadius, context.MaxClusterRadius);
        float minElong = Mathf.Max(context.MinClusterElongation, 0.01f);
        float maxElong = Mathf.Max(minElong, context.MaxClusterElongation);

        // basic: seed, octaves, cells_per_axis, padding
        AddInt((int)context.Seed);
        AddInt(octaves);
        AddInt(cellsPerAxis);
        AddInt(0);

        // chunk: chunk.x, chunk.y, chunk.z, padding
        AddInt(chunkCoordinate.X);
        AddInt(chunkCoordinate.Y);
        AddInt(chunkCoordinate.Z);
        AddInt(0);

        // volume (size xyz, padding)
        AddFloat(context.VolumeScale.X);
        AddFloat(context.VolumeScale.Y);
        AddFloat(context.VolumeScale.Z);
        AddFloat(0.0f);

        // origin (xyz, padding)
        AddFloat(context.FieldOrigin.X);
        AddFloat(context.FieldOrigin.Y);
        AddFloat(context.FieldOrigin.Z);
        AddFloat(0.0f);

        // generation (position_jitter, padding)
        AddFloat(Mathf.Clamp(context.PositionJitter, 0.0f, 1.0f));
        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);

        // density (threshold, power, max_probability, padding)
        AddFloat(context.DensityThreshold);
        AddFloat(Mathf.Max(context.DensityPower, 0.01f));
        AddFloat(Mathf.Clamp(context.MaxClusterProbability, 0.0f, 1.0f));
        AddFloat(0.0f);

        // radius (min_radius, radius_decay, max_radius, padding)
        AddFloat(minRadius);
        AddFloat(Mathf.Max(context.ClusterRadiusDecay, 0.0001f));
        AddFloat(maxRadius);
        AddFloat(0.0f);

        // shape (min_elongation, max_elongation, padding)
        AddFloat(minElong);
        AddFloat(maxElong);
        AddFloat(0.0f);
        AddFloat(0.0f);

        // alignment (alignment_strength, padding)
        AddFloat(Mathf.Clamp(context.FilamentAlignmentStrength, 0.0f, 1.0f));
        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);

        return [.. buffer];
    }

    private void SetupUniformSet()
    {
        if (_rd == null)
            return;

        Godot.Collections.Array<RDUniform> uniforms = new();

        RDUniform clusterUniform = new()
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = 0
        };
        clusterUniform.AddId(_clusterBuffer);
        uniforms.Add(clusterUniform);

        RDUniform paramsUniform = new()
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = 1
        };
        paramsUniform.AddId(_paramsBuffer);
        uniforms.Add(paramsUniform);

        RDUniform countUniform = new()
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = 2
        };
        countUniform.AddId(_clusterCountBuffer);
        uniforms.Add(countUniform);

        _uniformSet = _rd.UniformSetCreate(uniforms, _computeShader, 0);

        if (!_uniformSet.IsValid)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to create uniform set.");
        }
    }

    private byte[] GenerateChunkInGPU(Vector3I chunkCoordinate, GenerationContext context)
    {
        int cellsPerAxis = context.GetClampedCellsPerAxis();
        if (_rd == null || !EnsureInitialized(cellsPerAxis))
            return [];

        byte[] parameters = CreateComputeParams(chunkCoordinate, context);
        _rd.BufferUpdate(_paramsBuffer, 0, (uint)parameters.Length, parameters);

        byte[] zero = BitConverter.GetBytes(0);
        _rd.BufferUpdate(_clusterCountBuffer, 0, (uint)ClusterCountSize, zero);

        long computeList = _rd.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(computeList, _pipeline);
        _rd.ComputeListBindUniformSet(computeList, _uniformSet, 0);

        int groups = Mathf.Max(1, Mathf.CeilToInt((float)cellsPerAxis / WorkgroupSize));
        _rd.ComputeListDispatch(computeList, (uint)groups, (uint)groups, (uint)groups);
        _rd.ComputeListEnd();

        _rd.Submit();
        _rd.Sync();

        byte[] countData = _rd.BufferGetData(_clusterCountBuffer);
        if (countData.Length < ClusterCountSize)
            return [];

        uint clusterCount = BitConverter.ToUInt32(countData, 0);
        if (clusterCount == 0)
            return [];

        int maxClusters = cellsPerAxis * cellsPerAxis * cellsPerAxis;
        if (clusterCount > maxClusters)
        {
            clusterCount = (uint)maxClusters;
        }

        return _rd.BufferGetData(_clusterBuffer, 0, clusterCount * ClusterGpuStride);
    }

    public List<GalaxyCluster> GenerateChunk(Vector3I chunkCoordinate, GenerationContext context)
    {
        List<GalaxyCluster> result = [];

        byte[] data = GenerateChunkInGPU(chunkCoordinate, context);
        if (data.Length == 0)
            return result;

        int clusterCount = data.Length / ClusterGpuStride;

        for (int i = 0; i < clusterCount; i++)
        {
            int offset = i * ClusterGpuStride;

            Vector3 clusterPosition = new(
                BitConverter.ToSingle(data, offset + 0),
                BitConverter.ToSingle(data, offset + 4),
                BitConverter.ToSingle(data, offset + 8)
            );

            float radius = BitConverter.ToSingle(data, offset + 12);
            float elongation = BitConverter.ToSingle(data, offset + 16);

            Quaternion orientation = new(
                BitConverter.ToSingle(data, offset + 32),
                BitConverter.ToSingle(data, offset + 36),
                BitConverter.ToSingle(data, offset + 40),
                BitConverter.ToSingle(data, offset + 44)
            );

            Vector3I cellLocation = new(
                BitConverter.ToInt32(data, offset + 48),
                BitConverter.ToInt32(data, offset + 52),
                BitConverter.ToInt32(data, offset + 56)
            );

            result.Add(
                new GalaxyCluster(
                    clusterPosition,
                    radius,
                    orientation,
                    elongation,
                    chunkCoordinate,
                    cellLocation,
                    context
                )
            );
        }

        return result;
    }

    public List<GalaxyCluster> GenerateChunk(Vector3I chunkCoordinate, long seed)
    {
        GenerationContext context = GenerationContext.Default.Clone();
        context.Seed = seed;
        return GenerateChunk(chunkCoordinate, context);
    }

    public void Cleanup()
    {
        if (_rd == null)
            return;

        _rd.Submit();
        _rd.Sync();

        Rid[] resources =
        [
            _uniformSet,
            _clusterBuffer,
            _clusterCountBuffer,
            _paramsBuffer,
            _pipeline,
            _computeShader
        ];

        foreach (Rid resource in resources)
        {
            if (resource.IsValid)
                _rd.FreeRid(resource);
        }

        _uniformSet = new Rid();
        _clusterBuffer = new Rid();
        _clusterCountBuffer = new Rid();
        _paramsBuffer = new Rid();
        _pipeline = new Rid();
        _computeShader = new Rid();
        _allocatedCellsPerAxis = -1;
        _isInitialized = false;
    }
}
