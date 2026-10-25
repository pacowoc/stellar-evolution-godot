using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// A MultiMeshInstance3D representing a single universe chunk of galaxy clusters.
/// </summary>
public partial class GalaxyClusterChunk : MultiMeshInstance3D
{
    public const int SphereRadialSegments = 12;
    public const int SphereRings = 6;

    public const float EmissionMultiplier = 5.0f;
    public const float MaxRadius = 3.0f;
    public const float MaxElongation = 2.5f;

    public const float DefaultRegionSize = 100.0f;
    public const float DefaultChunkSize = 1.0f;

    public static readonly Color ClusterColor = new(1.0f, 0.754f, 0.396f);
    public static readonly Color ClusterColor2 = Colors.White;
    public static readonly Color ClusterColor3 = new(0.479f, 0.864f, 1.0f);
    public static readonly Color PickingHighlightColor = Colors.Red;

    protected SphereMesh? _sphereMesh;
    protected ShaderMaterial? _clusterMaterial;

    public Vector3I Location { get; set; }
    public float ChunkSize { get; set; } = DefaultChunkSize;
    public float RegionSize { get; set; } = DefaultRegionSize;
    public float DistanceFadeMax { get; set; } = 6.0f;
    public float DistanceFadeStrength { get; set; } = 1.0f;

    public List<GalaxyCluster> Clusters { get; set; } = [];

    public GalaxyClusterChunk()
    {
    }

    public GalaxyClusterChunk(
        GalaxyClusterChunkFactory factory,
        Vector3I location,
        long seed,
        float chunkSize = DefaultChunkSize,
        float regionSize = DefaultRegionSize,
        float distanceFadeMax = 6.0f,
        float distanceFadeStrength = 1.0f)
    {
        Location = location;
        ChunkSize = chunkSize;
        RegionSize = regionSize;
        DistanceFadeMax = distanceFadeMax;
        DistanceFadeStrength = distanceFadeStrength;
        Position = (Vector3)location * chunkSize;

        if (factory != null)
        {
            Clusters = factory.GenerateChunk(location, seed);
        }
    }

    public override void _Ready()
    {
        SetupMesh();
        Rebuild();
    }

    public void SetupMesh()
    {
        if (Multimesh != null)
            return;

        _sphereMesh = new SphereMesh
        {
            Radius = 1.0f,
            Height = 2.0f,
            RadialSegments = SphereRadialSegments,
            Rings = SphereRings
        };

        _clusterMaterial = CreateMaterial(DistanceFadeMax, DistanceFadeStrength);

        if (_clusterMaterial != null)
            _sphereMesh.Material = _clusterMaterial;

        MultiMesh mesh = new()
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = _sphereMesh
        };

        float halfExtent = 1.5f * ChunkSize + (MaxRadius / RegionSize) * MaxElongation;

        mesh.CustomAabb = new Aabb(
            -Vector3.One * halfExtent,
            Vector3.One * halfExtent * 2.0f
        );

        Multimesh = mesh;
    }

    private static ShaderMaterial? CreateMaterial(float fadeMax = 6.0f, float fadeStrength = 1.0f)
    {
        Shader? shader = GD.Load<Shader>("res://shaders/galaxy_cluster.gdshader");

        if (shader == null)
        {
            GD.PushError("GalaxyClusterChunk: Failed to load galaxy_cluster.gdshader");
            return null;
        }

        ShaderMaterial material = new()
        {
            Shader = shader
        };

        material.SetShaderParameter("emission_multiplier", EmissionMultiplier);
        material.SetShaderParameter("solid_alpha", 0.4f);
        material.SetShaderParameter("distance_fade_strength", fadeStrength);
        material.SetShaderParameter("distance_fade_max", fadeMax);

        return material;
    }

    /// <summary>
    /// Rebuilds the MultiMesh instance buffers using the current Clusters list.
    /// </summary>
    public void Rebuild()
    {
        if (Multimesh == null)
            SetupMesh();

        if (Multimesh == null)
            return;

        Multimesh.InstanceCount = Clusters.Count;

        if (Clusters.Count == 0)
            return;

        for (int i = 0; i < Clusters.Count; i++)
        {
            GalaxyCluster cluster = Clusters[i];

            float radius = cluster.Radius / RegionSize;

            Basis clusterBasis = Basis.Identity.Scaled(
                new Vector3(
                    radius,
                    radius,
                    radius * cluster.Elongation
                )
            );

            clusterBasis = new Basis(cluster.Orientation) * clusterBasis;

            Vector3 localPosition = cluster.Position * ChunkSize;

            Multimesh.SetInstanceTransform(
                i,
                new Transform3D(clusterBasis, localPosition)
            );

            Multimesh.SetInstanceColor(
                i,
                GetClusterBaseColor(cluster.Radius)
            );
        }
    }

    public readonly record struct ChunkClusterHit(
        int InstanceIndex,
        GalaxyCluster Cluster,
        float Distance
    );

    /// <summary>
    /// Performs a ray-cast against all clusters in this chunk, returning the nearest hit if any.
    /// Can be limited by maxDistance from the ray origin (e.g. camera position).
    /// </summary>
    public ChunkClusterHit? FindNearestCluster(
        Vector3 rayOrigin,
        Vector3 rayDirection,
        float pickingRadiusMultiplier = 1.0f,
        float maxDistance = float.PositiveInfinity)
    {
        if (Multimesh == null || Clusters.Count == 0)
            return null;

        int nearestIndex = -1;
        float nearestDistance = float.PositiveInfinity;

        Vector3 worldScale = GlobalTransform.Basis.Scale;
        float maxScale = Mathf.Max(worldScale.X, Mathf.Max(worldScale.Y, worldScale.Z));

        for (int i = 0; i < Clusters.Count; i++)
        {
            GalaxyCluster cluster = Clusters[i];
            Vector3 worldCenter = ToGlobal(cluster.Position * ChunkSize);

            // Skip clusters beyond maxDistance from camera
            if (rayOrigin.DistanceTo(worldCenter) > maxDistance)
                continue;

            float radius = (cluster.Radius * Mathf.Max(1.0f, cluster.Elongation) / RegionSize)
                           * maxScale * pickingRadiusMultiplier;

            float dist = RaySphereIntersection(rayOrigin, rayDirection, worldCenter, radius);
            if (dist >= 0.0f && dist <= maxDistance && dist < nearestDistance)
            {
                nearestDistance = dist;
                nearestIndex = i;
            }
        }

        if (nearestIndex == -1)
            return null;

        return new ChunkClusterHit(nearestIndex, Clusters[nearestIndex], nearestDistance);
    }

    /// <summary>
    /// Sets the hover highlight color on the specified instance.
    /// </summary>
    public void SetClusterHovered(int index, bool hovered)
    {
        if (Multimesh == null || index < 0 || index >= Clusters.Count)
            return;

        Multimesh.SetInstanceColor(
            index,
            hovered ? PickingHighlightColor : GetClusterBaseColor(Clusters[index].Radius)
        );
    }

    public static float RaySphereIntersection(
        Vector3 rayOrigin,
        Vector3 rayDirection,
        Vector3 center,
        float radius)
    {
        Vector3 oc = rayOrigin - center;

        float a = rayDirection.Dot(rayDirection);
        float b = 2.0f * oc.Dot(rayDirection);
        float c = oc.Dot(oc) - radius * radius;

        float discriminant = b * b - 4.0f * a * c;

        if (discriminant < 0.0f)
            return -1.0f;

        float sqrtD = Mathf.Sqrt(discriminant);

        float t1 = (-b - sqrtD) / (2.0f * a);
        float t2 = (-b + sqrtD) / (2.0f * a);

        if (t2 < 0.0f)
            return -1.0f;

        return t1 >= 0.0f ? t1 : t2;
    }

    public static Color GetClusterBaseColor(float radius)
    {
        if (radius > 1.0f)
            return ClusterColor;

        if (radius > 0.7f)
            return ClusterColor2;

        return ClusterColor3;
    }
}
