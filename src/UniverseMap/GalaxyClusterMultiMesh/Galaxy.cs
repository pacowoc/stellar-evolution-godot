using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// Scientifically grounded 3D structural decomposition parameters for a galaxy,
/// derived from Prugniel &amp; Simien (1997) / Lima Neto et al. (1999), Freeman (1970) /
/// van der Kruit &amp; Searle (1981) / Kregel et al. (2002), Padilla &amp; Strauss (2008),
/// Lin &amp; Shu (1964) / Seigar et al. (2008), Ferrers (1877) / Erwin (2018),
/// Xilouris et al. (1999), and Elmegreen et al. (2007).
/// </summary>
public readonly record struct GalaxyStructureParameters(
    double BulgeToTotal,
    double SersicIndex,
    double SersicBn,
    double SersicPn,
    double BulgeEffectiveRadiusKpc,
    double DiskScaleLengthKpc,
    double DiskScaleHeightKpc,
    double DiskTruncationRadiusKpc,
    double AxisRatioQ,
    double AxisRatioS,
    int SpiralArmCount,
    double SpiralPitchAngleDeg,
    double SpiralArmAmplitude,
    double SpiralPhaseOffsetRad,
    bool HasBar,
    double BarFraction,
    double BarHalfLengthKpc,
    double BarAngleRad,
    double DustScaleLengthKpc,
    double DustScaleHeightKpc,
    double DustOpticalDepth,
    double Clumpiness,
    Color BulgeColor,
    Color DiskColor,
    double VolumeHalfExtentKpc
);

/// <summary>
/// Represents an individual member galaxy inside a <see cref="GalaxyCluster"/>.
/// Positions and astrophysical properties are generated deterministically from the
/// mother cluster's properties using NFW, Schechter, morphology-density, Gallazzi,
/// van der Wel, and Ballesteros scaling relations.
/// </summary>
[GlobalClass]
public partial class Galaxy : RefCounted
{
    public const int DefaultMaxGalaxiesPerCluster = 400;
    public const int MaxGalaxiesPerCluster = DefaultMaxGalaxiesPerCluster;

    private string? _cachedName;

    public GalaxyCluster MotherCluster { get; init; } = null!;
    public int IndexInCluster { get; init; }
    public ulong Seed { get; init; }
    public Vector3 LocalOffsetWorldUnits { get; init; }
    public float NormalizedClusterRadius { get; init; }

    public double StellarMassSolar { get; init; }
    public double AgeGyr { get; init; }
    public double MetallicityFeH { get; init; }
    public double MetallicitySolar { get; init; }
    public double EffectiveRadiusKpc { get; init; }
    public double StarFormationRate { get; init; }
    public double PeculiarSpeedKmS { get; init; }
    public double ColorIndexBV { get; init; }
    public double EffectiveTemperatureK { get; init; }
    public Color AverageColor { get; init; }
    public string Morphology { get; init; } = "Spiral (S)";
    public float VisualDotScale { get; init; } = 1.0f;
    public GalaxyStructureParameters Structure { get; init; }

    public bool IsBcg => IndexInCluster == 0;

    public string Name => _cachedName ??= CelestialNameGenerator.Generate(Seed);

    public Vector3 GetWorldPosition(float chunkSize = 1.0f) =>
        MotherCluster.GetWorldPosition(chunkSize) + LocalOffsetWorldUnits;

    public override string ToString() =>
        $"{Name} ({Morphology}, M*={AstronomicalUnits.FormatSolarMass(StellarMassSolar, 2)}, Age={AgeGyr:F2} Gyr, Cluster={MotherCluster.Name})";

    /// <summary>
    /// Deterministically generates the internal galaxy population for a cluster using the
    /// provided <paramref name="context"/> (or the cluster's own <see cref="GalaxyCluster.Context"/>).
    /// Index 0 is always the Brightest Cluster Galaxy (BCG); indices 1..N-1 are satellites.
    /// </summary>
    public static List<Galaxy> GenerateForCluster(GalaxyCluster cluster, GenerationContext? context = null)
    {
        GenerationContext ctx = context ?? cluster.Context;
        double safeRegionSize = ctx.GetSafeRegionSize();
        GalaxyClusterProperties props = cluster.GetProperties(ctx);

        int minGalaxies = ctx.GetSafeMinGalaxiesPerCluster();
        int maxGalaxies = ctx.GetSafeMaxGalaxiesPerCluster();
        int count = Math.Clamp(props.EstimatedGalaxyCount, minGalaxies, maxGalaxies);
        var galaxies = new List<Galaxy>(count);

        double universeAgeGyr = ctx.GetSafeUniverseAgeGyr();
        double ageScale = universeAgeGyr / 13.0;
        double maxGalaxyAge = Math.Max(0.5, universeAgeGyr - 0.5);

        double logMassMin = ctx.GalaxyLogMassMin;
        double logMassMax = Math.Max(logMassMin + 0.1, ctx.GalaxyLogMassMax);
        double logMStar = Math.Log10(Math.Max(ctx.SchechterMStarSolar, 1e6));
        double schechterAlpha = ctx.SchechterAlpha;
        double schechterXMin = Math.Pow(10.0, logMassMin - logMStar);
        double schechterXMax = Math.Pow(10.0, logMassMax - logMStar);
        double schechterPMax;
        if (schechterAlpha + 1.0 <= 0.0)
        {
            schechterPMax = Math.Pow(schechterXMin, schechterAlpha + 1.0) * Math.Exp(-schechterXMin);
        }
        else
        {
            double xPeak = Math.Clamp(schechterAlpha + 1.0, schechterXMin, schechterXMax);
            schechterPMax = Math.Pow(xPeak, schechterAlpha + 1.0) * Math.Exp(-xPeak);
        }
        schechterPMax = Math.Max(schechterPMax, 1e-12);

        double logM14 = Math.Log10(Math.Max(props.MassSolar, 1e10) / 1e14);
        double concentration = Math.Clamp(
            4.5 * Math.Pow(Math.Max(props.MassSolar, 1e10) / 1e14, -0.10)
                * Math.Pow(Math.Max(props.AgeGyr, 0.5) / 6.0, 0.25)
                * Math.Max(ctx.NfwConcentrationScale, 0.1),
            1.5,
            15.0
        );
        double nfwNorm = Math.Log(1.0 + concentration) - concentration / (1.0 + concentration);

        float worldRadius = (float)(cluster.Radius / safeRegionSize);
        float elongation = Mathf.Max(1.0f, cluster.Elongation);
        Quaternion orientation = cluster.Orientation;

        bool isRelaxed = props.DynamicalState == "RELAXED";
        bool isMerging = props.DynamicalState == "MERGING";

        for (int i = 0; i < count; i++)
        {
            ulong seed = DeterministicHash.Combine(cluster.Seed, (ulong)i);
            ulong state = seed;

            float rNorm;
            double stellarMass;
            string morphology;
            double ageGyr;
            bool isLateType;
            double peculiarSpeed;

            if (i == 0)
            {
                // Brightest Cluster Galaxy (BCG) near the bottom of the potential well
                float maxBcgR = isMerging ? 0.12f : (isRelaxed ? 0.04f : 0.07f);
                rNorm = (float)(NextU01(ref state) * maxBcgR);

                double massScatter = Math.Clamp(SampleNormal(ref state) * 0.12, -0.30, 0.30);
                stellarMass = 4.5e11 * Math.Pow(Math.Max(props.MassSolar, 1e10) / 1e14, 0.42)
                              * Math.Pow(10.0, massScatter)
                              * Math.Max(ctx.BcgMassScale, 0.01);
                morphology = "BCG (cD)";
                isLateType = false;

                ageGyr = Math.Clamp(
                    (11.3 + 0.3 * logM14 + SampleNormal(ref state) * 0.6) * ageScale,
                    Math.Min(9.6 * ageScale, maxGalaxyAge),
                    maxGalaxyAge
                );
                peculiarSpeed = props.VelocityDispersionKmS * (0.08 + 0.14 * NextU01(ref state));
            }
            else
            {
                // Satellite radial distance from NFW profile inverse CDF
                rNorm = (float)SampleNfwRadius(NextU01(ref state), concentration, nfwNorm);

                // Satellite stellar mass from Schechter function
                stellarMass = SampleSchechterMass(ref state, logMassMin, logMassMax, logMStar, schechterAlpha, schechterPMax);
                double logM = Math.Log10(stellarMass);

                // Dressler (1980) morphology-density + mass-quenching relation
                double pEarly = Math.Clamp(
                    0.84 - 0.56 * rNorm + 0.14 * (logM - 10.0) + (props.AgeGyr - 6.0) * 0.02 + ctx.EarlyTypeFractionBias,
                    0.05,
                    0.98
                );

                if (NextU01(ref state) < pEarly)
                {
                    double pE = Math.Clamp(0.58 - 0.30 * rNorm + 0.12 * (logM - 10.0), 0.25, 0.85);
                    morphology = NextU01(ref state) < pE ? "Elliptical (E)" : "Lenticular (S0)";
                    isLateType = false;
                }
                else
                {
                    morphology = (stellarMass < 1.5e9 && rNorm > 0.45f) ? "Irregular (Irr)" : "Spiral (S)";
                    isLateType = true;
                }

                // Luminosity-weighted stellar population age (mass downsizing + radial quenching gradient)
                double nAge = SampleNormal(ref state);
                ageGyr = morphology switch
                {
                    "Elliptical (E)" => Math.Clamp((10.2 - 1.2 * rNorm + 0.6 * (logM - 10.2) + nAge * 0.9) * ageScale, Math.Min(6.5 * ageScale, maxGalaxyAge), Math.Min(12.4 * ageScale, maxGalaxyAge)),
                    "Lenticular (S0)" => Math.Clamp((8.2 - 1.4 * rNorm + 0.5 * (logM - 10.0) + nAge * 1.0) * ageScale, Math.Min(4.5 * ageScale, maxGalaxyAge), Math.Min(11.2 * ageScale, maxGalaxyAge)),
                    "Spiral (S)" => Math.Clamp((4.4 - 1.8 * rNorm + 0.5 * (logM - 9.8) + nAge * 0.9) * ageScale, Math.Min(1.2 * ageScale, maxGalaxyAge), Math.Min(7.0 * ageScale, maxGalaxyAge)),
                    _ => Math.Clamp((2.0 - 0.6 * rNorm + nAge * 0.6) * ageScale, Math.Min(0.5 * ageScale, maxGalaxyAge), Math.Min(4.0 * ageScale, maxGalaxyAge))
                };

                // Maxwell-like satellite peculiar speed scaled to cluster velocity dispersion
                double vNorm = Math.Abs(SampleNormal(ref state) * 0.42 + 1.0);
                peculiarSpeed = Math.Max(40.0, props.VelocityDispersionKmS * Math.Clamp(vNorm, 0.35, 2.2));
            }

            // Direction uniformly distributed on unit sphere, mapped into the oriented ellipsoid
            Vector3 unitDir = SampleUnitSphere(ref state);
            float rLocal = rNorm * worldRadius;
            Vector3 ellipsoidLocal = new(
                unitDir.X * rLocal,
                unitDir.Y * rLocal,
                unitDir.Z * rLocal * elongation
            );
            Vector3 offsetWorld = orientation * ellipsoidLocal;

            // Gallazzi et al. (2005) stellar mass-metallicity relation with cluster ICM offset
            double logMass = Math.Log10(Math.Max(stellarMass, 1e7));
            double metScatter = Math.Clamp(SampleNormal(ref state) * 0.12, -0.35, 0.35);
            double feH = Math.Clamp(
                -0.08 + 0.42 * Math.Tanh((logMass - 10.0) / 1.1) + 0.25 * (props.MetallicityFeH + 0.40) + metScatter + ctx.GalaxyMetallicityOffsetDex,
                -1.40,
                0.35
            );
            double metallicitySolar = Math.Pow(10.0, feH);

            // van der Wel et al. (2014) mass-size relation (effective radius R_eff in kpc)
            double sizeScatter = Math.Clamp(SampleNormal(ref state) * 0.12, -0.32, 0.32);
            double massRatio5e10 = Math.Max(stellarMass, 1e7) / 5e10;
            double effectiveRadiusKpc = isLateType
                ? Math.Clamp(5.2 * Math.Pow(massRatio5e10, 0.22) * Math.Pow(10.0, sizeScatter), 0.6, 22.0)
                : Math.Clamp(2.6 * Math.Pow(massRatio5e10, 0.75) * Math.Pow(10.0, sizeScatter), 0.4, 45.0);

            // Star formation rate (M_sun / yr)
            double sfr;
            if (isLateType)
            {
                double sfrScatter = Math.Clamp(SampleNormal(ref state) * 0.20, -0.50, 0.50);
                sfr = 1.8 * Math.Pow(stellarMass / 3e10, 0.75) * Math.Pow(4.0 / Math.Max(ageGyr, 0.8), 1.2)
                      * Math.Pow(10.0, sfrScatter);
                sfr = Math.Clamp(sfr, 0.05, 120.0);
            }
            else if (i == 0)
            {
                sfr = 0.001 + 0.049 * NextU01(ref state);
            }
            else
            {
                sfr = 0.002 + 0.078 * NextU01(ref state);
            }

            // Average visual color from luminosity-weighted stellar age (B-V -> Ballesteros Teff -> sRGB)
            (double bv, double teff, Color avgColor) = EstimateColorFromAge(ageGyr, feH, isLateType, ctx.GalaxyColorSaturation);

            // Deterministic 3D internal structure decomposition from published scaling relations
            GalaxyStructureParameters structure = ComputeStructureParameters(
                seed,
                morphology,
                stellarMass,
                ageGyr,
                feH,
                effectiveRadiusKpc,
                isLateType,
                ctx.GalaxyColorSaturation
            );

            float dotScale = Mathf.Clamp(0.70f + (float)((logMass - 8.5) * 0.35), 0.70f, 2.0f);

            galaxies.Add(new Galaxy
            {
                MotherCluster = cluster,
                IndexInCluster = i,
                Seed = seed,
                LocalOffsetWorldUnits = offsetWorld,
                NormalizedClusterRadius = rNorm,
                StellarMassSolar = stellarMass,
                AgeGyr = ageGyr,
                MetallicityFeH = feH,
                MetallicitySolar = metallicitySolar,
                EffectiveRadiusKpc = effectiveRadiusKpc,
                StarFormationRate = sfr,
                PeculiarSpeedKmS = peculiarSpeed,
                ColorIndexBV = bv,
                EffectiveTemperatureK = teff,
                AverageColor = avgColor,
                Morphology = morphology,
                VisualDotScale = dotScale,
                Structure = structure
            });
        }

        return galaxies;
    }

    /// <summary>
    /// Creates a representative spiral galaxy used as a standalone fallback when
    /// <c>res://src/GalaxyView/galaxy_view.tscn</c> is opened directly in the editor.
    /// </summary>
    public static Galaxy CreateSampleSpiralGalaxy()
    {
        var cluster = new GalaxyCluster(
            Vector3.Zero,
            1.4f,
            Quaternion.Identity,
            1.25f,
            Vector3I.Zero,
            Vector3I.Zero,
            GenerationContext.Default
        );

        const ulong seed = 0x51A7F00D1234ABCDUL;
        const string morphology = "Spiral (S)";
        const double stellarMass = 5.8e10;
        const double ageGyr = 4.6;
        const double feH = -0.02;
        const double effRadiusKpc = 5.6;
        (double bv, double teff, Color avgColor) = EstimateColorFromAge(ageGyr, feH, isLateType: true, 1.45);
        GalaxyStructureParameters structure = ComputeStructureParameters(
            seed,
            morphology,
            stellarMass,
            ageGyr,
            feH,
            effRadiusKpc,
            isLateType: true,
            1.45
        );

        return new Galaxy
        {
            MotherCluster = cluster,
            IndexInCluster = 0,
            Seed = seed,
            LocalOffsetWorldUnits = Vector3.Zero,
            NormalizedClusterRadius = 0.0f,
            StellarMassSolar = stellarMass,
            AgeGyr = ageGyr,
            MetallicityFeH = feH,
            MetallicitySolar = Math.Pow(10.0, feH),
            EffectiveRadiusKpc = effRadiusKpc,
            StarFormationRate = 2.4,
            PeculiarSpeedKmS = 410.0,
            ColorIndexBV = bv,
            EffectiveTemperatureK = teff,
            AverageColor = avgColor,
            Morphology = morphology,
            VisualDotScale = 1.45f,
            Structure = structure
        };
    }

    private static GalaxyStructureParameters ComputeStructureParameters(
        ulong galaxySeed,
        string morphology,
        double stellarMassSolar,
        double ageGyr,
        double feH,
        double effectiveRadiusKpc,
        bool isLateType,
        double saturation)
    {
        ulong state = DeterministicHash.Combine(galaxySeed, 0x7A3F9C12E5B84D01UL);
        double logM = Math.Log10(Math.Max(stellarMassSolar, 1e7));
        double safeRe = Math.Max(effectiveRadiusKpc, 0.35);

        double bToT;
        double sersicN;
        double bulgeReKpc;
        double diskScaleLengthKpc;
        double diskScaleHeightKpc;
        double diskTruncKpc;
        double axisQ;
        double axisS;
        int armCount = 0;
        double pitchDeg = 0.0;
        double armAmp = 0.0;
        double armPhase = NextU01(ref state) * 2.0 * Math.PI;
        bool hasBar = false;
        double barFraction = 0.0;
        double barHalfLengthKpc = 0.0;
        double barAngleRad = NextU01(ref state) * Math.PI;
        double dustScaleLengthKpc = 0.0;
        double dustScaleHeightKpc = 0.0;
        double dustTau = 0.0;
        double clumpiness;
        double bulgeAge;
        double diskAge;
        double volumeHalfExtentKpc;

        // Kregel, van der Kruit & de Grijs (2002): disk flattening h_R / z_0 = 7.3 +/- 2.2
        double hrOverZ0 = Math.Clamp(7.3 + SampleNormal(ref state) * 1.4, 4.2, 11.5);

        switch (morphology)
        {
            case "BCG (cD)":
                bToT = 1.0;
                // Massive cD galaxies have high Sersic indices n ~ 4.5 - 7.5
                sersicN = Math.Clamp(5.2 + 0.65 * (logM - 11.3) + SampleNormal(ref state) * 0.55, 3.8, 7.8);
                bulgeReKpc = safeRe;
                diskScaleLengthKpc = 0.0;
                diskScaleHeightKpc = 0.0;
                diskTruncKpc = 0.0;
                // Padilla & Strauss (2008) triaxial early-type axis ratios
                axisQ = Math.Clamp(0.84 + SampleNormal(ref state) * 0.07, 0.62, 0.98);
                axisS = Math.Clamp(0.64 + SampleNormal(ref state) * 0.08, 0.42, 0.86);
                clumpiness = 0.05;
                bulgeAge = ageGyr;
                diskAge = ageGyr;
                volumeHalfExtentKpc = Math.Clamp(safeRe * 4.2, 0.5, 200.0);
                break;

            case "Elliptical (E)":
                bToT = 1.0;
                sersicN = Math.Clamp(3.6 + 0.55 * (logM - 10.5) + SampleNormal(ref state) * 0.6, 2.2, 6.2);
                bulgeReKpc = safeRe;
                diskScaleLengthKpc = 0.0;
                diskScaleHeightKpc = 0.0;
                diskTruncKpc = 0.0;
                axisQ = Math.Clamp(0.82 + SampleNormal(ref state) * 0.09, 0.55, 0.98);
                axisS = Math.Clamp(0.60 + SampleNormal(ref state) * 0.10, 0.36, 0.85);
                dustScaleLengthKpc = safeRe * 0.35;
                dustScaleHeightKpc = safeRe * 0.06;
                dustTau = NextU01(ref state) < 0.25 ? 0.12 + 0.15 * NextU01(ref state) : 0.0;
                clumpiness = 0.06;
                bulgeAge = ageGyr;
                diskAge = ageGyr;
                volumeHalfExtentKpc = Math.Clamp(safeRe * 4.0, 0.5, 160.0);
                break;

            case "Lenticular (S0)":
                bToT = Math.Clamp(0.50 + 0.10 * (logM - 10.2) + SampleNormal(ref state) * 0.10, 0.30, 0.78);
                sersicN = Math.Clamp(2.6 + 0.45 * (logM - 10.2) + SampleNormal(ref state) * 0.45, 1.5, 4.5);
                diskScaleLengthKpc = safeRe / 1.67835 * Math.Clamp(1.05 + 0.12 * (1.0 - bToT), 0.95, 1.35);
                diskScaleHeightKpc = diskScaleLengthKpc / Math.Clamp(hrOverZ0 * 0.9, 3.8, 10.0);
                diskTruncKpc = diskScaleLengthKpc * 4.0;
                double maxBulgeReS0 = Math.Max(0.15, safeRe * 0.85);
                bulgeReKpc = Math.Clamp(safeRe * (0.28 + 0.28 * bToT), Math.Min(0.25, maxBulgeReS0), maxBulgeReS0);
                axisQ = Math.Clamp(0.90 + SampleNormal(ref state) * 0.05, 0.74, 1.0);
                axisS = Math.Clamp(0.68 + SampleNormal(ref state) * 0.07, 0.48, 0.86);
                // Erwin (2018) bar fraction peaks around log M* ~ 9.7 - 10.5
                double pBarS0 = Math.Clamp(0.52 - 0.16 * Math.Abs(logM - 10.0), 0.15, 0.65);
                hasBar = NextU01(ref state) < pBarS0;
                if (hasBar)
                {
                    barFraction = Math.Clamp(0.14 + 0.10 * NextU01(ref state), 0.10, 0.28);
                    barHalfLengthKpc = diskScaleLengthKpc * Math.Clamp(1.05 + SampleNormal(ref state) * 0.20, 0.70, 1.55);
                }
                // Xilouris et al. (1999) dust scale ratios (modest dust in S0)
                dustScaleLengthKpc = diskScaleLengthKpc * 1.4;
                dustScaleHeightKpc = diskScaleHeightKpc * 0.5;
                dustTau = 0.22 + 0.22 * NextU01(ref state);
                clumpiness = 0.10;
                bulgeAge = Math.Clamp(ageGyr + 1.2, 2.0, 12.6);
                diskAge = Math.Clamp(ageGyr - 0.6, 1.5, 11.5);
                volumeHalfExtentKpc = Math.Clamp(diskScaleLengthKpc * 4.6, 0.5, 120.0);
                break;

            case "Spiral (S)":
                bToT = Math.Clamp(0.18 + 0.10 * (logM - 10.0) + SampleNormal(ref state) * 0.08, 0.04, 0.46);
                sersicN = Math.Clamp(1.75 + 0.55 * bToT * 2.5 + SampleNormal(ref state) * 0.35, 1.0, 3.6);
                // Freeman (1970): R_e = 1.67835 * h_R for pure exponential disk
                diskScaleLengthKpc = safeRe / 1.67835 * Math.Clamp(1.0 + 0.18 * bToT, 1.0, 1.25);
                diskScaleHeightKpc = diskScaleLengthKpc / hrOverZ0;
                diskTruncKpc = diskScaleLengthKpc * Math.Clamp(4.1 + SampleNormal(ref state) * 0.35, 3.2, 4.8);
                double maxBulgeReS = Math.Max(0.12, diskScaleLengthKpc * 0.85);
                bulgeReKpc = Math.Clamp(diskScaleLengthKpc * (0.20 + 0.42 * bToT), Math.Min(0.20, maxBulgeReS), maxBulgeReS);
                axisQ = 0.96;
                axisS = Math.Clamp(0.65 + SampleNormal(ref state) * 0.08, 0.46, 0.86);
                // Lin & Shu (1964) / Seigar et al. (2008): tighter pitch angle for higher B/T
                double uArm = NextU01(ref state);
                armCount = uArm < 0.62 ? 2 : (uArm < 0.88 ? 3 : 4);
                pitchDeg = Math.Clamp(29.0 - 38.0 * bToT + SampleNormal(ref state) * 3.5, 8.0, 34.0);
                armAmp = Math.Clamp(0.55 + 0.35 * (1.0 - bToT) + SampleNormal(ref state) * 0.08, 0.35, 0.95);
                // Erwin (2018): bar fraction peaks ~0.70 near log M* = 9.7
                double pBarS = Math.Clamp(0.68 - 0.22 * Math.Abs(logM - 9.85), 0.18, 0.72);
                hasBar = NextU01(ref state) < pBarS;
                if (hasBar)
                {
                    barFraction = Math.Clamp(0.12 + 0.14 * NextU01(ref state), 0.08, 0.30);
                    barHalfLengthKpc = diskScaleLengthKpc * Math.Clamp(1.10 + SampleNormal(ref state) * 0.22, 0.70, 1.65);
                }
                // Xilouris et al. (1999): h_R,dust = 1.4 h_R, z_0,dust = 0.5 z_0
                dustScaleLengthKpc = diskScaleLengthKpc * 1.4;
                dustScaleHeightKpc = diskScaleHeightKpc * 0.5;
                dustTau = Math.Clamp(0.85 + 0.45 * (1.0 - bToT) + SampleNormal(ref state) * 0.18, 0.35, 1.65);
                clumpiness = Math.Clamp(0.28 + 0.22 * (1.0 - bToT), 0.18, 0.58);
                bulgeAge = Math.Clamp(ageGyr + 3.2, 4.0, 12.2);
                diskAge = Math.Clamp(ageGyr - 1.2, 0.8, 5.8);
                volumeHalfExtentKpc = Math.Clamp(diskScaleLengthKpc * 4.8, 0.5, 120.0);
                break;

            default: // Irregular (Irr) — Roychowdhury et al. (2010, 2013), Sanchez-Janssen et al. (2010), Elmegreen et al. (2007) puffy 3D triaxial clumpy galaxy
                bToT = 0.0;
                sersicN = Math.Clamp(0.95 + SampleNormal(ref state) * 0.22, 0.60, 1.45);
                bulgeReKpc = safeRe;
                diskScaleLengthKpc = 0.0;
                diskScaleHeightKpc = 0.0;
                diskTruncKpc = 0.0;
                // Intrinsic triaxial axis ratios (Roychowdhury et al. 2010, 2013; Sanchez-Janssen et al. 2010)
                axisQ = Math.Clamp(0.78 + SampleNormal(ref state) * 0.11, 0.56, 0.96);
                double rawAxisS = Math.Clamp(0.58 + SampleNormal(ref state) * 0.10, 0.42, 0.84);
                axisS = Math.Min(rawAxisS, axisQ);
                // 3D patchy dust distributed through the puffy irregular body rather than a thin midplane sheet
                dustScaleLengthKpc = safeRe * 1.15;
                dustScaleHeightKpc = safeRe * axisS * 0.85;
                dustTau = Math.Clamp(0.32 + 0.30 * NextU01(ref state), 0.18, 0.75);
                clumpiness = Math.Clamp(0.76 + 0.18 * NextU01(ref state), 0.62, 0.98);
                bulgeAge = Math.Clamp(ageGyr + 1.0, 0.8, 5.5);
                diskAge = Math.Clamp(ageGyr - 0.5, 0.5, 3.0);
                volumeHalfExtentKpc = Math.Clamp(safeRe * 3.2, 0.5, 60.0);
                break;
        }

        // Prugniel & Simien (1997) b_n and Lima Neto et al. (1999) p_n
        double sersicBn = Math.Max(0.1, 2.0 * sersicN - 1.0 / 3.0 + 0.009876 / sersicN);
        double sersicPn = Math.Clamp(1.0 - 0.6097 / sersicN + 0.05463 / (sersicN * sersicN), 0.0, 0.99);

        (_, _, Color bulgeColor) = EstimateColorFromAge(bulgeAge, Math.Min(0.35, feH + 0.12), isLateType: false, saturation);
        (_, _, Color diskColor) = EstimateColorFromAge(diskAge, feH - 0.08, isLateType: isLateType, saturation);

        return new GalaxyStructureParameters(
            BulgeToTotal: bToT,
            SersicIndex: sersicN,
            SersicBn: sersicBn,
            SersicPn: sersicPn,
            BulgeEffectiveRadiusKpc: bulgeReKpc,
            DiskScaleLengthKpc: diskScaleLengthKpc,
            DiskScaleHeightKpc: diskScaleHeightKpc,
            DiskTruncationRadiusKpc: diskTruncKpc,
            AxisRatioQ: axisQ,
            AxisRatioS: axisS,
            SpiralArmCount: armCount,
            SpiralPitchAngleDeg: pitchDeg,
            SpiralArmAmplitude: armAmp,
            SpiralPhaseOffsetRad: armPhase,
            HasBar: hasBar,
            BarFraction: barFraction,
            BarHalfLengthKpc: barHalfLengthKpc,
            BarAngleRad: barAngleRad,
            DustScaleLengthKpc: dustScaleLengthKpc,
            DustScaleHeightKpc: dustScaleHeightKpc,
            DustOpticalDepth: dustTau,
            Clumpiness: clumpiness,
            BulgeColor: bulgeColor,
            DiskColor: diskColor,
            VolumeHalfExtentKpc: volumeHalfExtentKpc
        );
    }

    public static List<Galaxy> GenerateForCluster(GalaxyCluster cluster, float regionSize)
    {
        if (Math.Abs(regionSize - cluster.Context.GetSafeRegionSize()) < 1e-4f)
            return GenerateForCluster(cluster, cluster.Context);

        GenerationContext ctx = cluster.Context.Clone();
        ctx.RegionSize = regionSize;
        return GenerateForCluster(cluster, ctx);
    }

    internal static (double BV, double Teff, Color Color) EstimateColorFromAge(
        double ageGyr,
        double feH,
        bool isLateType,
        double saturation)
    {
        double bv = Math.Clamp(
            0.08 + 0.82 * Math.Log10(Math.Max(ageGyr, 0.5)) + 0.14 * feH - (isLateType ? 0.10 : 0.0),
            -0.05,
            1.15
        );

        // Ballesteros (2012) analytic B-V to effective temperature formula
        double tEff = 4600.0 * (1.0 / (0.92 * bv + 1.7) + 1.0 / (0.92 * bv + 0.62));
        double temp = Math.Clamp(tEff, 2500.0, 15000.0) / 100.0;

        double r, g, b;
        if (temp <= 66.0)
        {
            r = 1.0;
            g = Math.Clamp((99.4708025861 * Math.Log(temp) - 161.1195681661) / 255.0, 0.0, 1.0);
            b = temp <= 19.0
                ? 0.0
                : Math.Clamp((138.5177312231 * Math.Log(temp - 10.0) - 305.0447927307) / 255.0, 0.0, 1.0);
        }
        else
        {
            r = Math.Clamp((329.698727446 * Math.Pow(temp - 60.0, -0.1332047592)) / 255.0, 0.0, 1.0);
            g = Math.Clamp((288.1221695283 * Math.Pow(temp - 60.0, -0.0755148492)) / 255.0, 0.0, 1.0);
            b = 1.0;
        }

        // Gentle saturation lift around luminance so young blue & old golden galaxies read clearly
        double lum = 0.2126 * r + 0.7152 * g + 0.0722 * b;
        double sat = Math.Max(saturation, 0.0);
        r = Math.Clamp(lum + (r - lum) * sat, 0.0, 1.0);
        g = Math.Clamp(lum + (g - lum) * sat, 0.0, 1.0);
        b = Math.Clamp(lum + (b - lum) * sat, 0.0, 1.0);

        return (bv, tEff, new Color((float)r, (float)g, (float)b, 1.0f));
    }

    private static double SampleNfwRadius(double u, double c, double norm)
    {
        double lo = 0.0;
        double hi = 1.0;
        for (int iter = 0; iter < 10; iter++)
        {
            double mid = 0.5 * (lo + hi);
            double cx = c * mid;
            double cdf = (Math.Log(1.0 + cx) - cx / (1.0 + cx)) / norm;
            if (cdf < u)
                lo = mid;
            else
                hi = mid;
        }
        return 0.5 * (lo + hi);
    }

    private static double SampleSchechterMass(
        ref ulong state,
        double logMassMin,
        double logMassMax,
        double logMStar,
        double schechterAlpha,
        double schechterPMax)
    {
        for (int attempt = 0; attempt < 32; attempt++)
        {
            double u1 = NextU01(ref state);
            double u2 = NextU01(ref state);
            double logM = logMassMin + u1 * (logMassMax - logMassMin);
            double x = Math.Pow(10.0, logM - logMStar);
            double p = Math.Pow(x, schechterAlpha + 1.0) * Math.Exp(-x);
            if (u2 * schechterPMax <= p)
                return Math.Pow(10.0, logM);
        }
        return Math.Pow(10.0, Math.Clamp(logMStar - 0.5, logMassMin, logMassMax));
    }

    private static Vector3 SampleUnitSphere(ref ulong state)
    {
        double z = 2.0 * NextU01(ref state) - 1.0;
        double phi = 2.0 * Math.PI * NextU01(ref state);
        double sinTheta = Math.Sqrt(Math.Max(0.0, 1.0 - z * z));
        return new Vector3(
            (float)(sinTheta * Math.Cos(phi)),
            (float)(sinTheta * Math.Sin(phi)),
            (float)z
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
