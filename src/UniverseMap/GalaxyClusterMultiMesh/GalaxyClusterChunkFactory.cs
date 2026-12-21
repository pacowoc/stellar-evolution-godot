using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

public readonly record struct RawClusterData(
    Vector3 Position,
    float Radius,
    float Elongation,
    Quaternion Orientation,
    Vector3I CellLocation
);

public readonly record struct CompletedChunkData(
    Vector3I ChunkCoord,
    int GenerationVersion,
    RawClusterData[] Clusters
);

public partial class GalaxyClusterChunkFactory : Node3D
{
    public const int WorkgroupSize = 8;
    public const int ClusterGpuStride = 64;
    public const int ClusterCountSize = 4;

    private sealed class ChunkComputeRequest
    {
        public required Vector3I ChunkCoord { get; init; }
        public required int GenerationVersion { get; init; }
        public required int CellsPerAxis { get; init; }
        public required byte[] ParamBytes { get; init; }
        public TaskCompletionSource<RawClusterData[]>? SyncWaiter { get; init; }
    }

    private RenderingDevice? _rd = null;

    private Rid _computeShader;
    private Rid _pipeline;
    private Rid _clusterBuffer;
    private Rid _clusterCountBuffer;
    private Rid _paramsBuffer;
    private Rid _uniformSet;

    private int _allocatedCellsPerAxis = -1;
    private volatile bool _isInitialized = false;

    private readonly object _queueLock = new();
    private readonly Dictionary<Vector3I, ChunkComputeRequest> _pendingRequests = [];
    private readonly ConcurrentQueue<CompletedChunkData> _completedQueue = new();
    private Thread? _workerThread;
    private volatile bool _stopping;
    private Vector3I _priorityCenter;
    private int _activeLoadDistance = 6;
    private int _activeGenerationVersion;

    public override void _Ready()
    {
        EnsureInitialized();
    }

    public override void _ExitTree()
    {
        Cleanup();
    }

    /// <summary>
    /// Loads SPIR-V on the calling (main) thread and starts the dedicated background worker thread
    /// that creates, exclusively owns, and disposes the local <see cref="RenderingDevice"/>
    /// (satisfying Godot's <c>render_thread_id</c> check).
    /// </summary>
    public bool EnsureInitialized(int cellsPerAxis = 27)
    {
        int clampedCells = Math.Clamp(cellsPerAxis, 1, 64);

        if (_isInitialized && _workerThread != null && _workerThread.IsAlive)
            return true;

        if (_workerThread != null && !_workerThread.IsAlive)
        {
            Cleanup();
        }

        RDShaderFile? shaderFile = GD.Load<RDShaderFile>("res://src/shaders/compute_clusters.glsl");
        if (shaderFile == null)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to load compute_clusters.glsl.");
            return false;
        }

        RDShaderSpirV? spirv = shaderFile.GetSpirV();
        if (spirv == null)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to get SPIR-V for compute shader.");
            return false;
        }

        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
        {
            GD.PushError($"GalaxyClusterChunkFactory: Compute shader compile error: {spirv.CompileErrorCompute}");
            return false;
        }

        _stopping = false;
        var initReady = new ManualResetEventSlim(false);
        bool initSucceeded = false;

        _workerThread = new Thread(() => WorkerLoop(spirv, clampedCells, initReady, ref initSucceeded))
        {
            IsBackground = true,
            Name = "GalaxyClusterGpuWorker"
        };
        _workerThread.Start();

        bool signaled = initReady.Wait(5000);
        initReady.Dispose();

        if (!signaled || !initSucceeded)
        {
            if (!signaled)
            {
                GD.PushError("GalaxyClusterChunkFactory: Timed out initializing GPU worker thread.");
            }
            Cleanup();
            return false;
        }

        return true;
    }

    private bool InitializeOnWorkerThread(RDShaderSpirV spirv, int initialCellsPerAxis)
    {
        _rd = RenderingServer.CreateLocalRenderingDevice();
        if (_rd == null)
        {
            GD.PushError("GalaxyClusterChunkFactory: RenderingDevice unavailable.");
            return false;
        }

        _computeShader = _rd.ShaderCreateFromSpirV(spirv);
        if (!_computeShader.IsValid)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to create compute shader.");
            return false;
        }

        _pipeline = _rd.ComputePipelineCreate(_computeShader);
        if (!_pipeline.IsValid)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to create compute pipeline.");
            return false;
        }

        SetupParamsBuffer();
        EnsureClusterBuffersOnOwnerThread(initialCellsPerAxis);
        return _uniformSet.IsValid;
    }

    /// <summary>
    /// Updates the worker's priority center and drops stale or out-of-range pending requests.
    /// </summary>
    public void UpdatePriorityCenter(Vector3I center, int loadDistance, int generationVersion)
    {
        int loadRadiusSq = loadDistance * loadDistance;
        lock (_queueLock)
        {
            _priorityCenter = center;
            _activeLoadDistance = loadDistance;
            _activeGenerationVersion = generationVersion;

            if (_pendingRequests.Count == 0)
                return;

            List<Vector3I> toDrop = [];
            foreach (KeyValuePair<Vector3I, ChunkComputeRequest> kvp in _pendingRequests)
            {
                ChunkComputeRequest req = kvp.Value;
                if (req.SyncWaiter != null)
                    continue;

                Vector3I diff = req.ChunkCoord - center;
                int distSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
                if (req.GenerationVersion != generationVersion || distSq > loadRadiusSq)
                {
                    toDrop.Add(kvp.Key);
                }
            }

            foreach (Vector3I key in toDrop)
            {
                _pendingRequests.Remove(key);
            }
        }
    }

    /// <summary>
    /// Cancels all non-synchronous queued chunk requests and drains completed results from prior versions.
    /// </summary>
    public void CancelAllPending(int newGenerationVersion)
    {
        lock (_queueLock)
        {
            _activeGenerationVersion = newGenerationVersion;

            if (_pendingRequests.Count > 0)
            {
                List<Vector3I> toDrop = [];
                foreach (KeyValuePair<Vector3I, ChunkComputeRequest> kvp in _pendingRequests)
                {
                    if (kvp.Value.SyncWaiter == null)
                    {
                        toDrop.Add(kvp.Key);
                    }
                }

                foreach (Vector3I key in toDrop)
                {
                    _pendingRequests.Remove(key);
                }
            }
        }

        while (_completedQueue.TryDequeue(out _))
        {
        }
    }

    /// <summary>
    /// Enqueues a chunk for asynchronous GPU generation on the worker thread.
    /// Parameters are serialized on the caller's (main) thread so the worker touches no Godot Resources.
    /// </summary>
    public bool EnqueueChunk(Vector3I chunkCoord, GenerationContext context, int generationVersion)
    {
        int cellsPerAxis = context.GetClampedCellsPerAxis();
        if (!EnsureInitialized(cellsPerAxis))
            return false;

        byte[] paramBytes = CreateComputeParams(chunkCoord, context);
        var request = new ChunkComputeRequest
        {
            ChunkCoord = chunkCoord,
            GenerationVersion = generationVersion,
            CellsPerAxis = cellsPerAxis,
            ParamBytes = paramBytes
        };

        lock (_queueLock)
        {
            if (_stopping)
                return false;

            if (_pendingRequests.ContainsKey(chunkCoord))
                return true;

            _pendingRequests[chunkCoord] = request;
            Monitor.Pulse(_queueLock);
        }

        return true;
    }

    public bool TryDequeueCompleted(out CompletedChunkData result)
    {
        return _completedQueue.TryDequeue(out result);
    }

    private void WorkerLoop(RDShaderSpirV spirv, int initialCellsPerAxis, ManualResetEventSlim initReady, ref bool initSucceeded)
    {
        try
        {
            bool ok = false;
            try
            {
                ok = InitializeOnWorkerThread(spirv, initialCellsPerAxis);
            }
            catch (Exception ex)
            {
                GD.PushError($"GalaxyClusterChunkFactory: Failed to initialize worker RenderingDevice: {ex.Message}");
                ok = false;
            }

            _isInitialized = ok;
            initSucceeded = ok;
            try
            {
                initReady.Set();
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (!ok)
                return;

            while (true)
            {
                ChunkComputeRequest? nextRequest = null;

                lock (_queueLock)
                {
                    while (!_stopping && _pendingRequests.Count == 0)
                    {
                        Monitor.Wait(_queueLock);
                    }

                    if (_stopping)
                        break;

                    // Prioritize synchronous waiters first, then closest pending chunk to _priorityCenter
                    Vector3I bestKey = default;
                    int bestDistSq = int.MaxValue;
                    bool found = false;

                    foreach (KeyValuePair<Vector3I, ChunkComputeRequest> kvp in _pendingRequests)
                    {
                        ChunkComputeRequest req = kvp.Value;
                        if (req.SyncWaiter != null)
                        {
                            bestKey = kvp.Key;
                            nextRequest = req;
                            found = true;
                            break;
                        }

                        Vector3I diff = req.ChunkCoord - _priorityCenter;
                        int distSq = diff.X * diff.X + diff.Y * diff.Y + diff.Z * diff.Z;
                        if (!found || distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            bestKey = kvp.Key;
                            nextRequest = req;
                            found = true;
                        }
                    }

                    if (found)
                    {
                        _pendingRequests.Remove(bestKey);
                    }
                }

                if (nextRequest == null)
                    continue;

                if (nextRequest.SyncWaiter == null)
                {
                    int currentVersion;
                    lock (_queueLock)
                    {
                        currentVersion = _activeGenerationVersion;
                    }
                    if (nextRequest.GenerationVersion != currentVersion)
                        continue;
                }

                RawClusterData[] clusters;
                try
                {
                    clusters = ExecuteChunkOnWorkerGpu(nextRequest.CellsPerAxis, nextRequest.ParamBytes);
                }
                catch (Exception ex)
                {
                    GD.PushError($"GalaxyClusterChunkFactory: Worker GPU error for chunk {nextRequest.ChunkCoord}: {ex.Message}");
                    clusters = [];
                }

                if (nextRequest.SyncWaiter != null)
                {
                    nextRequest.SyncWaiter.TrySetResult(clusters);
                }
                else
                {
                    bool stillValid;
                    lock (_queueLock)
                    {
                        stillValid = !_stopping && nextRequest.GenerationVersion == _activeGenerationVersion;
                    }

                    if (stillValid)
                    {
                        _completedQueue.Enqueue(new CompletedChunkData(
                            nextRequest.ChunkCoord,
                            nextRequest.GenerationVersion,
                            clusters
                        ));
                    }
                }
            }
        }
        finally
        {
            FreeResourcesOnOwnerThread();
        }
    }

    private void EnsureClusterBuffersOnOwnerThread(int cellsPerAxis)
    {
        if (_rd == null)
            return;

        if (_allocatedCellsPerAxis == cellsPerAxis && _clusterBuffer.IsValid && _clusterCountBuffer.IsValid && _uniformSet.IsValid)
            return;

        if (_uniformSet.IsValid)
        {
            _rd.FreeRid(_uniformSet);
            _uniformSet = new Rid();
        }

        if (_clusterBuffer.IsValid)
        {
            _rd.FreeRid(_clusterBuffer);
            _clusterBuffer = new Rid();
        }

        int maxClusters = cellsPerAxis * cellsPerAxis * cellsPerAxis;
        _clusterBuffer = _rd.StorageBufferCreate((uint)(maxClusters * ClusterGpuStride));

        if (!_clusterCountBuffer.IsValid)
        {
            byte[] countData = BitConverter.GetBytes(0);
            _clusterCountBuffer = _rd.StorageBufferCreate(ClusterCountSize, countData);
        }

        _allocatedCellsPerAxis = cellsPerAxis;
        SetupUniformSet();
    }

    private void SetupParamsBuffer()
    {
        if (_rd == null)
            return;

        byte[] data = CreateComputeParams(Vector3I.Zero, GenerationContext.Default);
        _paramsBuffer = _rd.StorageBufferCreate((uint)data.Length, data);
    }

    private static byte[] CreateComputeParams(Vector3I chunkCoordinate, GenerationContext context)
    {
        var buffer = new List<byte>(144);

        void AddInt(int value)
        {
            buffer.AddRange(BitConverter.GetBytes(value));
        }

        void AddFloat(float value)
        {
            buffer.AddRange(BitConverter.GetBytes(value));
        }

        int cellsPerAxis = context.GetClampedCellsPerAxis();
        int octaves = context.GetSafeOctaves();
        float minRadius = Mathf.Max(context.MinClusterRadius, 0.001f);
        float maxRadius = Mathf.Max(minRadius, context.MaxClusterRadius);
        float minElong = Mathf.Max(context.MinClusterElongation, 0.01f);
        float maxElong = Mathf.Max(minElong, context.MaxClusterElongation);

        // basic: seed, octaves, cells_per_axis, padding
        AddInt((int)context.Seed);
        AddInt(octaves);
        AddInt(cellsPerAxis);
        AddInt(0);

        // chunk: chunk.x, chunk.y, chunk.z, padding
        AddInt(chunkCoordinate.X);
        AddInt(chunkCoordinate.Y);
        AddInt(chunkCoordinate.Z);
        AddInt(0);

        // volume (size xyz, padding)
        AddFloat(context.VolumeScale.X);
        AddFloat(context.VolumeScale.Y);
        AddFloat(context.VolumeScale.Z);
        AddFloat(0.0f);

        // origin (xyz, padding)
        AddFloat(context.FieldOrigin.X);
        AddFloat(context.FieldOrigin.Y);
        AddFloat(context.FieldOrigin.Z);
        AddFloat(0.0f);

        // generation (position_jitter, padding)
        AddFloat(Mathf.Clamp(context.PositionJitter, 0.0f, 1.0f));
        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);

        // density (threshold, power, max_probability, padding)
        AddFloat(context.DensityThreshold);
        AddFloat(Mathf.Max(context.DensityPower, 0.01f));
        AddFloat(Mathf.Clamp(context.MaxClusterProbability, 0.0f, 1.0f));
        AddFloat(0.0f);

        // radius (min_radius, radius_decay, max_radius, padding)
        AddFloat(minRadius);
        AddFloat(Mathf.Max(context.ClusterRadiusDecay, 0.0001f));
        AddFloat(maxRadius);
        AddFloat(0.0f);

        // shape (min_elongation, max_elongation, padding)
        AddFloat(minElong);
        AddFloat(maxElong);
        AddFloat(0.0f);
        AddFloat(0.0f);

        // alignment (alignment_strength, padding)
        AddFloat(Mathf.Clamp(context.FilamentAlignmentStrength, 0.0f, 1.0f));
        AddFloat(0.0f);
        AddFloat(0.0f);
        AddFloat(0.0f);

        return [.. buffer];
    }

    private void SetupUniformSet()
    {
        if (_rd == null)
            return;

        Godot.Collections.Array<RDUniform> uniforms = new();

        RDUniform clusterUniform = new()
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = 0
        };
        clusterUniform.AddId(_clusterBuffer);
        uniforms.Add(clusterUniform);

        RDUniform paramsUniform = new()
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = 1
        };
        paramsUniform.AddId(_paramsBuffer);
        uniforms.Add(paramsUniform);

        RDUniform countUniform = new()
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = 2
        };
        countUniform.AddId(_clusterCountBuffer);
        uniforms.Add(countUniform);

        _uniformSet = _rd.UniformSetCreate(uniforms, _computeShader, 0);

        if (!_uniformSet.IsValid)
        {
            GD.PushError("GalaxyClusterChunkFactory: Failed to create uniform set.");
        }
    }

    /// <summary>
    /// Executes compute dispatch, submit, sync, and readback strictly on the worker thread.
    /// </summary>
    private RawClusterData[] ExecuteChunkOnWorkerGpu(int cellsPerAxis, byte[] parameters)
    {
        if (_rd == null)
            return [];

        EnsureClusterBuffersOnOwnerThread(cellsPerAxis);
        if (!_uniformSet.IsValid)
            return [];

        _rd.BufferUpdate(_paramsBuffer, 0, (uint)parameters.Length, parameters);

        byte[] zero = BitConverter.GetBytes(0);
        _rd.BufferUpdate(_clusterCountBuffer, 0, (uint)ClusterCountSize, zero);

        long computeList = _rd.ComputeListBegin();
        _rd.ComputeListBindComputePipeline(computeList, _pipeline);
        _rd.ComputeListBindUniformSet(computeList, _uniformSet, 0);

        int groups = Math.Max(1, (cellsPerAxis + WorkgroupSize - 1) / WorkgroupSize);
        _rd.ComputeListDispatch(computeList, (uint)groups, (uint)groups, (uint)groups);
        _rd.ComputeListEnd();

        _rd.Submit();
        _rd.Sync();

        byte[] countData = _rd.BufferGetData(_clusterCountBuffer);
        if (countData.Length < ClusterCountSize)
            return [];

        uint clusterCount = BitConverter.ToUInt32(countData, 0);
        if (clusterCount == 0)
            return [];

        int maxClusters = cellsPerAxis * cellsPerAxis * cellsPerAxis;
        if (clusterCount > maxClusters)
        {
            clusterCount = (uint)maxClusters;
        }

        byte[] data = _rd.BufferGetData(_clusterBuffer, 0, clusterCount * ClusterGpuStride);
        int actualCount = data.Length / ClusterGpuStride;
        var decoded = new RawClusterData[actualCount];

        for (int i = 0; i < actualCount; i++)
        {
            int offset = i * ClusterGpuStride;

            Vector3 clusterPosition = new(
                BitConverter.ToSingle(data, offset + 0),
                BitConverter.ToSingle(data, offset + 4),
                BitConverter.ToSingle(data, offset + 8)
            );

            float radius = BitConverter.ToSingle(data, offset + 12);
            float elongation = BitConverter.ToSingle(data, offset + 16);

            Quaternion orientation = new(
                BitConverter.ToSingle(data, offset + 32),
                BitConverter.ToSingle(data, offset + 36),
                BitConverter.ToSingle(data, offset + 40),
                BitConverter.ToSingle(data, offset + 44)
            );

            Vector3I cellLocation = new(
                BitConverter.ToInt32(data, offset + 48),
                BitConverter.ToInt32(data, offset + 52),
                BitConverter.ToInt32(data, offset + 56)
            );

            decoded[i] = new RawClusterData(
                clusterPosition,
                radius,
                elongation,
                orientation,
                cellLocation
            );
        }

        return decoded;
    }

    /// <summary>
    /// Converts decoded worker output into Godot <see cref="GalaxyCluster"/> objects on the main thread.
    /// </summary>
    public static List<GalaxyCluster> MaterializeClusters(
        Vector3I chunkCoordinate,
        GenerationContext context,
        RawClusterData[] rawClusters)
    {
        var result = new List<GalaxyCluster>(rawClusters.Length);
        for (int i = 0; i < rawClusters.Length; i++)
        {
            RawClusterData d = rawClusters[i];
            result.Add(new GalaxyCluster(
                d.Position,
                d.Radius,
                d.Orientation,
                d.Elongation,
                chunkCoordinate,
                d.CellLocation,
                context
            ));
        }
        return result;
    }

    /// <summary>
    /// Synchronous fallback that still executes the GPU work strictly on the dedicated worker thread.
    /// </summary>
    public List<GalaxyCluster> GenerateChunk(Vector3I chunkCoordinate, GenerationContext context)
    {
        int cellsPerAxis = context.GetClampedCellsPerAxis();
        if (!EnsureInitialized(cellsPerAxis))
            return [];

        var waiter = new TaskCompletionSource<RawClusterData[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        byte[] paramBytes = CreateComputeParams(chunkCoordinate, context);
        var request = new ChunkComputeRequest
        {
            ChunkCoord = chunkCoordinate,
            GenerationVersion = _activeGenerationVersion,
            CellsPerAxis = cellsPerAxis,
            ParamBytes = paramBytes,
            SyncWaiter = waiter
        };

        lock (_queueLock)
        {
            if (_stopping)
                return [];

            _pendingRequests[chunkCoordinate] = request;
            Monitor.Pulse(_queueLock);
        }

        RawClusterData[] raw = waiter.Task.GetAwaiter().GetResult();
        return MaterializeClusters(chunkCoordinate, context, raw);
    }

    public List<GalaxyCluster> GenerateChunk(Vector3I chunkCoordinate, long seed)
    {
        GenerationContext context = GenerationContext.Default.Clone();
        context.Seed = seed;
        return GenerateChunk(chunkCoordinate, context);
    }

    private void FreeResourcesOnOwnerThread()
    {
        if (_rd == null)
            return;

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
        _allocatedCellsPerAxis = -1;
        _isInitialized = false;

        _rd.Free();
        _rd = null;
    }

    public void Cleanup()
    {
        Thread? worker;
        lock (_queueLock)
        {
            _stopping = true;
            foreach (ChunkComputeRequest req in _pendingRequests.Values)
            {
                req.SyncWaiter?.TrySetResult([]);
            }
            _pendingRequests.Clear();
            worker = _workerThread;
            _workerThread = null;
            Monitor.PulseAll(_queueLock);
        }

        if (worker != null && worker.IsAlive && Thread.CurrentThread != worker)
        {
            worker.Join(2000);
        }

        while (_completedQueue.TryDequeue(out _))
        {
        }

        _isInitialized = false;
    }
}
