using Godot;

namespace StellarEvolution.UniverseMap;

public partial class GalaxyClusterMultiMesh
{
    public sealed class Cluster(
        Vector3 position,
        float radius,
        Quaternion orientation,
        float elongation,
        Vector3I location,
        Vector3I chunkCoordinate
    )
    {
        public Vector3 Position { get; } = position;
        public float Radius { get; } = radius;
        public Quaternion Orientation { get; } = orientation;
        public float Elongation { get; } = elongation;
        public Vector3I Location { get; } = location;
        public Vector3I ChunkCoordinate { get; } = chunkCoordinate;
    }

    protected readonly record struct InstanceClusterLookup(
        Vector3I Chunk,
        int ClusterIndex
    );

    private readonly record struct ClusterHit(
        int InstanceIndex,
        float Distance
    );
}