using System;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap;

/// <summary>
/// Centralized Godot <see cref="Resource"/> encapsulating all procedural universe,
/// galaxy cluster, galaxy population, and streaming generation parameters.
/// Can be edited in the Inspector, saved as reusable <c>.tres</c> presets,
/// or swapped at runtime via <see cref="GalaxyClusterMultiMesh.GalaxyClusterChunkManager.ApplyContext"/>.
/// </summary>
[GlobalClass]
public partial class GenerationContext : Resource
{
    public static GenerationContext Default { get; } = new();

    [ExportGroup("Universe & Cosmology")]
    [Export] public long Seed { get; set; } = 42;
    [Export] public double UniverseAgeGyr { get; set; } = AstronomicalUnits.UniverseAgeGyr;
    [Export] public double OmegaMatter { get; set; } = 0.30;
    [Export] public double OmegaLambda { get; set; } = 0.70;
    [Export] public double HubbleConstantH0 { get; set; } = 70.0;
    [Export] public float ChunkSize { get; set; } = 1.0f;
    [Export] public float RegionSize { get; set; } = 100.0f;
    [Export] public Vector3 VolumeScale { get; set; } = Vector3.One;
    [Export] public Vector3 FieldOrigin { get; set; } = Vector3.Zero;

    [ExportGroup("Cluster Distribution (GPU)")]
    [Export(PropertyHint.Range, "1,64,1")] public int CellsPerAxis { get; set; } = 27;
    [Export(PropertyHint.Range, "1,8,1")] public int Octaves { get; set; } = 3;
    [Export(PropertyHint.Range, "0.0,1.0,0.01")] public float PositionJitter { get; set; } = 1.0f;
    [Export(PropertyHint.Range, "0.0,1.0,0.005")] public float DensityThreshold { get; set; } = 0.05f;
    [Export(PropertyHint.Range, "0.1,8.0,0.05")] public float DensityPower { get; set; } = 2.5f;
    [Export(PropertyHint.Range, "0.0,1.0,0.01")] public float MaxClusterProbability { get; set; } = 1.0f;
    [Export] public float MinClusterRadius { get; set; } = 0.5f;
    [Export] public float ClusterRadiusDecay { get; set; } = 0.2f;
    [Export] public float MaxClusterRadius { get; set; } = 3.0f;
    [Export] public float MinClusterElongation { get; set; } = 1.0f;
    [Export] public float MaxClusterElongation { get; set; } = 2.5f;
    [Export(PropertyHint.Range, "0.0,1.0,0.01")] public float FilamentAlignmentStrength { get; set; } = 0.7f;

    [ExportGroup("Cluster Astrophysics")]
    [Export] public double ClusterMassScale { get; set; } = 1.0;
    [Export] public double ClusterAgeScatter { get; set; } = 0.16;
    [Export] public double ClusterMetallicityOffsetDex { get; set; } = 0.0;
    [Export] public double ClusterRichnessScale { get; set; } = 1.0;
    [Export] public int MinGalaxiesPerCluster { get; set; } = 4;
    [Export] public int MaxGalaxiesPerCluster { get; set; } = 400;

    [ExportGroup("Galaxy Population")]
    [Export] public double SchechterMStarSolar { get; set; } = 6.5e10;
    [Export] public double SchechterAlpha { get; set; } = -1.15;
    [Export] public double GalaxyLogMassMin { get; set; } = 8.5;
    [Export] public double GalaxyLogMassMax { get; set; } = 11.7;
    [Export] public double BcgMassScale { get; set; } = 1.0;
    [Export] public double NfwConcentrationScale { get; set; } = 1.0;
    [Export(PropertyHint.Range, "-0.5,0.5,0.01")] public double EarlyTypeFractionBias { get; set; } = 0.0;
    [Export] public double GalaxyMetallicityOffsetDex { get; set; } = 0.0;
    [Export] public double GalaxyColorSaturation { get; set; } = 1.45;

    [ExportGroup("Streaming & Population Limits")]
    [Export] public int ChunkSpawnDistance { get; set; } = 5;
    [Export] public int ChunkDespawnDistance { get; set; } = 7;
    [Export] public float GalaxyPopulateDistance { get; set; } = 3.0f;
    [Export] public float GalaxyUnloadDistance { get; set; } = 3.25f;
    [Export] public int MaxPopulatedClusters { get; set; } = 96;

    public static GenerationContext CreateDefault() => new();

    public GenerationContext Clone() => new()
    {
        Seed = Seed,
        UniverseAgeGyr = UniverseAgeGyr,
        OmegaMatter = OmegaMatter,
        OmegaLambda = OmegaLambda,
        HubbleConstantH0 = HubbleConstantH0,
        ChunkSize = ChunkSize,
        RegionSize = RegionSize,
        VolumeScale = VolumeScale,
        FieldOrigin = FieldOrigin,

        CellsPerAxis = CellsPerAxis,
        Octaves = Octaves,
        PositionJitter = PositionJitter,
        DensityThreshold = DensityThreshold,
        DensityPower = DensityPower,
        MaxClusterProbability = MaxClusterProbability,
        MinClusterRadius = MinClusterRadius,
        ClusterRadiusDecay = ClusterRadiusDecay,
        MaxClusterRadius = MaxClusterRadius,
        MinClusterElongation = MinClusterElongation,
        MaxClusterElongation = MaxClusterElongation,
        FilamentAlignmentStrength = FilamentAlignmentStrength,

        ClusterMassScale = ClusterMassScale,
        ClusterAgeScatter = ClusterAgeScatter,
        ClusterMetallicityOffsetDex = ClusterMetallicityOffsetDex,
        ClusterRichnessScale = ClusterRichnessScale,
        MinGalaxiesPerCluster = MinGalaxiesPerCluster,
        MaxGalaxiesPerCluster = MaxGalaxiesPerCluster,

        SchechterMStarSolar = SchechterMStarSolar,
        SchechterAlpha = SchechterAlpha,
        GalaxyLogMassMin = GalaxyLogMassMin,
        GalaxyLogMassMax = GalaxyLogMassMax,
        BcgMassScale = BcgMassScale,
        NfwConcentrationScale = NfwConcentrationScale,
        EarlyTypeFractionBias = EarlyTypeFractionBias,
        GalaxyMetallicityOffsetDex = GalaxyMetallicityOffsetDex,
        GalaxyColorSaturation = GalaxyColorSaturation,

        ChunkSpawnDistance = ChunkSpawnDistance,
        ChunkDespawnDistance = ChunkDespawnDistance,
        GalaxyPopulateDistance = GalaxyPopulateDistance,
        GalaxyUnloadDistance = GalaxyUnloadDistance,
        MaxPopulatedClusters = MaxPopulatedClusters
    };

    public int GetClampedCellsPerAxis() => Math.Clamp(CellsPerAxis, 1, 64);
    public int GetSafeOctaves() => Math.Max(1, Octaves);
    public float GetSafeChunkSize() => Mathf.Max(ChunkSize, 0.0001f);
    public float GetSafeRegionSize() => Mathf.Max(RegionSize, 0.0001f);
    public double GetSafeUniverseAgeGyr() => Math.Max(UniverseAgeGyr, 0.5);
    public double GetSafeOmegaMatter() => Math.Clamp(OmegaMatter, 0.01, 0.99);
    public double GetSafeOmegaLambda() => Math.Max(OmegaLambda, 1e-4);
    public double GetSafeHubbleConstantH0() => Math.Max(HubbleConstantH0, 1.0);
    public int GetSafeMinGalaxiesPerCluster() => Math.Max(1, MinGalaxiesPerCluster);
    public int GetSafeMaxGalaxiesPerCluster() => Math.Max(GetSafeMinGalaxiesPerCluster(), MaxGalaxiesPerCluster);
    public int GetSafeChunkRenderDistance() => Math.Max(0, ChunkSpawnDistance);
    public int GetSafeChunkLoadDistance() => GetSafeChunkRenderDistance() + 1;
    public int GetSafeChunkSpawnDistance() => GetSafeChunkRenderDistance();
    public int GetSafeChunkDespawnDistance() => Math.Max(GetSafeChunkLoadDistance(), ChunkDespawnDistance);
    public float GetSafeGalaxyPopulateDistance() => Mathf.Max(GalaxyPopulateDistance, 0.01f);
    public float GetSafeGalaxyUnloadDistance() => Mathf.Max(GetSafeGalaxyPopulateDistance(), GalaxyUnloadDistance);
    public int GetSafeMaxPopulatedClusters() => Math.Max(1, MaxPopulatedClusters);
}
