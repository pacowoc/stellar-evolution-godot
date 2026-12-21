using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// Manages chunk generation, active chunk lifecycle, MultiMesh rendering, and cluster picking
/// across universe coordinates. Strictly generates and streams chunks according to the current
/// location of the camera in 3D space.
/// </summary>
public partial class GalaxyClusterChunkManager : Node3D
{
    [Export] public GenerationContext? GenerationContext { get; set; }
    [Export] public Vector3I CenterChunk { get; set; } = Vector3I.Zero;

    [Export] public bool AutoRefreshOnCenterChange { get; set; } = true;
    [Export] public bool EnablePicking { get; set; } = true;
    [Export] public bool FocusCameraOnSelect { get; set; } = true;
    [Export] public float PickingRadiusMultiplier { get; set; } = 1.0f;
    [Export] public int MaxPickingRadiusChunks { get; set; } = 3;
    [Export] public int MaxChunkFinalizesPerFrame { get; set; } = 8;
    [Export] public float DistanceFadeStrength { get; set; } = 1.0f;
    [Export] public Camera3D? TargetCamera { get; set; }

    public GenerationContext Context => GenerationContext ??= CreateInitialContext();

    public int RenderDistance
    {
        get => SpawnDistance;
        set => SpawnDistance = value;
    }

    public int LoadDistance => Context.GetSafeChunkLoadDistance();

    public int SpawnDistance
    {
        get => Context.ChunkSpawnDistance;
        set => Context.ChunkSpawnDistance = value;
    }

    public int DespawnDistance
    {
        get => Context.ChunkDespawnDistance;
        set => Context.ChunkDespawnDistance = value;
    }

    public float ChunkSize
    {
        get => Context.GetSafeChunkSize();
        set => Context.ChunkSize = value;
    }

    public float RegionSize
    {
        get => Context.GetSafeRegionSize();
        set => Context.RegionSize = value;
    }

    public long Seed
    {
        get => Context.Seed;
        set => Context.Seed = value;
    }

    [Signal] public delegate void ChunksRefreshedEventHandler();
    [Signal] public delegate void ClusterHoveredEventHandler(GalaxyCluster cluster);
    [Signal] public delegate void ClusterUnhoveredEventHandler();
    [Signal] public delegate void ClusterSelectedEventHandler(GalaxyCluster cluster);
    [Signal] public delegate void SelectionClearedEventHandler();
    [Signal] public delegate void GenerationContextChangedEventHandler(GenerationContext context);

    public static readonly StringName SignalChunksRefreshed = "ChunksRefreshed";
    public static readonly StringName SignalClusterHovered = "ClusterHovered";
    public static readonly StringName SignalClusterUnhovered = "ClusterUnhovered";
    public static readonly StringName SignalClusterSelected = "ClusterSelected";
    public static readonly StringName SignalSelectionCleared = "SelectionCleared";
    public static readonly StringName SignalGenerationContextChanged = "GenerationContextChanged";

    protected GalaxyClusterChunkFactory? _factory;
    protected readonly Dictionary<Vector3I, GalaxyClusterChunk> _activeChunks = [];
    private readonly HashSet<Vector3I> _pendingChunks = [];
    private int _generationVersion;
    private bool _pendingSavedSessionRestore;

    protected GalaxyClusterChunk? _hoveredChunk;
    protected int _hoveredClusterIndex = -1;
    protected GalaxyClusterChunk? _selectedChunk;
    protected int _selectedClusterIndex = -1;
    private GalaxyDotFieldManager? _galaxyDotManager;

    private bool _isLeftMouseDown = false;
    private Vector2 _leftMouseDownPos = Vector2.Zero;
    private const float ClickDragThreshold = 5.0f;

    public IReadOnlyDictionary<Vector3I, GalaxyClusterChunk> ActiveChunks => _activeChunks;
    public GalaxyClusterChunkFactory? Factory => _factory;
    public bool IsInspectingSelectedCluster { get; private set; }
    private bool IsHoveringGalaxy => _galaxyDotManager != null && IsInstanceValid(_galaxyDotManager) && _galaxyDotManager.IsHoveringGalaxy;

    public GalaxyCluster? SelectedCluster =>
        (_selectedChunk != null &&
         IsInstanceValid(_selectedChunk) &&
         _selectedClusterIndex >= 0 &&
         _selectedClusterIndex < _selectedChunk.Clusters.Count)
            ? _selectedChunk.Clusters[_selectedClusterIndex]
            : null;

    private static GenerationContext CreateInitialContext()
    {
        return UniverseMapState.ActiveContext.Clone();
    }

    public override void _Ready()
    {
        InitializeFactory();

        if (GenerationContext == null)
        {
            GenerationContext = CreateInitialContext();
        }
        else if (GenerationContext.Seed == 42 && UniverseMapState.UniverseSeed != 42)
        {
            GenerationContext.Seed = UniverseMapState.UniverseSeed;
        }

        // Auto-detect camera if not explicitly assigned
        if (TargetCamera == null || !IsInstanceValid(TargetCamera))
        {
            TargetCamera = GetViewport()?.GetCamera3D();
        }

        // Initialize center chunk based strictly on the current camera location
        CenterChunk = GetCurrentCameraChunk();
        _pendingSavedSessionRestore = UniverseMapState.HasSavedClusterState;

        Refresh();
        EnsureGalaxyDotFieldManager();

        if (_pendingSavedSessionRestore)
        {
            TryRestoreSavedClusterSession();
        }
    }

    private void TryRestoreSavedClusterSession()
    {
        if (!_pendingSavedSessionRestore)
            return;

        if (!UniverseMapState.HasSavedClusterState)
        {
            _pendingSavedSessionRestore = false;
            return;
        }

        Vector3I chunkCoord = UniverseMapState.SavedMotherClusterChunk;
        ulong clusterSeed = UniverseMapState.SavedMotherClusterSeed;
        int galaxyIndex = UniverseMapState.SavedGalaxyIndex;

        GalaxyClusterChunk? chunk = GetChunk(chunkCoord);
        if (chunk == null || !IsInstanceValid(chunk))
            return;

        int foundIndex = -1;
        for (int i = 0; i < chunk.Clusters.Count; i++)
        {
            if (chunk.Clusters[i].Seed == clusterSeed)
            {
                foundIndex = i;
                break;
            }
        }

        if (foundIndex >= 0)
        {
            _selectedChunk = chunk;
            _selectedClusterIndex = foundIndex;
            IsInspectingSelectedCluster = true;
            RefreshClusterVisual(_selectedChunk, _selectedClusterIndex);

            GalaxyCluster cluster = chunk.Clusters[foundIndex];
            if (_galaxyDotManager != null && IsInstanceValid(_galaxyDotManager))
            {
                _galaxyDotManager.RestoreSelection(cluster, galaxyIndex);
            }
        }

        _pendingSavedSessionRestore = false;
        UniverseMapState.ClearSavedClusterState();
    }

    /// <summary>
    /// Applies a new <see cref="UniverseMap.GenerationContext"/> and regenerates all loaded chunks.
    /// </summary>
    public void ApplyContext(GenerationContext context)
    {
        GenerationContext = context ?? throw new ArgumentNullException(nameof(context));
        UniverseMapState.ActiveContext = context;
        Regenerate();
    }

    /// <summary>
    /// Unloads all active chunks and regenerates the universe around the camera using the current <see cref="Context"/>.
    /// </summary>
    public void Regenerate()
    {
        ClearSelection();
        _generationVersion++;
        _pendingChunks.Clear();
        _factory?.CancelAllPending(_generationVersion);

        List<Vector3I> allCoords = [.. _activeChunks.Keys];
        foreach (Vector3I coord in allCoords)
        {
            DespawnChunk(coord);
        }

        CenterChunk = GetCurrentCameraChunk();
        Refresh();
        EmitSignal(SignalGenerationContextChanged, Context);
    }

    private void EnsureGalaxyDotFieldManager()
    {
        Node? parent = GetParent();
        if (parent == null)
            return;

        foreach (Node child in parent.GetChildren())
        {
            if (child is GalaxyDotFieldManager existing)
            {
                _galaxyDotManager = existing;
                return;
            }
        }

        var manager = new GalaxyDotFieldManager
        {
            Name = "GalaxyDotFieldManager",
            ChunkManager = this
        };
        _galaxyDotManager = manager;
        parent.CallDeferred(Node.MethodName.AddChild, manager);
    }

    private void InitializeFactory()
    {
        _factory = GetNodeOrNull<GalaxyClusterChunkFactory>("Factory");
        if (_factory == null)
        {
            _factory = new GalaxyClusterChunkFactory
            {
                Name = "Factory"
            };
            AddChild(_factory);
        }

        _factory.EnsureInitialized();
    }

    public override void _Process(double delta)
    {
        // Auto-detect camera if not assigned or became invalid
        if (TargetCamera == null || !IsInstanceValid(TargetCamera))
        {
            TargetCamera = GetViewport()?.GetCamera3D();
        }

        // Generate chunks strictly according to the current location of the camera
        if (TargetCamera != null && IsInstanceValid(TargetCamera))
        {
            Vector3I cameraChunk = GetCurrentCameraChunk();
            SetCenterChunk(cameraChunk);
        }

        DrainCompletedChunks();

        if (_pendingSavedSessionRestore)
        {
            TryRestoreSavedClusterSession();
        }

        if (EnablePicking)
        {
            if (IsHoveringGalaxy)
            {
                if (_hoveredChunk != null || _hoveredClusterIndex != -1)
                {
                    GalaxyClusterChunk? prevHoveredChunk = _hoveredChunk;
                    int prevHoveredIndex = _hoveredClusterIndex;
                    _hoveredChunk = null;
                    _hoveredClusterIndex = -1;
                    RefreshClusterVisual(prevHoveredChunk, prevHoveredIndex);
                    EmitSignal(SignalClusterUnhovered);
                }
            }
            else
            {
                UpdateHover();
            }
        }
    }

    /// <summary>
    /// Gets the chunk coordinate containing the current location of the camera.
    /// </summary>
    public Vector3I GetCurrentCameraChunk()
    {
        if (TargetCamera == null || !IsInstanceValid(TargetCamera))
            return CenterChunk;

        Vector3 cameraLocalPos = ToLocal(TargetCamera.GlobalPosition);
        return WorldToChunkCoord(cameraLocalPos, ChunkSize);
    }

    /// <summary>
    /// Converts a local/world 3D position into chunk integer coordinates with exact half-chunk boundaries.
    /// </summary>
    public static Vector3I WorldToChunkCoord(Vector3 worldPos, float chunkSize = 1.0f)
    {
        float invSize = 1.0f / Mathf.Max(chunkSize, 0.0001f);
        return new Vector3I(
            Mathf.FloorToInt(worldPos.X * invSize + 0.5f),
            Mathf.FloorToInt(worldPos.Y * invSize + 0.5f),
            Mathf.FloorToInt(worldPos.Z * invSize + 0.5f)
        );
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!EnablePicking || IsHoveringGalaxy)
            return;

        if (@event is InputEventMouseButton mouseButton)
        {
            if (mouseButton.ButtonIndex == MouseButton.Right && mouseButton.Pressed)
            {
                SelectHoveredCluster();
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
                    if (mouseButton.Position.DistanceTo(_leftMouseDownPos) <= ClickDragThreshold)
                    {
                        SelectHoveredCluster();
                    }
                }
            }
        }
    }

    private void SelectHoveredCluster()
    {
        if (_hoveredChunk == null ||
            _hoveredClusterIndex < 0 ||
            _hoveredClusterIndex >= _hoveredChunk.Clusters.Count)
        {
            return;
        }

        GalaxyClusterChunk? prevSelectedChunk = _selectedChunk;
        int prevSelectedIndex = _selectedClusterIndex;

        _selectedChunk = _hoveredChunk;
        _selectedClusterIndex = _hoveredClusterIndex;
        IsInspectingSelectedCluster = false;

        RefreshClusterVisual(prevSelectedChunk, prevSelectedIndex);
        RefreshClusterVisual(_selectedChunk, _selectedClusterIndex);

        GalaxyCluster cluster = _hoveredChunk.Clusters[_hoveredClusterIndex];
        if (FocusCameraOnSelect && TargetCamera is OrbitCamera orbitCamera && IsInstanceValid(orbitCamera))
        {
            Vector3 worldPos = ToGlobal(cluster.GetWorldPosition(ChunkSize));
            float worldExtent = (cluster.Radius * Mathf.Max(1.0f, cluster.Elongation)) / Mathf.Max(RegionSize, 0.0001f);
            orbitCamera.FocusOn(worldPos, worldExtent);
        }
        ReportCluster(cluster, _hoveredChunk, _hoveredClusterIndex);
        EmitSignal(SignalClusterSelected, cluster);
    }

    public void SetInspectionMode(bool inspecting)
    {
        if (IsInspectingSelectedCluster == inspecting)
            return;

        IsInspectingSelectedCluster = inspecting;
        _isLeftMouseDown = false;

        if (inspecting)
        {
            GalaxyClusterChunk? prevHoveredChunk = _hoveredChunk;
            int prevHoveredIndex = _hoveredClusterIndex;
            _hoveredChunk = null;
            _hoveredClusterIndex = -1;
            RefreshClusterVisual(prevHoveredChunk, prevHoveredIndex);
            if (prevHoveredChunk != null && prevHoveredIndex != -1)
            {
                EmitSignal(SignalClusterUnhovered);
            }
        }

        RefreshClusterVisual(_selectedChunk, _selectedClusterIndex);
    }

    public void ClearSelection()
    {
        GalaxyClusterChunk? prevSelectedChunk = _selectedChunk;
        int prevSelectedIndex = _selectedClusterIndex;
        bool hadSelection = prevSelectedChunk != null && prevSelectedIndex >= 0;

        _selectedChunk = null;
        _selectedClusterIndex = -1;
        IsInspectingSelectedCluster = false;

        RefreshClusterVisual(prevSelectedChunk, prevSelectedIndex);

        if (TargetCamera is OrbitCamera orbitCamera && IsInstanceValid(orbitCamera))
        {
            orbitCamera.ClearTarget();
        }

        if (hadSelection)
        {
            EmitSignal(SignalSelectionCleared);
        }
    }

    public void SetClusterPopulatedBlend(Vector3I chunkCoord, int clusterIndex, float blend)
    {
        GalaxyClusterChunk? chunk = GetChunk(chunkCoord);
        if (chunk == null || !IsInstanceValid(chunk))
            return;

        chunk.SetClusterPopulatedBlend(clusterIndex, blend);
        RefreshClusterVisual(chunk, clusterIndex);
    }

    protected void RefreshClusterVisual(GalaxyClusterChunk? chunk, int index)
    {
        if (chunk == null || !IsInstanceValid(chunk) || index < 0)
            return;

        bool isHovered = chunk == _hoveredChunk && index == _hoveredClusterIndex;
        bool isSelected = chunk == _selectedChunk && index == _selectedClusterIndex;
        chunk.SetClusterColorState(index, isHovered, isSelected, isSelected && IsInspectingSelectedCluster);
    }

    /// <summary>
    /// Computes the spherical list of chunk coordinates required around a given center.
    /// </summary>
    public static List<Vector3I> GetRequiredChunkList(Vector3I center, int renderDistance)
    {
        List<Vector3I> result = [];
        int radiusSq = renderDistance * renderDistance;

        for (int x = -renderDistance; x <= renderDistance; x++)
        {
            for (int y = -renderDistance; y <= renderDistance; y++)
            {
                for (int z = -renderDistance; z <= renderDistance; z++)
                {
                    if (x * x + y * y + z * z <= radiusSq)
                    {
                        result.Add(center + new Vector3I(x, y, z));
                    }
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Updates the center chunk and refreshes loaded chunks if the camera crossed into a new chunk.
    /// </summary>
    public void SetCenterChunk(Vector3I newCenter)
    {
        if (CenterChunk == newCenter)
            return;

        CenterChunk = newCenter;

        if (AutoRefreshOnCenterChange)
        {
            Refresh();
        }
    }

    /// <summary>
    /// Refreshes all active chunks around the current CenterChunk using SpawnDistance and DespawnDistance.
    /// </summary>
    public void Refresh()
    {
        Refresh(CenterChunk, SpawnDistance, DespawnDistance, Seed);
    }

    /// <summary>
    /// Refreshes active chunks using concentric shells:
    /// render range (<paramref name="spawnDistance"/>) chunks are visible and pickable,
    /// load range (<c>render + 1</c>) chunks are pre-computed asynchronously off-thread with <c>Visible = false</c>,
    /// and chunks beyond <paramref name="despawnDistance"/> (at least load range) are despawned.
    /// </summary>
    public void Refresh(Vector3I center, int spawnDistance, int despawnDistance, long seed)
    {
        CenterChunk = center;
        SpawnDistance = Math.Max(0, spawnDistance);
        int renderDist = Context.GetSafeChunkRenderDistance();
        int loadDist = Context.GetSafeChunkLoadDistance();
        DespawnDistance = Mathf.Max(despawnDistance, loadDist);
        Seed = seed;

        if (_factory == null)
        {
            InitializeFactory();
        }

        GenerationContext ctx = Context;
        int renderRadiusSq = renderDist * renderDist;
        int loadRadiusSq = loadDist * loadDist;
        int despawnRadiusSq = DespawnDistance * DespawnDistance;

        _factory?.UpdatePriorityCenter(center, loadDist, _generationVersion);

        // Prune out-of-range pending requests tracked on the main thread
        if (_pendingChunks.Count > 0)
        {
            List<Vector3I> pendingToDrop = [];
            foreach (Vector3I coord in _pendingChunks)
            {
                Vector3I diff = coord - center;
                int distSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
                if (distSq > loadRadiusSq)
                {
                    pendingToDrop.Add(coord);
                }
            }

            foreach (Vector3I coord in pendingToDrop)
            {
                _pendingChunks.Remove(coord);
            }
        }

        // Despawn chunks whose distance from center exceeds DespawnDistance; update visibility for remaining chunks
        List<Vector3I> toRemove = [];
        foreach (KeyValuePair<Vector3I, GalaxyClusterChunk> kvp in _activeChunks)
        {
            Vector3I coord = kvp.Key;
            GalaxyClusterChunk chunk = kvp.Value;
            Vector3I diff = coord - center;
            int distSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
            if (distSq > despawnRadiusSq)
            {
                toRemove.Add(coord);
            }
            else if (IsInstanceValid(chunk))
            {
                bool shouldBeVisible = distSq <= renderRadiusSq;
                if (chunk.Visible != shouldBeVisible)
                {
                    chunk.Visible = shouldBeVisible;
                    if (!shouldBeVisible && _hoveredChunk == chunk)
                    {
                        GalaxyClusterChunk? prevHoveredChunk = _hoveredChunk;
                        int prevHoveredIndex = _hoveredClusterIndex;
                        _hoveredChunk = null;
                        _hoveredClusterIndex = -1;
                        RefreshClusterVisual(prevHoveredChunk, prevHoveredIndex);
                        EmitSignal(SignalClusterUnhovered);
                    }
                }
            }
        }

        foreach (Vector3I coord in toRemove)
        {
            DespawnChunk(coord);
        }

        // Enqueue missing chunks within loadDistance (renderDistance + 1) onto the background GPU worker thread
        if (_factory != null && _factory.EnsureInitialized(ctx.GetClampedCellsPerAxis()))
        {
            for (int x = -loadDist; x <= loadDist; x++)
            {
                for (int y = -loadDist; y <= loadDist; y++)
                {
                    for (int z = -loadDist; z <= loadDist; z++)
                    {
                        if (x * x + y * y + z * z <= loadRadiusSq)
                        {
                            Vector3I coord = center + new Vector3I(x, y, z);
                            if (!_activeChunks.ContainsKey(coord) && !_pendingChunks.Contains(coord))
                            {
                                if (_factory.EnqueueChunk(coord, ctx, _generationVersion))
                                {
                                    _pendingChunks.Add(coord);
                                }
                            }
                        }
                    }
                }
            }
        }

        EmitSignal(SignalChunksRefreshed);
    }

    private void DrainCompletedChunks()
    {
        if (_factory == null)
            return;

        GenerationContext ctx = Context;
        int renderDist = ctx.GetSafeChunkRenderDistance();
        int renderRadiusSq = renderDist * renderDist;
        int despawnRadiusSq = DespawnDistance * DespawnDistance;
        float chunkSize = ctx.GetSafeChunkSize();
        float fadeMax = Math.Max(1, renderDist) * chunkSize;
        int maxPerFrame = Math.Max(1, MaxChunkFinalizesPerFrame);
        int finalized = 0;

        while (finalized < maxPerFrame && _factory.TryDequeueCompleted(out CompletedChunkData completed))
        {
            _pendingChunks.Remove(completed.ChunkCoord);

            if (completed.GenerationVersion != _generationVersion)
                continue;

            if (_activeChunks.ContainsKey(completed.ChunkCoord))
                continue;

            Vector3I diff = completed.ChunkCoord - CenterChunk;
            int distSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
            if (distSq > despawnRadiusSq)
                continue;

            List<GalaxyCluster> clusters = GalaxyClusterChunkFactory.MaterializeClusters(
                completed.ChunkCoord,
                ctx,
                completed.Clusters
            );

            GalaxyClusterChunk chunk = new(
                completed.ChunkCoord,
                ctx,
                clusters,
                fadeMax,
                DistanceFadeStrength)
            {
                Name = $"Chunk_{completed.ChunkCoord.X}_{completed.ChunkCoord.Y}_{completed.ChunkCoord.Z}",
                Visible = distSq <= renderRadiusSq
            };

            chunk.Position = (Vector3)completed.ChunkCoord * chunkSize;
            AddChild(chunk);
            _activeChunks[completed.ChunkCoord] = chunk;
            finalized++;
        }

        if (finalized > 0)
        {
            EmitSignal(SignalChunksRefreshed);
        }
    }

    /// <summary>
    /// Overload for backwards compatibility.
    /// </summary>
    public void Refresh(Vector3I center, int renderDistance, long seed)
    {
        Refresh(center, renderDistance, Mathf.Max(renderDistance + 1, DespawnDistance), seed);
    }

    /// <summary>
    /// Instantiates and activates a single chunk at the specified coordinate using <see cref="Context"/>.
    /// </summary>
    public GalaxyClusterChunk? SpawnChunk(Vector3I chunkCoord)
    {
        if (_activeChunks.TryGetValue(chunkCoord, out GalaxyClusterChunk? existingChunk))
            return existingChunk;

        if (_factory == null)
            InitializeFactory();

        GenerationContext ctx = Context;
        if (_factory == null || !_factory.EnsureInitialized(ctx.GetClampedCellsPerAxis()))
        {
            GD.PushError("GalaxyClusterChunkManager: Factory could not be initialized.");
            return null;
        }

        int renderDist = ctx.GetSafeChunkRenderDistance();
        Vector3I diff = chunkCoord - CenterChunk;
        int distSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
        GalaxyClusterChunk chunk = new(
            _factory,
            chunkCoord,
            ctx,
            Math.Max(1, renderDist) * ctx.GetSafeChunkSize(),
            DistanceFadeStrength)
        {
            Name = $"Chunk_{chunkCoord.X}_{chunkCoord.Y}_{chunkCoord.Z}",
            Visible = distSq <= renderDist * renderDist
        };

        chunk.Position = (Vector3)chunkCoord * ctx.GetSafeChunkSize();
        AddChild(chunk);
        _activeChunks[chunkCoord] = chunk;
        _pendingChunks.Remove(chunkCoord);

        return chunk;
    }

    /// <summary>
    /// Instantiates and activates a single chunk at the specified coordinate.
    /// </summary>
    public GalaxyClusterChunk? SpawnChunk(Vector3I chunkCoord, long seed)
    {
        Context.Seed = seed;
        return SpawnChunk(chunkCoord);
    }

    /// <summary>
    /// Unloads and frees a chunk at the specified coordinate.
    /// </summary>
    public bool DespawnChunk(Vector3I chunkCoord)
    {
        if (!_activeChunks.Remove(chunkCoord, out GalaxyClusterChunk? chunk))
            return false;

        if (_hoveredChunk == chunk)
        {
            _hoveredChunk = null;
            _hoveredClusterIndex = -1;
            EmitSignal(SignalClusterUnhovered);
        }

        if (_selectedChunk == chunk)
        {
            _selectedChunk = null;
            _selectedClusterIndex = -1;
            IsInspectingSelectedCluster = false;
            EmitSignal(SignalSelectionCleared);
        }

        if (IsInstanceValid(chunk))
        {
            RemoveChild(chunk);
            chunk.QueueFree();
        }

        return true;
    }

    public List<GalaxyClusterChunk> GetActiveChunks()
    {
        return [.. _activeChunks.Values];
    }

    public GalaxyClusterChunk? GetChunk(Vector3I chunkCoord)
    {
        return _activeChunks.GetValueOrDefault(chunkCoord);
    }

    /// <summary>
    /// Performs ray casting from the current camera to detect hovering over clusters in any active chunk.
    /// </summary>
    protected void UpdateHover()
    {
        Viewport? viewport = GetViewport();
        if (viewport == null)
            return;

        Camera3D? camera = viewport.GetCamera3D();
        if (camera == null)
            return;

        Vector2 mouse = viewport.GetMousePosition();
        Vector3 rayOrigin = camera.ProjectRayOrigin(mouse);
        Vector3 rayDirection = camera.ProjectRayNormal(mouse);

        GalaxyClusterChunk? nearestChunk = null;
        int nearestIndex = -1;
        float nearestDistance = float.PositiveInfinity;

        Vector3I cameraChunk = GetCurrentCameraChunk();
        int maxPickingDistSq = MaxPickingRadiusChunks * MaxPickingRadiusChunks;
        float maxWorldPickDist = (MaxPickingRadiusChunks + 0.5f) * ChunkSize;

        foreach (GalaxyClusterChunk chunk in _activeChunks.Values)
        {
            if (!IsInstanceValid(chunk) || !chunk.Visible)
                continue;

            // Limit picking to within 3 chunks in radius from camera
            Vector3I diff = chunk.Location - cameraChunk;
            if (diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z > maxPickingDistSq)
                continue;

            int ignoreIndex = (IsInspectingSelectedCluster && chunk == _selectedChunk) ? _selectedClusterIndex : -1;
            var hit = chunk.FindNearestCluster(rayOrigin, rayDirection, PickingRadiusMultiplier, maxWorldPickDist, ignoreIndex);
            if (hit.HasValue && hit.Value.Distance < nearestDistance)
            {
                nearestDistance = hit.Value.Distance;
                nearestChunk = chunk;
                nearestIndex = hit.Value.InstanceIndex;
            }
        }

        if (nearestChunk == _hoveredChunk && nearestIndex == _hoveredClusterIndex)
            return;

        GalaxyClusterChunk? prevHoveredChunk = _hoveredChunk;
        int prevHoveredIndex = _hoveredClusterIndex;

        _hoveredChunk = nearestChunk;
        _hoveredClusterIndex = nearestIndex;

        RefreshClusterVisual(prevHoveredChunk, prevHoveredIndex);
        RefreshClusterVisual(_hoveredChunk, _hoveredClusterIndex);

        if (_hoveredChunk != null && _hoveredClusterIndex != -1)
        {
            GalaxyCluster cluster = _hoveredChunk.Clusters[_hoveredClusterIndex];
            EmitSignal(SignalClusterHovered, cluster);
        }
        else
        {
            EmitSignal(SignalClusterUnhovered);
        }
    }

    protected void ReportCluster(GalaxyCluster cluster, GalaxyClusterChunk chunk, int instanceIndex)
    {
        GalaxyClusterProperties p = cluster.GetProperties(RegionSize);
        GD.Print("========================================");
        GD.Print("Galaxy Cluster Selected: ", cluster.Name);
        GD.Print("Class: ", p.Classification, " (", p.DynamicalState, ")");
        GD.Print("========================================");
        GD.Print("Mass (M200): ", AstronomicalUnits.FormatSolarMass(p.MassSolar, 2));
        GD.Print("Age: ", $"{p.AgeGyr:F2} Gyr (z_form = {p.FormationRedshift:F2})");
        GD.Print("Metallicity: ", $"{p.MetallicitySolar:F2} Zsun ([Fe/H] = {p.MetallicityFeH:+0.00;-0.00})");
        GD.Print("ICM Temp: ", AstronomicalUnits.FormatTemperatureKeV(p.IcmTemperatureKeV));
        GD.Print("Velocity Dispersion: ", $"{p.VelocityDispersionKmS:F0} km/s");
        GD.Print("MultiMesh Instance: ", instanceIndex);
        GD.Print("Chunk Coordinate: ", cluster.Chunk);
        GD.Print("Cell Location: ", cluster.Location);
        GD.Print("Local Position: ", cluster.Position);
        GD.Print("World Position: ", cluster.GetWorldPosition(ChunkSize));
        GD.Print("Radius: ", cluster.Radius);
        GD.Print("Elongation: ", cluster.Elongation);
        GD.Print("Orientation: ", cluster.Orientation);
        GD.Print("========================================");
    }
}
