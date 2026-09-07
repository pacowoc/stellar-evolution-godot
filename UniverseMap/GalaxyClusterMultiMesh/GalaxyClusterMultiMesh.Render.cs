using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UniverseMap;

public partial class GalaxyClusterMultiMesh
{
    // ============================================================
    // Mesh
    // ============================================================

    private void SetupMesh()
    {
        _sphereMesh = new SphereMesh
        {
            Radius = 1.0f,
            Height = 2.0f,
            RadialSegments = SphereRadialSegments,
            Rings = SphereRings
        };

        _clusterMaterial = CreateMaterial();

        if (_clusterMaterial != null)
            _sphereMesh.Material = _clusterMaterial;

        MultiMesh mesh = new()
        {
            TransformFormat =
                MultiMesh.TransformFormatEnum.Transform3D,

            UseColors = true,
            Mesh = _sphereMesh
        };

        float maximumZoom =
            Mathf.Pow(3.0f, 10.0f);

        float normalizedRadius =
            MaxRadius /
            RegionSize *
            maximumZoom;

        float halfExtent =
            1.5f +
            normalizedRadius *
            MaxElongation;

        mesh.CustomAabb =
            new Aabb(
                -Vector3.One * halfExtent,
                Vector3.One *
                halfExtent *
                2.0f
            );

        Multimesh = mesh;
    }

    private ShaderMaterial? CreateMaterial()
    {
        Shader? shader =
            GD.Load<Shader>(
                "res://shaders/galaxy_cluster.gdshader"
            );

        if (shader == null)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Failed to load galaxy_cluster.gdshader"
            );

            return null;
        }

        ShaderMaterial material =
            new ShaderMaterial
            {
                Shader = shader
            };

        material.SetShaderParameter(
            "emission_multiplier",
            EmissionMultiplier
        );

        material.SetShaderParameter(
            "solid_alpha",
            0.4f
        );

        return material;
    }

    // ============================================================
    // MultiMesh rebuild
    // ============================================================

    private void Rebuild()
    {
        if (!_isInitialized || Multimesh == null)
            return;

        _instanceClusterLookup.Clear();

        int totalCount = 0;

        foreach (
            List<Cluster> clusters
            in _clusterChunks.Values)
        {
            totalCount += clusters.Count;
        }

        Multimesh.InstanceCount =
            totalCount;

        if (totalCount == 0)
            return;

        int instanceIndex = 0;

        foreach (
            KeyValuePair<Vector3I, List<Cluster>> pair
            in _clusterChunks)
        {
            Vector3I chunkCoordinate =
                pair.Key;

            List<Cluster> clusters =
                pair.Value;

            Vector3I relativeChunk =
                chunkCoordinate -
                _activeChunkCoordinate;

            Vector3 chunkOffset =
                (Vector3)relativeChunk;

            for (
                int clusterIndex = 0;
                clusterIndex < clusters.Count;
                clusterIndex++)
            {
                Cluster cluster =
                    clusters[clusterIndex];

                float radius =
                    cluster.Radius /
                    RegionSize;

                Basis clusterBasis =
                    Basis.Identity.Scaled(
                        new Vector3(
                            radius,
                            radius,
                            radius *
                            cluster.Elongation
                        )
                    );

                clusterBasis =
                    new Basis(
                        cluster.Orientation
                    ) *
                    clusterBasis;

                Vector3 localPosition =
                    chunkOffset +
                    cluster.Position;

                Multimesh.SetInstanceTransform(
                    instanceIndex,
                    new Transform3D(
                        clusterBasis,
                        localPosition
                    )
                );

                Multimesh.SetInstanceColor(
                    instanceIndex,
                    GetClusterBaseColor(
                        cluster.Radius
                    )
                );

                _instanceClusterLookup.Add(
                    new InstanceClusterLookup(
                        chunkCoordinate,
                        clusterIndex
                    )
                );

                instanceIndex++;
            }
        }
    }

    private Color GetClusterBaseColor(
        float radius)
    {
        if (radius > 1.0f)
            return ClusterColor;

        if (radius > 0.7f)
            return ClusterColor2;

        return ClusterColor3;
    }
}