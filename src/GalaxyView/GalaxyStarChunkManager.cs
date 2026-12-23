using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Godot;
using StellarEvolution.UI.Utils;
using StellarEvolution.UniverseMap;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Lightweight snapshot of a currently streamed active star with world position and distance in parsecs.
/// </summary>
public readonly record struct ActiveStarEntry(StarStats Star, Vector3 WorldPos, float DistancePc);

/// <summary>
/// Streams evolved stars and real physical nebulae (emission, dark molecular, reflection,
/// planetary, and supernova remnants) on the fly inside <see cref="GalaxyViewController"/>
/// when the camera approaches or flies into the galaxy. Uses a background worker thread with a
/// concentric <c>LoadDistance = RenderDistance + 1</c> preload shell matching cluster streaming.
/// </summary>
public partial class GalaxyStarChunkManager : Node3D
{
    public const int RenderDistance = 2;
    public const int LoadDistance = RenderDistance + 1;
    public const int DespawnDistance = LoadDistance + 1;
    public const int MaxChunkFinalizesPerFrame = 8;
    public const int MaxStarsPerChunk = 800;
    public const double TargetCoreMassPerChunkSolar = 110.0;
    public const float MinChunkSizePc = 0.5f;
    public const float MaxChunkSizePc = 64.0f;

    public const bool ShowNebulae = false;
    public const float NebulaActivationDistance = 7.0f * GalaxyViewController.WorldScale;
    public const float NebulaFadeFullDistance = 2.5f * GalaxyViewController.WorldScale;

    private readonly record struct CompletedStarChunk(
        Vector3I ChunkCoord,
        double TotalMassSolar,
        StarStats[] Stars,
        Transform3D[] Transforms,
        Color[] Colors,
        Color[] CustomData
    );

    private sealed class ActiveStarChunk
    {
        public required Vector3I Coord { get; init; }
        public required double TotalMassSolar { get; init; }
        public required MultiMeshInstance3D Instance { get; init; }
        public required StarStats[] Stars { get; init; }
        public required Color[] BaseLinearColors { get; init; }
    }

    public event Action<StarStats, GalacticNebula?>? StarSelected;
    public event Action<GalacticNebula>? NebulaSelected;
    public event Action<SmbhStats>? SmbhSelected;
    public event Action? ObjectSelectionCleared;

    private GalaxySceneSnapshot? _snapshot;
    private GalacticIsmModel? _ismModel;
    private Vector3 _physicalSizeKpc;
    private Vector3 _boundsCenterKpc;
    private float _kpcToDisplay = GalaxyViewController.WorldScale;
    private bool _isInitialized;
    private bool _isStreamActive;
    private float _starVisibilityAlpha;
    private float _nebulaVisibilityAlpha;
    private float _chunkSizePc = 4.0f;
    private float _chunkSizeDisplay = 0.005f * GalaxyViewController.WorldScale;
    private double _activeStellarMassSolar;
    private double _localDensitySolarPerPc3;

    private SphereMesh? _starMesh;
    private ShaderMaterial? _starMaterial;
    private SphereMesh? _nebulaMesh;
    private ShaderMaterial? _nebulaMaterial;
    private MultiMeshInstance3D? _nebulaeInstance;
    private MultiMesh? _nebulaeMultiMesh;
    private MeshInstance3D? _smbhInstance;
    private ShaderMaterial? _smbhMaterial;
    private SphereMesh? _smbhMesh;
    private float _smbhVisualRadiusDisplay = 0.002f * GalaxyViewController.WorldScale;
    private float _smbhVisibilityAlpha;

    private readonly Dictionary<Vector3I, ActiveStarChunk> _activeChunks = [];
    private readonly HashSet<Vector3I> _pendingChunks = [];
    private readonly object _queueLock = new();
    private readonly Dictionary<Vector3I, bool> _pendingRequests = [];
    private readonly ConcurrentQueue<CompletedStarChunk> _completedQueue = new();
    private Thread? _workerThread;
    private volatile bool _stopping;
    private Vector3I _centerChunk;
    private Vector3I _priorityCenter;

    private bool _hasSelectedStar;
    private StarStats _selectedStar;
    private int _selectedNebulaIndex = -1;
    private Func<StarStats, float, bool>? _starFilterPredicate;
    private bool _isolateFilteredIn3D;
    private Camera3D? _lastCamera;

    private int _activeStarCount;
    public int ActiveStarCount => _activeStarCount;
    public int ActiveStarsVersion { get; private set; }
    public double ActiveStellarMassSolar => _activeStellarMassSolar;
    public int ActiveChunkCount => _activeChunks.Count;
    public int NebulaCount => _ismModel?.Nebulae.Count ?? 0;
    public float VisibilityAlpha => _starVisibilityAlpha;
    public float CurrentRenderRadiusDisplay => (RenderDistance + 0.25f) * _chunkSizeDisplay;
    public float CurrentRenderRadiusPc => (RenderDistance + 0.25f) * _chunkSizePc;
    public double LocalDensitySolarPerPc3 => _localDensitySolarPerPc3;
    public bool IsActive => _isStreamActive && _starVisibilityAlpha > 0.01f;
    public GalacticIsmModel? IsmModel => _ismModel;
    public SmbhStats CentralSmbh { get; private set; }
    public bool HasCentralSmbh { get; private set; }
    public Vector3 SmbhLocalDisplayPos => -_boundsCenterKpc * _kpcToDisplay;
    public Vector3 SmbhWorldPos => ToGlobal(SmbhLocalDisplayPos);
    public float SmbhVisualRadiusDisplay => _smbhVisualRadiusDisplay;

    public override void _ExitTree()
    {
        StopWorker();
    }

    public void Initialize(GalaxySceneSnapshot snapshot, Vector3 physicalSizeKpc, Vector3 boundsCenterKpc, float kpcToDisplay)
    {
        if (_isInitialized)
            return;

        _snapshot = snapshot;
        _physicalSizeKpc = physicalSizeKpc;
        _boundsCenterKpc = boundsCenterKpc;
        _kpcToDisplay = MathF.Max(kpcToDisplay, 1e-6f);
        _ismModel = new GalacticIsmModel(snapshot, physicalSizeKpc, boundsCenterKpc);

        // Single fixed physical chunk size per galaxy anchored to the peak core density
        // so outer regions remain genuinely sparse compared to the dense core
        double peakRhoPc3 = _ismModel.PeakMassDensitySolarPerKpc3 * 1e-9;
        double idealCorePc = Math.Cbrt(TargetCoreMassPerChunkSolar / Math.Max(peakRhoPc3, 1e-7));
        _chunkSizePc = (float)Math.Clamp(idealCorePc, MinChunkSizePc, MaxChunkSizePc);
        _chunkSizeDisplay = (_chunkSizePc * 0.001f) * _kpcToDisplay;

        SetupMaterials();
        BuildNebulaeMultiMesh();
        BuildCentralSmbh(snapshot);
        StartWorker();

        _isInitialized = true;
        GD.Print(
            $"[GalaxyStars] Initialized 1:1 mass-conserving ISM model (M*={snapshot.StellarMassSolar:E2} M_sun, " +
            $"M_BH={CentralSmbh.MassSolar:E2} M_sun, a*={CentralSmbh.SpinAStar:F3}, " +
            $"chunk={_chunkSizePc:F2} pc, R={CurrentRenderRadiusPc:F2} pc, {_ismModel.Nebulae.Count} nebulae) for {snapshot.Name}."
        );
    }

    private void SetupMaterials()
    {
        Shader? starShader = GD.Load<Shader>("res://src/shaders/galaxy_star.gdshader");
        _starMaterial = new ShaderMaterial();
        if (starShader != null)
        {
            _starMaterial.Shader = starShader;
            _starMaterial.SetShaderParameter("global_alpha", 0.0f);
            _starMaterial.SetShaderParameter("render_radius", CurrentRenderRadiusDisplay);
            _starMaterial.SetShaderParameter("display_to_pc", 1000.0f / _kpcToDisplay);
        }
        else
        {
            GD.PushError("GalaxyStarChunkManager: Failed to load res://src/shaders/galaxy_star.gdshader");
        }

        _starMesh = new SphereMesh
        {
            Radius = 0.5f,
            Height = 1.0f,
            RadialSegments = 12,
            Rings = 6,
            Material = _starMaterial
        };

        Shader? nebulaShader = GD.Load<Shader>("res://src/shaders/galaxy_nebula.gdshader");
        _nebulaMaterial = new ShaderMaterial();
        if (nebulaShader != null)
        {
            _nebulaMaterial.Shader = nebulaShader;
            _nebulaMaterial.SetShaderParameter("global_alpha", 0.0f);
        }
        else
        {
            GD.PushError("GalaxyStarChunkManager: Failed to load res://src/shaders/galaxy_nebula.gdshader");
        }

        _nebulaMesh = new SphereMesh
        {
            Radius = 0.5f,
            Height = 1.0f,
            RadialSegments = 14,
            Rings = 8,
            Material = _nebulaMaterial
        };
    }

    private void BuildCentralSmbh(GalaxySceneSnapshot snapshot)
    {
        CentralSmbh = SupermassiveBlackHoleModel.GenerateForGalaxy(snapshot);
        HasCentralSmbh = true;

        float massScale = (float)Math.Clamp(0.09 + 0.028 * Math.Log10(Math.Max(CentralSmbh.MassSolar / 1e6, 0.01)), 0.07, 0.26);
        _smbhVisualRadiusDisplay = _chunkSizeDisplay * massScale;

        Shader? smbhShader = GD.Load<Shader>("res://src/shaders/galaxy_smbh.gdshader");
        _smbhMaterial = new ShaderMaterial();
        if (smbhShader != null)
        {
            _smbhMaterial.Shader = smbhShader;
            _smbhMaterial.SetShaderParameter("global_alpha", 0.0f);
            _smbhMaterial.SetShaderParameter("spin", (float)CentralSmbh.SpinAStar);
            _smbhMaterial.SetShaderParameter("disk_intensity", CentralSmbh.DiskIntensity);
            _smbhMaterial.SetShaderParameter("has_jet", CentralSmbh.HasRelativisticJet ? 1.0f : 0.0f);
            _smbhMaterial.SetShaderParameter("disk_inner_color", CentralSmbh.DiskInnerColor);
            _smbhMaterial.SetShaderParameter("disk_outer_color", CentralSmbh.DiskOuterColor);
        }
        else
        {
            GD.PushError("GalaxyStarChunkManager: Failed to load res://src/shaders/galaxy_smbh.gdshader");
        }

        _smbhMesh = new SphereMesh
        {
            Radius = 0.5f,
            Height = 1.0f,
            RadialSegments = 24,
            Rings = 16,
            Material = _smbhMaterial
        };

        float diameter = _smbhVisualRadiusDisplay * 2.0f;
        _smbhInstance = new MeshInstance3D
        {
            Name = "CentralSupermassiveBlackHole",
            Mesh = _smbhMesh,
            Position = SmbhLocalDisplayPos,
            Basis = CentralSmbh.SpinOrientation.Scaled(new Vector3(diameter, diameter, diameter)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_smbhInstance);
    }

    public void SelectCentralSmbh()
    {
        if (!HasCentralSmbh)
            return;

        _hasSelectedStar = false;
        _selectedNebulaIndex = -1;
        SmbhSelected?.Invoke(CentralSmbh);
    }

    private void BuildNebulaeMultiMesh()
    {
        if (_ismModel == null || _nebulaMesh == null)
            return;

        IReadOnlyList<GalacticNebula> nebulae = _ismModel.Nebulae;
        if (nebulae.Count == 0)
            return;

        float halfBox = 0.5f * MathF.Max(_physicalSizeKpc.X, MathF.Max(_physicalSizeKpc.Y, _physicalSizeKpc.Z)) * _kpcToDisplay + 4.0f * GalaxyViewController.WorldScale;
        var bounds = new Aabb(-Vector3.One * halfBox, Vector3.One * halfBox * 2.0f);

        _nebulaeMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = _nebulaMesh,
            CustomAabb = bounds,
            InstanceCount = nebulae.Count
        };

        for (int i = 0; i < nebulae.Count; i++)
        {
            GalacticNebula neb = nebulae[i];
            Vector3 localPos = (neb.PositionKpc - _boundsCenterKpc) * _kpcToDisplay;
            float diameter = neb.VisualRadiusKpc * 2.0f * _kpcToDisplay;
            Basis basis = Basis.Identity.Scaled(new Vector3(diameter, diameter, diameter));
            float phase = (float)((neb.Seed & 0xFFFFUL) / 65535.0 * 20.0);

            _nebulaeMultiMesh.SetInstanceTransform(i, new Transform3D(basis, localPos));
            _nebulaeMultiMesh.SetInstanceColor(i, neb.Color);
            _nebulaeMultiMesh.SetInstanceCustomData(i, new Color((float)neb.Type, phase, 0.0f, 0.0f));
        }

        _nebulaeInstance = new MultiMeshInstance3D
        {
            Name = "GalacticNebulaeMultiMesh",
            Multimesh = _nebulaeMultiMesh,
            CustomAabb = bounds,
            IgnoreOcclusionCulling = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_nebulaeInstance);
    }

    private void StartWorker()
    {
        if (_workerThread != null && _workerThread.IsAlive)
            return;

        _stopping = false;
        _workerThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "GalaxyStarChunkWorker"
        };
        _workerThread.Start();
    }

    private void StopWorker()
    {
        Thread? worker;
        lock (_queueLock)
        {
            _stopping = true;
            _pendingRequests.Clear();
            worker = _workerThread;
            _workerThread = null;
            Monitor.PulseAll(_queueLock);
        }

        if (worker != null && worker.IsAlive && Thread.CurrentThread != worker)
        {
            worker.Join(1500);
        }

        while (_completedQueue.TryDequeue(out _))
        {
        }
    }

    public void UpdateForCamera(Camera3D camera, float dt)
    {
        if (!_isInitialized || _ismModel == null || !IsInstanceValid(camera))
            return;

        _lastCamera = camera;
        Vector3 camLocal = ToLocal(camera.GlobalPosition);
        Vector3 halfDisplay = _physicalSizeKpc * (0.5f * _kpcToDisplay);

        // Distance from camera to galaxy bounding box surface (0 when flying inside the galaxy!)
        float dx = MathF.Max(MathF.Abs(camLocal.X) - halfDisplay.X, 0.0f);
        float dy = MathF.Max(MathF.Abs(camLocal.Y) - halfDisplay.Y, 0.0f);
        float dz = MathF.Max(MathF.Abs(camLocal.Z) - halfDisplay.Z, 0.0f);
        float distToBox = MathF.Sqrt(dx * dx + dy * dy + dz * dz);

        // Independent nebula fade so nebulae guide close exploration before entering the parsec star bubble
        float damp = 1.0f - MathF.Exp(-8.0f * Math.Clamp(dt, 0.0001f, 0.1f));
        if (ShowNebulae)
        {
            float nebSpan = MathF.Max(NebulaActivationDistance - NebulaFadeFullDistance, 0.1f * GalaxyViewController.WorldScale);
            float nebU = Math.Clamp((NebulaActivationDistance - distToBox) / nebSpan, 0.0f, 1.0f);
            float targetNebAlpha = nebU * nebU * (3.0f - 2.0f * nebU);
            _nebulaVisibilityAlpha = Mathf.Lerp(_nebulaVisibilityAlpha, targetNebAlpha, damp);
            if (_nebulaVisibilityAlpha < 0.002f && targetNebAlpha <= 0.0f)
            {
                _nebulaVisibilityAlpha = 0.0f;
            }
        }
        else
        {
            _nebulaVisibilityAlpha = 0.0f;
        }
        _nebulaMaterial?.SetShaderParameter("global_alpha", _nebulaVisibilityAlpha);
        if (_nebulaeInstance != null && IsInstanceValid(_nebulaeInstance))
        {
            _nebulaeInstance.Visible = ShowNebulae && _nebulaVisibilityAlpha > 0.005f;
        }

        // Track local physical stellar mass density at the camera for telemetry (chunk size stays fixed per galaxy)
        Vector3 chunkAnchor = new(
            Math.Clamp(camLocal.X, -halfDisplay.X, halfDisplay.X),
            Math.Clamp(camLocal.Y, -halfDisplay.Y, halfDisplay.Y),
            Math.Clamp(camLocal.Z, -halfDisplay.Z, halfDisplay.Z)
        );
        Vector3 anchorKpc = chunkAnchor * (1.0f / _kpcToDisplay) + _boundsCenterKpc;
        _localDensitySolarPerPc3 = _ismModel.EvaluatePhysicalMassDensitySolarPerKpc3(anchorKpc) * 1e-9;

        // Smoothly reveal the central supermassive black hole as the camera approaches the nucleus
        if (HasCentralSmbh && _smbhInstance != null && IsInstanceValid(_smbhInstance))
        {
            float camToSmbh = camLocal.DistanceTo(SmbhLocalDisplayPos);
            float smbhVisR = MathF.Max(CurrentRenderRadiusDisplay * 4.5f, _smbhVisualRadiusDisplay * 35.0f);
            float innerFade = smbhVisR * 0.60f;
            float smbhU = Math.Clamp((smbhVisR - camToSmbh) / MathF.Max(smbhVisR - innerFade, 1e-4f * GalaxyViewController.WorldScale), 0.0f, 1.0f);
            float targetSmbhAlpha = smbhU * smbhU * (3.0f - 2.0f * smbhU);
            _smbhVisibilityAlpha = Mathf.Lerp(_smbhVisibilityAlpha, targetSmbhAlpha, damp);
            if (_smbhVisibilityAlpha < 0.002f && targetSmbhAlpha <= 0.0f)
            {
                _smbhVisibilityAlpha = 0.0f;
            }
            _smbhMaterial?.SetShaderParameter("global_alpha", _smbhVisibilityAlpha);
            _smbhInstance.Visible = _smbhVisibilityAlpha > 0.005f;
        }

        // Very low parsec-scale star render distance: activate only when camera is inside/right next to the galaxy
        float renderRadDisp = CurrentRenderRadiusDisplay;
        float activateDist = MathF.Max(renderRadDisp * 1.6f, 0.02f * GalaxyViewController.WorldScale);
        float unloadDist = MathF.Max(renderRadDisp * 2.4f, 0.04f * GalaxyViewController.WorldScale);

        if (!_isStreamActive && distToBox <= activateDist)
        {
            _isStreamActive = true;
        }
        else if (_isStreamActive && distToBox >= unloadDist)
        {
            _isStreamActive = false;
            ClearAllChunks();
        }

        float targetAlpha = 0.0f;
        if (_isStreamActive)
        {
            float u = Math.Clamp((activateDist - distToBox) / MathF.Max(activateDist, 1e-4f * GalaxyViewController.WorldScale), 0.0f, 1.0f);
            targetAlpha = u * u * (3.0f - 2.0f * u);
        }

        _starVisibilityAlpha = Mathf.Lerp(_starVisibilityAlpha, targetAlpha, damp);
        if (_starVisibilityAlpha < 0.002f && targetAlpha <= 0.0f)
        {
            _starVisibilityAlpha = 0.0f;
        }

        _starMaterial?.SetShaderParameter("global_alpha", _starVisibilityAlpha);
        _starMaterial?.SetShaderParameter("render_radius", renderRadDisp);
        _starMaterial?.SetShaderParameter("display_to_pc", 1000.0f / _kpcToDisplay);

        if (!_isStreamActive)
            return;

        Vector3I newCenter = LocalToChunkCoord(camLocal, _chunkSizeDisplay);
        bool centerChanged = newCenter != _centerChunk;
        _centerChunk = newCenter;

        if (centerChanged || (_activeChunks.Count == 0 && _pendingChunks.Count == 0))
        {
            RefreshChunkRequests(newCenter, halfDisplay);
        }

        DrainCompletedChunks();
    }

    private void RefreshChunkRequests(Vector3I center, Vector3 halfDisplay)
    {
        int renderRadSq = RenderDistance * RenderDistance;
        int loadRadSq = LoadDistance * LoadDistance;
        int despawnRadSq = DespawnDistance * DespawnDistance;

        lock (_queueLock)
        {
            _priorityCenter = center;
            if (_pendingRequests.Count > 0)
            {
                List<Vector3I> toDrop = [];
                foreach (Vector3I c in _pendingRequests.Keys)
                {
                    Vector3I diff = c - center;
                    if (diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z > loadRadSq)
                    {
                        toDrop.Add(c);
                    }
                }
                foreach (Vector3I c in toDrop)
                {
                    _pendingRequests.Remove(c);
                }
            }
        }

        if (_pendingChunks.Count > 0)
        {
            List<Vector3I> dropPending = [];
            foreach (Vector3I c in _pendingChunks)
            {
                Vector3I diff = c - center;
                if (diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z > loadRadSq)
                {
                    dropPending.Add(c);
                }
            }
            foreach (Vector3I c in dropPending)
            {
                _pendingChunks.Remove(c);
            }
        }

        bool visibilityOrCountChanged = false;
        List<Vector3I> toDespawn = [];
        foreach (KeyValuePair<Vector3I, ActiveStarChunk> kvp in _activeChunks)
        {
            Vector3I diff = kvp.Key - center;
            int dSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
            if (dSq > despawnRadSq)
            {
                toDespawn.Add(kvp.Key);
            }
            else if (IsInstanceValid(kvp.Value.Instance))
            {
                bool shouldBeVis = dSq <= renderRadSq;
                if (kvp.Value.Instance.Visible != shouldBeVis)
                {
                    kvp.Value.Instance.Visible = shouldBeVis;
                    visibilityOrCountChanged = true;
                }
            }
        }

        foreach (Vector3I c in toDespawn)
        {
            if (_activeChunks.Remove(c, out ActiveStarChunk? removed))
            {
                _activeStarCount -= removed.Stars.Length;
                _activeStellarMassSolar = Math.Max(0.0, _activeStellarMassSolar - removed.TotalMassSolar);
                visibilityOrCountChanged = true;
                if (IsInstanceValid(removed.Instance))
                {
                    RemoveChild(removed.Instance);
                    removed.Instance.QueueFree();
                }
            }
        }

        if (visibilityOrCountChanged)
        {
            ActiveStarsVersion++;
        }

        // Enqueue missing chunks intersecting the galaxy box within LoadDistance (RenderDistance + 1)
        float halfChunk = _chunkSizeDisplay * 0.5f;
        lock (_queueLock)
        {
            for (int x = -LoadDistance; x <= LoadDistance; x++)
            {
                for (int y = -LoadDistance; y <= LoadDistance; y++)
                {
                    for (int z = -LoadDistance; z <= LoadDistance; z++)
                    {
                        if (x * x + y * y + z * z > loadRadSq)
                            continue;

                        Vector3I coord = center + new Vector3I(x, y, z);
                        if (_activeChunks.ContainsKey(coord) || _pendingChunks.Contains(coord))
                            continue;

                        // Skip chunks entirely outside the fitted galaxy bounding box
                        Vector3 chunkCenter = (Vector3)coord * _chunkSizeDisplay;
                        if (MathF.Abs(chunkCenter.X) - halfChunk > halfDisplay.X ||
                            MathF.Abs(chunkCenter.Y) - halfChunk > halfDisplay.Y ||
                            MathF.Abs(chunkCenter.Z) - halfChunk > halfDisplay.Z)
                        {
                            continue;
                        }

                        _pendingChunks.Add(coord);
                        _pendingRequests[coord] = true;
                    }
                }
            }
            Monitor.Pulse(_queueLock);
        }
    }

    private void ClearAllChunks()
    {
        lock (_queueLock)
        {
            _pendingRequests.Clear();
        }
        _pendingChunks.Clear();
        while (_completedQueue.TryDequeue(out _))
        {
        }

        foreach (ActiveStarChunk entry in _activeChunks.Values)
        {
            if (IsInstanceValid(entry.Instance))
            {
                RemoveChild(entry.Instance);
                entry.Instance.QueueFree();
            }
        }
        _activeChunks.Clear();
        _activeStarCount = 0;
        _activeStellarMassSolar = 0.0;
        ActiveStarsVersion++;
    }

    private void WorkerLoop()
    {
        while (true)
        {
            Vector3I nextCoord;
            bool hasWork = false;

            lock (_queueLock)
            {
                while (!_stopping && _pendingRequests.Count == 0)
                {
                    Monitor.Wait(_queueLock);
                }

                if (_stopping)
                    return;

                int bestDistSq = int.MaxValue;
                nextCoord = default;
                foreach (Vector3I coord in _pendingRequests.Keys)
                {
                    Vector3I diff = coord - _priorityCenter;
                    int dSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
                    if (!hasWork || dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        nextCoord = coord;
                        hasWork = true;
                    }
                }

                if (hasWork)
                {
                    _pendingRequests.Remove(nextCoord);
                }
            }

            if (!hasWork || _ismModel == null || _snapshot == null)
                continue;

            CompletedStarChunk chunkData = GenerateStarChunkData(nextCoord);
            if (!_stopping)
            {
                _completedQueue.Enqueue(chunkData);
            }
        }
    }

    private CompletedStarChunk GenerateStarChunkData(Vector3I chunkCoord)
    {
        GalaxySceneSnapshot snapshot = _snapshot!;
        GalacticIsmModel ismModel = _ismModel!;
        IReadOnlyList<GalacticNebula> nebulae = ismModel.Nebulae;

        ulong state = DeterministicHash.Combine(
            snapshot.Seed,
            DeterministicHash.Combine(chunkCoord, new Vector3I(0x5A17, 0x3C2D, 0x71B9))
        );

        Vector3 chunkCenterDisplay = (Vector3)chunkCoord * _chunkSizeDisplay;
        Vector3 chunkMinDisplay = chunkCenterDisplay - Vector3.One * (_chunkSizeDisplay * 0.5f);
        float invScale = 1.0f / _kpcToDisplay;
        float chunkSizeKpc = _chunkSizePc * 0.001f;
        double chunkVolKpc3 = (double)chunkSizeKpc * chunkSizeKpc * chunkSizeKpc;
        Vector3 chunkMinKpc = chunkMinDisplay * invScale + _boundsCenterKpc;
        Vector3 halfKpc = _physicalSizeKpc * 0.5f;
        Vector3 minBoundKpc = _boundsCenterKpc - halfKpc;
        Vector3 maxBoundKpc = _boundsCenterKpc + halfKpc;

        // Exact 8-octant physical stellar mass integral for this chunk (sums to M_* over the full galaxy)
        double sumDensity = 0.0;
        for (int ix = 0; ix < 2; ix++)
        {
            float px = chunkMinKpc.X + (ix + 0.5f) * 0.5f * chunkSizeKpc;
            for (int iy = 0; iy < 2; iy++)
            {
                float py = chunkMinKpc.Y + (iy + 0.5f) * 0.5f * chunkSizeKpc;
                for (int iz = 0; iz < 2; iz++)
                {
                    float pz = chunkMinKpc.Z + (iz + 0.5f) * 0.5f * chunkSizeKpc;
                    sumDensity += ismModel.EvaluatePhysicalMassDensitySolarPerKpc3(new Vector3(px, py, pz));
                }
            }
        }

        double chunkTargetMassSolar = (sumDensity / 8.0) * chunkVolKpc3;
        if (chunkTargetMassSolar <= 1e-6)
        {
            return new CompletedStarChunk(chunkCoord, 0.0, [], [], [], []);
        }

        double maxAge = Math.Max(0.5, snapshot.Context.GetSafeUniverseAgeGyr() - 0.3);
        var stars = new List<StarStats>(Math.Min(MaxStarsPerChunk, 128));
        var xforms = new List<Transform3D>(Math.Min(MaxStarsPerChunk, 128));
        var colors = new List<Color>(Math.Min(MaxStarsPerChunk, 128));
        var customs = new List<Color>(Math.Min(MaxStarsPerChunk, 128));

        // Unbiased 1:1 surviving-mass budget accumulator over the pure Kroupa (2001) IMF
        double accumulatedMass = 0.0;
        int attempt = 0;
        while (accumulatedMass < chunkTargetMassSolar && stars.Count < MaxStarsPerChunk)
        {
            Vector3 posKpc = Vector3.Zero;
            bool inside = false;
            for (int tries = 0; tries < 8; tries++)
            {
                posKpc = new Vector3(
                    chunkMinKpc.X + (float)NextU01(ref state) * chunkSizeKpc,
                    chunkMinKpc.Y + (float)NextU01(ref state) * chunkSizeKpc,
                    chunkMinKpc.Z + (float)NextU01(ref state) * chunkSizeKpc
                );
                if (posKpc.X >= minBoundKpc.X && posKpc.X <= maxBoundKpc.X &&
                    posKpc.Y >= minBoundKpc.Y && posKpc.Y <= maxBoundKpc.Y &&
                    posKpc.Z >= minBoundKpc.Z && posKpc.Z <= maxBoundKpc.Z)
                {
                    inside = true;
                    break;
                }
            }
            if (!inside)
                break;

            // Keep stars outside the central SMBH event horizon shadow
            if (HasCentralSmbh && posKpc.Length() * _kpcToDisplay < _smbhVisualRadiusDisplay * 0.45f)
            {
                attempt++;
                continue;
            }

            LocalIsmSample ism = ismModel.EvaluateLocalIsm(posKpc);
            int hostNebulaIdx = ism.NearestNebulaIndex;
            double birthAgeGyr;
            double birthDustTempK = ism.DustTempK;
            double feH = ism.MetallicityFeH;
            double alpha = ism.AlphaOverFe;

            if (hostNebulaIdx >= 0 && ism.NearestNebulaDistanceKpc <= nebulae[hostNebulaIdx].VisualRadiusKpc * 1.4f)
            {
                GalacticNebula neb = nebulae[hostNebulaIdx];
                birthDustTempK = neb.DustTempK;
                feH = neb.MetallicityFeH + SampleNormal(ref state) * 0.06;
                alpha = neb.AlphaOverFe + SampleNormal(ref state) * 0.03;

                birthAgeGyr = neb.Type switch
                {
                    GalacticNebulaType.EmissionNebula => 0.0005 + 0.015 * NextU01(ref state),
                    GalacticNebulaType.DarkNebula => 0.0001 + 0.008 * NextU01(ref state),
                    GalacticNebulaType.ReflectionNebula => 0.010 + 0.170 * NextU01(ref state),
                    _ => Math.Max(0.005, ism.MeanBirthAgeGyr * (0.55 + 0.90 * NextU01(ref state)))
                };
            }
            else
            {
                hostNebulaIdx = -1;
                if (ismModel.IsIrregular)
                {
                    if (NextU01(ref state) < 0.30 * ismModel.StarFormationActivity)
                    {
                        birthAgeGyr = 0.0005 + 0.25 * Math.Pow(NextU01(ref state), 2.0);
                    }
                    else
                    {
                        birthAgeGyr = Math.Clamp(Math.Min(snapshot.AgeGyr * 1.4, maxAge) * Math.Pow(NextU01(ref state), 0.85), 0.002, maxAge);
                    }
                }
                else if (ismModel.HasDisk && NextU01(ref state) >= ism.BulgeFraction)
                {
                    if (ism.ThickDiskFraction > 0.5f || ismModel.StarFormationActivity < 0.08)
                    {
                        double meanOld = Math.Min(snapshot.AgeGyr + 1.5, maxAge - 0.5);
                        birthAgeGyr = Math.Clamp(meanOld + SampleNormal(ref state) * 1.4, 1.5, maxAge);
                    }
                    else if (ism.ArmFactor > 0.30f && NextU01(ref state) < 0.28 * ism.ArmFactor * ismModel.StarFormationActivity)
                    {
                        birthAgeGyr = 0.0005 + 0.28 * Math.Pow(NextU01(ref state), 2.0);
                    }
                    else
                    {
                        birthAgeGyr = Math.Clamp(Math.Min(snapshot.AgeGyr * 1.35, maxAge) * Math.Pow(NextU01(ref state), 0.85), 0.002, maxAge);
                    }
                }
                else
                {
                    double meanOld = Math.Min(snapshot.AgeGyr + 1.2, maxAge - 0.4);
                    birthAgeGyr = Math.Clamp(meanOld + SampleNormal(ref state) * 1.35, 2.0, maxAge);
                }

                feH += SampleNormal(ref state) * 0.12;
                alpha += SampleNormal(ref state) * 0.04;
            }

            feH = Math.Clamp(feH, -2.50, 0.60);
            alpha = Math.Clamp(alpha, -0.10, 0.65);
            double zVal = GalacticIsmModel.FeHToZ(feH);

            ulong starSeed = DeterministicHash.Combine(snapshot.Seed, DeterministicHash.Combine(chunkCoord, new Vector3I(attempt++, stars.Count, hostNebulaIdx + 17)));
            ulong starRng = starSeed;
            double m0 = StellarEvolutionModel.SampleImfMass(ref starRng, birthDustTempK, zVal, minMass: 0.06);

            StarStats st = StellarEvolutionModel.EvolveStar(
                starSeed,
                posKpc,
                m0,
                birthAgeGyr,
                feH,
                alpha,
                birthDustTempK,
                hostNebulaIdx
            );

            // Unbiased boundary acceptance so E[sum M_curr] == chunkTargetMassSolar (brown dwarfs included)
            double starMass = Math.Max(st.CurrentMassSolar, 0.01);
            double remaining = chunkTargetMassSolar - accumulatedMass;
            if (starMass > remaining && NextU01(ref starRng) >= remaining / starMass)
                break;

            float glowProfile = st.State switch
            {
                StellarEvolutionState.BlackHole => 3.0f,
                StellarEvolutionState.WhiteDwarf or StellarEvolutionState.NeutronStar => 2.0f,
                StellarEvolutionState.RedGiant or StellarEvolutionState.AsymptoticGiant or
                StellarEvolutionState.Supergiant or StellarEvolutionState.CoreHeliumBurning => 1.0f,
                _ => 0.0f
            };

            float visualDiam = ComputeStarVisualDiameter(st, _chunkSizeDisplay);
            float effAbsMagV = ComputeEffectiveAbsMagV(st);
            Color linCol = StellarEvolutionModel.SrgbToLinear(st.Color);

            // Store offsets relative to chunk origin for full float32 precision inside sub-parsec chunks
            Vector3 localOffset = (posKpc - _boundsCenterKpc) * _kpcToDisplay - chunkCenterDisplay;
            Basis basis = Basis.Identity.Scaled(new Vector3(visualDiam, visualDiam, visualDiam));
            stars.Add(st);
            xforms.Add(new Transform3D(basis, localOffset));
            colors.Add(new Color(linCol.R, linCol.G, linCol.B, 1.0f));
            customs.Add(new Color(glowProfile, effAbsMagV, 0.0f, 0.0f));

            accumulatedMass += starMass;
            if (starMass > remaining)
                break;
        }

        return new CompletedStarChunk(
            chunkCoord,
            accumulatedMass,
            [.. stars],
            [.. xforms],
            [.. colors],
            [.. customs]
        );
    }

    private void DrainCompletedChunks()
    {
        if (_starMesh == null)
            return;

        int renderRadSq = RenderDistance * RenderDistance;
        int despawnRadSq = DespawnDistance * DespawnDistance;
        int finalized = 0;

        while (finalized < MaxChunkFinalizesPerFrame && _completedQueue.TryDequeue(out CompletedStarChunk data))
        {
            _pendingChunks.Remove(data.ChunkCoord);

            if (_activeChunks.ContainsKey(data.ChunkCoord))
                continue;

            Vector3I diff = data.ChunkCoord - _centerChunk;
            int dSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
            if (dSq > despawnRadSq)
                continue;

            var bounds = new Aabb(
                -Vector3.One * (_chunkSizeDisplay * 0.65f),
                Vector3.One * (_chunkSizeDisplay * 1.3f)
            );

            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = _starMesh,
                CustomAabb = bounds,
                InstanceCount = data.Stars.Length
            };

            for (int i = 0; i < data.Stars.Length; i++)
            {
                mm.SetInstanceTransform(i, data.Transforms[i]);
                mm.SetInstanceColor(i, data.Colors[i]);
                mm.SetInstanceCustomData(i, data.CustomData[i]);
            }

            var inst = new MultiMeshInstance3D
            {
                Name = $"StarChunk_{data.ChunkCoord.X}_{data.ChunkCoord.Y}_{data.ChunkCoord.Z}",
                Position = (Vector3)data.ChunkCoord * _chunkSizeDisplay,
                Multimesh = mm,
                CustomAabb = bounds,
                IgnoreOcclusionCulling = true,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = dSq <= renderRadSq
            };
            AddChild(inst);

            var newChunk = new ActiveStarChunk
            {
                Coord = data.ChunkCoord,
                TotalMassSolar = data.TotalMassSolar,
                Instance = inst,
                Stars = data.Stars,
                BaseLinearColors = data.Colors
            };
            _activeChunks[data.ChunkCoord] = newChunk;
            if (_isolateFilteredIn3D && _starFilterPredicate != null)
            {
                ApplyFilterToChunk(newChunk, _lastCamera);
            }
            _activeStarCount += data.Stars.Length;
            _activeStellarMassSolar += data.TotalMassSolar;
            ActiveStarsVersion++;
            finalized++;
        }
    }

    /// <summary>
    /// Populates <paramref name="output"/> with all currently visible active stars and their distances in parsecs.
    /// </summary>
    public void CollectActiveStars(Camera3D camera, List<ActiveStarEntry> output)
    {
        output.Clear();
        if (!_isInitialized || !IsInstanceValid(camera))
            return;

        Vector3 camPos = camera.GlobalPosition;
        float dispToPc = 1000.0f / _kpcToDisplay;
        foreach (ActiveStarChunk entry in _activeChunks.Values)
        {
            if (!IsInstanceValid(entry.Instance) || !entry.Instance.Visible)
                continue;

            StarStats[] stars = entry.Stars;
            for (int i = 0; i < stars.Length; i++)
            {
                Vector3 wp = ToGlobal((stars[i].LocalPosKpc - _boundsCenterKpc) * _kpcToDisplay);
                output.Add(new ActiveStarEntry(stars[i], wp, camPos.DistanceTo(wp) * dispToPc));
            }
        }
    }

    /// <summary>
    /// Programmatically selects a star, raises <see cref="StarSelected"/>, and returns its world position.
    /// </summary>
    public Vector3 SelectStar(StarStats star)
    {
        _hasSelectedStar = true;
        _selectedStar = star;
        _selectedNebulaIndex = -1;
        GalacticNebula? host = _ismModel != null && star.HostNebulaIndex >= 0 && star.HostNebulaIndex < _ismModel.Nebulae.Count
            ? _ismModel.Nebulae[star.HostNebulaIndex]
            : null;
        StarSelected?.Invoke(star, host);
        return ToGlobal((star.LocalPosKpc - _boundsCenterKpc) * _kpcToDisplay);
    }

    /// <summary>
    /// Selects a star reticle and returns its world position without raising <see cref="StarSelected"/>.
    /// </summary>
    public Vector3 FocusStar(StarStats star)
    {
        _hasSelectedStar = true;
        _selectedStar = star;
        _selectedNebulaIndex = -1;
        return ToGlobal((star.LocalPosKpc - _boundsCenterKpc) * _kpcToDisplay);
    }

    /// <summary>
    /// Selects a nebula reticle and returns its world position without raising <see cref="NebulaSelected"/>.
    /// </summary>
    public Vector3 FocusNebula(GalacticNebula nebula)
    {
        _hasSelectedStar = false;
        _selectedNebulaIndex = nebula.Index;
        return ToGlobal((nebula.PositionKpc - _boundsCenterKpc) * _kpcToDisplay);
    }

    public float GetNebulaVisualRadiusDisplay(GalacticNebula nebula) =>
        nebula.VisualRadiusKpc * _kpcToDisplay;

    /// <summary>
    /// Applies or clears 3D star dimming for non-matching stars based on the active search filter predicate.
    /// </summary>
    public void SetStarFilter(Func<StarStats, float, bool>? predicate, Camera3D? camera, bool isolateIn3D)
    {
        _starFilterPredicate = predicate;
        _isolateFilteredIn3D = isolateIn3D;
        foreach (ActiveStarChunk chunk in _activeChunks.Values)
        {
            ApplyFilterToChunk(chunk, camera);
        }
    }

    private void ApplyFilterToChunk(ActiveStarChunk chunk, Camera3D? camera)
    {
        if (!IsInstanceValid(chunk.Instance) || chunk.Instance.Multimesh == null)
            return;

        MultiMesh mm = chunk.Instance.Multimesh;
        Color[] baseColors = chunk.BaseLinearColors;
        StarStats[] stars = chunk.Stars;
        int count = Math.Min(stars.Length, baseColors.Length);

        if (!_isolateFilteredIn3D || _starFilterPredicate == null)
        {
            for (int i = 0; i < count; i++)
            {
                mm.SetInstanceColor(i, baseColors[i]);
            }
            return;
        }

        bool hasCam = camera != null && IsInstanceValid(camera);
        Vector3 camPos = hasCam ? camera!.GlobalPosition : Vector3.Zero;
        float dispToPc = 1000.0f / _kpcToDisplay;

        for (int i = 0; i < count; i++)
        {
            float distPc = 0.0f;
            if (hasCam)
            {
                Vector3 wp = ToGlobal((stars[i].LocalPosKpc - _boundsCenterKpc) * _kpcToDisplay);
                distPc = camPos.DistanceTo(wp) * dispToPc;
            }
            bool matches = _starFilterPredicate(stars[i], distPc);
            Color c = baseColors[i];
            mm.SetInstanceColor(i, new Color(c.R, c.G, c.B, matches ? 1.0f : 0.06f));
        }
    }

    /// <summary>
    /// Picks the central SMBH, closest star, or physical nebula under <paramref name="screenPos"/>.
    /// Returns true if an object was selected and notifies listeners.
    /// </summary>
    public bool TrySelectAtScreenPos(
        Camera3D camera,
        Vector2 screenPos,
        out Vector3 selectedWorldPos,
        out bool selectedIsStar,
        out bool selectedIsSmbh)
    {
        selectedWorldPos = Vector3.Zero;
        selectedIsStar = false;
        selectedIsSmbh = false;
        if (!_isInitialized || _ismModel == null)
            return false;

        Vector3 camPos = camera.GlobalPosition;

        // 0. Check central supermassive black hole first when visible
        if (HasCentralSmbh && _smbhVisibilityAlpha > 0.15f)
        {
            Vector3 smbhWp = SmbhWorldPos;
            if (!camera.IsPositionBehind(smbhWp))
            {
                float vpHeight = MathF.Max(GetViewport()?.GetVisibleRect().Size.Y ?? 720.0f, 1.0f);
                float tanHalfFov = MathF.Tan(Mathf.DegToRad(camera.Fov) * 0.5f);
                float projScale = vpHeight / MathF.Max(2.0f * tanHalfFov, 1e-4f);
                float camDist = MathF.Max(camPos.DistanceTo(smbhWp), 1e-5f * GalaxyViewController.WorldScale);
                float hitPx = Math.Clamp(_smbhVisualRadiusDisplay * 0.5f * projScale / camDist, 14.0f, 48.0f);
                if (screenPos.DistanceTo(camera.UnprojectPosition(smbhWp)) <= hitPx)
                {
                    _hasSelectedStar = false;
                    _selectedNebulaIndex = -1;
                    selectedWorldPos = smbhWp;
                    selectedIsSmbh = true;
                    SmbhSelected?.Invoke(CentralSmbh);
                    return true;
                }
            }
        }

        float bestScore = float.PositiveInfinity;
        bool foundStar = false;
        StarStats bestStar = default;
        int bestNebulaIdx = -1;
        Vector3 bestWorldPos = Vector3.Zero;

        // 1. Check visible nearby stars inside the parsec render bubble (tight 14 px hit radius)
        if (_starVisibilityAlpha > 0.15f)
        {
            float maxStarPickDist = CurrentRenderRadiusDisplay * 1.15f;
            foreach (ActiveStarChunk entry in _activeChunks.Values)
            {
                if (!IsInstanceValid(entry.Instance) || !entry.Instance.Visible)
                    continue;

                StarStats[] stars = entry.Stars;
                for (int i = 0; i < stars.Length; i++)
                {
                    Vector3 wp = ToGlobal((stars[i].LocalPosKpc - _boundsCenterKpc) * _kpcToDisplay);
                    if (camera.IsPositionBehind(wp))
                        continue;

                    float camDist = camPos.DistanceTo(wp);
                    if (camDist > maxStarPickDist)
                        continue;

                    Vector2 sp = camera.UnprojectPosition(wp);
                    float pxDist = screenPos.DistanceTo(sp);
                    if (pxDist <= 14.0f && pxDist < bestScore)
                    {
                        bestScore = pxDist;
                        foundStar = true;
                        bestStar = stars[i];
                        bestNebulaIdx = -1;
                        bestWorldPos = wp;
                    }
                }
            }
        }

        // 2. Check physical nebulae if no star was closer
        if (!foundStar && ShowNebulae && _nebulaVisibilityAlpha > 0.15f)
        {
            IReadOnlyList<GalacticNebula> nebulae = _ismModel.Nebulae;
            float vpHeight = MathF.Max(GetViewport()?.GetVisibleRect().Size.Y ?? 720.0f, 1.0f);
            float tanHalfFov = MathF.Tan(Mathf.DegToRad(camera.Fov) * 0.5f);
            float projScale = vpHeight / MathF.Max(2.0f * tanHalfFov, 1e-4f);

            for (int i = 0; i < nebulae.Count; i++)
            {
                GalacticNebula neb = nebulae[i];
                Vector3 wp = ToGlobal((neb.PositionKpc - _boundsCenterKpc) * _kpcToDisplay);
                if (camera.IsPositionBehind(wp))
                    continue;

                float camDist = camPos.DistanceTo(wp);
                float radDisplay = neb.VisualRadiusKpc * _kpcToDisplay;
                float hitPx = Math.Clamp(radDisplay * projScale / MathF.Max(camDist, 1e-4f * GalaxyViewController.WorldScale), 12.0f, 44.0f);
                Vector2 sp = camera.UnprojectPosition(wp);
                float pxDist = screenPos.DistanceTo(sp);
                if (pxDist <= hitPx && pxDist < bestScore)
                {
                    bestScore = pxDist;
                    bestNebulaIdx = i;
                    bestWorldPos = wp;
                }
            }
        }

        if (foundStar)
        {
            _hasSelectedStar = true;
            _selectedStar = bestStar;
            _selectedNebulaIndex = -1;
            selectedWorldPos = bestWorldPos;
            selectedIsStar = true;
            GalacticNebula? host = bestStar.HostNebulaIndex >= 0 && bestStar.HostNebulaIndex < _ismModel.Nebulae.Count
                ? _ismModel.Nebulae[bestStar.HostNebulaIndex]
                : null;
            StarSelected?.Invoke(bestStar, host);
            return true;
        }

        if (bestNebulaIdx >= 0)
        {
            _hasSelectedStar = false;
            _selectedNebulaIndex = bestNebulaIdx;
            selectedWorldPos = bestWorldPos;
            selectedIsStar = false;
            NebulaSelected?.Invoke(_ismModel.Nebulae[bestNebulaIdx]);
            return true;
        }

        if (_hasSelectedStar || _selectedNebulaIndex >= 0)
        {
            _hasSelectedStar = false;
            _selectedNebulaIndex = -1;
            ObjectSelectionCleared?.Invoke();
        }
        return false;
    }

    private static float ComputeStarVisualDiameter(StarStats st, float chunkSizeDisplay)
    {
        float rel;
        if (st.State == StellarEvolutionState.BlackHole)
        {
            rel = 0.014f;
        }
        else if (st.State == StellarEvolutionState.NeutronStar)
        {
            rel = 0.0050f;
        }
        else if (st.State == StellarEvolutionState.BrownDwarf)
        {
            rel = 0.0052f;
        }
        else if (st.State == StellarEvolutionState.WhiteDwarf)
        {
            double logLvWd = -0.4 * (Math.Clamp(st.AbsoluteMagV, 5.0, 20.0) - 4.83);
            rel = (float)Math.Clamp(0.0075 + 0.0012 * logLvWd, 0.0048, 0.011);
        }
        else
        {
            // Scale bounding sphere from optical visual magnitude M_V so faint dwarfs stay pinpoint
            // while bright giants/supergiants have headroom for their HDR bloom coronas
            double logLv = Math.Clamp(-0.4 * (st.AbsoluteMagV - 4.83), -5.0, 5.5);
            rel = (float)(0.013 * Math.Pow(10.0, 0.145 * logLv));
            if (st.State is StellarEvolutionState.Supergiant or StellarEvolutionState.AsymptoticGiant)
                rel *= 1.18f;
            rel = Math.Clamp(rel, 0.0048f, 0.072f);
        }
        return rel * 0.2f * chunkSizeDisplay;
    }

    private static float ComputeEffectiveAbsMagV(StarStats st)
    {
        if (st.State == StellarEvolutionState.BlackHole)
            return 15.5f; // Quiescent stellar-BH accretion rim, faint unless close
        return (float)Math.Clamp(st.AbsoluteMagV, -12.0, 32.0);
    }

    private static Vector3I LocalToChunkCoord(Vector3 localPos, float chunkSizeDisplay)
    {
        float inv = 1.0f / MathF.Max(chunkSizeDisplay, 1e-7f);
        return new Vector3I(
            Mathf.FloorToInt(localPos.X * inv + 0.5f),
            Mathf.FloorToInt(localPos.Y * inv + 0.5f),
            Mathf.FloorToInt(localPos.Z * inv + 0.5f)
        );
    }

    private static double NextU01(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = DeterministicHash.Mix(state);
        return ((z >> 11) + 0.5) * (1.0 / (1UL << 53));
    }

    private static double SampleNormal(ref ulong state)
    {
        double u1 = NextU01(ref state);
        double u2 = NextU01(ref state);
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
