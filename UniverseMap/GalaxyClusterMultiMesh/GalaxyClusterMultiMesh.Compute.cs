using Godot;
using System;
using System.Collections.Generic;

namespace StellarEvolution.UniverseMap;

public partial class GalaxyClusterMultiMesh
{
    // ============================================================
    // Compute shader
    // ============================================================

    private void SetupComputeShader()
    {
        if (_rd == null)
            return;

        RDShaderFile? shaderFile =
            GD.Load<RDShaderFile>(
                "res://shaders/compute_clusters.glsl"
            );

        if (shaderFile == null)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to load compute_clusters.glsl"
            );
            return;
        }

        RDShaderSpirV? spirv =
            shaderFile.GetSpirV();

        if (spirv == null)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to compile compute shader."
            );
            return;
        }

        _computeShader =
            _rd.ShaderCreateFromSpirV(spirv);

        if (!_computeShader.IsValid)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to create compute shader."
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
                "GalaxyClusterMultiMesh: Failed to create compute pipeline."
            );
            return;
        }

        SetupClusterBuffers();
        SetupParamsBuffer();
        SetupUniformSet();
    }

    private void SetupClusterBuffers()
    {
        if (_rd == null)
            return;

        int maxClusters =
            CellsPerAxis *
            CellsPerAxis *
            CellsPerAxis;

        _clusterBuffer =
            _rd.StorageBufferCreate(
                (uint)(maxClusters * ClusterGpuStride)
            );

        byte[] countData =
            BitConverter.GetBytes(0);

        _clusterCountBuffer =
            _rd.StorageBufferCreate(
                ClusterCountSize,
                countData
            );

        if (!_clusterBuffer.IsValid)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to create cluster buffer."
            );
        }

        if (!_clusterCountBuffer.IsValid)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to create cluster count buffer."
            );
        }
    }

    private void SetupParamsBuffer()
    {
        if (_rd == null)
            return;

        byte[] data =
            CreateComputeParams(Vector3I.Zero);

        _paramsBuffer =
            _rd.StorageBufferCreate(
                (uint)data.Length,
                data
            );

        if (!_paramsBuffer.IsValid)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to create parameter buffer."
            );
        }
    }

    private byte[] CreateComputeParams(
        Vector3I chunkCoordinate)
    {
        if (_universeMapState == null)
            return [];

        float scale =
            Mathf.Pow(
                3.0f,
                ClusterStartLayer - 1
            );

        Vector3 physicalSize =
            VolumeSize /
            scale *
            DefaultZoom;

        var buffer = new List<byte>(144);

        void AddInt(int value)
        {
            buffer.AddRange(
                BitConverter.GetBytes(value)
            );
        }

        void AddFloat(float value)
        {
            buffer.AddRange(
                BitConverter.GetBytes(value)
            );
        }

        AddInt(_universeMapState.UniverseSeed);
        AddInt(Octaves);
        AddInt(CellsPerAxis);
        AddInt(0);

        AddInt(chunkCoordinate.X);
        AddInt(chunkCoordinate.Y);
        AddInt(chunkCoordinate.Z);
        AddInt(0);

        AddFloat(physicalSize.X);
        AddFloat(physicalSize.Y);
        AddFloat(physicalSize.Z);
        AddFloat(0.0f);

        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);

        AddFloat(PositionJitter);
        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);

        AddFloat(DensityThreshold);
        AddFloat(DensityPower);
        AddFloat(MaxClusterProbability);
        AddFloat(0.0f);

        AddFloat(MinRadius);
        AddFloat(RadiusDecay);
        AddFloat(MaxRadius);
        AddFloat(0.0f);

        AddFloat(MinElongation);
        AddFloat(MaxElongation);
        AddFloat(0.0f);
        AddFloat(0.0f);

        AddFloat(AlignmentStrength);
        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);

        return buffer.ToArray();
    }

    private void SetupUniformSet()
    {
        if (_rd == null)
            return;

        Godot.Collections.Array<RDUniform> uniforms = new();

        RDUniform clusterUniform = new()
        {
            UniformType =
                RenderingDevice.UniformType.StorageBuffer,
            Binding = 0
        };

        clusterUniform.AddId(_clusterBuffer);
        uniforms.Add(clusterUniform);

        RDUniform paramsUniform = new()
        {
            UniformType =
                RenderingDevice.UniformType.StorageBuffer,
            Binding = 1
        };

        paramsUniform.AddId(_paramsBuffer);
        uniforms.Add(paramsUniform);

        RDUniform countUniform = new()
        {
            UniformType =
                RenderingDevice.UniformType.StorageBuffer,
            Binding = 2
        };

        countUniform.AddId(_clusterCountBuffer);
        uniforms.Add(countUniform);

        _uniformSet =
            _rd.UniformSetCreate(
                uniforms,
                _computeShader,
                0
            );

        if (!_uniformSet.IsValid)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to create uniform set."
            );
        }
    }

    // ============================================================
    // GPU generation
    // ============================================================

    private byte[] GenerateChunkGpu(
        Vector3I chunkCoordinate)
    {
        if (_rd == null)
            return [];

        byte[] parameters =
            CreateComputeParams(chunkCoordinate);

        _rd.BufferUpdate(
            _paramsBuffer,
            0,
            (uint)parameters.Length,
            parameters
        );

        byte[] zero =
            BitConverter.GetBytes(0);

        _rd.BufferUpdate(
            _clusterCountBuffer,
            0,
            (uint)ClusterCountSize,
            zero
        );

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

        int groups =
            Mathf.Max(
                1,
                Mathf.CeilToInt(
                    (float)CellsPerAxis /
                    WorkgroupSize
                )
            );

        _rd.ComputeListDispatch(
            computeList,
            (uint)groups,
            (uint)groups,
            (uint)groups
        );

        _rd.ComputeListEnd();

        _rd.Submit();
        _rd.Sync();

        byte[] countData =
            _rd.BufferGetData(
                _clusterCountBuffer
            );

        if (countData.Length < ClusterCountSize)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to read cluster count."
            );

            return [];
        }

        uint clusterCount =
            BitConverter.ToUInt32(
                countData,
                0
            );

        if (clusterCount == 0)
            return [];

        int maxClusters =
            CellsPerAxis *
            CellsPerAxis *
            CellsPerAxis;

        if (clusterCount > maxClusters)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: GPU cluster count exceeded buffer capacity."
            );

            clusterCount =
                (uint)maxClusters;
        }

        return _rd.BufferGetData(
            _clusterBuffer,
            0,
            clusterCount *
            (uint)ClusterGpuStride
        );
    }

    private List<Cluster> GenerateChunk(
        Vector3I chunkCoordinate)
    {
        GD.Print(
            "GalaxyClusterMultiMesh: generating ",
            chunkCoordinate
        );

        List<Cluster> result = new();

        byte[] data =
            GenerateChunkGpu(
                chunkCoordinate
            );

        if (data.Length == 0)
            return result;

        int clusterCount =
            data.Length /
            ClusterGpuStride;

        for (int i = 0; i < clusterCount; i++)
        {
            int offset =
                i * ClusterGpuStride;

            Vector3 clusterPosition =
                new(
                    BitConverter.ToSingle(
                        data,
                        offset + 0
                    ),
                    BitConverter.ToSingle(
                        data,
                        offset + 4
                    ),
                    BitConverter.ToSingle(
                        data,
                        offset + 8
                    )
                );

            float radius =
                BitConverter.ToSingle(
                    data,
                    offset + 12
                );

            float elongation =
                BitConverter.ToSingle(
                    data,
                    offset + 16
                );

            Quaternion orientation =
                new(
                    BitConverter.ToSingle(
                        data,
                        offset + 32
                    ),
                    BitConverter.ToSingle(
                        data,
                        offset + 36
                    ),
                    BitConverter.ToSingle(
                        data,
                        offset + 40
                    ),
                    BitConverter.ToSingle(
                        data,
                        offset + 44
                    )
                );

            Vector3I cellLocation =
                new(
                    BitConverter.ToInt32(
                        data,
                        offset + 48
                    ),
                    BitConverter.ToInt32(
                        data,
                        offset + 52
                    ),
                    BitConverter.ToInt32(
                        data,
                        offset + 56
                    )
                );

            result.Add(
                new Cluster(
                    clusterPosition,
                    radius,
                    orientation,
                    elongation,
                    cellLocation,
                    chunkCoordinate
                )
            );
        }

        return result;
    }
}