using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using StellarEvolution.UI.Utils;
using StellarEvolution.UniverseMap;
using StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Generates a 128x128x128 RGBA8 <see cref="ImageTexture3D"/> encoding a galaxy's 3D
/// luminous emission (RGB) and optical density (A) from peer-reviewed analytic profiles:
/// Prugniel &amp; Simien (1997) / Lima Neto et al. (1999) Sérsic bulge/elliptical,
/// Freeman (1970) / van der Kruit &amp; Searle (1981) / Kregel et al. (2002) sech² disk,
/// Lin &amp; Shu (1964) / Seigar et al. (2008) logarithmic spiral arms,
/// Ferrers (1877) / Erwin (2018) stellar bar, Xilouris et al. (1999) midplane dust lane,
/// Cardelli, Clayton &amp; Mathis (1989) wavelength-dependent dust reddening,
/// González Delgado et al. (2015) / La Barbera et al. (2012) radial age &amp; metallicity gradients,
/// Yoachim &amp; Dalcanton (2006) vertical thin/thick disk population gradient,
/// Roychowdhury et al. (2010, 2013) / Sánchez-Janssen et al. (2010) triaxial puffy irregulars,
/// and Elmegreen et al. (2007) clumpy star-forming knots.
/// </summary>
public static class GalaxyVolumeGenerator
{
    public const int Resolution = 128;
    public static readonly int[] ProgressiveResolutions = [128, 256, 512];
    private const int CoarseRes = 32;
    private const int WorkgroupSize = 8;
    private const int RefinementSlabDepth = 16;
    private const string EvalShaderPath = "res://src/shaders/compute_galaxy_volume_eval.glsl";
    private const string PackShaderPath = "res://src/shaders/compute_galaxy_volume_pack.glsl";
    private const string SlabShaderPath = "res://src/shaders/compute_galaxy_volume_slab.glsl";

    public readonly record struct GeneratedGalaxyVolume(
        ImageTexture3D Texture,
        Vector3 PhysicalSizeKpc,
        Basis Orientation,
        double ElapsedMs,
        bool UsedGpu
    );

    public readonly record struct GeneratedGalaxyVolumeData(
        int Resolution,
        byte[][] Slices,
        Vector3 PhysicalSizeKpc,
        Vector3 BoundsCenterKpc,
        Basis Orientation,
        double ElapsedMs,
        bool UsedGpu,
        bool HasMoreStages
    );

    private sealed class PreparedShaderSpirV
    {
        public required RDShaderSpirV EvalSpirV { get; init; }
        public required RDShaderSpirV PackSpirV { get; init; }
        public RDShaderSpirV? SlabSpirV { get; init; }
    }

    /// <summary>
    /// Tracks a background progressive refinement worker baking 128³ → 256³ → 512³ on a
    /// single low-priority thread-local <see cref="RenderingDevice"/> without interfering
    /// with the frontend. Dispose on scene exit to cancel cleanly.
    /// </summary>
    public sealed class ProgressiveVolumeSession : IDisposable
    {
        private readonly ConcurrentQueue<GeneratedGalaxyVolumeData> _completedStages = new();
        private readonly CancellationTokenSource _cts = new();
        private Thread? _workerThread;
        private volatile bool _isFinished;
        private volatile Exception? _error;

        public bool IsFinished => _isFinished;
        public Exception? Error => _error;
        internal CancellationToken Token => _cts.Token;

        internal void Start(Thread worker)
        {
            _workerThread = worker;
            worker.Start();
        }

        internal void PushStage(GeneratedGalaxyVolumeData stage)
        {
            _completedStages.Enqueue(stage);
        }

        internal void MarkFinished(Exception? error = null)
        {
            _error = error;
            _isFinished = true;
        }

        public bool TryDequeueStage(out GeneratedGalaxyVolumeData stage)
        {
            return _completedStages.TryDequeue(out stage);
        }

        public void Cancel()
        {
            try
            {
                _cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public void Dispose()
        {
            Cancel();
            Thread? worker = _workerThread;
            _workerThread = null;
            if (worker != null && worker.IsAlive && Thread.CurrentThread != worker)
            {
                worker.Join(1500);
            }
            while (_completedStages.TryDequeue(out _))
            {
            }
            _cts.Dispose();
        }
    }

    private readonly struct ClumpKnot
    {
        public readonly float X, Y, Z;
        public readonly float Sigma;
        public readonly float InvTwoSigmaSq;
        public readonly float Weight;
        public readonly float ColR, ColG, ColB;

        public ClumpKnot(float x, float y, float z, float sigma, float weight, float colR, float colG, float colB)
        {
            X = x;
            Y = y;
            Z = z;
            Sigma = sigma;
            InvTwoSigmaSq = 0.5f / Math.Max(sigma * sigma, 1e-4f);
            Weight = weight;
            ColR = colR;
            ColG = colG;
            ColB = colB;
        }
    }

    private readonly struct EvalParams
    {
        public readonly bool IsIrregular;
        public readonly bool HasDisk;
        public readonly bool HasBar;

        public readonly float BToT;
        public readonly float DiskWeight;
        public readonly float InvSersicN;
        public readonly float SersicBn;
        public readonly float SersicPn;
        public readonly float BulgeRe;
        public readonly float BulgeSoftSq;
        public readonly float InvQ;
        public readonly float InvS;
        public readonly float BulgeAmp;
        public readonly float BulgeMaxRaw;

        public readonly float HR;
        public readonly float InvHR;
        public readonly float Z0;
        public readonly float TruncR;
        public readonly float TruncWidth;

        public readonly int ArmCount;
        public readonly float ArmAmp;
        public readonly float ArmPhase;
        public readonly float CotPitch;
        public readonly float ArmRefR;

        public readonly float BarFrac;
        public readonly float InvBarA;
        public readonly float InvBarB;
        public readonly float InvBarC;
        public readonly float CosBar;
        public readonly float SinBar;

        public readonly float InvDustHR;
        public readonly float InvDustZ0;
        public readonly float DustTau;

        public readonly float Clumpiness;

        public readonly float IrrScale;
        public readonly float IrrCoreU;
        public readonly float IrrAmp;
        public readonly float IrrWarpFreq;
        public readonly float IrrCloudFreq;
        public readonly float IrrDustFreq;
        public readonly float LobeX;
        public readonly float LobeY;
        public readonly float LobeZ;
        public readonly float LobeInvScale;
        public readonly float LobeWeight;

        public readonly float CoreOldR, CoreOldG, CoreOldB;
        public readonly float OuterHaloR, OuterHaloG, OuterHaloB;
        public readonly float InterArmR, InterArmG, InterArmB;
        public readonly float YoungDiskR, YoungDiskG, YoungDiskB;
        public readonly float SfActivity;
        public readonly uint NoiseSeed;

        public EvalParams(
            bool isIrregular,
            bool hasDisk,
            bool hasBar,
            float bToT,
            float diskWeight,
            float invSersicN,
            float sersicBn,
            float sersicPn,
            float bulgeRe,
            float bulgeSoftSq,
            float invQ,
            float invS,
            float bulgeAmp,
            float bulgeMaxRaw,
            float hR,
            float invHR,
            float z0,
            float truncR,
            float truncWidth,
            int armCount,
            float armAmp,
            float armPhase,
            float cotPitch,
            float armRefR,
            float barFrac,
            float invBarA,
            float invBarB,
            float invBarC,
            float cosBar,
            float sinBar,
            float invDustHR,
            float invDustZ0,
            float dustTau,
            float clumpiness,
            float irrScale,
            float irrCoreU,
            float irrAmp,
            float irrWarpFreq,
            float irrCloudFreq,
            float irrDustFreq,
            float lobeX,
            float lobeY,
            float lobeZ,
            float lobeInvScale,
            float lobeWeight,
            float coreOldR, float coreOldG, float coreOldB,
            float outerHaloR, float outerHaloG, float outerHaloB,
            float interArmR, float interArmG, float interArmB,
            float youngDiskR, float youngDiskG, float youngDiskB,
            float sfActivity,
            uint noiseSeed)
        {
            IsIrregular = isIrregular;
            HasDisk = hasDisk;
            HasBar = hasBar;
            BToT = bToT;
            DiskWeight = diskWeight;
            InvSersicN = invSersicN;
            SersicBn = sersicBn;
            SersicPn = sersicPn;
            BulgeRe = bulgeRe;
            BulgeSoftSq = bulgeSoftSq;
            InvQ = invQ;
            InvS = invS;
            BulgeAmp = bulgeAmp;
            BulgeMaxRaw = bulgeMaxRaw;
            HR = hR;
            InvHR = invHR;
            Z0 = z0;
            TruncR = truncR;
            TruncWidth = truncWidth;
            ArmCount = armCount;
            ArmAmp = armAmp;
            ArmPhase = armPhase;
            CotPitch = cotPitch;
            ArmRefR = armRefR;
            BarFrac = barFrac;
            InvBarA = invBarA;
            InvBarB = invBarB;
            InvBarC = invBarC;
            CosBar = cosBar;
            SinBar = sinBar;
            InvDustHR = invDustHR;
            InvDustZ0 = invDustZ0;
            DustTau = dustTau;
            Clumpiness = clumpiness;
            IrrScale = irrScale;
            IrrCoreU = irrCoreU;
            IrrAmp = irrAmp;
            IrrWarpFreq = irrWarpFreq;
            IrrCloudFreq = irrCloudFreq;
            IrrDustFreq = irrDustFreq;
            LobeX = lobeX;
            LobeY = lobeY;
            LobeZ = lobeZ;
            LobeInvScale = lobeInvScale;
            LobeWeight = lobeWeight;
            CoreOldR = coreOldR;
            CoreOldG = coreOldG;
            CoreOldB = coreOldB;
            OuterHaloR = outerHaloR;
            OuterHaloG = outerHaloG;
            OuterHaloB = outerHaloB;
            InterArmR = interArmR;
            InterArmG = interArmG;
            InterArmB = interArmB;
            YoungDiskR = youngDiskR;
            YoungDiskG = youngDiskG;
            YoungDiskB = youngDiskB;
            SfActivity = sfActivity;
            NoiseSeed = noiseSeed;
        }
    }

    /// <summary>
    /// Synchronously generates a 128³ <see cref="ImageTexture3D"/> galaxy volume.
    /// Prefer <see cref="GenerateAsync"/> + <see cref="BuildTexture3D"/> to avoid main-thread GPU sync stalls.
    /// </summary>
    public static GeneratedGalaxyVolume Generate(GalaxySceneSnapshot snapshot)
    {
        double baseSat = snapshot.Context != null ? snapshot.Context.GalaxyColorSaturation : 1.45;
        PreparedShaderSpirV? spirv = PrepareShaderSpirV();
        GeneratedGalaxyVolumeData data = GenerateDataWorker(snapshot, baseSat, spirv, CancellationToken.None);
        ImageTexture3D texture3D = BuildTexture3D(data);
        return new GeneratedGalaxyVolume(
            texture3D,
            data.PhysicalSizeKpc,
            data.Orientation,
            data.ElapsedMs,
            data.UsedGpu
        );
    }

    /// <summary>
    /// Loads shader SPIR-V on the calling (main) thread, then creates a thread-local
    /// <see cref="RenderingDevice"/> on a background thread to run coarse bounding-box fitting,
    /// two-pass GPU compute dispatch/sync/readback, and full RID/<c>Free()</c> cleanup without
    /// stalling the main thread or violating Godot's <c>render_thread_id</c> requirement.
    /// </summary>
    public static Task<GeneratedGalaxyVolumeData> GenerateAsync(
        GalaxySceneSnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        double baseSat = snapshot.Context != null ? snapshot.Context.GalaxyColorSaturation : 1.45;
        PreparedShaderSpirV? spirv = PrepareShaderSpirV();
        return Task.Run(
            () => GenerateDataWorker(snapshot, baseSat, spirv, cancellationToken),
            CancellationToken.None
        );
    }

    /// <summary>
    /// Builds a Godot <see cref="ImageTexture3D"/> from baked slice bytes. Call strictly on the main thread.
    /// </summary>
    public static ImageTexture3D BuildTexture3D(GeneratedGalaxyVolumeData data)
    {
        int res = data.Slices.Length;
        var images = new Godot.Collections.Array<Image>();
        for (int z = 0; z < res; z++)
        {
            images.Add(Image.CreateFromData(res, res, useMipmaps: false, Image.Format.Rgba8, data.Slices[z]));
        }

        var texture3D = new ImageTexture3D();
        texture3D.Create(Image.Format.Rgba8, res, res, res, useMipmaps: false, images);
        return texture3D;
    }

    /// <summary>
    /// Starts a low-priority background thread that creates its own local
    /// <see cref="RenderingDevice"/> and progressively refines the galaxy volume
    /// from 128³ → 256³ → 512³ using Z-slabbed direct packing so VRAM stays tiny
    /// and the frontend remains smooth.
    /// </summary>
    public static ProgressiveVolumeSession StartProgressiveRefinement(GalaxySceneSnapshot snapshot)
    {
        double baseSat = snapshot.Context != null ? snapshot.Context.GalaxyColorSaturation : 1.45;
        PreparedShaderSpirV? spirv = PrepareShaderSpirV();
        var session = new ProgressiveVolumeSession();
        CancellationToken ct = session.Token;

        var worker = new Thread(() =>
        {
            try
            {
                var sw = Stopwatch.StartNew();
                GenerateDataCore(snapshot, baseSat, spirv, sw, ct, progressiveSession: session);
                session.MarkFinished();
            }
            catch (OperationCanceledException)
            {
                session.MarkFinished();
            }
            catch (Exception ex)
            {
                session.MarkFinished(ex);
            }
        })
        {
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
            Name = "GalaxyVolumeRefineWorker"
        };

        session.Start(worker);
        return session;
    }

    private static GeneratedGalaxyVolumeData GenerateDataWorker(
        GalaxySceneSnapshot snapshot,
        double baseSat,
        PreparedShaderSpirV? spirv,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        cancellationToken.ThrowIfCancellationRequested();
        return GenerateDataCore(snapshot, baseSat, spirv, sw, cancellationToken, progressiveSession: null);
    }

    private static GeneratedGalaxyVolumeData GenerateDataCore(
        GalaxySceneSnapshot snapshot,
        double baseSat,
        PreparedShaderSpirV? spirv,
        Stopwatch sw,
        CancellationToken cancellationToken,
        ProgressiveVolumeSession? progressiveSession)
    {
        GalaxyStructureParameters s = snapshot.Structure;
        const int res = Resolution;
        int slicePixels = res * res;
        int totalVoxels = res * slicePixels;

        float bToT = (float)Math.Clamp(s.BulgeToTotal, 0.0, 1.0);
        float diskWeight = 1.0f - bToT;
        float sersicN = (float)Math.Max(s.SersicIndex, 0.5);
        float invSersicN = 1.0f / sersicN;
        float sersicBn = (float)s.SersicBn;
        float sersicPn = (float)s.SersicPn;
        float bulgeRe = (float)Math.Max(s.BulgeEffectiveRadiusKpc, 0.1);
        float bulgeSoftSq = (0.045f * bulgeRe) * (0.045f * bulgeRe);
        float invQ = 1.0f / (float)Math.Max(s.AxisRatioQ, 0.2);
        float invS = 1.0f / (float)Math.Max(s.AxisRatioS, 0.2);

        // Normalize Sérsic amplitude at m = R_e with realistic ~8:1 core-to-R_e contrast
        float bulgeRef = MathF.Exp(-sersicBn);
        float bulgeAmp = bToT * 0.95f / Math.Max(bulgeRef, 1e-6f);
        // Preserve steep inner-core peak so outer Sérsic halos fall off to space-gas levels
        float bulgeMaxRaw = bToT * 7.5f;

        float hR = (float)Math.Max(s.DiskScaleLengthKpc, 0.05);
        float invHR = 1.0f / hR;
        float z0 = (float)Math.Max(s.DiskScaleHeightKpc, 0.02);
        float invZ0 = 1.0f / z0;
        float truncR = (float)Math.Max(s.DiskTruncationRadiusKpc, hR * 2.5f);
        float truncWidth = Math.Max(0.45f * hR, 0.25f);
        bool isIrregular = snapshot.Morphology == "Irregular (Irr)";
        bool hasDisk = !isIrregular && diskWeight > 0.01f && s.DiskScaleLengthKpc > 0.01;

        int armCount = s.SpiralArmCount;
        float armAmp = (float)s.SpiralArmAmplitude;
        float armPhase = (float)s.SpiralPhaseOffsetRad;
        float cotPitch = armCount > 0
            ? 1.0f / MathF.Tan(Math.Clamp((float)s.SpiralPitchAngleDeg, 5.0f, 45.0f) * (MathF.PI / 180.0f))
            : 0.0f;
        float armRefR = Math.Max(0.22f * hR, 0.15f);

        bool hasBar = s.HasBar && s.BarHalfLengthKpc > 0.05 && s.BarFraction > 0.001;
        float barFrac = (float)s.BarFraction;
        float barA = (float)Math.Max(s.BarHalfLengthKpc, 0.1);
        float barB = barA * 0.30f;
        float barC = barA * 0.16f;
        float invBarA = 1.0f / barA;
        float invBarB = 1.0f / barB;
        float invBarC = 1.0f / barC;
        float cosBar = MathF.Cos(-(float)s.BarAngleRad);
        float sinBar = MathF.Sin(-(float)s.BarAngleRad);

        float dustHR = (float)Math.Max(s.DustScaleLengthKpc, 0.05);
        float invDustHR = 1.0f / dustHR;
        float dustZ0 = (float)Math.Max(s.DustScaleHeightKpc, 0.015);
        float invDustZ0 = 1.0f / dustZ0;
        float dustTau = (float)Math.Max(s.DustOpticalDepth, 0.0);

        float clumpiness = (float)Math.Clamp(s.Clumpiness, 0.0, 1.0);
        float axisQ = (float)Math.Max(s.AxisRatioQ, 0.2);
        float axisS = (float)Math.Max(s.AxisRatioS, 0.2);

        // Deterministic 3D orientation and asymmetric secondary lobe for triaxial irregulars.
        // Irregular voxels are evaluated in the local triaxial frame; Orientation rotates the FogVolume.
        ulong irrState = DeterministicHash.Combine(snapshot.Seed, 0x91A4E3C7B2D6085FUL);
        float irrYaw = NextU01(ref irrState) * MathF.Tau;
        float irrPitch = (NextU01(ref irrState) - 0.5f) * 1.6f;
        float irrRoll = (NextU01(ref irrState) - 0.5f) * 1.4f;
        Basis irrBasis = Basis.FromEuler(new Vector3(irrPitch, irrYaw, irrRoll), EulerOrder.Yxz);

        float irrScale = Math.Max(bulgeRe, 0.35f);
        const float irrCoreU = 0.28f;
        float irrRef = MathF.Pow(irrCoreU, -sersicPn * 0.45f) * MathF.Exp(-sersicBn * MathF.Pow(irrCoreU, invSersicN));
        float irrAmp = 1.15f / MathF.Max(irrRef, 1e-5f);
        float irrWarpFreq = 0.55f / irrScale;
        float irrCloudFreq = 1.15f / irrScale;
        float irrDustFreq = 1.35f / irrScale;

        float lobeCosT = NextU01(ref irrState) * 2.0f - 1.0f;
        float lobeSinT = MathF.Sqrt(MathF.Max(0.0f, 1.0f - lobeCosT * lobeCosT));
        float lobePhi = NextU01(ref irrState) * MathF.Tau;
        float lobeDist = irrScale * (0.55f + 0.45f * NextU01(ref irrState));
        float lobeX = lobeSinT * MathF.Cos(lobePhi) * lobeDist;
        float lobeY = lobeCosT * lobeDist * Math.Max(axisS, 0.3f);
        float lobeZ = lobeSinT * MathF.Sin(lobePhi) * lobeDist * Math.Max(axisQ, 0.3f);
        float lobeInvScale = 1.0f / (irrScale * (0.55f + 0.25f * NextU01(ref irrState)));
        float lobeWeight = 0.55f + 0.30f * NextU01(ref irrState);

        // Local stellar population palette derived via Ballesteros (2012) B-V -> Teff -> RGB
        // Natural saturation lets ACES Filmic tonemapping roll bright cores to incandescent white
        double age = snapshot.AgeGyr;
        double feH = snapshot.MetallicityFeH;
        (_, _, Color coreOldCol) = Galaxy.EstimateColorFromAge(
            Math.Clamp(age + 2.8, 4.5, 13.0),
            Math.Clamp(feH + 0.25, -1.5, 0.50),
            isLateType: false,
            baseSat * 1.05
        );
        (_, _, Color outerHaloCol) = Galaxy.EstimateColorFromAge(
            Math.Clamp(age - 2.0, 2.2, 9.5),
            Math.Clamp(feH - 0.55, -2.2, 0.10),
            isLateType: false,
            baseSat * 0.98
        );
        (_, _, Color interArmCol) = Galaxy.EstimateColorFromAge(
            Math.Clamp(age + 1.8, 3.2, 11.0),
            Math.Clamp(feH + 0.08, -1.6, 0.40),
            isLateType: false,
            baseSat * 1.02
        );
        (_, _, Color youngDiskCol) = Galaxy.EstimateColorFromAge(
            Math.Clamp(age * 0.28, 0.35, 1.8),
            Math.Clamp(feH - 0.28, -2.0, 0.15),
            isLateType: true,
            baseSat * 1.12
        );
        float sfActivity = (float)Math.Clamp(Math.Log10(1.0 + Math.Max(snapshot.StarFormationRate, 0.0) * 8.0) / 1.5, 0.0, 1.0);
        uint noiseSeed = unchecked((uint)(snapshot.Seed & 0xFFFFFFFFUL));

        // Deterministic giant H II star-forming clumps (Elmegreen et al. 2007)
        ClumpKnot[] knots = BuildClumpKnots(
            snapshot.Seed,
            isIrregular,
            hR,
            z0,
            bulgeRe,
            axisQ,
            axisS,
            new Vector3(lobeX, lobeY, lobeZ),
            armCount,
            armPhase,
            cotPitch,
            armRefR,
            clumpiness,
            youngDiskCol,
            interArmCol
        );

        var evalParams = new EvalParams(
            isIrregular, hasDisk, hasBar,
            bToT, diskWeight, invSersicN, sersicBn, sersicPn,
            bulgeRe, bulgeSoftSq, invQ, invS, bulgeAmp, bulgeMaxRaw,
            hR, invHR, z0, truncR, truncWidth,
            armCount, armAmp, armPhase, cotPitch, armRefR,
            barFrac, invBarA, invBarB, invBarC, cosBar, sinBar,
            invDustHR, invDustZ0, dustTau, clumpiness,
            irrScale, irrCoreU, irrAmp, irrWarpFreq, irrCloudFreq, irrDustFreq,
            lobeX, lobeY, lobeZ, lobeInvScale, lobeWeight,
            coreOldCol.R, coreOldCol.G, coreOldCol.B,
            outerHaloCol.R, outerHaloCol.G, outerHaloCol.B,
            interArmCol.R, interArmCol.G, interArmCol.B,
            youngDiskCol.R, youngDiskCol.G, youngDiskCol.B,
            sfActivity,
            noiseSeed
        );

        // Stage A: per-axis physical search envelope (no arbitrary large kpc floor)
        Vector3 sMin;
        Vector3 sMax;
        if (isIrregular)
        {
            sMin = new Vector3(-3.2f * irrScale, -3.2f * irrScale * axisS, -3.2f * irrScale * axisQ);
            sMax = new Vector3(3.2f * irrScale, 3.2f * irrScale * axisS, 3.2f * irrScale * axisQ);

            float lobePad = 2.2f / Math.Max(lobeInvScale, 1e-4f);
            sMin.X = MathF.Min(sMin.X, lobeX - lobePad);
            sMin.Y = MathF.Min(sMin.Y, lobeY - lobePad * axisS);
            sMin.Z = MathF.Min(sMin.Z, lobeZ - lobePad * axisQ);
            sMax.X = MathF.Max(sMax.X, lobeX + lobePad);
            sMax.Y = MathF.Max(sMax.Y, lobeY + lobePad * axisS);
            sMax.Z = MathF.Max(sMax.Z, lobeZ + lobePad * axisQ);

            for (int k = 0; k < knots.Length; k++)
            {
                ref readonly ClumpKnot kn = ref knots[k];
                float pad = 2.5f * kn.Sigma;
                sMin.X = MathF.Min(sMin.X, kn.X - pad);
                sMin.Y = MathF.Min(sMin.Y, kn.Y - pad);
                sMin.Z = MathF.Min(sMin.Z, kn.Z - pad);
                sMax.X = MathF.Max(sMax.X, kn.X + pad);
                sMax.Y = MathF.Max(sMax.Y, kn.Y + pad);
                sMax.Z = MathF.Max(sMax.Z, kn.Z + pad);
            }
        }
        else if (hasDisk)
        {
            float rMax = MathF.Max(truncR + truncWidth, 4.5f * hR);
            if (bToT > 0.01f)
            {
                rMax = MathF.Max(rMax, bulgeRe * 3.5f);
            }

            float yMax = MathF.Max(5.0f * z0, 0.25f * hR);
            if (bToT > 0.01f)
            {
                yMax = MathF.Max(yMax, bulgeRe * axisS * 3.5f);
            }
            if (hasBar)
            {
                yMax = MathF.Max(yMax, barC * 1.5f);
            }

            for (int k = 0; k < knots.Length; k++)
            {
                ref readonly ClumpKnot kn = ref knots[k];
                float pad = 2.5f * kn.Sigma;
                rMax = MathF.Max(rMax, MathF.Max(MathF.Abs(kn.X), MathF.Abs(kn.Z)) + pad);
                yMax = MathF.Max(yMax, MathF.Abs(kn.Y) + pad);
            }

            sMin = new Vector3(-rMax, -yMax, -rMax);
            sMax = new Vector3(rMax, yMax, rMax);
        }
        else
        {
            float rSearch = MathF.Max(bulgeRe * 4.2f, 0.25f);
            sMin = new Vector3(-rSearch, -rSearch * axisS, -rSearch * axisQ);
            sMax = new Vector3(rSearch, rSearch * axisS, rSearch * axisQ);
        }

        // Stage B: fast 32^3 parallel coarse scan to tightly fit the visible 3D galaxy body
        Vector3 coarseStep = (sMax - sMin) / CoarseRes;
        int coarseSlice = CoarseRes * CoarseRes;
        float[] coarseDen = new float[CoarseRes * coarseSlice];
        float[] coarseSliceMax = new float[CoarseRes];

        Parallel.For(0, CoarseRes, iz =>
        {
            float z = sMin.Z + (iz + 0.5f) * coarseStep.Z;
            int zBase = iz * coarseSlice;
            float localMax = 0.0f;

            for (int iy = 0; iy < CoarseRes; iy++)
            {
                float y = sMin.Y + (iy + 0.5f) * coarseStep.Y;
                float absY = MathF.Abs(y);
                float sechDisk = hasDisk ? Sech2(absY * invZ0) : 0.0f;
                float sechDust = (!isIrregular && dustTau > 0.0f) ? Sech2(absY * invDustZ0) : 0.0f;
                int rowBase = zBase + iy * CoarseRes;

                for (int ix = 0; ix < CoarseRes; ix++)
                {
                    float x = sMin.X + (ix + 0.5f) * coarseStep.X;
                    EvaluateVoxel(
                        in evalParams, knots, x, y, z, sechDisk, sechDust,
                        computeColor: false,
                        out _, out _, out _, out _, out float d
                    );
                    coarseDen[rowBase + ix] = d;
                    if (d > localMax) localMax = d;
                }
            }

            coarseSliceMax[iz] = localMax;
        });

        float coarseMaxDen = 0.0f;
        for (int iz = 0; iz < CoarseRes; iz++)
        {
            if (coarseSliceMax[iz] > coarseMaxDen) coarseMaxDen = coarseSliceMax[iz];
        }

        Vector3 tightMin = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 tightMax = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        bool foundAny = false;
        float denCutoff = coarseMaxDen * 0.012f;

        if (denCutoff > 0.0f)
        {
            for (int iz = 0; iz < CoarseRes; iz++)
            {
                float z = sMin.Z + (iz + 0.5f) * coarseStep.Z;
                int zBase = iz * coarseSlice;

                for (int iy = 0; iy < CoarseRes; iy++)
                {
                    float y = sMin.Y + (iy + 0.5f) * coarseStep.Y;
                    int rowBase = zBase + iy * CoarseRes;

                    for (int ix = 0; ix < CoarseRes; ix++)
                    {
                        if (coarseDen[rowBase + ix] >= denCutoff)
                        {
                            float x = sMin.X + (ix + 0.5f) * coarseStep.X;
                            if (x < tightMin.X) tightMin.X = x;
                            if (y < tightMin.Y) tightMin.Y = y;
                            if (z < tightMin.Z) tightMin.Z = z;
                            if (x > tightMax.X) tightMax.X = x;
                            if (y > tightMax.Y) tightMax.Y = y;
                            if (z > tightMax.Z) tightMax.Z = z;
                            foundAny = true;
                        }
                    }
                }
            }
        }

        if (!foundAny)
        {
            tightMin = sMin;
            tightMax = sMax;
        }
        else if (!isIrregular)
        {
            // Keep symmetric morphologies centered at the origin
            float hx = MathF.Max(MathF.Abs(tightMin.X), MathF.Abs(tightMax.X));
            float hy = MathF.Max(MathF.Abs(tightMin.Y), MathF.Abs(tightMax.Y));
            float hz = MathF.Max(MathF.Abs(tightMin.Z), MathF.Abs(tightMax.Z));
            tightMin = new Vector3(-hx, -hy, -hz);
            tightMax = new Vector3(hx, hy, hz);
        }

        Vector3 tightSpan = tightMax - tightMin;
        Vector3 boundsPad = coarseStep + tightSpan * 0.08f;
        Vector3 boundsMin = tightMin - boundsPad;
        Vector3 boundsMax = tightMax + boundsPad;

        // Enforce a safe minimum aspect floor so no axis degenerates to zero
        Vector3 span = boundsMax - boundsMin;
        float maxSpan = MathF.Max(span.X, MathF.Max(span.Y, span.Z));
        float minAxisSpan = MathF.Max(maxSpan * 0.06f, 0.05f);

        if (span.X < minAxisSpan)
        {
            float mid = 0.5f * (boundsMin.X + boundsMax.X);
            boundsMin.X = mid - 0.5f * minAxisSpan;
            boundsMax.X = mid + 0.5f * minAxisSpan;
        }
        if (span.Y < minAxisSpan)
        {
            float mid = 0.5f * (boundsMin.Y + boundsMax.Y);
            boundsMin.Y = mid - 0.5f * minAxisSpan;
            boundsMax.Y = mid + 0.5f * minAxisSpan;
        }
        if (span.Z < minAxisSpan)
        {
            float mid = 0.5f * (boundsMin.Z + boundsMax.Z);
            boundsMin.Z = mid - 0.5f * minAxisSpan;
            boundsMax.Z = mid + 0.5f * minAxisSpan;
        }

        Vector3 physicalSize = boundsMax - boundsMin;
        Vector3 boundsCenter = 0.5f * (boundsMin + boundsMax);
        float stepX = physicalSize.X / res;
        float stepY = physicalSize.Y / res;
        float stepZ = physicalSize.Z / res;

        cancellationToken.ThrowIfCancellationRequested();

        Basis orientation = isIrregular ? irrBasis : Basis.Identity;

        // Progressive mode: own one thread-local RenderingDevice for 128³ → 256³ → 512³
        if (progressiveSession != null)
        {
            return RunProgressiveRefinementOnWorker(
                spirv,
                in evalParams,
                knots,
                res,
                totalVoxels,
                slicePixels,
                boundsMin,
                physicalSize,
                boundsCenter,
                stepX,
                stepY,
                stepZ,
                hasDisk,
                isIrregular,
                invZ0,
                invDustZ0,
                dustTau,
                orientation,
                sw,
                cancellationToken,
                progressiveSession
            );
        }

        // Single-shot mode (128³)
        byte[][]? slices = TryGenerateSlicesOnGpu(
            spirv, in evalParams, knots, res, boundsMin, stepX, stepY, stepZ, out _
        );
        bool usedGpu = slices != null;

        if (!usedGpu)
        {
            cancellationToken.ThrowIfCancellationRequested();
            slices = GenerateSlicesOnCpu(
                evalParams, knots, res, totalVoxels, slicePixels,
                boundsMin, stepX, stepY, stepZ, hasDisk, isIrregular, invZ0, invDustZ0, dustTau
            );
        }

        sw.Stop();
        return new GeneratedGalaxyVolumeData(
            res,
            slices!,
            physicalSize,
            boundsCenter,
            orientation,
            sw.Elapsed.TotalMilliseconds,
            usedGpu,
            HasMoreStages: false
        );
    }

    private static GeneratedGalaxyVolumeData RunProgressiveRefinementOnWorker(
        PreparedShaderSpirV? spirv,
        in EvalParams evalParams,
        ClumpKnot[] knots,
        int baseRes,
        int baseTotalVoxels,
        int baseSlicePixels,
        Vector3 boundsMin,
        Vector3 physicalSize,
        Vector3 boundsCenter,
        float stepX,
        float stepY,
        float stepZ,
        bool hasDisk,
        bool isIrregular,
        float invZ0,
        float invDustZ0,
        float dustTau,
        Basis orientation,
        Stopwatch sw,
        CancellationToken ct,
        ProgressiveVolumeSession session)
    {
        RenderingDevice? rd = spirv != null ? RenderingServer.CreateLocalRenderingDevice() : null;
        Rid evalShader = new();
        Rid packShader = new();
        Rid slabShader = new();
        Rid evalPipeline = new();
        Rid packPipeline = new();
        Rid slabPipeline = new();

        try
        {
            bool gpuReady = false;
            if (rd != null && spirv != null)
            {
                evalShader = rd.ShaderCreateFromSpirV(spirv.EvalSpirV);
                packShader = rd.ShaderCreateFromSpirV(spirv.PackSpirV);
                if (evalShader.IsValid && packShader.IsValid)
                {
                    evalPipeline = rd.ComputePipelineCreate(evalShader);
                    packPipeline = rd.ComputePipelineCreate(packShader);
                    gpuReady = evalPipeline.IsValid && packPipeline.IsValid;
                }

                if (gpuReady && spirv.SlabSpirV != null)
                {
                    slabShader = rd.ShaderCreateFromSpirV(spirv.SlabSpirV);
                    if (slabShader.IsValid)
                    {
                        slabPipeline = rd.ComputePipelineCreate(slabShader);
                    }
                }
            }

            // Stage 1: 128³ fast base bake (provides exact exposure normalization for higher stages)
            float globalMaxLum = 1.0f;
            byte[][]? baseSlices = null;
            bool usedGpu = false;

            if (gpuReady && rd != null)
            {
                baseSlices = TryGenerateBaseOnGpu(
                    rd, evalShader, packShader, evalPipeline, packPipeline,
                    in evalParams, knots, baseRes, boundsMin, stepX, stepY, stepZ,
                    out globalMaxLum
                );
                usedGpu = baseSlices != null;
            }

            if (!usedGpu)
            {
                ct.ThrowIfCancellationRequested();
                baseSlices = GenerateSlicesOnCpu(
                    evalParams, knots, baseRes, baseTotalVoxels, baseSlicePixels,
                    boundsMin, stepX, stepY, stepZ, hasDisk, isIrregular, invZ0, invDustZ0, dustTau
                );
            }

            bool hasSlabStages = usedGpu && slabPipeline.IsValid;
            var baseData = new GeneratedGalaxyVolumeData(
                baseRes,
                baseSlices!,
                physicalSize,
                boundsCenter,
                orientation,
                sw.Elapsed.TotalMilliseconds,
                usedGpu,
                HasMoreStages: hasSlabStages
            );
            session.PushStage(baseData);

            if (!hasSlabStages || rd == null)
            {
                return baseData;
            }

            // Reuse exact 128³ exposure normalization so progressive swaps never flicker brightness
            float lumNorm = 1.0f / MathF.Max(globalMaxLum * 0.85f, 1e-4f);
            GeneratedGalaxyVolumeData latest = baseData;

            for (int i = 1; i < ProgressiveResolutions.Length; i++)
            {
                if (ct.IsCancellationRequested)
                    break;

                int targetRes = ProgressiveResolutions[i];
                bool hasMore = i < ProgressiveResolutions.Length - 1;
                int interSlabSleepMs = targetRes >= 512 ? 4 : 2;
                var stageSw = Stopwatch.StartNew();

                byte[][]? refined = TryGenerateSlabbedOnGpu(
                    rd,
                    slabShader,
                    slabPipeline,
                    in evalParams,
                    knots,
                    targetRes,
                    boundsMin,
                    physicalSize,
                    lumNorm,
                    interSlabSleepMs,
                    ct
                );
                stageSw.Stop();

                if (refined == null || ct.IsCancellationRequested)
                    break;

                latest = new GeneratedGalaxyVolumeData(
                    targetRes,
                    refined,
                    physicalSize,
                    boundsCenter,
                    orientation,
                    stageSw.Elapsed.TotalMilliseconds,
                    UsedGpu: true,
                    HasMoreStages: hasMore
                );
                session.PushStage(latest);
            }

            return latest;
        }
        finally
        {
            if (rd != null)
            {
                if (slabPipeline.IsValid) rd.FreeRid(slabPipeline);
                if (packPipeline.IsValid) rd.FreeRid(packPipeline);
                if (evalPipeline.IsValid) rd.FreeRid(evalPipeline);
                if (slabShader.IsValid) rd.FreeRid(slabShader);
                if (packShader.IsValid) rd.FreeRid(packShader);
                if (evalShader.IsValid) rd.FreeRid(evalShader);
                rd.Free();
            }
        }
    }

    private static PreparedShaderSpirV? PrepareShaderSpirV()
    {
        RDShaderSpirV? evalSpirV = LoadShaderSpirV(EvalShaderPath);
        RDShaderSpirV? packSpirV = LoadShaderSpirV(PackShaderPath);
        if (evalSpirV == null || packSpirV == null)
            return null;

        RDShaderSpirV? slabSpirV = LoadShaderSpirV(SlabShaderPath);
        return new PreparedShaderSpirV
        {
            EvalSpirV = evalSpirV,
            PackSpirV = packSpirV,
            SlabSpirV = slabSpirV
        };
    }

    private static RDShaderSpirV? LoadShaderSpirV(string path)
    {
        RDShaderFile? shaderFile = GD.Load<RDShaderFile>(path);
        if (shaderFile == null)
        {
            GD.PushError($"GalaxyVolumeGenerator: Failed to load {path}.");
            return null;
        }

        RDShaderSpirV? spirv = shaderFile.GetSpirV();
        if (spirv == null)
        {
            GD.PushError($"GalaxyVolumeGenerator: Failed to retrieve SPIR-V for {path}.");
            return null;
        }

        if (!string.IsNullOrEmpty(spirv.CompileErrorCompute))
        {
            GD.PushError($"GalaxyVolumeGenerator: Compute shader compile error in {path}: {spirv.CompileErrorCompute}");
            return null;
        }

        return spirv;
    }

    private static byte[][]? TryGenerateSlicesOnGpu(
        PreparedShaderSpirV? spirv,
        in EvalParams evalParams,
        ClumpKnot[] knots,
        int res,
        Vector3 boundsMin,
        float stepX,
        float stepY,
        float stepZ,
        out float globalMaxLum)
    {
        globalMaxLum = 1.0f;
        if (spirv == null)
            return null;

        // Create local RenderingDevice on this worker thread so render_thread_id matches all calls
        RenderingDevice? rd = RenderingServer.CreateLocalRenderingDevice();
        if (rd == null)
        {
            GD.PushWarning("GalaxyVolumeGenerator: Local RenderingDevice unavailable; falling back to CPU.");
            return null;
        }

        Rid evalShader = new();
        Rid packShader = new();
        Rid evalPipeline = new();
        Rid packPipeline = new();

        try
        {
            evalShader = rd.ShaderCreateFromSpirV(spirv.EvalSpirV);
            packShader = rd.ShaderCreateFromSpirV(spirv.PackSpirV);
            if (!evalShader.IsValid || !packShader.IsValid)
            {
                GD.PushError("GalaxyVolumeGenerator: ShaderCreateFromSpirV failed.");
                return null;
            }

            evalPipeline = rd.ComputePipelineCreate(evalShader);
            packPipeline = rd.ComputePipelineCreate(packShader);
            if (!evalPipeline.IsValid || !packPipeline.IsValid)
            {
                GD.PushError("GalaxyVolumeGenerator: Failed to create compute pipeline(s).");
                return null;
            }

            return TryGenerateBaseOnGpu(
                rd, evalShader, packShader, evalPipeline, packPipeline,
                in evalParams, knots, res, boundsMin, stepX, stepY, stepZ,
                out globalMaxLum
            );
        }
        finally
        {
            if (packPipeline.IsValid) rd.FreeRid(packPipeline);
            if (evalPipeline.IsValid) rd.FreeRid(evalPipeline);
            if (packShader.IsValid) rd.FreeRid(packShader);
            if (evalShader.IsValid) rd.FreeRid(evalShader);
            rd.Free();
        }
    }

    private static byte[][]? TryGenerateBaseOnGpu(
        RenderingDevice rd,
        Rid evalShader,
        Rid packShader,
        Rid evalPipeline,
        Rid packPipeline,
        in EvalParams evalParams,
        ClumpKnot[] knots,
        int res,
        Vector3 boundsMin,
        float stepX,
        float stepY,
        float stepZ,
        out float globalMaxLum)
    {
        globalMaxLum = 1.0f;
        Rid paramsBuffer = new();
        Rid knotsBuffer = new();
        Rid rawBuffer = new();
        Rid statsBuffer = new();
        Rid packParamsBuffer = new();
        Rid packedBuffer = new();
        Rid evalUniformSet = new();
        Rid packUniformSet = new();

        try
        {
            int slicePixels = res * res;
            int totalVoxels = res * slicePixels;

            byte[] evalParamBytes = PackEvalParams(in evalParams, knots.Length, res, boundsMin, stepX, stepY, stepZ);
            byte[] knotBytes = PackKnots(knots);
            byte[] zeroStats = BitConverter.GetBytes(0u);
            byte[] packParamBytes = PackPackParams(res);

            paramsBuffer = rd.StorageBufferCreate((uint)evalParamBytes.Length, evalParamBytes);
            knotsBuffer = rd.StorageBufferCreate((uint)knotBytes.Length, knotBytes);
            rawBuffer = rd.StorageBufferCreate((uint)(totalVoxels * 16));
            statsBuffer = rd.StorageBufferCreate((uint)zeroStats.Length, zeroStats);
            packParamsBuffer = rd.StorageBufferCreate((uint)packParamBytes.Length, packParamBytes);
            packedBuffer = rd.StorageBufferCreate((uint)(totalVoxels * 4));

            var evalUniforms = new Godot.Collections.Array<RDUniform>
            {
                CreateStorageUniform(0, paramsBuffer),
                CreateStorageUniform(1, knotsBuffer),
                CreateStorageUniform(2, rawBuffer),
                CreateStorageUniform(3, statsBuffer)
            };
            evalUniformSet = rd.UniformSetCreate(evalUniforms, evalShader, 0);

            var packUniforms = new Godot.Collections.Array<RDUniform>
            {
                CreateStorageUniform(0, packParamsBuffer),
                CreateStorageUniform(1, rawBuffer),
                CreateStorageUniform(2, statsBuffer),
                CreateStorageUniform(3, packedBuffer)
            };
            packUniformSet = rd.UniformSetCreate(packUniforms, packShader, 0);

            if (!evalUniformSet.IsValid || !packUniformSet.IsValid)
            {
                GD.PushError("GalaxyVolumeGenerator: Failed to create compute uniform set(s).");
                return null;
            }

            uint groups = (uint)Math.Max(1, (res + WorkgroupSize - 1) / WorkgroupSize);

            long computeList = rd.ComputeListBegin();
            rd.ComputeListBindComputePipeline(computeList, evalPipeline);
            rd.ComputeListBindUniformSet(computeList, evalUniformSet, 0);
            rd.ComputeListDispatch(computeList, groups, groups, groups);

            // Ensure Pass 1 raw voxels and global max luminance reduction are visible to Pass 2
            rd.ComputeListAddBarrier(computeList);

            rd.ComputeListBindComputePipeline(computeList, packPipeline);
            rd.ComputeListBindUniformSet(computeList, packUniformSet, 0);
            rd.ComputeListDispatch(computeList, groups, groups, groups);
            rd.ComputeListEnd();

            rd.Submit();
            rd.Sync();

            byte[] statsBytes = rd.BufferGetData(statsBuffer);
            uint maxBits = statsBytes.Length >= 4 ? BitConverter.ToUInt32(statsBytes, 0) : 0u;
            globalMaxLum = MathF.Max(BitConverter.UInt32BitsToSingle(maxBits), 1e-5f);

            byte[] packed = rd.BufferGetData(packedBuffer);
            int expectedBytes = totalVoxels * 4;
            if (packed.Length < expectedBytes)
            {
                GD.PushError($"GalaxyVolumeGenerator: Short GPU readback ({packed.Length} < {expectedBytes} bytes).");
                return null;
            }

            int sliceBytes = slicePixels * 4;
            byte[][] slices = new byte[res][];
            for (int iz = 0; iz < res; iz++)
            {
                byte[] slice = new byte[sliceBytes];
                Buffer.BlockCopy(packed, iz * sliceBytes, slice, 0, sliceBytes);
                slices[iz] = slice;
            }

            return slices;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"GalaxyVolumeGenerator: GPU compute failed ({ex.Message}); falling back to CPU.");
            return null;
        }
        finally
        {
            if (packUniformSet.IsValid) rd.FreeRid(packUniformSet);
            if (evalUniformSet.IsValid) rd.FreeRid(evalUniformSet);
            if (packedBuffer.IsValid) rd.FreeRid(packedBuffer);
            if (rawBuffer.IsValid) rd.FreeRid(rawBuffer);
            if (statsBuffer.IsValid) rd.FreeRid(statsBuffer);
            if (knotsBuffer.IsValid) rd.FreeRid(knotsBuffer);
            if (paramsBuffer.IsValid) rd.FreeRid(paramsBuffer);
            if (packParamsBuffer.IsValid) rd.FreeRid(packParamsBuffer);
        }
    }

    private static byte[][]? TryGenerateSlabbedOnGpu(
        RenderingDevice rd,
        Rid slabShader,
        Rid slabPipeline,
        in EvalParams evalParams,
        ClumpKnot[] knots,
        int targetRes,
        Vector3 boundsMin,
        Vector3 physicalSize,
        float lumNorm,
        int interSlabSleepMs,
        CancellationToken ct)
    {
        Rid paramsBuffer = new();
        Rid knotsBuffer = new();
        Rid packedBuffer = new();
        Rid slabInfoBuffer = new();
        Rid slabUniformSet = new();

        try
        {
            float stepX = physicalSize.X / targetRes;
            float stepY = physicalSize.Y / targetRes;
            float stepZ = physicalSize.Z / targetRes;

            int slicePixels = targetRes * targetRes;
            int sliceBytes = slicePixels * 4;
            int slabDepth = Math.Min(RefinementSlabDepth, targetRes);
            uint slabOutputBytes = (uint)((long)sliceBytes * slabDepth);

            byte[] evalParamBytes = PackEvalParams(in evalParams, knots.Length, targetRes, boundsMin, stepX, stepY, stepZ);
            byte[] knotBytes = PackKnots(knots);
            byte[] initialSlabInfo = PackSlabInfo(0, slabDepth, lumNorm);

            paramsBuffer = rd.StorageBufferCreate((uint)evalParamBytes.Length, evalParamBytes);
            knotsBuffer = rd.StorageBufferCreate((uint)knotBytes.Length, knotBytes);
            packedBuffer = rd.StorageBufferCreate(slabOutputBytes);
            slabInfoBuffer = rd.StorageBufferCreate((uint)initialSlabInfo.Length, initialSlabInfo);

            var uniforms = new Godot.Collections.Array<RDUniform>
            {
                CreateStorageUniform(0, paramsBuffer),
                CreateStorageUniform(1, knotsBuffer),
                CreateStorageUniform(2, packedBuffer),
                CreateStorageUniform(3, slabInfoBuffer)
            };
            slabUniformSet = rd.UniformSetCreate(uniforms, slabShader, 0);
            if (!slabUniformSet.IsValid)
            {
                GD.PushError($"GalaxyVolumeGenerator: Failed to create slab uniform set for {targetRes}^3.");
                return null;
            }

            uint groupsXY = (uint)Math.Max(1, (targetRes + WorkgroupSize - 1) / WorkgroupSize);
            byte[][] slices = new byte[targetRes][];

            for (int zOffset = 0; zOffset < targetRes; zOffset += slabDepth)
            {
                if (ct.IsCancellationRequested)
                    return null;

                int curDepth = Math.Min(slabDepth, targetRes - zOffset);
                byte[] slabInfoBytes = PackSlabInfo(zOffset, curDepth, lumNorm);
                rd.BufferUpdate(slabInfoBuffer, 0, (uint)slabInfoBytes.Length, slabInfoBytes);

                uint groupsZ = (uint)Math.Max(1, (curDepth + WorkgroupSize - 1) / WorkgroupSize);

                long computeList = rd.ComputeListBegin();
                rd.ComputeListBindComputePipeline(computeList, slabPipeline);
                rd.ComputeListBindUniformSet(computeList, slabUniformSet, 0);
                rd.ComputeListDispatch(computeList, groupsXY, groupsXY, groupsZ);
                rd.ComputeListEnd();

                rd.Submit();
                rd.Sync();

                uint readBytes = (uint)((long)curDepth * sliceBytes);
                byte[] slabPacked = rd.BufferGetData(packedBuffer, 0, readBytes);
                if (slabPacked.Length < readBytes)
                {
                    GD.PushError($"GalaxyVolumeGenerator: Short slab readback at z={zOffset} ({slabPacked.Length} < {readBytes}).");
                    return null;
                }

                for (int dz = 0; dz < curDepth; dz++)
                {
                    byte[] slice = new byte[sliceBytes];
                    Buffer.BlockCopy(slabPacked, dz * sliceBytes, slice, 0, sliceBytes);
                    slices[zOffset + dz] = slice;
                }

                if (interSlabSleepMs > 0 && zOffset + curDepth < targetRes)
                {
                    Thread.Sleep(interSlabSleepMs);
                }
            }

            return slices;
        }
        catch (Exception ex)
        {
            GD.PushWarning($"GalaxyVolumeGenerator: {targetRes}^3 slabbed GPU refinement failed ({ex.Message}).");
            return null;
        }
        finally
        {
            if (slabUniformSet.IsValid) rd.FreeRid(slabUniformSet);
            if (slabInfoBuffer.IsValid) rd.FreeRid(slabInfoBuffer);
            if (packedBuffer.IsValid) rd.FreeRid(packedBuffer);
            if (knotsBuffer.IsValid) rd.FreeRid(knotsBuffer);
            if (paramsBuffer.IsValid) rd.FreeRid(paramsBuffer);
        }
    }

    private static byte[] PackSlabInfo(int zOffset, int slabDepth, float lumNorm)
    {
        byte[] bytes = new byte[32];
        Buffer.BlockCopy(BitConverter.GetBytes(zOffset), 0, bytes, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(slabDepth), 0, bytes, 4, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(lumNorm), 0, bytes, 16, 4);
        return bytes;
    }

    private static RDUniform CreateStorageUniform(int binding, Rid buffer)
    {
        var uniform = new RDUniform
        {
            UniformType = RenderingDevice.UniformType.StorageBuffer,
            Binding = binding
        };
        uniform.AddId(buffer);
        return uniform;
    }

    private static byte[] PackEvalParams(
        in EvalParams p,
        int knotCount,
        int res,
        Vector3 boundsMin,
        float stepX,
        float stepY,
        float stepZ)
    {
        // Exact 320-byte std430 layout (20 x ivec4/vec4) matching compute_galaxy_volume_eval.glsl
        var buffer = new List<byte>(320);

        void AddInt(int v) => buffer.AddRange(BitConverter.GetBytes(v));
        void AddFloat(float v) => buffer.AddRange(BitConverter.GetBytes(v));

        // flags
        AddInt(res);
        AddInt(p.IsIrregular ? 1 : 0);
        AddInt(p.HasDisk ? 1 : 0);
        AddInt(p.HasBar ? 1 : 0);

        // counts
        AddInt(p.ArmCount);
        AddInt(knotCount);
        AddInt(unchecked((int)p.NoiseSeed));
        AddInt(0);

        // bounds_min
        AddFloat(boundsMin.X);
        AddFloat(boundsMin.Y);
        AddFloat(boundsMin.Z);
        AddFloat(0.0f);

        // voxel_step
        AddFloat(stepX);
        AddFloat(stepY);
        AddFloat(stepZ);
        AddFloat(0.0f);

        // bulge0
        AddFloat(p.BToT);
        AddFloat(p.DiskWeight);
        AddFloat(p.InvSersicN);
        AddFloat(p.SersicBn);

        // bulge1
        AddFloat(p.SersicPn);
        AddFloat(p.BulgeRe);
        AddFloat(p.BulgeSoftSq);
        AddFloat(p.InvQ);

        // bulge2
        AddFloat(p.InvS);
        AddFloat(p.BulgeAmp);
        AddFloat(p.BulgeMaxRaw);
        AddFloat(p.Clumpiness);

        // disk0
        AddFloat(p.HR);
        AddFloat(p.InvHR);
        AddFloat(p.Z0);
        AddFloat(1.0f / Math.Max(p.Z0, 1e-4f));

        // disk1
        AddFloat(p.TruncR);
        AddFloat(p.TruncWidth);
        AddFloat(p.ArmAmp);
        AddFloat(p.ArmPhase);

        // disk2
        AddFloat(p.CotPitch);
        AddFloat(p.ArmRefR);
        AddFloat(p.SfActivity);
        AddFloat(0.0f);

        // bar0
        AddFloat(p.BarFrac);
        AddFloat(p.InvBarA);
        AddFloat(p.InvBarB);
        AddFloat(p.InvBarC);

        // bar1
        AddFloat(p.CosBar);
        AddFloat(p.SinBar);
        AddFloat(0.0f);
        AddFloat(0.0f);

        // dust0
        AddFloat(p.InvDustHR);
        AddFloat(p.InvDustZ0);
        AddFloat(p.DustTau);
        AddFloat(0.0f);

        // irr0
        AddFloat(p.IrrScale);
        AddFloat(p.IrrCoreU);
        AddFloat(p.IrrAmp);
        AddFloat(p.IrrWarpFreq);

        // irr1
        AddFloat(p.IrrCloudFreq);
        AddFloat(p.IrrDustFreq);
        AddFloat(p.LobeInvScale);
        AddFloat(p.LobeWeight);

        // irr_lobe
        AddFloat(p.LobeX);
        AddFloat(p.LobeY);
        AddFloat(p.LobeZ);
        AddFloat(0.0f);

        // col_core
        AddFloat(p.CoreOldR);
        AddFloat(p.CoreOldG);
        AddFloat(p.CoreOldB);
        AddFloat(0.0f);

        // col_halo
        AddFloat(p.OuterHaloR);
        AddFloat(p.OuterHaloG);
        AddFloat(p.OuterHaloB);
        AddFloat(0.0f);

        // col_inter
        AddFloat(p.InterArmR);
        AddFloat(p.InterArmG);
        AddFloat(p.InterArmB);
        AddFloat(0.0f);

        // col_young
        AddFloat(p.YoungDiskR);
        AddFloat(p.YoungDiskG);
        AddFloat(p.YoungDiskB);
        AddFloat(0.0f);

        return [.. buffer];
    }

    private static byte[] PackKnots(ClumpKnot[] knots)
    {
        // std430 requires a non-empty storage buffer binding even when knotCount == 0
        if (knots.Length == 0)
            return new byte[32];

        var buffer = new List<byte>(knots.Length * 32);
        void AddFloat(float v) => buffer.AddRange(BitConverter.GetBytes(v));

        for (int i = 0; i < knots.Length; i++)
        {
            ref readonly ClumpKnot kn = ref knots[i];
            AddFloat(kn.X);
            AddFloat(kn.Y);
            AddFloat(kn.Z);
            AddFloat(kn.InvTwoSigmaSq);
            AddFloat(kn.ColR);
            AddFloat(kn.ColG);
            AddFloat(kn.ColB);
            AddFloat(kn.Weight);
        }

        return [.. buffer];
    }

    private static byte[] PackPackParams(int res)
    {
        var buffer = new List<byte>(16);
        buffer.AddRange(BitConverter.GetBytes(res));
        buffer.AddRange(BitConverter.GetBytes(0));
        buffer.AddRange(BitConverter.GetBytes(0));
        buffer.AddRange(BitConverter.GetBytes(0));
        return [.. buffer];
    }

    private static byte[][] GenerateSlicesOnCpu(
        EvalParams evalParams,
        ClumpKnot[] knots,
        int res,
        int totalVoxels,
        int slicePixels,
        Vector3 boundsMin,
        float stepX,
        float stepY,
        float stepZ,
        bool hasDisk,
        bool isIrregular,
        float invZ0,
        float invDustZ0,
        float dustTau)
    {
        float[] rawR = new float[totalVoxels];
        float[] rawG = new float[totalVoxels];
        float[] rawB = new float[totalVoxels];
        float[] rawDust = new float[totalVoxels];
        float[] sliceMaxLum = new float[res];

        // Pass 1: evaluate 128^3 anisotropic volume keeping RGB starlight decoupled from A dust
        Parallel.For(0, res, iz =>
        {
            if (iz == 0 || iz == res - 1)
            {
                sliceMaxLum[iz] = 1e-6f;
                return;
            }

            float z = boundsMin.Z + (iz + 0.5f) * stepZ;
            int zBase = iz * slicePixels;
            float localMaxLum = 1e-6f;

            for (int iy = 1; iy < res - 1; iy++)
            {
                float y = boundsMin.Y + (iy + 0.5f) * stepY;
                float absY = MathF.Abs(y);

                // van der Kruit & Searle (1981): vertical sech^2 profile (disk morphologies only)
                float sechDisk = hasDisk ? Sech2(absY * invZ0) : 0.0f;
                float sechDust = (!isIrregular && dustTau > 0.0f) ? Sech2(absY * invDustZ0) : 0.0f;

                int rowBase = zBase + iy * res;

                for (int ix = 1; ix < res - 1; ix++)
                {
                    float x = boundsMin.X + (ix + 0.5f) * stepX;

                    EvaluateVoxel(
                        in evalParams, knots, x, y, z, sechDisk, sechDust,
                        computeColor: true,
                        out float emR, out float emG, out float emB, out float dustD, out float totalDensity
                    );

                    if (totalDensity <= 1e-5f)
                        continue;

                    float peak = MathF.Max(emR, MathF.Max(emG, emB));

                    int idx = rowBase + ix;
                    rawR[idx] = emR;
                    rawG[idx] = emG;
                    rawB[idx] = emB;
                    rawDust[idx] = dustD;

                    if (peak > localMaxLum) localMaxLum = peak;
                }
            }

            sliceMaxLum[iz] = localMaxLum;
        });

        float globalMaxLum = 1e-5f;
        for (int z = 0; z < res; z++)
        {
            if (sliceMaxLum[z] > globalMaxLum) globalMaxLum = sliceMaxLum[z];
        }

        // Encode gamma-2.2 optically-thin RGB emission & gamma-2.2 physical dust optical depth in A
        float lumNorm = 1.0f / MathF.Max(globalMaxLum * 0.85f, 1e-4f);
        const float invGamma = 1.0f / 2.2f;

        byte[][] slices = new byte[res][];

        // Pass 2: tone-map and quantize RGBA8 slices in parallel
        Parallel.For(0, res, iz =>
        {
            byte[] sliceBytes = new byte[slicePixels * 4];
            int zBase = iz * slicePixels;

            for (int p = 0; p < slicePixels; p++)
            {
                int idx = zBase + p;
                float r = rawR[idx] * lumNorm;
                float g = rawG[idx] * lumNorm;
                float b = rawB[idx] * lumNorm;
                float dRaw = rawDust[idx];

                if (r <= 1e-5f && g <= 1e-5f && b <= 1e-5f && dRaw <= 1e-5f)
                    continue;

                // Soft shoulder preserving hue before gamma-2.2 encoding
                float peak = MathF.Max(r, MathF.Max(g, b));
                if (peak > 1e-5f)
                {
                    float compressed = peak / (1.0f + 0.35f * peak);
                    float scale = compressed / peak;
                    r = MathF.Pow(Math.Clamp(r * scale, 0.0f, 1.0f), invGamma);
                    g = MathF.Pow(Math.Clamp(g * scale, 0.0f, 1.0f), invGamma);
                    b = MathF.Pow(Math.Clamp(b * scale, 0.0f, 1.0f), invGamma);
                }
                else
                {
                    r = 0.0f;
                    g = 0.0f;
                    b = 0.0f;
                }

                // Fixed physical dust scale so low-dust ellipticals don't stretch into dark blobs
                float aEnc = 0.0f;
                if (dRaw > 1e-5f)
                {
                    float dLin = dRaw / 1.8f;
                    float dMapped = dLin / (1.0f + 0.35f * dLin);
                    aEnc = MathF.Pow(Math.Clamp(dMapped, 0.0f, 1.0f), invGamma);
                }

                int o = p * 4;
                sliceBytes[o + 0] = ToByte(r);
                sliceBytes[o + 1] = ToByte(g);
                sliceBytes[o + 2] = ToByte(b);
                sliceBytes[o + 3] = ToByte(aEnc);
            }

            slices[iz] = sliceBytes;
        });

        return slices;
    }

    private static void EvaluateVoxel(
        in EvalParams p,
        ClumpKnot[] knots,
        float x,
        float y,
        float z,
        float sechDisk,
        float sechDust,
        bool computeColor,
        out float emR,
        out float emG,
        out float emB,
        out float outDustDensity,
        out float totalDensity)
    {
        // Natural-saturation O/B supergiant associations and ionized H II nebulae (H-alpha + [O III])
        const float obR = 0.52f, obG = 0.74f, obB = 1.00f;
        const float hiiR = 1.00f, hiiG = 0.44f, hiiB = 0.62f;

        float xSq = x * x;
        float zSq = z * z;
        float rCyl = MathF.Sqrt(xSq + zSq);

        // 1. Prugniel & Simien (1997) / Lima Neto et al. (1999) deprojected 3D Sérsic bulge/elliptical
        float rhoBulge = 0.0f;
        float bulgeU = 0.0f;
        if (!p.IsIrregular && p.BToT > 0.001f)
        {
            float zOverQ = z * p.InvQ;
            float yOverS = y * p.InvS;
            float m = MathF.Sqrt(xSq + zOverQ * zOverQ + yOverS * yOverS + p.BulgeSoftSq);
            bulgeU = m / p.BulgeRe;
            float raw = p.BulgeAmp * MathF.Pow(bulgeU, -p.SersicPn) * MathF.Exp(-p.SersicBn * MathF.Pow(bulgeU, p.InvSersicN));
            rhoBulge = MathF.Min(raw, p.BulgeMaxRaw);
            if (p.HasDisk)
            {
                // Taper disk-galaxy bulge halo cleanly instead of wrapping the outer disk in bright fog
                rhoBulge *= 1.0f - SmoothStep(1.8f, 3.2f, bulgeU);
            }
        }

        // 2. Freeman (1970) exponential disk * sech^2(y / z_0) or triaxial puffy irregular
        float rhoDisk = 0.0f;
        float rhoArmSF = 0.0f;
        float spiralShock = 0.0f;
        float dustDensity = 0.0f;

        float bulgeR = p.CoreOldR, bulgeG = p.CoreOldG, bulgeB = p.CoreOldB;
        float diskR = p.InterArmR, diskG = p.InterArmG, diskB = p.InterArmB;
        float sfR = obR, sfG = obG, sfB = obB;

        if (p.IsIrregular)
        {
            // Roychowdhury et al. (2010, 2013) / Sanchez-Janssen et al. (2010):
            // evaluated directly in the local triaxial frame (x, y, z)
            float r3D = MathF.Sqrt(xSq + y * y + zSq);
            if (r3D < 2.75f * p.IrrScale)
            {
                float wx = (Fbm3(x * p.IrrWarpFreq + 11.3f, y * p.IrrWarpFreq, z * p.IrrWarpFreq, p.NoiseSeed) - 0.5f) * 0.85f * p.IrrScale;
                float wy = (Fbm3(x * p.IrrWarpFreq, y * p.IrrWarpFreq + 23.7f, z * p.IrrWarpFreq, p.NoiseSeed + 101u) - 0.5f) * 0.85f * p.IrrScale;
                float wz = (Fbm3(x * p.IrrWarpFreq, y * p.IrrWarpFreq, z * p.IrrWarpFreq + 37.1f, p.NoiseSeed + 211u) - 0.5f) * 0.85f * p.IrrScale;
                float ux = x + wx;
                float uy = y + wy;
                float uz = z + wz;

                float uzOverQ = uz * p.InvQ;
                float uyOverS = uy * p.InvS;
                float mNorm = MathF.Sqrt((ux * ux + uzOverQ * uzOverQ + uyOverS * uyOverS) / (p.IrrScale * p.IrrScale) + p.IrrCoreU * p.IrrCoreU);
                float mainEnv = p.IrrAmp * MathF.Pow(mNorm, -p.SersicPn * 0.45f) * MathF.Exp(-p.SersicBn * MathF.Pow(mNorm, p.InvSersicN));

                float dlx = ux - p.LobeX;
                float dly = uy - p.LobeY;
                float dlz = uz - p.LobeZ;
                float dlzOverQ = dlz * p.InvQ;
                float dlyOverS = dly * p.InvS;
                float lobeR = MathF.Sqrt(dlx * dlx + dlzOverQ * dlzOverQ + dlyOverS * dlyOverS) * p.LobeInvScale;
                float lobeEnv = p.LobeWeight * MathF.Exp(-1.35f * lobeR);

                float outerTaper = 1.0f - SmoothStep(1.85f * p.IrrScale, 2.75f * p.IrrScale, r3D);
                float env = (mainEnv + lobeEnv) * outerTaper;

                float cloudFbm = Fbm3(ux * p.IrrCloudFreq, uy * p.IrrCloudFreq, uz * p.IrrCloudFreq, p.NoiseSeed + 307u);
                float cloudRidge = RidgedFbm3(ux * p.IrrCloudFreq * 1.25f, uy * p.IrrCloudFreq * 1.25f, uz * p.IrrCloudFreq * 1.25f, p.NoiseSeed + 431u);
                float cloudMix = 0.55f * cloudFbm + 0.45f * cloudRidge;
                float cloudMod = 0.08f + 1.38f * MathF.Pow(MathF.Max(0.0f, cloudMix * 1.28f - 0.16f), 1.75f);

                // Subtle warmer diffuse core, wispy puffy filaments, and bright blue-white star-forming threads
                rhoBulge = env * 0.12f * MathF.Exp(-1.0f * mNorm);
                rhoDisk = env * cloudMod;
                rhoArmSF = env * MathF.Pow(MathF.Max(0.0f, cloudMix - 0.36f) / 0.64f, 1.70f) * (0.55f + 0.90f * p.Clumpiness);

                if (computeColor)
                {
                    // Patchy 3D stellar population age contrast across irregular clouds
                    float popFreq = p.IrrCloudFreq * 0.62f;
                    float popFbm = Fbm3(
                        ux * popFreq + 17.3f,
                        uy * popFreq - 11.9f,
                        uz * popFreq + 23.1f,
                        p.NoiseSeed + 919u
                    );
                    if (popFbm < 0.45f)
                    {
                        float tWarm = 1.0f - SmoothStep(0.20f, 0.45f, popFbm);
                        diskR = Lerp(p.InterArmR, p.CoreOldR, tWarm * 0.55f);
                        diskG = Lerp(p.InterArmG, p.CoreOldG, tWarm * 0.55f);
                        diskB = Lerp(p.InterArmB, p.CoreOldB, tWarm * 0.55f);
                    }
                    else if (popFbm < 0.65f)
                    {
                        float tMid = SmoothStep(0.45f, 0.65f, popFbm);
                        diskR = Lerp(p.InterArmR, p.YoungDiskR, tMid);
                        diskG = Lerp(p.InterArmG, p.YoungDiskG, tMid);
                        diskB = Lerp(p.InterArmB, p.YoungDiskB, tMid);
                    }
                    else
                    {
                        float tYoung = SmoothStep(0.65f, 0.85f, popFbm);
                        diskR = Lerp(p.YoungDiskR, obR, tYoung * 0.72f);
                        diskG = Lerp(p.YoungDiskG, obG, tYoung * 0.72f);
                        diskB = Lerp(p.YoungDiskB, obB, tYoung * 0.72f);
                    }

                    // Blend ionized H II rose-pink tint into the densest star-forming filaments
                    float hiiMix = SmoothStep(0.62f, 0.88f, cloudFbm) * 0.38f;
                    sfR = Lerp(obR, hiiR, hiiMix);
                    sfG = Lerp(obG, hiiG, hiiMix);
                    sfB = Lerp(obB, hiiB, hiiMix);
                }

                if (p.DustTau > 0.0f)
                {
                    float dEllip = MathF.Sqrt(
                        (ux * p.InvDustHR) * (ux * p.InvDustHR) +
                        (uz * p.InvDustHR * p.InvQ) * (uz * p.InvDustHR * p.InvQ) +
                        (uy * p.InvDustZ0) * (uy * p.InvDustZ0)
                    );
                    float dustFbm = Fbm3(ux * p.IrrDustFreq + 5.7f, uy * p.IrrDustFreq - 8.3f, uz * p.IrrDustFreq + 14.1f, p.NoiseSeed + 509u);
                    float dustPatch = SmoothStep(0.42f, 0.78f, dustFbm) * (0.50f + 0.85f * cloudRidge);
                    dustDensity = p.DustTau * MathF.Exp(-dEllip * 1.15f) * dustPatch * 1.55f * outerTaper;
                }
            }
        }
        else if (p.HasDisk && sechDisk > 1e-4f)
        {
            float radialTrunc = 1.0f - SmoothStep(p.TruncR - p.TruncWidth, p.TruncR + p.TruncWidth, rCyl);
            if (radialTrunc > 1e-4f)
            {
                float baseDisk = p.DiskWeight * MathF.Exp(-rCyl * p.InvHR) * sechDisk * radialTrunc;
                float thickWarm = SmoothStep(0.55f * p.Z0, 2.2f * p.Z0, MathF.Abs(y));

                // 3D fBM flocculence / ISM turbulence
                float nx = x * 0.72f / Math.Max(p.HR * 0.45f, 0.3f);
                float ny = y * 1.15f / Math.Max(p.Z0 * 1.8f, 0.15f);
                float nz = z * 0.72f / Math.Max(p.HR * 0.45f, 0.3f);
                float fbm = Fbm3(nx, ny, nz, p.NoiseSeed);

                float armRidge = 0.0f;
                float armRadialMask = 0.0f;
                float phi = 0.0f;
                float diskRidge = 0.5f;
                if (p.ArmCount > 0)
                {
                    // Lin & Shu (1964) / Seigar et al. (2008) logarithmic spiral arms with shear warp & feathery spurs
                    float theta = MathF.Atan2(z, x);
                    float logTerm = MathF.Log(MathF.Max(rCyl, p.ArmRefR) / p.ArmRefR) * p.CotPitch;
                    float phaseWarp = (fbm - 0.5f) * 1.45f;
                    phi = p.ArmCount * (theta - p.ArmPhase - logTerm) + phaseWarp;

                    float armWave = 0.5f + 0.5f * MathF.Cos(phi);
                    armRidge = MathF.Pow(armWave, 2.8f);
                    // Fade arms smoothly inside the bulge-dominated core
                    armRadialMask = SmoothStep(0.18f * p.HR, 0.95f * p.HR, rCyl);

                    diskRidge = RidgedFbm3(nx * 1.35f + 4.1f, ny * 1.35f, nz * 1.35f - 7.3f, p.NoiseSeed + 419u);
                    float spurBoost = armRidge * (0.65f + 0.85f * diskRidge);
                    float armBoost = 1.0f + p.ArmAmp * armRadialMask * (2.15f * spurBoost - 0.38f);
                    float floc = (1.0f - p.Clumpiness * 0.45f) + p.Clumpiness * (0.35f + 1.15f * diskRidge);

                    rhoDisk = baseDisk * MathF.Max(0.06f, armBoost) * MathF.Max(0.20f, floc);
                    // OB associations hug the thin midplane (suppressed at thick-disk heights)
                    rhoArmSF = baseDisk * armRadialMask * spurBoost * MathF.Max(0.18f, diskRidge * 1.55f) * (0.45f + 0.65f * p.Clumpiness) * (1.0f - 0.65f * thickWarm);
                    spiralShock = armRadialMask * MathF.Pow(0.5f + 0.5f * MathF.Cos(phi - 0.55f), 3.4f);
                }
                else
                {
                    float floc = 1.0f + p.Clumpiness * 0.4f * (fbm - 0.5f);
                    rhoDisk = baseDisk * MathF.Max(0.4f, floc);
                }

                if (computeColor)
                {
                    // Radial inside-out (Gonzalez Delgado et al. 2015) and vertical thin/thick disk (Yoachim & Dalcanton 2006) gradients
                    float radBlue = SmoothStep(0.35f * p.HR, 2.8f * p.HR, rCyl);
                    float popFbm = Fbm3(
                        nx * 0.65f + 13.7f,
                        ny * 0.65f - 5.9f,
                        nz * 0.65f + 29.3f,
                        p.NoiseSeed + 811u
                    );

                    if (p.ArmCount > 0)
                    {
                        float armYouth = armRadialMask * armRidge;
                        float diskBlueMix = Math.Clamp(
                            (0.20f + 0.55f * radBlue + 0.55f * armYouth + (popFbm - 0.5f) * 0.45f) * (1.0f - 0.70f * thickWarm),
                            0.0f,
                            1.0f
                        );
                        diskR = Lerp(p.InterArmR, p.YoungDiskR, diskBlueMix);
                        diskG = Lerp(p.InterArmG, p.YoungDiskG, diskBlueMix);
                        diskB = Lerp(p.InterArmB, p.YoungDiskB, diskBlueMix);

                        float thickShift = thickWarm * 0.45f;
                        diskR = Lerp(diskR, p.CoreOldR, thickShift);
                        diskG = Lerp(diskG, p.CoreOldG, thickShift);
                        diskB = Lerp(diskB, p.CoreOldB, thickShift);

                        // Subtle H-alpha rose tint inside the densest spiral-arm knots
                        if (fbm > 0.68f && armRidge > 0.55f)
                        {
                            float hMix = SmoothStep(0.68f, 0.90f, fbm) * 0.45f;
                            sfR = Lerp(obR, hiiR, hMix);
                            sfG = Lerp(obG, hiiG, hMix);
                            sfB = Lerp(obB, hiiB, hMix);
                        }
                    }
                    else
                    {
                        // Passive / lenticular disk: gentle inside-out gradient + subtle patchiness + warm thick disk
                        float lenMix = Math.Clamp(
                            (radBlue * (0.35f + 0.35f * p.SfActivity) + (popFbm - 0.5f) * 0.28f) * (1.0f - 0.65f * thickWarm),
                            0.0f,
                            1.0f
                        );
                        float targetR = Lerp(p.OuterHaloR, p.YoungDiskR, p.SfActivity);
                        float targetG = Lerp(p.OuterHaloG, p.YoungDiskG, p.SfActivity);
                        float targetB = Lerp(p.OuterHaloB, p.YoungDiskB, p.SfActivity);
                        diskR = Lerp(p.InterArmR, targetR, lenMix);
                        diskG = Lerp(p.InterArmG, targetG, lenMix);
                        diskB = Lerp(p.InterArmB, targetB, lenMix);

                        float thickShift = thickWarm * 0.45f;
                        diskR = Lerp(diskR, p.CoreOldR, thickShift);
                        diskG = Lerp(diskG, p.CoreOldG, thickShift);
                        diskB = Lerp(diskB, p.CoreOldB, thickShift);
                    }
                }
            }
        }

        // 3. Ferrers (1877) n=2 triaxial bar
        float rhoBar = 0.0f;
        float barUSq = 0.0f;
        if (p.HasBar)
        {
            float bx = (x * p.CosBar - z * p.SinBar) * p.InvBarA;
            float bz = (x * p.SinBar + z * p.CosBar) * p.InvBarB;
            float by = y * p.InvBarC;
            barUSq = bx * bx + by * by + bz * bz;
            if (barUSq < 1.0f)
            {
                float oneMinus = 1.0f - barUSq;
                rhoBar = p.BarFrac * 2.2f * oneMinus * oneMinus;
            }
        }

        // 4. Giant H II / OB star-forming clumps (Elmegreen et al. 2007)
        float rhoKnots = 0.0f;
        float knotR = 0.0f, knotG = 0.0f, knotB = 0.0f;
        for (int k = 0; k < knots.Length; k++)
        {
            ref readonly ClumpKnot kn = ref knots[k];
            float dx = x - kn.X;
            float dy = y - kn.Y;
            float dz = z - kn.Z;
            float d2 = dx * dx + dy * dy + dz * dz;
            if (d2 * kn.InvTwoSigmaSq < 9.0f)
            {
                float w = kn.Weight * MathF.Exp(-d2 * kn.InvTwoSigmaSq);
                rhoKnots += w;
                if (computeColor)
                {
                    knotR += w * kn.ColR;
                    knotG += w * kn.ColG;
                    knotB += w * kn.ColB;
                }
            }
        }

        // Modulate knots with high-frequency ridged turbulence so complexes look ragged, not round beads
        if (rhoKnots > 1e-4f)
        {
            float knotFreq = 2.8f / Math.Max(p.IsIrregular ? p.IrrScale : p.HR, 0.3f);
            float knotTurb = 0.42f + 1.05f * RidgedFbm3(x * knotFreq + 2.3f, y * knotFreq - 5.1f, z * knotFreq + 9.7f, p.NoiseSeed + 617u);
            rhoKnots *= knotTurb;
            if (computeColor)
            {
                knotR *= knotTurb;
                knotG *= knotTurb;
                knotB *= knotTurb;
            }
        }

        // 5. Xilouris et al. (1999) midplane dust lane fractured into wispy dark dust veins
        if (!p.IsIrregular && p.DustTau > 0.0f && sechDust > 1e-4f)
        {
            float dustRadial = MathF.Exp(-rCyl * p.InvDustHR);
            if (p.HasDisk)
            {
                dustRadial *= 1.0f - SmoothStep(p.TruncR * 0.85f, p.TruncR * 1.15f, rCyl);
            }
            if (dustRadial > 1e-4f)
            {
                float dustFreq = 1.45f / Math.Max(p.HR * 0.45f, 0.3f);
                float dustRidge = RidgedFbm3(x * dustFreq - 6.7f, y * dustFreq * 1.6f, z * dustFreq + 12.3f, p.NoiseSeed + 677u);
                dustDensity = p.DustTau * dustRadial * sechDust * (0.65f + 1.65f * spiralShock) * (0.35f + 1.45f * dustRidge);
            }
        }

        outDustDensity = dustDensity;
        float starsTotal = rhoBulge + rhoBar + rhoDisk + rhoArmSF + rhoKnots;
        if (starsTotal <= 1e-5f && dustDensity <= 1e-5f)
        {
            emR = 0.0f;
            emG = 0.0f;
            emB = 0.0f;
            totalDensity = 0.0f;
            return;
        }

        totalDensity = starsTotal + dustDensity * 0.85f;
        if (!computeColor)
        {
            emR = 0.0f;
            emG = 0.0f;
            emB = 0.0f;
            return;
        }

        // Radial metallicity/age gradient + subtle 3D patchiness for bulge / elliptical / BCG
        if (!p.IsIrregular && rhoBulge > 1e-5f)
        {
            float uGrad = SmoothStep(0.35f, 2.2f, bulgeU);
            float popFreq = 0.85f / Math.Max(p.BulgeRe, 0.3f);
            float popPatch = (Fbm3(
                x * popFreq + 19.1f,
                y * popFreq - 7.3f,
                z * popFreq + 31.7f,
                p.NoiseSeed + 733u
            ) - 0.5f) * 0.30f;
            float tHalo = Math.Clamp(uGrad + popPatch, 0.0f, 1.0f);
            bulgeR = Lerp(p.CoreOldR, p.OuterHaloR, tHalo);
            bulgeG = Lerp(p.CoreOldG, p.OuterHaloG, tHalo);
            bulgeB = Lerp(p.CoreOldB, p.OuterHaloB, tHalo);
        }

        // Warm older bar core with subtle young resonance tips (ansae) in active barred spirals
        float barR = p.CoreOldR, barG = p.CoreOldG, barB = p.CoreOldB;
        if (rhoBar > 1e-5f && p.ArmCount > 0 && barUSq > 0.52f)
        {
            float tipMix = SmoothStep(0.52f, 0.96f, barUSq) * 0.42f * p.SfActivity;
            barR = Lerp(p.CoreOldR, p.YoungDiskR, tipMix);
            barG = Lerp(p.CoreOldG, p.YoungDiskG, tipMix);
            barB = Lerp(p.CoreOldB, p.YoungDiskB, tipMix);
        }

        // Combine local stellar-population emission before wavelength-dependent dust reddening
        emR = rhoBulge * bulgeR + rhoBar * barR + rhoDisk * diskR + rhoArmSF * sfR + knotR;
        emG = rhoBulge * bulgeG + rhoBar * barG + rhoDisk * diskG + rhoArmSF * sfG + knotG;
        emB = rhoBulge * bulgeB + rhoBar * barB + rhoDisk * diskB + rhoArmSF * sfB + knotB;

        // Cardelli, Clayton & Mathis (1989) R_V = 3.1 selective RGB dust reddening (A_B > A_V > A_R)
        float tR = MathF.Exp(-dustDensity * 0.82f);
        float tG = MathF.Exp(-dustDensity * 1.15f);
        float tB = MathF.Exp(-dustDensity * 1.62f);
        emR *= tR;
        emG *= tG;
        emB *= tB;
    }

    private static ClumpKnot[] BuildClumpKnots(
        ulong galaxySeed,
        bool isIrregular,
        float hR,
        float z0,
        float bulgeRe,
        float axisQ,
        float axisS,
        Vector3 lobeCenterLocal,
        int armCount,
        float armPhase,
        float cotPitch,
        float armRefR,
        float clumpiness,
        Color youngDiskCol,
        Color interArmCol)
    {
        if (!isIrregular && armCount <= 0)
            return [];

        const float obR = 0.52f, obG = 0.74f, obB = 1.00f;
        const float hiiR = 1.00f, hiiG = 0.44f, hiiB = 0.62f;

        ulong state = DeterministicHash.Combine(galaxySeed, 0xC41B9D2E8F7A3051UL);
        int count = isIrregular ? 26 : 24;
        var knots = new ClumpKnot[count];

        for (int i = 0; i < count; i++)
        {
            float popU = NextU01(ref state);

            if (isIrregular)
            {
                // Distribute giant H II / OB clumps across the full 3D triaxial ellipsoid and secondary lobe
                float cosT = NextU01(ref state) * 2.0f - 1.0f;
                float sinT = MathF.Sqrt(MathF.Max(0.0f, 1.0f - cosT * cosT));
                float phi = NextU01(ref state) * MathF.Tau;
                float rNorm = 0.18f + 1.65f * MathF.Pow(NextU01(ref state), 0.55f);

                Vector3 localPos = new Vector3(
                    rNorm * bulgeRe * sinT * MathF.Cos(phi),
                    rNorm * bulgeRe * axisS * cosT,
                    rNorm * bulgeRe * axisQ * sinT * MathF.Sin(phi)
                );

                if (i % 3 == 0)
                {
                    localPos = localPos * 0.55f + lobeCenterLocal;
                }

                float sigma = bulgeRe * (0.14f + 0.20f * NextU01(ref state));
                float weight;
                float colR, colG, colB;

                if (popU < 0.38f)
                {
                    // Ultra-young H II nebula (H-alpha rose-pink jittered slightly toward coral/magenta)
                    float jitter = NextU01(ref state);
                    colR = Lerp(hiiR, 1.00f, jitter * 0.20f);
                    colG = Lerp(hiiG, 0.50f, jitter * 0.45f);
                    colB = Lerp(hiiB, 0.78f, jitter * 0.45f);
                    weight = (0.36f + 0.50f * NextU01(ref state)) * clumpiness;
                }
                else if (popU < 0.83f)
                {
                    // Hot O/B supergiant cluster (vivid cobalt-sapphire blended slightly toward cyan-white)
                    float jitter = NextU01(ref state) * 0.38f;
                    colR = Lerp(obR, 0.78f, jitter);
                    colG = Lerp(obG, 0.90f, jitter);
                    colB = obB;
                    weight = (0.42f + 0.65f * NextU01(ref state)) * clumpiness;
                }
                else
                {
                    // Older intermediate/AGB star cluster
                    colR = interArmCol.R;
                    colG = interArmCol.G;
                    colB = interArmCol.B;
                    weight = (0.32f + 0.42f * NextU01(ref state)) * clumpiness;
                }

                knots[i] = new ClumpKnot(localPos.X, localPos.Y, localPos.Z, sigma, weight, colR, colG, colB);
            }
            else
            {
                int armIdx = i % armCount;
                float r = hR * (0.55f + 2.3f * NextU01(ref state));
                float logAngle = MathF.Log(MathF.Max(r, armRefR) / armRefR) * cotPitch;
                float armJitter = (NextU01(ref state) - 0.5f) * 0.35f;
                float theta = armPhase + logAngle + (MathF.Tau * armIdx / armCount) + armJitter;
                float y = z0 * (NextU01(ref state) * 2.0f - 1.0f) * 0.45f;

                float sigma;
                float weight;
                float colR, colG, colB;

                if (popU < 0.42f)
                {
                    // H II star-forming nebula along the spiral-arm crest
                    sigma = hR * (0.055f + 0.06f * NextU01(ref state));
                    weight = (0.26f + 0.38f * NextU01(ref state)) * clumpiness;
                    colR = hiiR;
                    colG = hiiG;
                    colB = hiiB;
                }
                else if (popU < 0.85f)
                {
                    // Hot O/B association
                    sigma = hR * (0.07f + 0.08f * NextU01(ref state));
                    weight = (0.28f + 0.42f * NextU01(ref state)) * clumpiness;
                    colR = obR;
                    colG = obG;
                    colB = obB;
                }
                else
                {
                    // Young A/F star cloud
                    sigma = hR * (0.08f + 0.08f * NextU01(ref state));
                    weight = (0.24f + 0.34f * NextU01(ref state)) * clumpiness;
                    colR = youngDiskCol.R;
                    colG = youngDiskCol.G;
                    colB = youngDiskCol.B;
                }

                knots[i] = new ClumpKnot(r * MathF.Cos(theta), y, r * MathF.Sin(theta), sigma, weight, colR, colG, colB);
            }
        }

        return knots;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float Sech2(float x)
    {
        if (x > 12.0f)
            return 0.0f;
        float e = MathF.Exp(-2.0f * x);
        float denom = 1.0f + e;
        return (4.0f * e) / (denom * denom);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / Math.Max(edge1 - edge0, 1e-6f), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }

    private static float Fbm3(float x, float y, float z, uint seed)
    {
        float val = 0.0f;
        float amp = 0.5f;
        float freq = 1.0f;
        float norm = 0.0f;

        for (int o = 0; o < 4; o++)
        {
            val += amp * ValueNoise3(x * freq, y * freq, z * freq, seed + (uint)(o * 7919));
            norm += amp;
            freq *= 2.03f;
            amp *= 0.5f;
        }

        return val / norm;
    }

    private static float RidgedFbm3(float x, float y, float z, uint seed)
    {
        float val = 0.0f;
        float amp = 0.5f;
        float freq = 1.0f;
        float norm = 0.0f;

        for (int o = 0; o < 4; o++)
        {
            float n = ValueNoise3(x * freq, y * freq, z * freq, seed + (uint)(o * 104729));
            float r = 1.0f - MathF.Abs(2.0f * n - 1.0f);
            val += amp * (r * r);
            norm += amp;
            freq *= 2.07f;
            amp *= 0.5f;
        }

        return val / norm;
    }

    private static float ValueNoise3(float x, float y, float z, uint seed)
    {
        int ix = (int)MathF.Floor(x);
        int iy = (int)MathF.Floor(y);
        int iz = (int)MathF.Floor(z);

        float fx = x - ix;
        float fy = y - iy;
        float fz = z - iz;

        float ux = fx * fx * (3.0f - 2.0f * fx);
        float uy = fy * fy * (3.0f - 2.0f * fy);
        float uz = fz * fz * (3.0f - 2.0f * fz);

        float c000 = HashFloat(ix, iy, iz, seed);
        float c100 = HashFloat(ix + 1, iy, iz, seed);
        float c010 = HashFloat(ix, iy + 1, iz, seed);
        float c110 = HashFloat(ix + 1, iy + 1, iz, seed);
        float c001 = HashFloat(ix, iy, iz + 1, seed);
        float c101 = HashFloat(ix + 1, iy, iz + 1, seed);
        float c011 = HashFloat(ix, iy + 1, iz + 1, seed);
        float c111 = HashFloat(ix + 1, iy + 1, iz + 1, seed);

        float x00 = c000 + (c100 - c000) * ux;
        float x10 = c010 + (c110 - c010) * ux;
        float x01 = c001 + (c101 - c001) * ux;
        float x11 = c011 + (c111 - c011) * ux;

        float y0 = x00 + (x10 - x00) * uy;
        float y1 = x01 + (x11 - x01) * uy;
        return y0 + (y1 - y0) * uz;
    }

    private static float HashFloat(int x, int y, int z, uint seed)
    {
        uint h = seed;
        h ^= unchecked((uint)x * 0x9E3779B9u);
        h ^= unchecked((uint)y * 0x85EBCA6Bu);
        h ^= unchecked((uint)z * 0xC2B2AE35u);
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;
        return (h >> 8) * (1.0f / 16777216.0f);
    }

    private static float NextU01(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = DeterministicHash.Mix(state);
        return (float)(((z >> 11) + 0.5) * (1.0 / (1UL << 53)));
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)(v * 255.0f + 0.5f), 0, 255);
}
