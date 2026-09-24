using StellarEvolution.UI.Utils;
using static StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;
namespace StellarEvolution;
public sealed class ClusterView(Cluster c)
    {
        public readonly Cluster cluster = c;
        public string name = GetName(c);

        private static string GetName(Cluster cluster)
        {
            return CelestialNameGenerator.Generate((ulong)cluster.GetHashCode());
        }
    }