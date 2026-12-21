using System;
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

    public const float DefaultClusterAlpha = 0.0f;
    public const float UnpopulatedMinAlpha = 0.16f;
    public const float UnpopulatedMaxAlpha = 0.36f;
    public const float HoverHighlightAlpha = 0.45f;
    public const float SelectedHighlightAlpha = 0.85f;
    public const float InspectedHaloAlpha = 0.0f;

    public static readonly Color ClusterColor = new(1.0f, 1.0f, 1.0f, DefaultClusterAlpha);
    public static readonly Color ClusterColor2 = ClusterColor;
    public static readonly Color ClusterColor3 = ClusterColor;
    public static readonly Color PickingHighlightColor = new(1.0f, 0.25f, 0.25f, HoverHighlightAlpha);
    public static readonly Color SelectedHighlightColor = new(1.0f, 0.90f, 0.20f, SelectedHighlightAlpha);
    public static readonly Color InspectedHighlightColor = new(1.0f, 0.90f, 0.20f, InspectedHaloAlpha);

    protected SphereMesh? _sphereMesh;
    protected ShaderMaterial? _clusterMaterial;
    private float[] _populatedBlends = [];

    public Vector3I Location { get; set; }
    public GenerationContext Context { get; set; } = GenerationContext.Default;
    public float ChunkSize { get; set; } = DefaultChunkSize;
    public float RegionSize { get; set; } = DefaultRegionSize;
    public float DistanceFadeMax { get; set; } = 6.0f;
    public float DistanceFadeStrength { get; set; } = 1.0f;

    public List<GalaxyCluster> Clusters { get; set; } = [];

    public GalaxyClusterChunk()
    {
    }

    public GalaxyClusterChunk(
        Vector3I location,
        GenerationContext context,
        List<GalaxyCluster> precomputedClusters,
        float distanceFadeMax = 6.0f,
        float distanceFadeStrength = 1.0f)
    {
        Location = location;
        Context = context ?? GenerationContext.Default;
        ChunkSize = Context.GetSafeChunkSize();
        RegionSize = Context.GetSafeRegionSize();
        DistanceFadeMax = distanceFadeMax;
        DistanceFadeStrength = distanceFadeStrength;
        Position = (Vector3)location * ChunkSize;
        Clusters = precomputedClusters ?? [];
    }

    public GalaxyClusterChunk(
        GalaxyClusterChunkFactory factory,
        Vector3I location,
        GenerationContext context,
        float distanceFadeMax = 6.0f,
        float distanceFadeStrength = 1.0f)
    {
        Location = location;
        Context = context ?? GenerationContext.Default;
        ChunkSize = Context.GetSafeChunkSize();
        RegionSize = Context.GetSafeRegionSize();
        DistanceFadeMax = distanceFadeMax;
        DistanceFadeStrength = distanceFadeStrength;
        Position = (Vector3)location * ChunkSize;

        if (factory != null)
        {
            Clusters = factory.GenerateChunk(location, Context);
        }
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
        GenerationContext context = GenerationContext.Default.Clone();
        context.Seed = seed;
        context.ChunkSize = chunkSize;
        context.RegionSize = regionSize;

        Location = location;
        Context = context;
        ChunkSize = context.GetSafeChunkSize();
        RegionSize = context.GetSafeRegionSize();
        DistanceFadeMax = distanceFadeMax;
        DistanceFadeStrength = distanceFadeStrength;
        Position = (Vector3)location * ChunkSize;

        if (factory != null)
        {
            Clusters = factory.GenerateChunk(location, context);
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

        float maxRadius = Mathf.Max(MaxRadius, Context.MaxClusterRadius);
        float maxElongation = Mathf.Max(MaxElongation, Context.MaxClusterElongation);
        float halfExtent = 1.5f * ChunkSize + (maxRadius / Mathf.Max(RegionSize, 0.0001f)) * maxElongation;

        mesh.CustomAabb = new Aabb(
            -Vector3.One * halfExtent,
            Vector3.One * halfExtent * 2.0f
        );

        Multimesh = mesh;
    }

    private static ShaderMaterial? CreateMaterial(float fadeMax = 6.0f, float fadeStrength = 1.0f)
    {
        Shader? shader = GD.Load<Shader>("res://src/shaders/galaxy_cluster.gdshader");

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
        material.SetShaderParameter("solid_alpha", 0.05f);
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
        _populatedBlends = new float[Clusters.Count];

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
                GetClusterBaseColorAt(i)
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
        float maxDistance = float.PositiveInfinity,
        int ignoreIndex = -1)
    {
        if (Multimesh == null || Clusters.Count == 0)
            return null;

        int nearestIndex = -1;
        float nearestDistance = float.PositiveInfinity;

        Vector3 worldScale = GlobalTransform.Basis.Scale;
        float maxScale = Mathf.Max(worldScale.X, Mathf.Max(worldScale.Y, worldScale.Z));

        for (int i = 0; i < Clusters.Count; i++)
        {
            if (i == ignoreIndex)
                continue;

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
    /// Sets the visual color/alpha state on the specified instance.
    /// Selection takes priority over hover, which takes priority over the base color.
    /// When inspecting a selected cluster's internal galaxies, it dims to a faint golden halo.
    /// </summary>
    public void SetClusterColorState(int index, bool hovered, bool selected, bool inspected = false)
    {
        if (Multimesh == null || index < 0 || index >= Clusters.Count)
            return;

        Color color = selected
            ? (inspected ? InspectedHighlightColor : SelectedHighlightColor)
            : hovered
                ? PickingHighlightColor
                : GetClusterBaseColorAt(index);

        Multimesh.SetInstanceColor(index, color);
    }

    public void SetClusterPopulatedBlend(int index, float blend)
    {
        if (index >= 0 && index < _populatedBlends.Length)
        {
            _populatedBlends[index] = Mathf.Clamp(blend, 0.0f, 1.0f);
        }
    }

    public static float ComputeUnpopulatedAlpha(GalaxyCluster cluster)
    {
        int minGal = cluster.Context.GetSafeMinGalaxiesPerCluster();
        int maxGal = cluster.Context.GetSafeMaxGalaxiesPerCluster();
        int count = Math.Clamp(cluster.EstimatedGalaxyCount, minGal, maxGal);
        float denom = Math.Max(1.0f, Mathf.Log(Math.Max(2.0f, 160.0f / Math.Max(1, minGal))));
        float richnessT = Mathf.Clamp(Mathf.Log(Math.Max(1.0f, (float)count / Math.Max(1, minGal))) / denom, 0.0f, 1.0f);
        return Mathf.Lerp(UnpopulatedMinAlpha, UnpopulatedMaxAlpha, richnessT);
    }

    private Color GetClusterBaseColorAt(int index)
    {
        float unpopulatedAlpha = ComputeUnpopulatedAlpha(Clusters[index]);
        float blend = (index >= 0 && index < _populatedBlends.Length) ? _populatedBlends[index] : 0.0f;
        float alpha = Mathf.Lerp(unpopulatedAlpha, DefaultClusterAlpha, blend);
        return new Color(1.0f, 1.0f, 1.0f, alpha);
    }

    /// <summary>
    /// Sets the hover highlight color on the specified instance.
    /// </summary>
    public void SetClusterHovered(int index, bool hovered)
    {
        SetClusterColorState(index, hovered, selected: false);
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

    public static Color GetClusterBaseColor(float radius) => ClusterColor;
}
