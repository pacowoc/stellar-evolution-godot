using System;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// Scientifically grounded physical properties derived for a <see cref="GalaxyCluster"/>
/// assuming a flat Lambda-CDM universe of age 13.0 Gyr (Omega_m = 0.30, Omega_L = 0.70, H_0 = 70 km/s/Mpc).
/// </summary>
public readonly record struct GalaxyClusterProperties(
    double VirialRadiusMpc,
    double MassSolar,
    double DarkMatterFraction,
    double GasFraction,
    double StellarFraction,
    double DarkMatterMassSolar,
    double GasMassSolar,
    double StellarMassSolar,
    double AgeGyr,
    double FormationRedshift,
    double MetallicitySolar,
    double MetallicityFeH,
    double VelocityDispersionKmS,
    double IcmTemperatureKeV,
    double XRayLuminosityErgS,
    int EstimatedGalaxyCount,
    string Classification,
    string DynamicalState
);

/// <summary>
/// Represents an individual galaxy cluster within a chunk.
/// Derives from RefCounted so it can be passed across Godot signals and variants.
/// </summary>
[GlobalClass]
public partial class GalaxyCluster : RefCounted
{
    private const double OmegaMatter = 0.30;
    private const double OmegaLambda = 0.70;
    private const double CriticalDensityMsunPerMpc3 = 1.36e11; // H_0 = 70 km/s/Mpc
    private const double VirialOverdensityCoeff = (4.0 / 3.0) * Math.PI * 200.0 * CriticalDensityMsunPerMpc3;

    private static readonly double SqrtLambdaOverMatter = Math.Sqrt(OmegaLambda / OmegaMatter);
    private static readonly double AsinhNow = Math.Asinh(SqrtLambdaOverMatter);

    // Independent SplitMix64 streams for deterministic intrinsic scatter
    private const ulong StreamMass = 0x517CC1B727220A95UL;
    private const ulong StreamAge = 0x9E3779B97F4A7C15UL;
    private const ulong StreamMetallicity = 0xBF58476D1CE4E5B9UL;
    private const ulong StreamGas = 0x94D049BB133111EBUL;
    private const ulong StreamStellar = 0xD1B54A32D192ED03UL;
    private const ulong StreamRichness = 0xA24BAED4963EE407UL;

    private string? _cachedName;
    private ulong? _cachedSeed;
    private GalaxyClusterProperties? _cachedProperties;

    public Vector3 Position { get; init; }
    public float Radius { get; init; }
    public Quaternion Orientation { get; init; }
    public float Elongation { get; init; }
    public Vector3I Chunk { get; init; }
    public Vector3I Location { get; init; }

    public GalaxyCluster()
    {
    }

    public GalaxyCluster(
        Vector3 position,
        float radius,
        Quaternion orientation,
        float elongation,
        Vector3I chunk,
        Vector3I location
    )
    {
        Position = position;
        Radius = radius;
        Orientation = orientation;
        Elongation = elongation;
        Chunk = chunk;
        Location = location;
    }

    /// <summary>
    /// Deterministic 64-bit identity hash derived from chunk and cell location.
    /// </summary>
    public ulong Seed => _cachedSeed ??= DeterministicHash.Combine(Chunk, Location);

    /// <summary>
    /// Procedurally generated name for this cluster based on its deterministic seed.
    /// </summary>
    public string Name => _cachedName ??= CelestialNameGenerator.Generate(Seed);

    /// <summary>
    /// Lazily computed astrophysical properties (assuming RegionSize = 100.0, i.e., 1 world unit = 100 Mpc).
    /// </summary>
    public GalaxyClusterProperties Properties => _cachedProperties ??= ComputeProperties();

    public double VirialRadiusMpc => Properties.VirialRadiusMpc;
    public double MassSolar => Properties.MassSolar;
    public double DarkMatterFraction => Properties.DarkMatterFraction;
    public double GasFraction => Properties.GasFraction;
    public double StellarFraction => Properties.StellarFraction;
    public double AgeGyr => Properties.AgeGyr;
    public double FormationRedshift => Properties.FormationRedshift;
    public double MetallicitySolar => Properties.MetallicitySolar;
    public double MetallicityFeH => Properties.MetallicityFeH;
    public double VelocityDispersionKmS => Properties.VelocityDispersionKmS;
    public double IcmTemperatureKeV => Properties.IcmTemperatureKeV;
    public double XRayLuminosityErgS => Properties.XRayLuminosityErgS;
    public int EstimatedGalaxyCount => Properties.EstimatedGalaxyCount;
    public string Classification => Properties.Classification;
    public string DynamicalState => Properties.DynamicalState;

    /// <summary>
    /// Computes physical properties for this cluster using the given <paramref name="regionSize"/>
    /// (where 1 world unit equals 100 Mpc).
    /// </summary>
    public GalaxyClusterProperties GetProperties(float regionSize)
    {
        if (Math.Abs(regionSize - GalaxyClusterChunk.DefaultRegionSize) < 1e-4f)
            return Properties;

        return ComputeProperties(regionSize);
    }

    private GalaxyClusterProperties ComputeProperties(float regionSize = GalaxyClusterChunk.DefaultRegionSize)
    {
        ulong seed = Seed;
        double safeRegionSize = Math.Max(regionSize, 1e-4);
        double radiusMpc = AstronomicalUnits.ClusterUnitsToMpc(Radius / safeRegionSize);
        double elongation = Math.Max(1.0, Elongation);

        // 1. Equivalent spherical virial radius R_200 and halo mass M_200
        double virialRadiusMpc = radiusMpc * Math.Cbrt(elongation);
        double massScatter = Math.Clamp(SampleNormal(seed, StreamMass) * 0.08, -0.22, 0.22);
        double massSolar = VirialOverdensityCoeff * virialRadiusMpc * virialRadiusMpc * virialRadiusMpc
                           * Math.Pow(10.0, massScatter);
        double logM14 = Math.Log10(Math.Max(massSolar, 1e10) / 1e14);

        // 2. Hierarchical Lambda-CDM formation redshift & lookback age (universe age = 13.0 Gyr)
        // Massive and strongly elongated (merging) halos assemble later than smaller relaxed ones.
        double ageScatter = Math.Clamp(SampleNormal(seed, StreamAge) * 0.16, -0.45, 0.45);
        double ln1PlusZ = 0.68 - 0.24 * logM14 - 0.18 * (elongation - 1.35) + ageScatter;
        double formationRedshift = Math.Clamp(Math.Exp(ln1PlusZ) - 1.0, 0.12, 4.5);
        double cosmicTimeAtFormation = CosmicTimeGyr(formationRedshift);
        double ageGyr = Math.Clamp(
            AstronomicalUnits.UniverseAgeGyr - cosmicTimeAtFormation,
            0.25,
            AstronomicalUnits.UniverseAgeGyr - 0.25
        );

        // 3. ICM metallicity scaling positively with both cluster age (SN Ia enrichment) and halo mass (potential depth)
        double metScatter = Math.Clamp(SampleNormal(seed, StreamMetallicity) * 0.08, -0.22, 0.22);
        double feH = Math.Clamp(
            -0.72 + 0.46 * (ageGyr / AstronomicalUnits.UniverseAgeGyr) + 0.16 * Math.Tanh(logM14 / 1.1) + metScatter,
            -1.10,
            0.05
        );
        double metallicitySolar = Math.Pow(10.0, feH);

        // 4. Baryon / dark-matter budget (gas rises slightly with mass, stellar fraction falls)
        double gasScatter = Math.Clamp(SampleNormal(seed, StreamGas) * 0.008, -0.02, 0.02);
        double stellarScatter = Math.Clamp(SampleNormal(seed, StreamStellar) * 0.003, -0.008, 0.008);
        double gasFraction = Math.Clamp(0.115 + 0.016 * logM14 + gasScatter, 0.075, 0.145);
        double stellarFraction = Math.Clamp(0.022 - 0.006 * logM14 + stellarScatter, 0.009, 0.040);
        double darkMatterFraction = 1.0 - gasFraction - stellarFraction;

        // 5. Virial scaling relations (Evrard et al. 2008; Pratt et al. 2009)
        double velocityDispersionKmS = 1082.9 * Math.Pow(0.70 * massSolar / 1e15, 0.3361);
        double sigma1000 = velocityDispersionKmS / 1000.0;
        double icmTempKeV = 6.17 * sigma1000 * sigma1000;
        double xRayLuminosityErgS = 1e44 * Math.Pow(Math.Max(icmTempKeV, 0.05) / 3.0, 2.70);

        double richnessScatter = Math.Clamp(SampleNormal(seed, StreamRichness) * 0.08, -0.20, 0.20);
        int estimatedGalaxyCount = Math.Max(
            4,
            (int)Math.Round(28.0 * Math.Pow(massSolar / 1e14, 0.85) * Math.Pow(10.0, richnessScatter))
        );

        string classification = massSolar switch
        {
            < 5e13 => "GALAXY GROUP",
            < 3e14 => "GALAXY CLUSTER",
            < 1e15 => "RICH CLUSTER",
            _ => "MASSIVE CLUSTER"
        };

        string dynamicalState = (elongation < 1.30 && ageGyr > 6.5)
            ? "RELAXED"
            : (elongation > 1.75 || ageGyr < 3.5)
                ? "MERGING"
                : "SEMI-RELAXED";

        return new GalaxyClusterProperties(
            VirialRadiusMpc: virialRadiusMpc,
            MassSolar: massSolar,
            DarkMatterFraction: darkMatterFraction,
            GasFraction: gasFraction,
            StellarFraction: stellarFraction,
            DarkMatterMassSolar: massSolar * darkMatterFraction,
            GasMassSolar: massSolar * gasFraction,
            StellarMassSolar: massSolar * stellarFraction,
            AgeGyr: ageGyr,
            FormationRedshift: formationRedshift,
            MetallicitySolar: metallicitySolar,
            MetallicityFeH: feH,
            VelocityDispersionKmS: velocityDispersionKmS,
            IcmTemperatureKeV: icmTempKeV,
            XRayLuminosityErgS: xRayLuminosityErgS,
            EstimatedGalaxyCount: estimatedGalaxyCount,
            Classification: classification,
            DynamicalState: dynamicalState
        );
    }

    private static double CosmicTimeGyr(double redshift)
    {
        double a32 = Math.Pow(1.0 + Math.Max(redshift, 0.0), -1.5);
        return AstronomicalUnits.UniverseAgeGyr * Math.Asinh(SqrtLambdaOverMatter * a32) / AsinhNow;
    }

    private static double SampleNormal(ulong seed, ulong stream)
    {
        ulong h1 = DeterministicHash.Mix(seed ^ stream);
        ulong h2 = DeterministicHash.Mix(h1 + 0x9E3779B97F4A7C15UL);
        // Convert to (0, 1] using top 53 bits for full double precision
        double u1 = ((h1 >> 11) + 0.5) * (1.0 / (1UL << 53));
        double u2 = ((h2 >> 11) + 0.5) * (1.0 / (1UL << 53));
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    /// <summary>
    /// Computes the cluster's world position given the chunk size.
    /// </summary>
    public Vector3 GetWorldPosition(float chunkSize = 1.0f) =>
        (Vector3)Chunk * chunkSize + Position * chunkSize;

    public override string ToString() =>
        $"{Name} (Chunk={Chunk}, Cell={Location}, M={AstronomicalUnits.FormatSolarMass(MassSolar, 2)}, Age={AgeGyr:F2} Gyr, Z={MetallicitySolar:F2} Zsun)";
}
