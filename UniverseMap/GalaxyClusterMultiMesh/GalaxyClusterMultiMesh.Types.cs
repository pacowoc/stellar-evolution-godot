using Godot;

namespace StellarEvolution.UniverseMap;

public partial class GalaxyClusterMultiMesh
{
    protected sealed class Cluster
    {
        public Vector3 Position { get; }
        public float Radius { get; }
        public Quaternion Orientation { get; }
        public float Elongation { get; }
        public Vector3I Location { get; }
        public Vector3I ChunkCoordinate { get; }

        public Cluster(
            Vector3 position,
            float radius,
            Quaternion orientation,
            float elongation,
            Vector3I location,
            Vector3I chunkCoordinate)
        {
            Position = position;
            Radius = radius;
            Orientation = orientation;
            Elongation = elongation;
            Location = location;
            ChunkCoordinate = chunkCoordinate;
        }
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