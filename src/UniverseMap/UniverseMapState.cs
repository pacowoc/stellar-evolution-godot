using Godot;
using StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

namespace StellarEvolution.UniverseMap;

/// <summary>
/// Full immutable snapshot of a selected galaxy and its mother cluster, preserved
/// across full scene unloads between cluster-level and galaxy-level views.
/// </summary>
public sealed record GalaxySceneSnapshot(
    string Name,
    ulong Seed,
    int IndexInCluster,
    string Morphology,
    double StellarMassSolar,
    double AgeGyr,
    double MetallicityFeH,
    double MetallicitySolar,
    double EffectiveRadiusKpc,
    double StarFormationRate,
    double PeculiarSpeedKmS,
    double ColorIndexBV,
    double EffectiveTemperatureK,
    Color AverageColor,
    float NormalizedClusterRadius,
    Vector3 LocalOffsetWorldUnits,
    GalaxyStructureParameters Structure,
    string MotherClusterName,
    ulong MotherClusterSeed,
    string MotherClusterClassification,
    string MotherClusterDynamicalState,
    double MotherClusterMassSolar,
    double MotherClusterAgeGyr,
    Vector3I MotherClusterChunk,
    Vector3I MotherClusterLocation,
    GenerationContext Context
)
{
    public static GalaxySceneSnapshot FromGalaxy(Galaxy galaxy, GenerationContext context)
    {
        GalaxyCluster cluster = galaxy.MotherCluster;
        GalaxyClusterProperties cp = cluster.GetProperties(context);

        return new GalaxySceneSnapshot(
            Name: galaxy.Name,
            Seed: galaxy.Seed,
            IndexInCluster: galaxy.IndexInCluster,
            Morphology: galaxy.Morphology,
            StellarMassSolar: galaxy.StellarMassSolar,
            AgeGyr: galaxy.AgeGyr,
            MetallicityFeH: galaxy.MetallicityFeH,
            MetallicitySolar: galaxy.MetallicitySolar,
            EffectiveRadiusKpc: galaxy.EffectiveRadiusKpc,
            StarFormationRate: galaxy.StarFormationRate,
            PeculiarSpeedKmS: galaxy.PeculiarSpeedKmS,
            ColorIndexBV: galaxy.ColorIndexBV,
            EffectiveTemperatureK: galaxy.EffectiveTemperatureK,
            AverageColor: galaxy.AverageColor,
            NormalizedClusterRadius: galaxy.NormalizedClusterRadius,
            LocalOffsetWorldUnits: galaxy.LocalOffsetWorldUnits,
            Structure: galaxy.Structure,
            MotherClusterName: cluster.Name,
            MotherClusterSeed: cluster.Seed,
            MotherClusterClassification: cp.Classification,
            MotherClusterDynamicalState: cp.DynamicalState,
            MotherClusterMassSolar: cp.MassSolar,
            MotherClusterAgeGyr: cp.AgeGyr,
            MotherClusterChunk: cluster.Chunk,
            MotherClusterLocation: cluster.Location,
            Context: context.Clone()
        );
    }
}

public static partial class UniverseMapState
{
    public const string ClusterScenePath = "res://src/UI/control.tscn";
    public const string GalaxyScenePath = "res://src/GalaxyView/galaxy_view.tscn";

    public static GenerationContext ActiveContext { get; set; } = GenerationContext.CreateDefault();

    public static long UniverseSeed
    {
        get => ActiveContext.Seed;
        set => ActiveContext.Seed = value;
    }

    public static bool HasSavedClusterState { get; private set; }
    public static Transform3D SavedCameraTransform { get; private set; } = Transform3D.Identity;
    public static float SavedCameraYaw { get; private set; }
    public static float SavedCameraPitch { get; private set; }
    public static bool SavedCameraSlowMode { get; private set; }
    public static Vector3I SavedMotherClusterChunk { get; private set; } = Vector3I.Zero;
    public static ulong SavedMotherClusterSeed { get; private set; }
    public static int SavedGalaxyIndex { get; private set; } = -1;
    public static GalaxySceneSnapshot? ActiveGalaxySnapshot { get; private set; }

    public static void SaveClusterSession(
        GenerationContext context,
        Transform3D cameraTransform,
        float cameraYaw,
        float cameraPitch,
        bool cameraSlowMode,
        Galaxy galaxy)
    {
        ActiveContext = context.Clone();
        SavedCameraTransform = cameraTransform;
        SavedCameraYaw = cameraYaw;
        SavedCameraPitch = cameraPitch;
        SavedCameraSlowMode = cameraSlowMode;
        SavedMotherClusterChunk = galaxy.MotherCluster.Chunk;
        SavedMotherClusterSeed = galaxy.MotherCluster.Seed;
        SavedGalaxyIndex = galaxy.IndexInCluster;
        ActiveGalaxySnapshot = GalaxySceneSnapshot.FromGalaxy(galaxy, ActiveContext);
        HasSavedClusterState = true;
    }

    public static void ClearSavedClusterState()
    {
        HasSavedClusterState = false;
        SavedGalaxyIndex = -1;
        SavedMotherClusterSeed = 0;
        SavedMotherClusterChunk = Vector3I.Zero;
    }
}
