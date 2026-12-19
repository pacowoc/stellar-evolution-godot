using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// Represents an individual member galaxy inside a <see cref="GalaxyCluster"/>.
/// Positions and astrophysical properties are generated deterministically from the
/// mother cluster's properties using NFW, Schechter, morphology-density, Gallazzi,
/// van der Wel, and Ballesteros scaling relations.
/// </summary>
[GlobalClass]
public partial class Galaxy : RefCounted
{
    public const int MaxGalaxiesPerCluster = 400;

    private const double SchechterMStarSolar = 6.5e10;
    private const double SchechterAlpha = -1.15;
    private const double LogMassMin = 8.5;
    private const double LogMassMax = 11.7;

    private static readonly double LogMStar = Math.Log10(SchechterMStarSolar);
    private static readonly double SchechterXMin = Math.Pow(10.0, LogMassMin - LogMStar);
    private static readonly double SchechterPMax =
        Math.Pow(SchechterXMin, SchechterAlpha + 1.0) * Math.Exp(-SchechterXMin);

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

    public bool IsBcg => IndexInCluster == 0;

    public string Name => _cachedName ??= CelestialNameGenerator.Generate(Seed);

    public Vector3 GetWorldPosition(float chunkSize = 1.0f) =>
        MotherCluster.GetWorldPosition(chunkSize) + LocalOffsetWorldUnits;

    public override string ToString() =>
        $"{Name} ({Morphology}, M*={AstronomicalUnits.FormatSolarMass(StellarMassSolar, 2)}, Age={AgeGyr:F2} Gyr, Cluster={MotherCluster.Name})";

    /// <summary>
    /// Deterministically generates the internal galaxy population for a cluster.
    /// Index 0 is always the Brightest Cluster Galaxy (BCG); indices 1..N-1 are satellites.
    /// </summary>
    public static List<Galaxy> GenerateForCluster(GalaxyCluster cluster, float regionSize)
    {
        double safeRegionSize = Math.Max(regionSize, 1e-4);
        GalaxyClusterProperties props = cluster.GetProperties((float)safeRegionSize);
        int count = Math.Clamp(props.EstimatedGalaxyCount, 4, MaxGalaxiesPerCluster);
        var galaxies = new List<Galaxy>(count);

        double logM14 = Math.Log10(Math.Max(props.MassSolar, 1e10) / 1e14);
        double concentration = Math.Clamp(
            4.5 * Math.Pow(Math.Max(props.MassSolar, 1e10) / 1e14, -0.10) * Math.Pow(Math.Max(props.AgeGyr, 0.5) / 6.0, 0.25),
            2.2,
            9.5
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
                stellarMass = 4.5e11 * Math.Pow(Math.Max(props.MassSolar, 1e10) / 1e14, 0.42) * Math.Pow(10.0, massScatter);
                morphology = "BCG (cD)";
                isLateType = false;

                ageGyr = Math.Clamp(
                    11.3 + 0.3 * logM14 + SampleNormal(ref state) * 0.6,
                    9.6,
                    12.5
                );
                peculiarSpeed = props.VelocityDispersionKmS * (0.08 + 0.14 * NextU01(ref state));
            }
            else
            {
                // Satellite radial distance from NFW profile inverse CDF
                rNorm = (float)SampleNfwRadius(NextU01(ref state), concentration, nfwNorm);

                // Satellite stellar mass from Schechter function
                stellarMass = SampleSchechterMass(ref state);
                double logM = Math.Log10(stellarMass);

                // Dressler (1980) morphology-density + mass-quenching relation
                double pEarly = Math.Clamp(
                    0.84 - 0.56 * rNorm + 0.14 * (logM - 10.0) + (props.AgeGyr - 6.0) * 0.02,
                    0.12,
                    0.96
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
                    "Elliptical (E)" => Math.Clamp(10.2 - 1.2 * rNorm + 0.6 * (logM - 10.2) + nAge * 0.9, 6.5, 12.4),
                    "Lenticular (S0)" => Math.Clamp(8.2 - 1.4 * rNorm + 0.5 * (logM - 10.0) + nAge * 1.0, 4.5, 11.2),
                    "Spiral (S)" => Math.Clamp(4.4 - 1.8 * rNorm + 0.5 * (logM - 9.8) + nAge * 0.9, 1.2, 7.0),
                    _ => Math.Clamp(2.0 - 0.6 * rNorm + nAge * 0.6, 0.5, 4.0)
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
                -0.08 + 0.42 * Math.Tanh((logMass - 10.0) / 1.1) + 0.25 * (props.MetallicityFeH + 0.40) + metScatter,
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
            (double bv, double teff, Color avgColor) = EstimateColorFromAge(ageGyr, feH, isLateType);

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
                VisualDotScale = dotScale
            });
        }

        return galaxies;
    }

    private static (double BV, double Teff, Color Color) EstimateColorFromAge(
        double ageGyr,
        double feH,
        bool isLateType)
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

        // Gentle 1.45x saturation lift around luminance so young blue & old golden galaxies read clearly
        double lum = 0.2126 * r + 0.7152 * g + 0.0722 * b;
        const double sat = 1.45;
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

    private static double SampleSchechterMass(ref ulong state)
    {
        for (int attempt = 0; attempt < 32; attempt++)
        {
            double u1 = NextU01(ref state);
            double u2 = NextU01(ref state);
            double logM = LogMassMin + u1 * (LogMassMax - LogMassMin);
            double x = Math.Pow(10.0, logM - LogMStar);
            double p = Math.Pow(x, SchechterAlpha + 1.0) * Math.Exp(-x);
            if (u2 * SchechterPMax <= p)
                return Math.Pow(10.0, logM);
        }
        return 2.0e10;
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
