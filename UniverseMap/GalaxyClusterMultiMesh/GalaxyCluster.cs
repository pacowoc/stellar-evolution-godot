using System;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// Represents an individual galaxy cluster within a chunk.
/// Derives from RefCounted so it can be passed across Godot signals and variants.
/// </summary>
[GlobalClass]
public partial class GalaxyCluster : RefCounted
{
    public Vector3 Position { get; init; }
    public float Radius { get; init; }
    public Quaternion Orientation { get; init; }
    public float Elongation { get; init; }
    public Vector3I Chunk { get; init; }
    public Vector3I Location { get; init; }

    public GalaxyCluster()
    {
    }

    public GalaxyCluster(
        Vector3 position,
        float radius,
        Quaternion orientation,
        float elongation,
        Vector3I chunk,
        Vector3I location
    )
    {
        Position = position;
        Radius = radius;
        Orientation = orientation;
        Elongation = elongation;
        Chunk = chunk;
        Location = location;
    }

    /// <summary>
    /// Procedurally generated name for this cluster based on its chunk and cell location.
    /// </summary>
    public string Name => CelestialNameGenerator.Generate((ulong)HashCode.Combine(Chunk, Location));

    /// <summary>
    /// Computes the cluster's world position given the chunk size.
    /// </summary>
    public Vector3 GetWorldPosition(float chunkSize = 1.0f) =>
        (Vector3)Chunk * chunkSize + Position * chunkSize;

    public override string ToString() =>
        $"{Name} (Chunk={Chunk}, Cell={Location}, Pos={Position}, R={Radius:F2})";
}
