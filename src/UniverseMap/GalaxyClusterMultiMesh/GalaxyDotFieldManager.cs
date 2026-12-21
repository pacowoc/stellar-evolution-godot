using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// Manages an independent <see cref="MultiMeshInstance3D"/> rendering member galaxies
/// as age-colored glowing dots inside nearby, visible galaxy clusters.
/// Galaxies are only populated while their mother cluster is close and visible in the
/// camera frustum, and are only selectable after selecting the mother cluster and pressing Enter.
/// </summary>
[GlobalClass]
public partial class GalaxyDotFieldManager : Node3D
{
    private const float AmbientDotAlpha = 0.90f;
    private const float DimmedOtherClusterAlpha = 0.22f;
    private const float InspectedDotAlpha = 1.0f;
    private const float HoverDotScaleMultiplier = 1.6f;
    private const float SelectedDotScaleMultiplier = 1.9f;
    private const float ClickDragThreshold = 5.0f;
    private const float ScaleRefreshMoveThresholdSq = 0.000625f;
    private const float RankHysteresisFactor = 0.85f;
    private const float FrustumEntryMargin = 0.06f;
    private const float FrustumExitMargin = 0.18f;

    [Export] public GalaxyClusterChunkManager? ChunkManager { get; set; }
    [Export] public GenerationContext? ContextOverride { get; set; }
    [Export] public float GalaxyClickableDistance { get; set; } = 1.0f;
    [Export] public float BaseDotWorldSize { get; set; } = 0.0018f;
    [Export] public float MinAngularDotSize { get; set; } = 0.0022f;
    [Export] public float PickingRadiusMultiplier { get; set; } = 2.2f;
    [Export] public float IconMinSizePx { get; set; } = 10.0f;
    [Export] public float IconMaxSizePx { get; set; } = 26.0f;
    [Export] public float IconFadeStartDistance { get; set; } = 3.0f;

    public GenerationContext Context => ContextOverride ?? ChunkManager?.Context ?? GenerationContext.Default;

    public float GalaxyPopulateDistance
    {
        get => Context.GetSafeGalaxyPopulateDistance();
        set => Context.GalaxyPopulateDistance = value;
    }

    public float GalaxyUnloadDistance
    {
        get => Context.GetSafeGalaxyUnloadDistance();
        set => Context.GalaxyUnloadDistance = value;
    }

    public int MaxPopulatedClusters
    {
        get => Context.GetSafeMaxPopulatedClusters();
        set => Context.MaxPopulatedClusters = value;
    }

    [Signal] public delegate void ClusterInspectionEnteredEventHandler(GalaxyCluster cluster);
    [Signal] public delegate void ClusterInspectionExitedEventHandler();
    [Signal] public delegate void GalaxyHoveredEventHandler(Galaxy galaxy);
    [Signal] public delegate void GalaxyUnhoveredEventHandler();
    [Signal] public delegate void GalaxySelectedEventHandler(Galaxy galaxy);
    [Signal] public delegate void GalaxyDeselectedEventHandler();

    public static readonly StringName SignalClusterInspectionEntered = "ClusterInspectionEntered";
    public static readonly StringName SignalClusterInspectionExited = "ClusterInspectionExited";
    public static readonly StringName SignalGalaxyHovered = "GalaxyHovered";
    public static readonly StringName SignalGalaxyUnhovered = "GalaxyUnhovered";
    public static readonly StringName SignalGalaxySelected = "GalaxySelected";
    public static readonly StringName SignalGalaxyDeselected = "GalaxyDeselected";

    private sealed class PopulatedCluster
    {
        public required GalaxyCluster Cluster { get; init; }
        public required Vector3I ChunkCoord { get; init; }
        public required int ClusterIndex { get; init; }
        public required List<Galaxy> Galaxies { get; init; }
        public int MultiMeshOffset { get; set; }
        public float LastAppliedBlend { get; set; } = -1.0f;
    }

    private MultiMeshInstance3D _multiMeshInstance = null!;
    private MultiMesh _multiMesh = null!;
    private CanvasLayer? _iconLayer;
    private GalaxyIconOverlay? _iconOverlay;

    private readonly Dictionary<ulong, PopulatedCluster> _populated = [];
    private readonly List<ulong> _toRemoveScratch = [];
    private readonly HashSet<ulong> _desiredSeedsScratch = [];
    private readonly List<(ulong Seed, GalaxyCluster Cluster, Vector3I ChunkCoord, int ClusterIndex, float DistSq)> _candidatesScratch = [];
    private readonly Plane[] _frustumPlanes = new Plane[6];
    private readonly float[] _frustumSigns = new float[6];
    private int _frustumPlaneCount;

    private bool _isDirty = false;
    private bool _hasLoggedFirstPopulation = false;
    private Vector3 _lastScaleCamPos = new(float.NaN, float.NaN, float.NaN);
    private bool _isLeftMouseDown = false;
    private Vector2 _leftMouseDownPos = Vector2.Zero;

    private GalaxyCluster? _inspectedCluster;
    private ulong _inspectedClusterSeed;
    private int _hoveredGalaxyIndex = -1;
    private int _selectedGalaxyIndex = -1;

    public bool IsInspectingCluster => _inspectedCluster != null;
    public bool IsHoveringGalaxy => IsInspectingCluster && _hoveredGalaxyIndex >= 0;
    public GalaxyCluster? InspectedCluster => _inspectedCluster;
    public int PopulatedClusterCount => _populated.Count;

    public Galaxy? SelectedGalaxy =>
        (_inspectedCluster != null &&
         _populated.TryGetValue(_inspectedClusterSeed, out PopulatedCluster? entry) &&
         _selectedGalaxyIndex >= 0 &&
         _selectedGalaxyIndex < entry.Galaxies.Count)
            ? entry.Galaxies[_selectedGalaxyIndex]
            : null;

    public override void _Ready()
    {
        SetupMultiMesh();
        SetupIconOverlay();

        if (ChunkManager == null)
        {
            ChunkManager = GetTree()?.Root.FindChild(
                "GalaxyClusterChunkManager",
                recursive: true,
                owned: false
            ) as GalaxyClusterChunkManager;
        }

        if (ChunkManager != null)
        {
            ChunkManager.ClusterSelected += OnMotherClusterSelected;
            ChunkManager.SelectionCleared += OnMotherSelectionCleared;
            ChunkManager.GenerationContextChanged += OnGenerationContextChanged;
        }
        else
        {
            GD.PushWarning("GalaxyDotFieldManager: GalaxyClusterChunkManager reference not found.");
        }
    }

    public override void _ExitTree()
    {
        if (ChunkManager != null && IsInstanceValid(ChunkManager))
        {
            foreach (PopulatedCluster entry in _populated.Values)
            {
                if (entry.ClusterIndex >= 0)
                {
                    ChunkManager.SetClusterPopulatedBlend(entry.ChunkCoord, entry.ClusterIndex, 0.0f);
                }
            }
            ChunkManager.ClusterSelected -= OnMotherClusterSelected;
            ChunkManager.SelectionCleared -= OnMotherSelectionCleared;
            ChunkManager.GenerationContextChanged -= OnGenerationContextChanged;
        }

        if (_iconLayer != null && IsInstanceValid(_iconLayer))
        {
            _iconLayer.QueueFree();
            _iconLayer = null;
            _iconOverlay = null;
        }
    }

    private void SetupIconOverlay()
    {
        SubViewport? subViewport = GetViewport() as SubViewport;
        SubViewportContainer? container = subViewport?.GetParent() as SubViewportContainer;
        Node? host = GetTree()?.CurrentScene ?? (Node?)container ?? GetTree()?.Root;

        _iconLayer = new CanvasLayer
        {
            Name = "GalaxyIconLayer",
            Layer = 5
        };

        _iconOverlay = new GalaxyIconOverlay();
        _iconOverlay.Configure(this, subViewport, container);
        _iconLayer.AddChild(_iconOverlay);

        host?.CallDeferred(Node.MethodName.AddChild, _iconLayer);
    }

    private void SetupMultiMesh()
    {
        var sphereMesh = new SphereMesh
        {
            Radius = 0.5f,
            Height = 1.0f,
            RadialSegments = 10,
            Rings = 5
        };

        Shader? shader = GD.Load<Shader>("res://src/shaders/galaxy_dot.gdshader");
        if (shader != null)
        {
            sphereMesh.Material = new ShaderMaterial
            {
                Shader = shader
            };
        }
        else
        {
            GD.PushError("GalaxyDotFieldManager: Failed to load res://src/shaders/galaxy_dot.gdshader");
        }

        Aabb initialBounds = new(-Vector3.One * 500.0f, Vector3.One * 1000.0f);
        _multiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = sphereMesh,
            CustomAabb = initialBounds
        };

        _multiMeshInstance = new MultiMeshInstance3D
        {
            Name = "GalaxyDotsMultiMesh",
            Multimesh = _multiMesh,
            CustomAabb = initialBounds,
            IgnoreOcclusionCulling = true,
            ExtraCullMargin = 1000.0f,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };

        AddChild(_multiMeshInstance);
    }

    public Camera3D? GetActiveCamera()
    {
        Camera3D? camera = ChunkManager?.TargetCamera;
        if (camera == null || !IsInstanceValid(camera))
        {
            camera = GetViewport()?.GetCamera3D();
        }
        return (camera != null && IsInstanceValid(camera)) ? camera : null;
    }

    public float ComputeIconSizePx(Galaxy g, float camDist, float scaleMult = 1.0f)
    {
        float distScale = Mathf.Clamp(11.5f / Mathf.Max(camDist, 0.22f), IconMinSizePx, IconMaxSizePx);
        float massFactor = Mathf.Clamp(0.75f + (g.VisualDotScale - 0.70f) * 0.42f, 0.75f, 1.45f);
        return Mathf.Clamp(distScale * massFactor * scaleMult, IconMinSizePx * 0.85f, IconMaxSizePx * 1.45f);
    }

    private static int GetMorphologySlot(string morphology) => morphology switch
    {
        "BCG (cD)" => 0,
        "Elliptical (E)" => 1,
        "Lenticular (S0)" => 2,
        "Spiral (S)" => 3,
        _ => 4
    };

    public void PopulateIconDrawList(Camera3D camera, List<GalaxyIconDrawItem> output)
    {
        output.Clear();
        if (ChunkManager == null || !IsInstanceValid(ChunkManager))
            return;

        Vector3 camPos = camera.GlobalPosition;
        float chunkSize = ChunkManager.ChunkSize;
        float fadeSpan = Mathf.Max(GalaxyPopulateDistance - IconFadeStartDistance, 0.01f);

        foreach (PopulatedCluster entry in _populated.Values)
        {
            bool isInspectedEntry = IsInspectingCluster && entry.Cluster.Seed == _inspectedClusterSeed;
            Vector3 clusterWorldPos = ChunkManager.ToGlobal(entry.Cluster.GetWorldPosition(chunkSize));
            float clusterDist = camPos.DistanceTo(clusterWorldPos);

            if (!isInspectedEntry && clusterDist >= GalaxyPopulateDistance)
                continue;

            float distFade = isInspectedEntry
                ? 1.0f
                : Mathf.Clamp(1.0f - (clusterDist - IconFadeStartDistance) / fadeSpan, 0.0f, 1.0f);
            if (distFade <= 0.01f)
                continue;

            float baseAlpha = !IsInspectingCluster
                ? AmbientDotAlpha * distFade
                : isInspectedEntry
                    ? InspectedDotAlpha
                    : DimmedOtherClusterAlpha * distFade;

            List<Galaxy> galaxies = entry.Galaxies;
            for (int i = 0; i < galaxies.Count; i++)
            {
                Galaxy g = galaxies[i];
                Vector3 worldPos = ChunkManager.ToGlobal(g.GetWorldPosition(chunkSize));
                if (camera.IsPositionBehind(worldPos))
                    continue;

                Vector2 vpPos = camera.UnprojectPosition(worldPos);
                float camDist = camPos.DistanceTo(worldPos);
                bool isHovered = isInspectedEntry && i == _hoveredGalaxyIndex;
                bool isSelected = isInspectedEntry && i == _selectedGalaxyIndex;
                float scaleMult = isSelected ? 1.40f : isHovered ? 1.30f : 1.0f;
                float iconSize = ComputeIconSizePx(g, camDist, scaleMult);
                Color tint = ComputeGalaxyColor(g, baseAlpha, isHovered, isSelected);

                output.Add(new GalaxyIconDrawItem(
                    g,
                    vpPos,
                    camDist,
                    iconSize,
                    tint,
                    GetMorphologySlot(g.Morphology),
                    isHovered,
                    isSelected
                ));
            }
        }
    }

    private static float ComputeGalaxyPhysicalDiameterUnits(Galaxy g)
    {
        // Real physical effective diameter (2 * R_e) in cluster world units (1 unit = 100 Mpc = 100,000 kpc)
        double diameterUnits = AstronomicalUnits.ConvertLength(
            g.EffectiveRadiusKpc * 2.0,
            LengthUnit.Kiloparsec,
            LengthUnit.GalaxyClusterUnit
        );
        return Mathf.Max((float)diameterUnits, 1e-6f);
    }

    private float ComputeDotDiameter(Galaxy g, Vector3 worldPos, Camera3D? camera, float scaleMult)
    {
        return ComputeGalaxyPhysicalDiameterUnits(g) * scaleMult;
    }

    public override void _Process(double delta)
    {
        if (ChunkManager == null || !IsInstanceValid(ChunkManager))
            return;

        Camera3D? camera = GetActiveCamera();
        if (camera == null)
            return;

        UpdatePopulatedClusters(camera);

        if (_isDirty)
        {
            RebuildMultiMesh(camera);
            _isDirty = false;
        }
        else if (_populated.Count > 0 &&
                 (float.IsNaN(_lastScaleCamPos.X) ||
                  camera.GlobalPosition.DistanceSquaredTo(_lastScaleCamPos) > ScaleRefreshMoveThresholdSq))
        {
            RefreshDotTransforms(camera);
        }

        if (IsInspectingCluster)
        {
            UpdateGalaxyHover(camera);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (ChunkManager == null || !IsInstanceValid(ChunkManager) || !IsInspectingCluster)
            return;

        if (@event is InputEventKey keyEvent &&
            keyEvent.Pressed &&
            !keyEvent.Echo &&
            (keyEvent.Keycode == Key.Enter || keyEvent.Keycode == Key.KpEnter))
        {
            if (SelectedGalaxy != null)
            {
                EnterSelectedGalaxyScene();
                GetViewport().SetInputAsHandled();
            }
            return;
        }

        if (@event is InputEventMouseButton mouseButton)
        {
            if (mouseButton.ButtonIndex == MouseButton.Right && mouseButton.Pressed)
            {
                if (_hoveredGalaxyIndex >= 0)
                {
                    SelectHoveredGalaxy();
                    GetViewport().SetInputAsHandled();
                }
            }
            else if (mouseButton.ButtonIndex == MouseButton.Left)
            {
                if (mouseButton.Pressed)
                {
                    _isLeftMouseDown = true;
                    _leftMouseDownPos = mouseButton.Position;
                }
                else if (_isLeftMouseDown)
                {
                    _isLeftMouseDown = false;
                    if (mouseButton.Position.DistanceTo(_leftMouseDownPos) <= ClickDragThreshold &&
                        _hoveredGalaxyIndex >= 0)
                    {
                        SelectHoveredGalaxy();
                    }
                }
            }
        }
    }

    private void OnMotherClusterSelected(GalaxyCluster cluster)
    {
        EnterClusterInspection(cluster, focusCamera: false);
    }

    public void EnterSelectedGalaxyScene()
    {
        Galaxy? galaxy = SelectedGalaxy;
        if (ChunkManager == null || !IsInstanceValid(ChunkManager) || galaxy == null)
            return;

        Transform3D camTransform = Transform3D.Identity;
        float camYaw = 0.0f;
        float camPitch = 0.0f;
        bool camSlowMode = true;

        if (ChunkManager.TargetCamera is OrbitCamera orbitCamera && IsInstanceValid(orbitCamera))
        {
            camTransform = orbitCamera.Transform;
            camYaw = orbitCamera.Yaw;
            camPitch = orbitCamera.Pitch;
            camSlowMode = orbitCamera.IsSlowMovementMode;
        }
        else if (GetActiveCamera() is Camera3D cam)
        {
            camTransform = cam.Transform;
        }

        UniverseMapState.SaveClusterSession(
            ChunkManager.Context,
            camTransform,
            camYaw,
            camPitch,
            camSlowMode,
            galaxy
        );

        Error err = GetTree().ChangeSceneToFile(UniverseMapState.GalaxyScenePath);
        if (err != Error.Ok)
        {
            GD.PushError($"GalaxyDotFieldManager: Failed to open galaxy scene ({err}).");
        }
    }

    public void RestoreSelection(GalaxyCluster cluster, int galaxyIndex)
    {
        if (ChunkManager == null || !IsInstanceValid(ChunkManager))
            return;

        _inspectedCluster = cluster;
        _inspectedClusterSeed = cluster.Seed;
        _hoveredGalaxyIndex = -1;
        _isLeftMouseDown = false;

        EnsureClusterPopulated(cluster);
        ChunkManager.SetInspectionMode(true);

        Galaxy? restoredGalaxy = null;
        if (_populated.TryGetValue(_inspectedClusterSeed, out PopulatedCluster? entry) &&
            galaxyIndex >= 0 &&
            galaxyIndex < entry.Galaxies.Count)
        {
            _selectedGalaxyIndex = galaxyIndex;
            restoredGalaxy = entry.Galaxies[galaxyIndex];
        }
        else
        {
            _selectedGalaxyIndex = -1;
        }

        _isDirty = true;
        RebuildMultiMesh(GetActiveCamera());
        _isDirty = false;

        if (ChunkManager.TargetCamera is OrbitCamera orbitCamera && IsInstanceValid(orbitCamera))
        {
            Vector3 targetWorld = restoredGalaxy != null
                ? ChunkManager.ToGlobal(restoredGalaxy.GetWorldPosition(ChunkManager.ChunkSize))
                : ChunkManager.ToGlobal(cluster.GetWorldPosition(ChunkManager.ChunkSize));
            orbitCamera.SetTarget(targetWorld, allowTargetZoom: restoredGalaxy == null);
            orbitCamera.SetSlowMovementMode(true);
        }

        EmitSignal(SignalClusterInspectionEntered, cluster);
        if (restoredGalaxy != null)
        {
            EmitSignal(SignalGalaxySelected, restoredGalaxy);
        }
    }

    public void EnterClusterInspection(GalaxyCluster cluster, bool focusCamera = true)
    {
        if (ChunkManager == null || !IsInstanceValid(ChunkManager))
            return;

        _inspectedCluster = cluster;
        _inspectedClusterSeed = cluster.Seed;
        _hoveredGalaxyIndex = -1;
        _selectedGalaxyIndex = -1;
        _isLeftMouseDown = false;

        EnsureClusterPopulated(cluster);
        ChunkManager.SetInspectionMode(true);

        _isDirty = true;
        RebuildMultiMesh(GetActiveCamera());
        _isDirty = false;

        if (focusCamera && ChunkManager.TargetCamera is OrbitCamera orbitCamera && IsInstanceValid(orbitCamera))
        {
            Vector3 worldPos = ChunkManager.ToGlobal(cluster.GetWorldPosition(ChunkManager.ChunkSize));
            float worldExtent = (cluster.Radius * Mathf.Max(1.0f, cluster.Elongation))
                                / Mathf.Max(ChunkManager.RegionSize, 0.0001f);
            orbitCamera.FocusOn(worldPos, worldExtent, distanceMultiplierOverride: 2.8f, minDistanceOverride: 0.05f);
        }

        EmitSignal(SignalClusterInspectionEntered, cluster);
    }

    public void ExitClusterInspection()
    {
        if (!IsInspectingCluster)
            return;

        bool hadGalaxySelection = _selectedGalaxyIndex >= 0;
        bool hadGalaxyHover = _hoveredGalaxyIndex >= 0;

        _inspectedCluster = null;
        _inspectedClusterSeed = 0;
        _hoveredGalaxyIndex = -1;
        _selectedGalaxyIndex = -1;
        _isLeftMouseDown = false;

        if (ChunkManager != null && IsInstanceValid(ChunkManager))
        {
            ChunkManager.SetInspectionMode(false);
        }

        _isDirty = true;

        if (hadGalaxyHover)
        {
            EmitSignal(SignalGalaxyUnhovered);
        }
        if (hadGalaxySelection)
        {
            EmitSignal(SignalGalaxyDeselected);
        }

        EmitSignal(SignalClusterInspectionExited);
    }

    public void ClearGalaxySelection()
    {
        if (_selectedGalaxyIndex < 0)
            return;

        int prevSelected = _selectedGalaxyIndex;
        _selectedGalaxyIndex = -1;

        if (_inspectedCluster != null && _populated.TryGetValue(_inspectedClusterSeed, out PopulatedCluster? entry))
        {
            RefreshSingleGalaxyVisual(entry, prevSelected);
        }

        if (_inspectedCluster != null && ChunkManager?.TargetCamera is OrbitCamera orbitCamera && IsInstanceValid(orbitCamera))
        {
            Vector3 worldPos = ChunkManager.ToGlobal(_inspectedCluster.GetWorldPosition(ChunkManager.ChunkSize));
            orbitCamera.SetTarget(worldPos);
        }

        EmitSignal(SignalGalaxyDeselected);
    }

    private void OnMotherSelectionCleared()
    {
        if (IsInspectingCluster)
        {
            ExitClusterInspection();
        }
    }

    private void OnGenerationContextChanged(GenerationContext context)
    {
        _populated.Clear();
        _inspectedCluster = null;
        _inspectedClusterSeed = 0;
        _hoveredGalaxyIndex = -1;
        _selectedGalaxyIndex = -1;
        _isLeftMouseDown = false;
        _isDirty = true;

        if (_multiMesh != null)
        {
            _multiMesh.InstanceCount = 0;
        }
    }

    private void EnsureClusterPopulated(GalaxyCluster cluster)
    {
        ulong seed = cluster.Seed;
        if (_populated.ContainsKey(seed))
            return;

        int clusterIndex = ChunkManager?.GetChunk(cluster.Chunk)?.Clusters.IndexOf(cluster) ?? -1;
        _populated[seed] = new PopulatedCluster
        {
            Cluster = cluster,
            ChunkCoord = cluster.Chunk,
            ClusterIndex = clusterIndex,
            Galaxies = Galaxy.GenerateForCluster(cluster, Context)
        };
        _isDirty = true;
    }

    private void UpdatePopulatedClusters(Camera3D camera)
    {
        if (ChunkManager == null)
            return;

        Vector3 camPos = camera.GlobalPosition;
        float chunkSize = ChunkManager.ChunkSize;
        float invRegion = 1.0f / Mathf.Max(ChunkManager.RegionSize, 0.0001f);
        float populateDistSq = GalaxyPopulateDistance * GalaxyPopulateDistance;
        float unloadDistSq = GalaxyUnloadDistance * GalaxyUnloadDistance;

        CacheFrustum(camera);

        // 1. Gather nearby visible candidate clusters inside the camera frustum with hysteresis
        _candidatesScratch.Clear();
        _desiredSeedsScratch.Clear();
        int maxChunkRadius = Mathf.CeilToInt(GalaxyUnloadDistance / Mathf.Max(chunkSize, 0.0001f)) + 1;
        int maxChunkDistSq = maxChunkRadius * maxChunkRadius;
        Vector3I camChunk = ChunkManager.GetCurrentCameraChunk();

        foreach (KeyValuePair<Vector3I, GalaxyClusterChunk> kvp in ChunkManager.ActiveChunks)
        {
            GalaxyClusterChunk chunk = kvp.Value;
            if (!IsInstanceValid(chunk) || !chunk.Visible)
                continue;

            Vector3I diff = kvp.Key - camChunk;
            if (diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z > maxChunkDistSq)
                continue;

            for (int i = 0; i < chunk.Clusters.Count; i++)
            {
                GalaxyCluster c = chunk.Clusters[i];
                bool alreadyPopulated = _populated.ContainsKey(c.Seed);
                Vector3 worldCenter = ChunkManager.ToGlobal(c.GetWorldPosition(chunkSize));
                float distSq = camPos.DistanceSquaredTo(worldCenter);
                float maxDistSq = alreadyPopulated ? unloadDistSq : populateDistSq;
                if (distSq > maxDistSq)
                    continue;

                float boundRadius = c.Radius * Mathf.Max(1.0f, c.Elongation) * invRegion;
                float frustumMargin = alreadyPopulated ? FrustumExitMargin : FrustumEntryMargin;
                if (!IsSphereInFrustum(camera, worldCenter, boundRadius, frustumMargin))
                    continue;

                float sortDistSq = alreadyPopulated ? distSq * RankHysteresisFactor : distSq;
                _candidatesScratch.Add((c.Seed, c, kvp.Key, i, sortDistSq));
            }
        }

        _candidatesScratch.Sort((a, b) => a.DistSq.CompareTo(b.DistSq));

        // 2. Pin the actively inspected cluster if its chunk is still active
        if (IsInspectingCluster &&
            _populated.TryGetValue(_inspectedClusterSeed, out PopulatedCluster? inspectedEntry) &&
            ChunkManager.ActiveChunks.ContainsKey(inspectedEntry.ChunkCoord))
        {
            _desiredSeedsScratch.Add(_inspectedClusterSeed);
        }

        // 3. Keep deterministically the closest visible clusters up to MaxPopulatedClusters
        int limit = Mathf.Max(1, MaxPopulatedClusters);
        for (int i = 0; i < _candidatesScratch.Count && _desiredSeedsScratch.Count < limit; i++)
        {
            var cand = _candidatesScratch[i];
            if (_desiredSeedsScratch.Add(cand.Seed) && !_populated.ContainsKey(cand.Seed))
            {
                _populated[cand.Seed] = new PopulatedCluster
                {
                    Cluster = cand.Cluster,
                    ChunkCoord = cand.ChunkCoord,
                    ClusterIndex = cand.ClusterIndex,
                    Galaxies = Galaxy.GenerateForCluster(cand.Cluster, Context)
                };
                _isDirty = true;
            }
        }

        // 4. Evict any cluster outside the desired set (farther, off-frustum, or beyond rank cutoff)
        _toRemoveScratch.Clear();
        foreach (ulong seed in _populated.Keys)
        {
            if (!_desiredSeedsScratch.Contains(seed))
            {
                _toRemoveScratch.Add(seed);
            }
        }

        foreach (ulong seed in _toRemoveScratch)
        {
            if (_populated.TryGetValue(seed, out PopulatedCluster? removed) && removed.ClusterIndex >= 0)
            {
                ChunkManager.SetClusterPopulatedBlend(removed.ChunkCoord, removed.ClusterIndex, 0.0f);
            }
            _populated.Remove(seed);
            _isDirty = true;
        }

        // 5. Cross-fade cluster sphere alpha inversely with galaxy icon fade-in
        float fadeSpan = Mathf.Max(GalaxyPopulateDistance - IconFadeStartDistance, 0.01f);
        foreach (PopulatedCluster entry in _populated.Values)
        {
            if (entry.ClusterIndex < 0)
                continue;

            bool isInspectedEntry = IsInspectingCluster && entry.Cluster.Seed == _inspectedClusterSeed;
            float blend;
            if (isInspectedEntry)
            {
                blend = 1.0f;
            }
            else
            {
                Vector3 clusterWorldPos = ChunkManager.ToGlobal(entry.Cluster.GetWorldPosition(chunkSize));
                float clusterDist = camPos.DistanceTo(clusterWorldPos);
                blend = clusterDist >= GalaxyPopulateDistance
                    ? 0.0f
                    : Mathf.Clamp(1.0f - (clusterDist - IconFadeStartDistance) / fadeSpan, 0.0f, 1.0f);
            }

            if (Mathf.Abs(blend - entry.LastAppliedBlend) > 0.01f)
            {
                entry.LastAppliedBlend = blend;
                ChunkManager.SetClusterPopulatedBlend(entry.ChunkCoord, entry.ClusterIndex, blend);
            }
        }
    }

    private void RebuildMultiMesh(Camera3D? camera)
    {
        if (ChunkManager == null)
            return;

        int totalCount = 0;
        foreach (PopulatedCluster entry in _populated.Values)
        {
            entry.MultiMeshOffset = totalCount;
            totalCount += entry.Galaxies.Count;
        }

        _multiMesh.InstanceCount = totalCount;
        if (totalCount == 0)
            return;

        float chunkSize = ChunkManager.ChunkSize;
        Vector3 minBound = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 maxBound = new(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        Vector3 sampleLocalPos = Vector3.Zero;
        float sampleScale = 0.0f;
        Color sampleColor = Colors.White;
        bool hasSample = false;

        foreach (PopulatedCluster entry in _populated.Values)
        {
            bool isInspectedEntry = IsInspectingCluster && entry.Cluster.Seed == _inspectedClusterSeed;
            float alpha = !IsInspectingCluster
                ? AmbientDotAlpha
                : isInspectedEntry
                    ? InspectedDotAlpha
                    : DimmedOtherClusterAlpha;

            int baseOffset = entry.MultiMeshOffset;
            List<Galaxy> galaxies = entry.Galaxies;

            for (int i = 0; i < galaxies.Count; i++)
            {
                Galaxy g = galaxies[i];
                bool isHovered = isInspectedEntry && i == _hoveredGalaxyIndex;
                bool isSelected = isInspectedEntry && i == _selectedGalaxyIndex;

                float scaleMult = isSelected
                    ? SelectedDotScaleMultiplier
                    : isHovered
                        ? HoverDotScaleMultiplier
                        : 1.0f;

                Vector3 worldPos = ChunkManager.ToGlobal(g.GetWorldPosition(chunkSize));
                Vector3 localPos = ToLocal(worldPos);
                float scale = ComputeDotDiameter(g, worldPos, camera, scaleMult);
                Color color = ComputeGalaxyColor(g, alpha, isHovered, isSelected);

                minBound = new Vector3(
                    Mathf.Min(minBound.X, localPos.X),
                    Mathf.Min(minBound.Y, localPos.Y),
                    Mathf.Min(minBound.Z, localPos.Z)
                );
                maxBound = new Vector3(
                    Mathf.Max(maxBound.X, localPos.X),
                    Mathf.Max(maxBound.Y, localPos.Y),
                    Mathf.Max(maxBound.Z, localPos.Z)
                );

                Basis basis = Basis.Identity.Scaled(new Vector3(scale, scale, scale));
                _multiMesh.SetInstanceTransform(baseOffset + i, new Transform3D(basis, localPos));
                _multiMesh.SetInstanceColor(baseOffset + i, color);

                if (!hasSample)
                {
                    sampleLocalPos = localPos;
                    sampleScale = scale;
                    sampleColor = color;
                    hasSample = true;
                }
            }
        }

        Vector3 pad = Vector3.One * (BaseDotWorldSize * 4.0f + 0.05f);
        Aabb bounds = new(minBound - pad, (maxBound - minBound) + pad * 2.0f);
        _multiMesh.CustomAabb = bounds;
        _multiMeshInstance.CustomAabb = bounds;

        if (camera != null && IsInstanceValid(camera))
        {
            _lastScaleCamPos = camera.GlobalPosition;
        }

        if (!_hasLoggedFirstPopulation)
        {
            _hasLoggedFirstPopulation = true;
            GD.Print($"GalaxyDotFieldManager: Populated {_populated.Count} visible clusters ({totalCount} galaxy dots). Sample pos={sampleLocalPos}, scale={sampleScale:F4}, color={sampleColor}");
        }
    }

    private void RefreshDotTransforms(Camera3D camera)
    {
        if (ChunkManager == null)
            return;

        float chunkSize = ChunkManager.ChunkSize;
        int instanceCount = _multiMesh.InstanceCount;

        foreach (PopulatedCluster entry in _populated.Values)
        {
            bool isInspectedEntry = IsInspectingCluster && entry.Cluster.Seed == _inspectedClusterSeed;
            int baseOffset = entry.MultiMeshOffset;
            List<Galaxy> galaxies = entry.Galaxies;

            for (int i = 0; i < galaxies.Count; i++)
            {
                int mmIndex = baseOffset + i;
                if (mmIndex >= instanceCount)
                    break;

                Galaxy g = galaxies[i];
                bool isHovered = isInspectedEntry && i == _hoveredGalaxyIndex;
                bool isSelected = isInspectedEntry && i == _selectedGalaxyIndex;

                float scaleMult = isSelected
                    ? SelectedDotScaleMultiplier
                    : isHovered
                        ? HoverDotScaleMultiplier
                        : 1.0f;

                Vector3 worldPos = ChunkManager.ToGlobal(g.GetWorldPosition(chunkSize));
                Vector3 localPos = ToLocal(worldPos);
                float scale = ComputeDotDiameter(g, worldPos, camera, scaleMult);

                Basis basis = Basis.Identity.Scaled(new Vector3(scale, scale, scale));
                _multiMesh.SetInstanceTransform(mmIndex, new Transform3D(basis, localPos));
            }
        }

        _lastScaleCamPos = camera.GlobalPosition;
    }

    private void RefreshSingleGalaxyVisual(PopulatedCluster entry, int galaxyIndex)
    {
        if (ChunkManager == null || galaxyIndex < 0 || galaxyIndex >= entry.Galaxies.Count)
            return;

        int mmIndex = entry.MultiMeshOffset + galaxyIndex;
        if (mmIndex < 0 || mmIndex >= _multiMesh.InstanceCount)
            return;

        Galaxy g = entry.Galaxies[galaxyIndex];
        bool isInspectedEntry = IsInspectingCluster && entry.Cluster.Seed == _inspectedClusterSeed;
        bool isHovered = isInspectedEntry && galaxyIndex == _hoveredGalaxyIndex;
        bool isSelected = isInspectedEntry && galaxyIndex == _selectedGalaxyIndex;

        float alpha = !IsInspectingCluster
            ? AmbientDotAlpha
            : isInspectedEntry
                ? InspectedDotAlpha
                : DimmedOtherClusterAlpha;

        float scaleMult = isSelected
            ? SelectedDotScaleMultiplier
            : isHovered
                ? HoverDotScaleMultiplier
                : 1.0f;

        Vector3 worldPos = ChunkManager.ToGlobal(g.GetWorldPosition(ChunkManager.ChunkSize));
        Vector3 localPos = ToLocal(worldPos);
        float scale = ComputeDotDiameter(g, worldPos, GetActiveCamera(), scaleMult);

        Basis basis = Basis.Identity.Scaled(new Vector3(scale, scale, scale));
        _multiMesh.SetInstanceTransform(mmIndex, new Transform3D(basis, localPos));
        _multiMesh.SetInstanceColor(mmIndex, ComputeGalaxyColor(g, alpha, isHovered, isSelected));
    }

    private static Color ComputeGalaxyColor(Galaxy g, float baseAlpha, bool hovered, bool selected)
    {
        if (selected)
        {
            Color c = g.AverageColor.Lerp(Colors.White, 0.45f);
            c.A = 1.0f;
            return c;
        }

        if (hovered)
        {
            Color c = g.AverageColor.Lerp(Colors.White, 0.65f);
            c.A = 1.0f;
            return c;
        }

        return new Color(g.AverageColor.R, g.AverageColor.G, g.AverageColor.B, baseAlpha);
    }

    private void UpdateGalaxyHover(Camera3D camera)
    {
        if (ChunkManager == null ||
            !_populated.TryGetValue(_inspectedClusterSeed, out PopulatedCluster? entry))
        {
            return;
        }

        Viewport? viewport = GetViewport();
        if (viewport == null)
            return;

        Vector2 mouse = viewport.GetMousePosition();
        Vector3 camPos = camera.GlobalPosition;
        float chunkSize = ChunkManager.ChunkSize;

        int nearestIndex = -1;
        float bestScreenDist = float.PositiveInfinity;
        float bestCamDist = float.PositiveInfinity;
        List<Galaxy> galaxies = entry.Galaxies;

        for (int i = 0; i < galaxies.Count; i++)
        {
            Galaxy g = galaxies[i];
            Vector3 worldPos = ChunkManager.ToGlobal(g.GetWorldPosition(chunkSize));
            if (camera.IsPositionBehind(worldPos))
                continue;

            Vector2 vpPos = camera.UnprojectPosition(worldPos);
            float camDist = camPos.DistanceTo(worldPos);
            if (camDist > GalaxyClickableDistance)
                continue;

            float hitRadiusPx = Mathf.Max(ComputeIconSizePx(g, camDist) * 0.65f, 10.0f);
            float screenDist = mouse.DistanceTo(vpPos);

            if (screenDist > hitRadiusPx)
                continue;

            bool isBetter = screenDist < bestScreenDist - 2.0f ||
                            (Mathf.Abs(screenDist - bestScreenDist) <= 2.0f && camDist < bestCamDist);
            if (isBetter)
            {
                bestScreenDist = screenDist;
                bestCamDist = camDist;
                nearestIndex = i;
            }
        }

        if (nearestIndex == _hoveredGalaxyIndex)
            return;

        int prevHover = _hoveredGalaxyIndex;
        _hoveredGalaxyIndex = nearestIndex;

        RefreshSingleGalaxyVisual(entry, prevHover);
        RefreshSingleGalaxyVisual(entry, _hoveredGalaxyIndex);

        if (_hoveredGalaxyIndex >= 0)
        {
            EmitSignal(SignalGalaxyHovered, entry.Galaxies[_hoveredGalaxyIndex]);
        }
        else
        {
            EmitSignal(SignalGalaxyUnhovered);
        }
    }

    private void SelectHoveredGalaxy()
    {
        if (ChunkManager == null ||
            _hoveredGalaxyIndex < 0 ||
            !_populated.TryGetValue(_inspectedClusterSeed, out PopulatedCluster? entry) ||
            _hoveredGalaxyIndex >= entry.Galaxies.Count)
        {
            return;
        }

        int prevSelected = _selectedGalaxyIndex;
        _selectedGalaxyIndex = _hoveredGalaxyIndex;

        RefreshSingleGalaxyVisual(entry, prevSelected);
        RefreshSingleGalaxyVisual(entry, _selectedGalaxyIndex);

        Galaxy galaxy = entry.Galaxies[_selectedGalaxyIndex];
        if (ChunkManager.FocusCameraOnSelect && ChunkManager.TargetCamera is OrbitCamera orbitCamera && IsInstanceValid(orbitCamera))
        {
            Vector3 worldPos = ChunkManager.ToGlobal(galaxy.GetWorldPosition(ChunkManager.ChunkSize));
            float dotRadius = 0.5f * ComputeGalaxyPhysicalDiameterUnits(galaxy);
            orbitCamera.FocusOn(worldPos, dotRadius, distanceMultiplierOverride: 8.0f, minDistanceOverride: 0.02f, allowTargetZoom: false);
        }

        EmitSignal(SignalGalaxySelected, galaxy);
    }

    private void CacheFrustum(Camera3D camera)
    {
        Godot.Collections.Array<Plane> planes = camera.GetFrustum();
        Vector3 insideRef = camera.GlobalPosition - camera.GlobalTransform.Basis.Z.Normalized() * 1.0f;

        _frustumPlaneCount = Math.Min(6, planes.Count);
        for (int i = 0; i < _frustumPlaneCount; i++)
        {
            Plane p = planes[i];
            _frustumPlanes[i] = p;
            _frustumSigns[i] = p.DistanceTo(insideRef) >= 0.0f ? 1.0f : -1.0f;
        }
    }

    private bool IsSphereInFrustum(Camera3D camera, Vector3 worldCenter, float radius, float extraMargin = FrustumEntryMargin)
    {
        if (camera.IsPositionInFrustum(worldCenter))
            return true;

        if (_frustumPlaneCount < 6)
            return true;

        float margin = radius + extraMargin;
        for (int i = 0; i < 6; i++)
        {
            if (_frustumPlanes[i].DistanceTo(worldCenter) * _frustumSigns[i] < -margin)
                return false;
        }
        return true;
    }
}
