using Godot;
using System.Collections.Generic;

namespace StellarEvolution.UniverseMap;

public partial class GalaxyClusterMultiMesh : MultiMeshInstance3D
{
    [ExportGroup("Region")]
    [Export] public float RegionSize { get; set; } = 100.0f;
    [Export] public int CellsPerAxis { get; set; } = 27;
    [Export] public Vector3 VolumeSize { get; set; } = Vector3.One;
    [Export] public float DefaultZoom { get; set; } = 1.0f;

    [ExportGroup("Density Sampling")]
    [Export] public int Octaves { get; set; } = 3;

    [Export(PropertyHint.Range, "0.0,1.0,0.001")]
    public float DensityThreshold { get; set; } = 0.05f;

    [Export] public float DensityPower { get; set; } = 2.5f;

    [Export(PropertyHint.Range, "0.0,1.0,0.001")]
    public float MaxClusterProbability { get; set; } = 1.0f;

    [ExportGroup("Cluster Generation")]
    [Export] public float MinRadius { get; set; } = 0.5f;
    [Export] public float RadiusDecay { get; set; } = 0.2f;
    [Export] public float MaxRadius { get; set; } = 3.0f;

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float PositionJitter { get; set; } = 1.0f;

    [ExportGroup("Cluster Shape")]
    [Export] public float MinElongation { get; set; } = 1.0f;
    [Export] public float MaxElongation { get; set; } = 2.5f;

    [ExportGroup("Filament Alignment")]
    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float AlignmentStrength { get; set; } = 0.7f;

    [ExportGroup("Sphere")]
    [Export(PropertyHint.Range, "4,64,1")]
    public int SphereRadialSegments { get; set; } = 12;

    [Export(PropertyHint.Range, "2,32,1")]
    public int SphereRings { get; set; } = 6;

    [ExportGroup("Rendering")]
    [Export] public float EmissionMultiplier { get; set; } = 5.0f;

    [Export] public Color ClusterColor { get; set; }
        = new Color(1.0f, 0.754f, 0.396f);

    [Export] public Color ClusterColor2 { get; set; }
        = Colors.White;

    [Export] public Color ClusterColor3 { get; set; }
        = new Color(0.479f, 0.864f, 1.0f);

    [ExportGroup("Picking")]
    [Export] public int PickingMinLayer { get; set; } = 4;

    [Export] public Color PickingHighlightColor { get; set; }
        = Colors.Red;

    [Export] public float PickingRadiusMultiplier { get; set; } = 1.0f;

    // ============================================================
    // Constants
    // ============================================================

    protected const int ClusterStartLayer = 3;
    protected const int ClusterStartIndex = ClusterStartLayer - 1;

    protected const int ChunkRadius = 1;
    protected const int ChunkDiameter = 3;
    protected const int WorkgroupSize = 8;

    protected const int ClusterGpuStride = 64;
    protected const int ClusterCountSize = 4;

    // ============================================================
    // References
    // ============================================================

    protected UniverseMapState? _universeMapState;

    protected RenderingDevice? _rd;

    protected Rid _computeShader;
    protected Rid _pipeline;
    protected Rid _clusterBuffer;
    protected Rid _clusterCountBuffer;
    protected Rid _paramsBuffer;
    protected Rid _uniformSet;

    protected SphereMesh? _sphereMesh;
    protected ShaderMaterial? _clusterMaterial;

    // ============================================================
    // State
    // ============================================================

    protected readonly Dictionary<Vector3I, List<Cluster>>
        _clusterChunks = new();

    protected Vector3I _activeChunkCoordinate = Vector3I.Zero;

    protected readonly List<InstanceClusterLookup>
        _instanceClusterLookup = new();

    protected int _hoveredClusterIndex = -1;

    protected bool _isInitialized = false;

    // ============================================================
    // Lifecycle
    // ============================================================

    public override void _Ready()
    {
        Visible = false;

        _universeMapState =
            GetParent()
                ?.GetParent()
                ?.GetNodeOrNull<UniverseMapState>("UniverseMapState");

        if (_universeMapState == null)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: UniverseMapState not found."
            );
            return;
        }

        _universeMapState.UniverseOriginChanged +=
            OnUniverseMapStateUniverseOriginChanged;

        _universeMapState.UniverseLayerChanged +=
            OnUniverseMapStateUniverseLayerChanged;

        SetupMesh();

        _rd = RenderingServer.CreateLocalRenderingDevice();

        if (_rd == null)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: RenderingDevice unavailable."
            );
            return;
        }

        GD.Print(
            "GalaxyClusterMultiMesh GPU: ",
            _rd.GetDeviceName()
        );

        SetupComputeShader();

        if (!_pipeline.IsValid)
        {
            GD.PushError(
                "GalaxyClusterMultiMesh: Compute pipeline initialization failed."
            );
            return;
        }

        _isInitialized = true;

        UpdateLayer();
    }

    public override void _ExitTree()
    {
        Cleanup();
    }

    public override void _Process(double delta)
    {
        if (GetCurrentLayer() < PickingMinLayer)
        {
            _hoveredClusterIndex = -1;
            return;
        }

        if (Visible)
            UpdateHover();
        else
            _hoveredClusterIndex = -1;
    }

    // ============================================================
    // Layer / coordinates
    // ============================================================

    protected int GetCurrentLayer()
    {
        return _universeMapState?.CoordLayers.Count ?? 0;
    }

    protected float GetZoomFactor()
    {
        int layer = GetCurrentLayer();

        if (layer <= ClusterStartLayer)
            return 1.0f;

        return Mathf.Pow(
            3.0f,
            layer - ClusterStartLayer
        );
    }

    protected Vector3I GetAbsoluteLayer3Coordinate()
    {
        if (_universeMapState == null)
            return Vector3I.Zero;

        if (_universeMapState.CoordLayers.Count < ClusterStartLayer)
            return Vector3I.Zero;

        Vector3I result = Vector3I.Zero;

        for (int i = 0; i < ClusterStartLayer; i++)
        {
            Vector3I coordinate =
                _universeMapState.CoordLayers[i];

            int exponent = ClusterStartIndex - i;

            int scaleFactor =
                (int)Mathf.Pow(3.0f, exponent);

            result += coordinate * scaleFactor;
        }

        return result;
    }

    protected Vector3 GetLayer3RelativeCoordinate()
    {
        if (_universeMapState == null)
            return Vector3.Zero;

        Vector3 result = Vector3.Zero;

        int layer3Index = ClusterStartIndex;

        for (
            int i = layer3Index + 1;
            i < _universeMapState.CoordLayers.Count;
            i++)
        {
            Vector3I coordinate =
                _universeMapState.CoordLayers[i];

            float scaleFactor =
                Mathf.Pow(
                    3.0f,
                    -(i - layer3Index)
                );

            result +=
                (Vector3)coordinate *
                scaleFactor;
        }

        return result;
    }

    // ============================================================
    // Chunk streaming
    // ============================================================

    protected List<Vector3I> GetRequiredChunkCoordinates(
        Vector3I center)
    {
        List<Vector3I> result = new();

        if (_universeMapState == null)
            return result;

        if (_universeMapState.CoordLayers.Count <= ClusterStartLayer)
        {
            for (int z = -ChunkRadius; z <= ChunkRadius; z++)
            {
                for (int y = -ChunkRadius; y <= ChunkRadius; y++)
                {
                    for (int x = -ChunkRadius; x <= ChunkRadius; x++)
                    {
                        result.Add(
                            center + new Vector3I(x, y, z)
                        );
                    }
                }
            }
        }
        else
        {
            result.Add(center);
        }

        return result;
    }

    protected void UpdateChunkWindow()
    {
        Vector3I newCenter =
            GetAbsoluteLayer3Coordinate();

        List<Vector3I> required =
            GetRequiredChunkCoordinates(newCenter);

        HashSet<Vector3I> requiredSet =
            new(required);

        foreach (Vector3I chunkCoordinate in required)
        {
            if (_clusterChunks.ContainsKey(chunkCoordinate))
                continue;

            GD.Print(
                "GalaxyClusterMultiMesh: generating chunk ",
                chunkCoordinate
            );

            _clusterChunks[chunkCoordinate] =
                GenerateChunk(chunkCoordinate);
        }

        List<Vector3I> oldCoordinates =
            new(_clusterChunks.Keys);

        foreach (Vector3I oldCoordinate in oldCoordinates)
        {
            if (!requiredSet.Contains(oldCoordinate))
                _clusterChunks.Remove(oldCoordinate);
        }

        _activeChunkCoordinate = newCenter;

        GD.Print(
            "GalaxyClusterMultiMesh: active chunk = ",
            _activeChunkCoordinate,
            " | cached chunks = ",
            _clusterChunks.Count
        );

        Rebuild();
    }

    protected void UpdateLayer()
    {
        if (GetCurrentLayer() < ClusterStartLayer)
        {
            Visible = false;

            if (Multimesh != null)
                Multimesh.InstanceCount = 0;

            _clusterChunks.Clear();
            _instanceClusterLookup.Clear();

            return;
        }

        UpdateChunkWindow();
        UpdateClusterTransform();

        Visible = true;
    }

    protected void Refresh()
    {
        if (GetCurrentLayer() < ClusterStartLayer)
        {
            Visible = false;

            if (Multimesh != null)
                Multimesh.InstanceCount = 0;

            _clusterChunks.Clear();
            _instanceClusterLookup.Clear();
            _hoveredClusterIndex = -1;

            return;
        }

        if (_hoveredClusterIndex != -1)
        {
            SetClusterHovered(
                _hoveredClusterIndex,
                false
            );
        }

        _hoveredClusterIndex = -1;

        UpdateChunkWindow();
        UpdateClusterTransform();

        Visible = true;
    }

    protected void UpdateClusterTransform()
    {
        if (GetCurrentLayer() < ClusterStartLayer)
            return;

        float zoom = GetZoomFactor();
        Vector3 offset = GetLayer3RelativeCoordinate();

        Position = -offset * zoom;
        Scale = Vector3.One * zoom;
    }

    // ============================================================
    // Signals
    // ============================================================

    private void OnUniverseMapStateUniverseOriginChanged()
    {
        Refresh();
    }

    private void OnUniverseMapStateUniverseLayerChanged()
    {
        if (_hoveredClusterIndex != -1)
        {
            SetClusterHovered(
                _hoveredClusterIndex,
                false
            );
        }

        _hoveredClusterIndex = -1;

        Refresh();
    }

    // ============================================================
    // Cleanup
    // ============================================================

    protected void Cleanup()
    {
        if (_universeMapState != null)
        {
            _universeMapState.UniverseOriginChanged -=
                OnUniverseMapStateUniverseOriginChanged;

            _universeMapState.UniverseLayerChanged -=
                OnUniverseMapStateUniverseLayerChanged;
        }

        if (_rd == null)
            return;

        _rd.Submit();
        _rd.Sync();

        Rid[] resources =
        [
            _uniformSet,
            _clusterBuffer,
            _clusterCountBuffer,
            _paramsBuffer,
            _pipeline,
            _computeShader
        ];

        foreach (Rid resource in resources)
        {
            if (resource.IsValid)
                _rd.FreeRid(resource);
        }

        _uniformSet = new Rid();
        _clusterBuffer = new Rid();
        _clusterCountBuffer = new Rid();
        _paramsBuffer = new Rid();
        _pipeline = new Rid();
        _computeShader = new Rid();

        _clusterChunks.Clear();
        _instanceClusterLookup.Clear();

        _isInitialized = false;
    }
}