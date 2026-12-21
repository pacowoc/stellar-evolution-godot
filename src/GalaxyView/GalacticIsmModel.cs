using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.UI.Utils;
using StellarEvolution.UniverseMap;
using StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Real physical interstellar medium (ISM) nebulae embedded inside a galaxy.
/// </summary>
public enum GalacticNebulaType
{
    EmissionNebula = 0,
    DarkNebula = 1,
    ReflectionNebula = 2,
    PlanetaryNebula = 3,
    SupernovaRemnant = 4
}

public readonly record struct GalacticNebula(
    ulong Seed,
    int Index,
    GalacticNebulaType Type,
    Vector3 PositionKpc,
    float RadiusKpc,
    float VisualRadiusKpc,
    double MassSolar,
    double AgeGyr,
    double DustTempK,
    double RadiationFieldU,
    double MetallicityFeH,
    double AlphaOverFe,
    double ImfTurnoverMassSolar,
    Color Color,
    string Name
);

public readonly record struct LocalIsmSample(
    float StellarDensity,
    double StellarMassDensitySolarPerKpc3,
    float DustDensity,
    double RadiationFieldU,
    double DustTempK,
    double MetallicityFeH,
    double MetallicityZ,
    double AlphaOverFe,
    double MeanBirthAgeGyr,
    float StarFormationWeight,
    int NearestNebulaIndex,
    float NearestNebulaDistanceKpc,
    float ArmFactor,
    float BulgeFraction,
    float ThickDiskFraction
);

/// <summary>
/// Deterministic model of real physical galactic nebulae (emission nebulae, dark molecular nebulae,
/// reflection nebulae, planetary nebulae, supernova remnants), local chemical enrichment ([Fe/H], [α/Fe]),
/// ISRF intensity <c>U</c>, and dust equilibrium temperature <c>T_dust</c>:
/// <list type="bullet">
///   <item>Dark molecular nebulae: Larson (1981) <c>M ∝ R²</c>, Sanders et al. (1985) <c>dN/dM ∝ M^-1.6</c>.</item>
///   <item>Emission nebulae: Strömgren (1939), Kennicutt &amp; Evans (2012).</item>
///   <item>SNRs &amp; PNe: Sedov (1959) / Taylor (1950) / Cioffi et al. (1988), Frew (2008), Badenes et al. (2015).</item>
///   <item>ISRF &amp; Dust equilibrium temperature: Mathis et al. (1983), Draine (2003), Draine &amp; Li (2007), Fixsen (2009).</item>
///   <item>Two-process chemical enrichment: Matteucci &amp; François (1989), Chiappini et al. (1997),
///         Nomoto et al. (2013), Bensby et al. (2014), Weinberg et al. (2017), Krumholz &amp; Ting (2018).</item>
/// </list>
/// </summary>
public sealed class GalacticIsmModel
{
    public const double CmbTempNowK = 2.725; // Fixsen (2009)
    public const double TypeIaDelayGyr = 1.0; // Matteucci & François (1989); Weinberg et al. (2017)

    private readonly GalaxySceneSnapshot _snapshot;
    private readonly GalaxyStructureParameters _s;
    private readonly bool _isIrregular;
    private readonly bool _hasDisk;
    private readonly bool _hasBar;
    private readonly float _hR;
    private readonly float _z0;
    private readonly float _bulgeRe;
    private readonly float _sersicBn;
    private readonly float _sersicPn;
    private readonly float _invSersicN;
    private readonly float _bulgeSoftSq;
    private readonly float _bulgeAmp;
    private readonly float _bulgeMaxRaw;
    private readonly float _irrScale;
    private readonly float _irrCoreU;
    private readonly float _irrAmp;
    private readonly float _lobeX;
    private readonly float _lobeY;
    private readonly float _lobeZ;
    private readonly float _lobeInvScale;
    private readonly float _lobeWeight;
    private readonly float _axisQ;
    private readonly float _axisS;
    private readonly float _truncR;
    private readonly float _cotPitch;
    private readonly float _armRefR;
    private readonly float _cosBar;
    private readonly float _sinBar;
    private readonly float _barA;
    private readonly float _barB;
    private readonly float _barC;
    private readonly double _universeAgeGyr;
    private readonly double _sfActivity;
    private readonly GalacticNebula[] _nebulae;

    public IReadOnlyList<GalacticNebula> Nebulae => _nebulae;
    public Vector3 PhysicalSizeKpc { get; }
    public Vector3 BoundsCenterKpc { get; }
    public double TotalMassNormalizationIntegral { get; }
    public double MassScaleSolarPerKpc3 { get; }
    public double PeakMassDensitySolarPerKpc3 { get; }
    public bool HasDisk => _hasDisk;
    public bool IsIrregular => _isIrregular;
    public float DiskScaleHeightKpc => _z0;
    public double StarFormationActivity => _sfActivity;

    public GalacticIsmModel(GalaxySceneSnapshot snapshot, Vector3 physicalSizeKpc, Vector3 boundsCenterKpc)
    {
        _snapshot = snapshot;
        _s = snapshot.Structure;
        PhysicalSizeKpc = physicalSizeKpc;
        BoundsCenterKpc = boundsCenterKpc;

        _isIrregular = snapshot.Morphology == "Irregular (Irr)";
        _hasDisk = !_isIrregular && (1.0 - _s.BulgeToTotal) > 0.01 && _s.DiskScaleLengthKpc > 0.01;
        _hasBar = _s.HasBar && _s.BarHalfLengthKpc > 0.05 && _s.BarFraction > 0.001;
        _hR = (float)Math.Max(_s.DiskScaleLengthKpc, 0.15);
        _z0 = (float)Math.Max(_s.DiskScaleHeightKpc, 0.04);
        _bulgeRe = (float)Math.Max(_s.BulgeEffectiveRadiusKpc, 0.25);
        _axisQ = (float)Math.Max(_s.AxisRatioQ, 0.25);
        _axisS = (float)Math.Max(_s.AxisRatioS, 0.25);

        // Match GalaxyVolumeGenerator's exact Prugniel-Simien / Lima Neto 3D Sérsic normalization
        _sersicBn = (float)_s.SersicBn;
        _sersicPn = (float)_s.SersicPn;
        _invSersicN = 1.0f / (float)Math.Max(_s.SersicIndex, 0.5);
        _bulgeSoftSq = (0.045f * _bulgeRe) * (0.045f * _bulgeRe);
        _bulgeAmp = (float)_s.BulgeToTotal * 0.95f / MathF.Max(MathF.Exp(-_sersicBn), 1e-6f);
        _bulgeMaxRaw = (float)_s.BulgeToTotal * 7.5f;

        // Replicate GalaxyVolumeGenerator's deterministic triaxial irregular lobe geometry
        _irrScale = MathF.Max(_bulgeRe, 0.35f);
        _irrCoreU = 0.28f;
        float irrRef = MathF.Pow(_irrCoreU, -_sersicPn * 0.45f) * MathF.Exp(-_sersicBn * MathF.Pow(_irrCoreU, _invSersicN));
        _irrAmp = 1.15f / MathF.Max(irrRef, 1e-5f);
        ulong irrState = DeterministicHash.Combine(snapshot.Seed, 0x91A4E3C7B2D6085FUL);
        _ = (float)NextU01(ref irrState); // yaw
        _ = (float)NextU01(ref irrState); // pitch
        _ = (float)NextU01(ref irrState); // roll
        float lobeCosT = (float)NextU01(ref irrState) * 2.0f - 1.0f;
        float lobeSinT = MathF.Sqrt(MathF.Max(0.0f, 1.0f - lobeCosT * lobeCosT));
        float lobePhi = (float)NextU01(ref irrState) * MathF.Tau;
        float lobeDist = _irrScale * (0.55f + 0.45f * (float)NextU01(ref irrState));
        _lobeX = lobeSinT * MathF.Cos(lobePhi) * lobeDist;
        _lobeY = lobeCosT * lobeDist * MathF.Max(_axisS, 0.3f);
        _lobeZ = lobeSinT * MathF.Sin(lobePhi) * lobeDist * MathF.Max(_axisQ, 0.3f);
        _lobeInvScale = 1.0f / (_irrScale * (0.55f + 0.25f * (float)NextU01(ref irrState)));
        _lobeWeight = 0.55f + 0.30f * (float)NextU01(ref irrState);
        _truncR = (float)Math.Max(_s.DiskTruncationRadiusKpc, _hR * 3.0);
        _cotPitch = _s.SpiralArmCount > 0
            ? 1.0f / MathF.Tan(Math.Clamp((float)_s.SpiralPitchAngleDeg, 5.0f, 45.0f) * (MathF.PI / 180.0f))
            : 0.0f;
        _armRefR = MathF.Max(0.22f * _hR, 0.15f);
        _cosBar = MathF.Cos(-(float)_s.BarAngleRad);
        _sinBar = MathF.Sin(-(float)_s.BarAngleRad);
        _barA = (float)Math.Max(_s.BarHalfLengthKpc, 0.1);
        _barB = _barA * 0.30f;
        _barC = _barA * 0.16f;
        _universeAgeGyr = snapshot.Context != null ? snapshot.Context.GetSafeUniverseAgeGyr() : 13.0;
        _sfActivity = Math.Clamp(Math.Log10(1.0 + Math.Max(snapshot.StarFormationRate, 0.0) * 6.0) / 1.5, 0.0, 1.0);

        _nebulae = GenerateNebulae();
        (double integral, double peakWeight) = ComputeMassNormalizationIntegral();
        TotalMassNormalizationIntegral = integral;
        MassScaleSolarPerKpc3 = Math.Max(snapshot.StellarMassSolar, 1e5) / Math.Max(TotalMassNormalizationIntegral, 1e-9);
        PeakMassDensitySolarPerKpc3 = Math.Max(peakWeight, 1e-6) * MassScaleSolarPerKpc3;
    }

    private (double Integral, double PeakWeight) ComputeMassNormalizationIntegral()
    {
        const int nx = 40;
        const int ny = 28;
        const int nz = 40;

        Vector3 minKpc = BoundsCenterKpc - PhysicalSizeKpc * 0.5f;
        float dx = PhysicalSizeKpc.X / nx;
        float dy = PhysicalSizeKpc.Y / ny;
        float dz = PhysicalSizeKpc.Z / nz;
        double dv = (double)dx * dy * dz;
        double subDv = dv / 27.0;
        float maxStep = MathF.Max(dx, MathF.Max(dy, dz));
        float refineR = MathF.Max(_bulgeRe * 1.4f, 1.5f * maxStep);

        double structuralIntegral = 0.0;
        double peakWeight = EvaluateStructuralDensity(Vector3.Zero, out _, out _, out _, out _);
        for (int ix = 0; ix < nx; ix++)
        {
            float cx = minKpc.X + (ix + 0.5f) * dx;
            bool nearX = MathF.Abs(cx) < refineR;
            for (int iy = 0; iy < ny; iy++)
            {
                float cy = minKpc.Y + (iy + 0.5f) * dy;
                bool nearXY = nearX && MathF.Abs(cy) < refineR;
                for (int iz = 0; iz < nz; iz++)
                {
                    float cz = minKpc.Z + (iz + 0.5f) * dz;
                    if (nearXY && MathF.Abs(cz) < refineR)
                    {
                        for (int sx = -1; sx <= 1; sx++)
                        {
                            float px = cx + sx * (dx / 3.0f);
                            for (int sy = -1; sy <= 1; sy++)
                            {
                                float py = cy + sy * (dy / 3.0f);
                                for (int sz = -1; sz <= 1; sz++)
                                {
                                    float pz = cz + sz * (dz / 3.0f);
                                    double w = EvaluateStructuralDensity(new Vector3(px, py, pz), out _, out _, out _, out _);
                                    if (w > peakWeight) peakWeight = w;
                                    structuralIntegral += w * subDv;
                                }
                            }
                        }
                    }
                    else
                    {
                        double w = EvaluateStructuralDensity(new Vector3(cx, cy, cz), out _, out _, out _, out _);
                        if (w > peakWeight) peakWeight = w;
                        structuralIntegral += w * dv;
                    }
                }
            }
        }

        // Exact analytic truncated 3D Gaussian integral (r <= 3σ factor 0.97071, (2π)^(3/2) = 15.74960995)
        const double gaussCoeff = 0.97071 * 15.74960995;
        double nebulaIntegral = 0.0;
        for (int i = 0; i < _nebulae.Length; i++)
        {
            ref readonly GalacticNebula neb = ref _nebulae[i];
            double amp = neb.Type switch
            {
                GalacticNebulaType.EmissionNebula => 1.1,
                GalacticNebulaType.DarkNebula => 0.85,
                GalacticNebulaType.ReflectionNebula => 0.35,
                _ => 0.0
            };
            if (amp <= 0.0)
                continue;

            double sigma = MathF.Max(neb.VisualRadiusKpc, 0.05f);
            nebulaIntegral += amp * gaussCoeff * sigma * sigma * sigma;

            double wAtNeb = EvaluateStructuralDensity(neb.PositionKpc, out _, out _, out _, out _) + amp;
            if (wAtNeb > peakWeight) peakWeight = wAtNeb;
        }

        return (Math.Max(structuralIntegral + nebulaIntegral, 1e-6), Math.Max(peakWeight, 1e-6));
    }

    private float EvaluateStructuralDensity(
        Vector3 posKpc,
        out float bulgeDen,
        out float diskDen,
        out float barDen,
        out float armFactor)
    {
        float x = posKpc.X;
        float y = posKpc.Y;
        float z = posKpc.Z;
        float rCyl = MathF.Sqrt(x * x + z * z);
        float absY = MathF.Abs(y);

        bulgeDen = 0.0f;
        if (!_isIrregular && _s.BulgeToTotal > 0.001)
        {
            float m = MathF.Sqrt(x * x + (z / _axisQ) * (z / _axisQ) + (y / _axisS) * (y / _axisS) + _bulgeSoftSq);
            float u = m / _bulgeRe;
            float raw = _bulgeAmp * MathF.Pow(u, -_sersicPn) * MathF.Exp(-_sersicBn * MathF.Pow(u, _invSersicN));
            bulgeDen = MathF.Min(raw, _bulgeMaxRaw);
            if (_hasDisk)
            {
                bulgeDen *= 1.0f - SmoothStep(1.8f, 3.2f, u);
            }
        }

        diskDen = 0.0f;
        armFactor = 0.0f;
        if (_hasDisk)
        {
            float trunc = 1.0f - SmoothStep(_truncR - 0.5f * _hR, _truncR + 0.5f * _hR, rCyl);
            float ch = MathF.Cosh(MathF.Min(absY / _z0, 10.0f));
            float sech2 = 1.0f / (ch * ch);
            diskDen = (float)(1.0 - _s.BulgeToTotal) * MathF.Exp(-rCyl / _hR) * sech2 * trunc;
            if (_s.SpiralArmCount > 0)
            {
                float theta = rCyl > 1e-4f ? MathF.Atan2(z, x) : 0.0f;
                float phi = _s.SpiralArmCount * (theta - (float)_s.SpiralPhaseOffsetRad - MathF.Log(MathF.Max(rCyl, _armRefR) / _armRefR) * _cotPitch);
                armFactor = MathF.Pow(0.5f + 0.5f * MathF.Cos(phi), 2.4f) * SmoothStep(0.2f * _hR, 0.9f * _hR, rCyl);
                diskDen *= 0.55f + 1.75f * armFactor;
            }
        }
        else if (_isIrregular)
        {
            float r3D = MathF.Sqrt(x * x + y * y + z * z);
            if (r3D < 2.75f * _irrScale)
            {
                float zOverQ = z / _axisQ;
                float yOverS = y / _axisS;
                float mNorm = MathF.Sqrt((x * x + zOverQ * zOverQ + yOverS * yOverS) / (_irrScale * _irrScale) + _irrCoreU * _irrCoreU);
                float mainEnv = _irrAmp * MathF.Pow(mNorm, -_sersicPn * 0.45f) * MathF.Exp(-_sersicBn * MathF.Pow(mNorm, _invSersicN));

                float dlx = x - _lobeX;
                float dly = y - _lobeY;
                float dlz = z - _lobeZ;
                float dlzOverQ = dlz / _axisQ;
                float dlyOverS = dly / _axisS;
                float lobeR = MathF.Sqrt(dlx * dlx + dlzOverQ * dlzOverQ + dlyOverS * dlyOverS) * _lobeInvScale;
                float lobeEnv = _lobeWeight * MathF.Exp(-1.35f * lobeR);

                float outerTaper = 1.0f - SmoothStep(1.85f * _irrScale, 2.75f * _irrScale, r3D);
                diskDen = (mainEnv + lobeEnv) * outerTaper;
            }
        }

        barDen = 0.0f;
        if (_hasBar)
        {
            float bx = (x * _cosBar - z * _sinBar) / _barA;
            float bz = (x * _sinBar + z * _cosBar) / _barB;
            float by = y / _barC;
            float u2 = bx * bx + by * by + bz * bz;
            if (u2 < 1.0f)
            {
                float om = 1.0f - u2;
                barDen = (float)_s.BarFraction * 1.8f * om * om;
            }
        }

        return bulgeDen + diskDen + barDen;
    }

    /// <summary>
    /// Returns the exact physical stellar mass density in <c>M_sun / kpc³</c> normalized so that
    /// the volume integral over the galaxy bounds equals <c>snapshot.StellarMassSolar</c>.
    /// </summary>
    public double EvaluatePhysicalMassDensitySolarPerKpc3(Vector3 posKpc)
    {
        Vector3 half = PhysicalSizeKpc * 0.5f;
        if (MathF.Abs(posKpc.X - BoundsCenterKpc.X) > half.X ||
            MathF.Abs(posKpc.Y - BoundsCenterKpc.Y) > half.Y ||
            MathF.Abs(posKpc.Z - BoundsCenterKpc.Z) > half.Z)
        {
            return 0.0;
        }

        float stellarDen = EvaluateStructuralDensity(posKpc, out _, out _, out _, out _);
        float sfBoost = 0.0f;
        for (int i = 0; i < _nebulae.Length; i++)
        {
            ref readonly GalacticNebula neb = ref _nebulae[i];
            float amp = neb.Type switch
            {
                GalacticNebulaType.EmissionNebula => 1.1f,
                GalacticNebulaType.DarkNebula => 0.85f,
                GalacticNebulaType.ReflectionNebula => 0.35f,
                _ => 0.0f
            };
            if (amp <= 0.0f)
                continue;

            float influenceR = MathF.Max(neb.VisualRadiusKpc * 3.0f, 0.35f);
            float d = posKpc.DistanceTo(neb.PositionKpc);
            if (d >= influenceR)
                continue;

            float normD = d / MathF.Max(neb.VisualRadiusKpc, 0.05f);
            sfBoost += amp * MathF.Exp(-0.5f * normD * normD);
        }

        return (stellarDen + sfBoost) * MassScaleSolarPerKpc3;
    }

    private GalacticNebula[] GenerateNebulae()
    {
        ulong state = DeterministicHash.Combine(_snapshot.Seed, 0xA9E3C1D7B5F04821UL);
        var list = new List<GalacticNebula>(80);

        double logM = Math.Log10(Math.Max(_snapshot.StellarMassSolar, 1e7));
        double massFactor = Math.Clamp((logM - 8.5) / 3.0, 0.2, 1.4);
        bool isEarlyType = !_isIrregular && !_hasDisk;

        int nEmission = isEarlyType ? 0 : (int)Math.Round(12 + 24 * _sfActivity * massFactor);
        int nDark = isEarlyType ? 2 : (int)Math.Round(10 + 22 * _sfActivity * massFactor);
        int nRefl = isEarlyType ? 0 : (int)Math.Round(6 + 12 * _sfActivity * massFactor);
        int nPn = (int)Math.Round(8 + 12 * massFactor);
        int nSnr = isEarlyType ? 1 : (int)Math.Round(5 + 10 * _sfActivity * massFactor);

        float maxHalf = 0.5f * MathF.Max(PhysicalSizeKpc.X, MathF.Max(PhysicalSizeKpc.Y, PhysicalSizeKpc.Z));
        float minVisR = MathF.Max(maxHalf * 0.022f, 0.14f);

        void AddNebula(GalacticNebulaType type)
        {
            int idx = list.Count;
            ulong nSeed = DeterministicHash.Combine(_snapshot.Seed, (ulong)(0xC1000000UL + (uint)idx));
            Vector3 pos = SampleNebulaPosition(ref state, type);
            double rKpc = Math.Sqrt(pos.X * pos.X + pos.Z * pos.Z);
            double baseFeH = ComputeBaselineFeH(pos, rKpc, _snapshot.AgeGyr * 0.35);

            float physRadius;
            float visualRadius;
            double mass;
            double ageGyr;
            double uField;
            double dustTempK;
            double feH = baseFeH;
            double alpha;
            Color color;

            switch (type)
            {
                case GalacticNebulaType.EmissionNebula:
                    // Strömgren (1939) / Kennicutt & Evans (2012) ionized H II emission nebulae
                    physRadius = (float)(0.06 + 0.22 * NextU01(ref state));
                    visualRadius = MathF.Max(physRadius * 1.45f, minVisR * 1.25f);
                    mass = 1.5e5 * Math.Pow(physRadius / 0.10, 2.0) * (0.6 + 0.8 * NextU01(ref state));
                    ageGyr = 0.002 + 0.018 * NextU01(ref state); // 2–20 Myr
                    uField = 12.0 + 180.0 * NextU01(ref state);
                    feH = Math.Clamp(baseFeH + 0.08 + SampleNormal(ref state) * 0.06, -2.0, 0.55);
                    alpha = 0.06 + 0.10 * NextU01(ref state);
                    dustTempK = ComputeEquilibriumDustTemp(uField, FeHToZ(feH), ageGyr, shielded: false);
                    color = new Color(1.00f, 0.38f, 0.62f, 0.38f);
                    break;

                case GalacticNebulaType.DarkNebula:
                    // Larson (1981) M ∝ R^2 (Σ ≈ 100 M_sun/pc^2); Sanders et al. (1985) dN/dM ∝ M^-1.6
                    double uM = NextU01(ref state);
                    mass = Math.Pow(
                        Math.Pow(1e4, -0.6) + uM * (Math.Pow(5e6, -0.6) - Math.Pow(1e4, -0.6)),
                        -1.0 / 0.6
                    );
                    physRadius = Math.Clamp((float)(Math.Sqrt(mass / (Math.PI * 100.0)) * 0.001) * 1.5f, 0.03f, 0.25f);
                    visualRadius = MathF.Max(physRadius * 1.6f, minVisR * 1.15f);
                    ageGyr = 0.005 + 0.035 * NextU01(ref state);
                    uField = 0.15 + 0.65 * NextU01(ref state); // dust-shielded interior
                    feH = Math.Clamp(baseFeH + 0.04 + SampleNormal(ref state) * 0.06, -2.0, 0.50);
                    alpha = 0.02 + 0.08 * NextU01(ref state);
                    dustTempK = Math.Clamp(ComputeEquilibriumDustTemp(uField, FeHToZ(feH), ageGyr, shielded: true), 9.0, 18.0);
                    color = new Color(0.55f, 0.32f, 0.22f, 0.36f);
                    break;

                case GalacticNebulaType.ReflectionNebula:
                    // Draine (2003) dust-scattered blue reflection nebula
                    physRadius = (float)(0.03 + 0.09 * NextU01(ref state));
                    visualRadius = MathF.Max(physRadius * 1.8f, minVisR * 1.05f);
                    mass = 5e2 + 8e3 * NextU01(ref state);
                    ageGyr = 0.02 + 0.18 * NextU01(ref state);
                    uField = 6.0 + 35.0 * NextU01(ref state);
                    feH = Math.Clamp(baseFeH + 0.02 + SampleNormal(ref state) * 0.08, -2.0, 0.45);
                    alpha = 0.04 + 0.08 * NextU01(ref state);
                    dustTempK = ComputeEquilibriumDustTemp(uField, FeHToZ(feH), ageGyr, shielded: false);
                    color = new Color(0.38f, 0.64f, 1.00f, 0.34f);
                    break;

                case GalacticNebulaType.PlanetaryNebula:
                    // Frew (2008) / Badenes et al. (2015) ionized shell around young white dwarf
                    physRadius = (float)(0.005 + 0.015 * NextU01(ref state));
                    visualRadius = MathF.Max(physRadius * 4.0f, minVisR * 0.80f);
                    mass = 0.15 + 0.45 * NextU01(ref state);
                    ageGyr = 0.00002 + 0.00005 * NextU01(ref state);
                    uField = 8.0 + 30.0 * NextU01(ref state);
                    feH = Math.Clamp(baseFeH + SampleNormal(ref state) * 0.12, -2.0, 0.45);
                    alpha = 0.05 + 0.12 * NextU01(ref state);
                    dustTempK = ComputeEquilibriumDustTemp(uField, FeHToZ(feH), 0.5, shielded: false);
                    color = new Color(0.26f, 0.92f, 0.86f, 0.45f);
                    break;

                default: // SupernovaRemnant: Sedov (1959) / Taylor (1950) / Cioffi et al. (1988)
                    physRadius = (float)(0.02 + 0.06 * NextU01(ref state));
                    visualRadius = MathF.Max(physRadius * 2.4f, minVisR * 1.10f);
                    mass = 15.0 + 350.0 * NextU01(ref state);
                    ageGyr = 0.00001 + 0.00008 * NextU01(ref state); // 10–90 kyr
                    uField = 25.0 + 110.0 * NextU01(ref state);
                    feH = Math.Clamp(baseFeH + 0.24 + 0.18 * NextU01(ref state), -1.5, 0.75); // enriched ejecta!
                    alpha = Math.Clamp(0.35 + 0.25 * NextU01(ref state), 0.20, 0.65); // core-collapse α-rich
                    dustTempK = Math.Clamp(ComputeEquilibriumDustTemp(uField, FeHToZ(feH), 0.001, shielded: false), 35.0, 95.0);
                    color = new Color(1.00f, 0.52f, 0.26f, 0.48f);
                    break;
            }

            double mc = StellarEvolutionModel.ComputeImfTurnoverMass(dustTempK, FeHToZ(feH));
            string name = $"{GetNebulaPrefix(type)} {CelestialNameGenerator.Generate(nSeed)}";

            list.Add(new GalacticNebula(
                Seed: nSeed,
                Index: idx,
                Type: type,
                PositionKpc: pos,
                RadiusKpc: physRadius,
                VisualRadiusKpc: visualRadius,
                MassSolar: mass,
                AgeGyr: ageGyr,
                DustTempK: dustTempK,
                RadiationFieldU: uField,
                MetallicityFeH: feH,
                AlphaOverFe: alpha,
                ImfTurnoverMassSolar: mc,
                Color: color,
                Name: name
            ));
        }

        for (int i = 0; i < nEmission; i++) AddNebula(GalacticNebulaType.EmissionNebula);
        for (int i = 0; i < nDark; i++) AddNebula(GalacticNebulaType.DarkNebula);
        for (int i = 0; i < nRefl; i++) AddNebula(GalacticNebulaType.ReflectionNebula);
        for (int i = 0; i < nPn; i++) AddNebula(GalacticNebulaType.PlanetaryNebula);
        for (int i = 0; i < nSnr; i++) AddNebula(GalacticNebulaType.SupernovaRemnant);

        return [.. list];
    }

    private Vector3 SampleNebulaPosition(ref ulong state, GalacticNebulaType type)
    {
        if (_hasDisk)
        {
            float r = (float)(_hR * (0.25 + 3.0 * Math.Pow(NextU01(ref state), 0.72)));
            r = MathF.Min(r, _truncR * 0.98f);
            float theta;
            if (_s.SpiralArmCount > 0 && type != GalacticNebulaType.PlanetaryNebula)
            {
                int arm = (int)(NextU01(ref state) * _s.SpiralArmCount) % _s.SpiralArmCount;
                float baseAngle = (float)_s.SpiralPhaseOffsetRad
                    + arm * (MathF.Tau / _s.SpiralArmCount)
                    + MathF.Log(MathF.Max(r, _armRefR) / _armRefR) * _cotPitch;
                float spread = type == GalacticNebulaType.EmissionNebula ? 0.18f : 0.34f;
                theta = baseAngle + (float)SampleNormal(ref state) * spread;
            }
            else
            {
                theta = (float)(NextU01(ref state) * Math.Tau);
            }

            float vScale = type == GalacticNebulaType.PlanetaryNebula ? _z0 * 2.1f : _z0 * 0.55f;
            float y = (float)(SampleNormal(ref state) * vScale);
            return new Vector3(r * MathF.Cos(theta), y, r * MathF.Sin(theta));
        }

        // Irregular or early-type triaxial body
        double rr = _bulgeRe * (0.2 + 2.2 * Math.Pow(NextU01(ref state), 0.7));
        double ct = 2.0 * NextU01(ref state) - 1.0;
        double st = Math.Sqrt(Math.Max(0.0, 1.0 - ct * ct));
        double p = 2.0 * Math.PI * NextU01(ref state);
        return new Vector3(
            (float)(rr * st * Math.Cos(p)),
            (float)(rr * ct * _axisS),
            (float)(rr * st * Math.Sin(p) * _axisQ)
        );
    }

    /// <summary>
    /// Evaluates local galactic stellar/dust density, chemical enrichment ([Fe/H], [α/Fe]),
    /// interstellar radiation field <c>U</c>, equilibrium dust temperature <c>T_dust</c>,
    /// and nearest host physical nebula at <paramref name="posKpc"/>.
    /// </summary>
    public LocalIsmSample EvaluateLocalIsm(Vector3 posKpc)
    {
        float x = posKpc.X;
        float y = posKpc.Y;
        float z = posKpc.Z;
        float rCyl = MathF.Sqrt(x * x + z * z);
        float absY = MathF.Abs(y);

        // Background structural density (matching GalaxyVolumeGenerator exactly)
        float stellarDen = EvaluateStructuralDensity(posKpc, out float bulgeDen, out _, out _, out float armFactor);
        float dustDen = (float)_s.DustOpticalDepth * (_hasDisk
            ? MathF.Exp(-rCyl / MathF.Max((float)_s.DustScaleLengthKpc, 0.1f)) * MathF.Exp(-absY / MathF.Max((float)_s.DustScaleHeightKpc, 0.04f))
            : MathF.Exp(-MathF.Sqrt(x * x + y * y + z * z) / MathF.Max(_bulgeRe, 0.25f)));

        // Nearby nebula influences: chemical enrichment, radiative heating, dust shielding, & SF boost
        double uIsrf = 0.25 + 4.5 * Math.Min(stellarDen, 3.0) * (0.4 + 0.8 * _sfActivity) + 3.0 * armFactor;
        double enrichDeltaFeH = 0.0;
        double enrichDeltaAlpha = 0.0;
        float sfBoost = 0.0f;
        bool insideShieldedDust = false;
        int nearestIdx = -1;
        float nearestDist = float.PositiveInfinity;

        for (int i = 0; i < _nebulae.Length; i++)
        {
            ref readonly GalacticNebula neb = ref _nebulae[i];
            float d = posKpc.DistanceTo(neb.PositionKpc);
            if (d < nearestDist && d <= neb.VisualRadiusKpc * 2.2f)
            {
                nearestDist = d;
                nearestIdx = i;
            }

            float influenceR = MathF.Max(neb.VisualRadiusKpc * 3.0f, 0.35f);
            if (d >= influenceR)
                continue;

            float normD = d / MathF.Max(neb.VisualRadiusKpc, 0.05f);
            float gauss = MathF.Exp(-0.5f * normD * normD);

            switch (neb.Type)
            {
                case GalacticNebulaType.EmissionNebula:
                    uIsrf += neb.RadiationFieldU * 0.65 * gauss;
                    enrichDeltaFeH += 0.10 * gauss;
                    enrichDeltaAlpha += 0.08 * gauss;
                    sfBoost += 1.1f * gauss;
                    break;
                case GalacticNebulaType.SupernovaRemnant:
                    uIsrf += neb.RadiationFieldU * 0.50 * gauss;
                    // Core-collapse SN turbulent mixing (Krumholz & Ting 2018; Nomoto et al. 2013)
                    enrichDeltaFeH += 0.22 * gauss;
                    enrichDeltaAlpha += 0.24 * gauss;
                    break;
                case GalacticNebulaType.DarkNebula:
                    if (normD < 1.35f) insideShieldedDust = true;
                    sfBoost += 0.85f * gauss;
                    break;
                case GalacticNebulaType.ReflectionNebula:
                    uIsrf += neb.RadiationFieldU * 0.25 * gauss;
                    sfBoost += 0.35f * gauss;
                    break;
            }
        }

        // Characteristic stellar birth age from local galactic population
        double thickFrac = _hasDisk ? SmoothStep(0.55f * _z0, 2.2f * _z0, absY) : 0.0;
        double bulgeFrac = stellarDen > 1e-4f ? Math.Clamp(bulgeDen / stellarDen, 0.0, 1.0) : 0.0;
        double meanAge = _hasDisk
            ? Lerp(_snapshot.AgeGyr * (0.65 + 0.65 * thickFrac - 0.35 * armFactor), Math.Min(_snapshot.AgeGyr + 3.0, _universeAgeGyr - 0.5), bulgeFrac)
            : _snapshot.AgeGyr;
        meanAge = Math.Clamp(meanAge, 0.05, Math.Max(0.5, _universeAgeGyr - 0.4));

        // Two-process chemical enrichment (Matteucci & François 1989; Weinberg et al. 2017; Bensby et al. 2014)
        double baseFeH = ComputeBaselineFeH(posKpc, rCyl, meanAge);
        double feH = Math.Clamp(baseFeH + enrichDeltaFeH, -2.50, 0.60);
        double zVal = FeHToZ(feH);
        double alpha = ComputeAlphaOverFe(meanAge, thickFrac, enrichDeltaAlpha);
        double dustTempK = ComputeEquilibriumDustTemp(uIsrf, zVal, meanAge, insideShieldedDust);

        return new LocalIsmSample(
            StellarDensity: stellarDen,
            StellarMassDensitySolarPerKpc3: (stellarDen + sfBoost) * MassScaleSolarPerKpc3,
            DustDensity: dustDen,
            RadiationFieldU: uIsrf,
            DustTempK: dustTempK,
            MetallicityFeH: feH,
            MetallicityZ: zVal,
            AlphaOverFe: alpha,
            MeanBirthAgeGyr: meanAge,
            StarFormationWeight: stellarDen + sfBoost,
            NearestNebulaIndex: nearestIdx,
            NearestNebulaDistanceKpc: nearestDist,
            ArmFactor: armFactor,
            BulgeFraction: (float)bulgeFrac,
            ThickDiskFraction: (float)thickFrac
        );
    }

    private double ComputeBaselineFeH(Vector3 posKpc, double rCylKpc, double ageGyr)
    {
        // Radial metallicity gradient (~ -0.05 dex/kpc in disks, steeper in early-type cores)
        double gradPerKpc = _hasDisk ? -0.048 : -0.075 / Math.Max(_bulgeRe * 0.4, 0.5);
        double rRef = _hasDisk ? _hR * 1.4 : _bulgeRe * 0.8;
        double radTerm = Math.Clamp((rCylKpc - rRef) * gradPerKpc, -0.85, 0.45);

        // Age-metallicity enrichment buildup: ISM enriches monotonically with cosmic time
        double tCosmic = Math.Clamp(_universeAgeGyr - ageGyr, 0.2, _universeAgeGyr);
        double ageTerm = 0.45 * Math.Log10(tCosmic / Math.Max(_universeAgeGyr * 0.5, 1.0));

        // Vertical thin/thick disk offset (Yoachim & Dalcanton 2006; Bensby et al. 2014)
        double vertTerm = _hasDisk ? -0.18 * SmoothStep(0.55f * _z0, 2.2f * _z0, MathF.Abs(posKpc.Y)) : 0.0;

        return Math.Clamp(_snapshot.MetallicityFeH + radTerm + ageTerm + vertTerm, -2.50, 0.55);
    }

    private double ComputeAlphaOverFe(double ageGyr, double thickFrac, double enrichDeltaAlpha)
    {
        // Type Ia delay (τ_Ia ≈ 1 Gyr): older stars formed before SN Ia enrichment are α-enhanced
        double tCosmic = Math.Clamp(_universeAgeGyr - ageGyr, 0.15, _universeAgeGyr);
        double snIaFrac = 1.0 - Math.Exp(-tCosmic / TypeIaDelayGyr);
        double baseAlpha = 0.36 * (1.0 - snIaFrac) + 0.04 * snIaFrac + 0.12 * thickFrac;
        return Math.Clamp(baseAlpha + enrichDeltaAlpha, -0.10, 0.65);
    }

    /// <summary>
    /// Equilibrium dust temperature <c>T_dust</c> from ISRF scaling <c>U</c> (β = 2 modified blackbody,
    /// Draine 2003; Draine &amp; Li 2007), metallicity opacity coupling, and CMB floor (Fixsen 2009).
    /// </summary>
    public double ComputeEquilibriumDustTemp(double uIsrf, double metallicityZ, double ageGyr, bool shielded)
    {
        double safeU = Math.Max(uIsrf, 0.05);
        double zRatio = Math.Clamp(metallicityZ / StellarEvolutionModel.SolarMetallicityZ, 0.01, 3.0);
        double shieldFactor = shielded ? 0.68 : 1.0;
        double tEq = 18.0 * shieldFactor * Math.Pow(safeU, 1.0 / 6.0) * Math.Pow(zRatio, -0.08);

        // Cosmic microwave background temperature floor T_CMB(z) = 2.725 * (1 + z_birth)
        double tCosmic = Math.Clamp(_universeAgeGyr - ageGyr, 0.3, _universeAgeGyr);
        double zBirth = Math.Clamp(Math.Pow(_universeAgeGyr / tCosmic, 2.0 / 3.0) - 1.0, 0.0, 12.0);
        double tCmb = CmbTempNowK * (1.0 + zBirth);

        return Math.Clamp(Math.Max(tEq, tCmb), 8.0, 120.0);
    }

    public static double FeHToZ(double feH) =>
        Math.Clamp(StellarEvolutionModel.SolarMetallicityZ * Math.Pow(10.0, feH), 1e-4, 0.06);

    public static string GetNebulaTypeDisplayName(GalacticNebulaType type) => type switch
    {
        GalacticNebulaType.EmissionNebula => "Emission Nebula",
        GalacticNebulaType.DarkNebula => "Dark Nebula",
        GalacticNebulaType.ReflectionNebula => "Reflection Nebula",
        GalacticNebulaType.PlanetaryNebula => "Planetary Nebula",
        GalacticNebulaType.SupernovaRemnant => "Supernova Remnant",
        _ => type.ToString()
    };

    private static string GetNebulaPrefix(GalacticNebulaType type) => type switch
    {
        GalacticNebulaType.EmissionNebula => "EN",
        GalacticNebulaType.DarkNebula => "DN",
        GalacticNebulaType.ReflectionNebula => "RN",
        GalacticNebulaType.PlanetaryNebula => "PN",
        GalacticNebulaType.SupernovaRemnant => "SNR",
        _ => "NEB"
    };

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Math.Clamp((x - e0) / MathF.Max(e1 - e0, 1e-6f), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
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
