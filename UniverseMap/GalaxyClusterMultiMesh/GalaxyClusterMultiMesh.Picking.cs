using Godot;
using System.Collections.Generic;

namespace StellarEvolution.UniverseMap;

public partial class GalaxyClusterMultiMesh
{
    // ============================================================
    // Picking
    // ============================================================

    private void UpdateHover()
    {
        Camera3D? camera =
            GetViewport().GetCamera3D();

        if (camera == null)
            return;

        Vector2 mouse =
            GetViewport().GetMousePosition();

        ClusterHit? result =
            FindNearestCluster(
                camera.ProjectRayOrigin(mouse),
                camera.ProjectRayNormal(mouse)
            );

        int newIndex =
            result?.InstanceIndex ?? -1;

        if (newIndex == _hoveredClusterIndex)
            return;

        if (_hoveredClusterIndex != -1)
        {
            SetClusterHovered(
                _hoveredClusterIndex,
                false
            );
        }

        if (newIndex != -1)
        {
            SetClusterHovered(
                newIndex,
                true
            );
        }

        _hoveredClusterIndex =
            newIndex;
    }

    private ClusterHit? FindNearestCluster(
        Vector3 rayOrigin,
        Vector3 rayDirection)
    {
        int nearestIndex = -1;

        float nearestDistance =
            float.PositiveInfinity;

        Vector3 worldScale =
            GlobalTransform.Basis.Scale;

        float maxScale =
            Mathf.Max(
                worldScale.X,
                Mathf.Max(
                    worldScale.Y,
                    worldScale.Z
                )
            );

        for (
            int instanceIndex = 0;
            instanceIndex < _instanceClusterLookup.Count;
            instanceIndex++)
        {
            InstanceClusterLookup lookup =
                _instanceClusterLookup[
                    instanceIndex
                ];

            if (!_clusterChunks.TryGetValue(
                    lookup.Chunk,
                    out List<Cluster>? clusters))
            {
                continue;
            }

            if (
                lookup.ClusterIndex < 0 ||
                lookup.ClusterIndex >= clusters.Count
            )
            {
                continue;
            }

            Cluster cluster =
                clusters[lookup.ClusterIndex];

            Vector3I relativeChunk =
                lookup.Chunk -
                _activeChunkCoordinate;

            Vector3 localPosition =
                (Vector3)relativeChunk +
                cluster.Position;

            Vector3 center =
                ToGlobal(localPosition);

            float radius =
                cluster.Radius *
                Mathf.Max(
                    1.0f,
                    cluster.Elongation
                ) /
                RegionSize *
                maxScale *
                PickingRadiusMultiplier;

            float distance =
                RaySphereIntersection(
                    rayOrigin,
                    rayDirection,
                    center,
                    radius
                );

            if (
                distance >= 0.0f &&
                distance < nearestDistance
            )
            {
                nearestDistance = distance;
                nearestIndex = instanceIndex;
            }
        }

        if (nearestIndex == -1)
            return null;

        return new ClusterHit(
            nearestIndex,
            nearestDistance
        );
    }

    private static float RaySphereIntersection(
        Vector3 rayOrigin,
        Vector3 rayDirection,
        Vector3 center,
        float radius)
    {
        Vector3 oc =
            rayOrigin - center;

        float a =
            rayDirection.Dot(
                rayDirection
            );

        float b =
            2.0f *
            oc.Dot(rayDirection);

        float c =
            oc.Dot(oc) -
            radius * radius;

        float discriminant =
            b * b -
            4.0f *
            a *
            c;

        if (discriminant < 0.0f)
            return -1.0f;

        float sqrtD =
            Mathf.Sqrt(discriminant);

        float t1 =
            (-b - sqrtD) /
            (2.0f * a);

        float t2 =
            (-b + sqrtD) /
            (2.0f * a);

        if (t2 < 0.0f)
            return -1.0f;

        return t1 >= 0.0f
            ? t1
            : t2;
    }

    private void SetClusterHovered(
        int index,
        bool hovered)
    {
        if (Multimesh == null)
            return;

        if (
            index < 0 ||
            index >= Multimesh.InstanceCount
        )
        {
            return;
        }

        if (index >= _instanceClusterLookup.Count)
            return;

        InstanceClusterLookup lookup =
            _instanceClusterLookup[index];

        if (!_clusterChunks.TryGetValue(
                lookup.Chunk,
                out List<Cluster>? clusters))
        {
            return;
        }

        if (
            lookup.ClusterIndex < 0 ||
            lookup.ClusterIndex >= clusters.Count
        )
        {
            return;
        }

        Cluster cluster =
            clusters[lookup.ClusterIndex];

        Multimesh.SetInstanceColor(
            index,
            hovered
                ? PickingHighlightColor
                : GetClusterBaseColor(
                    cluster.Radius
                )
        );
    }

    // ============================================================
    // Reporting
    // ============================================================

    private void ReportCluster(
        int instanceIndex)
    {
        if (
            instanceIndex < 0 ||
            instanceIndex >=
                _instanceClusterLookup.Count
        )
        {
            return;
        }

        InstanceClusterLookup lookup =
            _instanceClusterLookup[
                instanceIndex
            ];

        if (!_clusterChunks.TryGetValue(
                lookup.Chunk,
                out List<Cluster>? clusters))
        {
            return;
        }

        if (
            lookup.ClusterIndex < 0 ||
            lookup.ClusterIndex >= clusters.Count
        )
        {
            return;
        }

        Cluster cluster =
            clusters[lookup.ClusterIndex];

        GD.Print(
            "========================================"
        );

        GD.Print(
            "Galaxy Cluster Selected"
        );

        GD.Print(
            "========================================"
        );

        GD.Print(
            "MultiMesh Instance: ",
            instanceIndex
        );

        GD.Print(
            "Absolute Chunk: ",
            lookup.Chunk
        );

        GD.Print(
            "Cluster Index: ",
            lookup.ClusterIndex
        );

        GD.Print(
            "Local position: ",
            cluster.Position
        );

        GD.Print(
            "Hierarchical location: ",
            $"[{lookup.Chunk}, {cluster.Location}]"
        );

        GD.Print(
            "Radius: ",
            cluster.Radius
        );

        GD.Print(
            "Elongation: ",
            cluster.Elongation
        );

        GD.Print(
            "Orientation: ",
            cluster.Orientation
        );

        GD.Print(
            "========================================"
        );
    }

    public override void _UnhandledInput(
        InputEvent @event)
    {
        if (GetCurrentLayer() < PickingMinLayer)
            return;

        if (
            @event is InputEventMouseButton mouseButton &&
            mouseButton.ButtonIndex == MouseButton.Left &&
            mouseButton.Pressed &&
            _hoveredClusterIndex != -1
        )
        {
            ReportCluster(
                _hoveredClusterIndex
            );
        }
    }
}