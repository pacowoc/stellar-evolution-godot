using Godot;
using StellarEvolution.UniverseMap;
using System;
using System.Collections.Generic;
using static StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

namespace StellarEvolution.UI;

public partial class CelestialObjTree : Tree
{

    private readonly List<ClusterView> _clusterViews = [];

    [Export] public GalaxyClusterMultiMesh _clusterSource = null!;

    private TreeItem? _root;

    public override void _Ready()
    {
        Columns = 1;

        _root = CreateItem();
        _root.SetText(0, "Object List");

        _clusterSource.ClusterRefresh += SetClusters;
    }

    private void SetClusters()
    {
        Clear();
        _root = CreateItem();
        _root.SetText(0, "Object List");

        List<ClusterView> temp = [];

        foreach (IEnumerable<Cluster> clusterChunk in _clusterSource.ClusterChunks.Values)
        {
            foreach (Cluster cluster in clusterChunk)
            {
                temp.Add(new ClusterView(cluster));
            }
        }

        temp.Sort((a, b) => a.name.CompareTo(b.name));

        foreach (ClusterView clusterView in temp)
        {
            AddCluster(clusterView);
        }
    }

    private TreeItem AddCluster(ClusterView cluster)
    {
        TreeItem item = CreateItem(_root);

        item.SetText(0, cluster.name);

        _clusterViews.Add(cluster);

        item.SetMetadata(0, _clusterViews.Count - 1);
        
        return item;
    }

    private ClusterView? GetCluster(TreeItem item)
    {
        int metadata = (int)item.GetMetadata(0);

        return _clusterViews[metadata];
    }

    private void Cleanup()
    {
        _clusterSource.ClusterRefresh -= SetClusters;
    }
}