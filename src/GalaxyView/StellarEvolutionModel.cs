using System;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Evolutionary phase of an individual star, following the SSE state taxonomy of
/// Hurley, Pols &amp; Tout (2000), extended with pre-MS protostars and brown dwarfs.
/// </summary>
public enum StellarEvolutionState
{
    Protostar,
    BrownDwarf,
    MainSequence,
    Subgiant,
    RedGiant,
    CoreHeliumBurning,
    AsymptoticGiant,
    Supergiant,
    WhiteDwarf,
    NeutronStar,
    BlackHole
}

public enum CompositionComponent
{
    Hydrogen,
    Helium,
    CarbonOxygen,
    NeonMagnesium,
    Metals,
    Neutrons,
    IronCrust
}

public readonly record struct CompositionSlice(
    CompositionComponent Component,
    string Symbol,
    double Fraction
);

public readonly record struct StarInteriorSummary(
    CompositionSlice[] Composition,
    string CoreLabel,
    string EnvelopeLabel,
    double CoreHydrogenFraction
);

/// <summary>
/// Complete physical &amp; observational state of an evolved star inside a galaxy.
/// </summary>
public readonly record struct StarStats(
    ulong Seed,
    Vector3 LocalPosKpc,
    double InitialMassSolar,
    double CurrentMassSolar,
    double LuminositySolar,
    double RadiusSolar,
    double EffectiveTempK,
    double LogG,
    double AbsoluteMagV,
    double AgeGyr,
    double MsLifetimeGyr,
    double MetallicityFeH,
    double AlphaOverFe,
    double BirthDustTempK,
    StellarEvolutionState State,
    string SpectralClass,
    Color Color,
    int HostNebulaIndex,
    double AngularMomentumCgs,
    double RotationPeriodDays,
    double EquatorialVelocityKmS,
    double SpinAStar,
    Vector3 SpinAxis
);

/// <summary>
/// Analytic stellar evolution &amp; IMF engine grounded in peer-reviewed formulae:
/// <list type="bullet">
///   <item>Kroupa (2001) broken power-law IMF modulated by local dust temperature and metallicity
///         (Larson 2005; Bate 2009; Jermyn, Steinhardt &amp; Tout 2018).</item>
///   <item>Tout, Pols, Eggleton &amp; Han (1996) ZAMS <c>L(M, Z)</c> and <c>R(M, Z)</c> rational fits.</item>
///   <item>Hurley, Pols &amp; Tout (2000) SSE main-sequence / giant lifetimes, evolution phases, and
///         Mestel (1952) / Nauenberg (1972) / Tout et al. (1997) white dwarf cooling &amp; radius.</item>
///   <item>Cummings et al. (2018) piecewise-linear white dwarf IFMR.</item>
///   <item>Fryer et al. (2012) delayed core-collapse neutron star &amp; black hole remnant masses.</item>
///   <item>Hayashi (1961) / Stahler &amp; Palla (2004) pre-MS Kelvin-Helmholtz contraction.</item>
///   <item>Burrows et al. (2001) brown dwarf cooling tracks; Reimers (1975) giant wind mass loss.</item>
///   <item>Pecaut &amp; Mamajek (2013) bolometric correction &amp; spectral classification.</item>
/// </list>
/// </summary>
public static class StellarEvolutionModel
{
    public const double SolarMetallicityZ = 0.02; // Tout et al. (1996) & Hurley et al. (2000) reference Z_sun
    public const double SolarTeffK = 5778.0;
    public const double SolarLogG = 4.4377; // log10(G * M_sun / R_sun^2 in cgs)
    public const double SolarAbsBolMag = 4.74;
    public const double ChandrasekharMassSolar = 1.44;
    public const double NeutronStarRadiusSolar = 1.58e-5; // ~11 km in R_sun
    public const double MinWhiteDwarfRadiusSolar = 1.4e-5;

    private const double G_Cgs = 6.67430e-8;
    private const double C_Cgs = 2.99792458e10;
    private const double SolarMassG = 1.98847e33;
    private const double SolarRadiusCm = 6.957e10;
    private const double SecondsPerDay = 86_400.0;
    private const double SecondsPerGyr = 3.15576e16;

    /// <summary>
    /// Computes the characteristic IMF turnover mass <c>m_c</c> shifted by local birth
    /// dust temperature and metallicity (Larson 2005; Bate 2009; Jermyn et al. 2018).
    /// </summary>
    public static double ComputeImfTurnoverMass(double dustTempK, double metallicityZ)
    {
        double safeT = Math.Clamp(dustTempK, 5.0, 200.0);
        double safeZ = Math.Clamp(metallicityZ, 1e-4, 0.06);
        double scale = Math.Pow(safeT / 18.0, 1.7) * Math.Pow(safeZ / SolarMetallicityZ, -0.12);
        return 0.50 * Math.Clamp(scale, 0.25, 4.5);
    }

    /// <summary>
    /// Analytically samples initial stellar mass from a dust-temperature- and metallicity-shifted
    /// Kroupa (2001) broken power-law IMF over [0.02, 100] M_sun via exact inverse CDF.
    /// </summary>
    public static double SampleImfMass(ref ulong state, double dustTempK, double metallicityZ, double minMass = 0.02, double maxMass = 100.0)
    {
        double m0 = Math.Clamp(minMass, 0.015, 0.075);
        const double m1 = 0.08;
        double m2 = Math.Clamp(ComputeImfTurnoverMass(dustTempK, metallicityZ), 0.12, 2.25);
        double m3 = Math.Max(m2 + 0.5, Math.Clamp(maxMass, 1.0, 120.0));

        const double a0 = 0.3;
        const double a1 = 1.3;
        const double a2 = 2.3;

        // Continuity weights: p(m) continuous at m1 and m2
        double c0 = 1.0;
        double c1 = c0 * Math.Pow(m1, a1 - a0);
        double c2 = c1 * Math.Pow(m2, a2 - a1);

        double i0 = c0 * (Math.Pow(m1, 1.0 - a0) - Math.Pow(m0, 1.0 - a0)) / (1.0 - a0);
        double i1 = c1 * (Math.Pow(m2, 1.0 - a1) - Math.Pow(m1, 1.0 - a1)) / (1.0 - a1);
        double i2 = c2 * (Math.Pow(m3, 1.0 - a2) - Math.Pow(m2, 1.0 - a2)) / (1.0 - a2);

        double total = i0 + i1 + i2;
        double u = NextU01(ref state) * total;

        if (u < i0)
        {
            double frac = u / Math.Max(i0, 1e-18);
            double lo = Math.Pow(m0, 1.0 - a0);
            double hi = Math.Pow(m1, 1.0 - a0);
            return Math.Pow(lo + frac * (hi - lo), 1.0 / (1.0 - a0));
        }

        u -= i0;
        if (u < i1)
        {
            double frac = u / Math.Max(i1, 1e-18);
            double lo = Math.Pow(m1, 1.0 - a1);
            double hi = Math.Pow(m2, 1.0 - a1);
            return Math.Pow(lo + frac * (hi - lo), 1.0 / (1.0 - a1));
        }

        u -= i1;
        double frac2 = Math.Clamp(u / Math.Max(i2, 1e-18), 0.0, 1.0);
        double lo2 = Math.Pow(m2, 1.0 - a2);
        double hi2 = Math.Pow(m3, 1.0 - a2);
        return Math.Pow(lo2 + frac2 * (hi2 - lo2), 1.0 / (1.0 - a2));
    }

    /// <summary>
    /// Tout, Pols, Eggleton &amp; Han (1996) MNRAS 281, 257 Eqs. (1)–(2) ZAMS luminosity &amp; radius
    /// using the exact published solar-metallicity rational polynomial coefficients (Tables 1–2)
    /// paired with smooth metallicity scaling across Z ∈ [1e-4, 0.03].
    /// </summary>
    public static (double LuminositySolar, double RadiusSolar) ComputeToutZams(double massSolar, double metallicityZ)
    {
        double m = Math.Clamp(massSolar, 0.1, 100.0);
        double zClamped = Math.Clamp(metallicityZ, 1e-4, 0.03);
        double zeta = Math.Log10(zClamped / SolarMetallicityZ);

        // Exact Tout et al. (1996) Table 1 base coefficients (Z = 0.02)
        double m3 = m * m * m;
        double m5 = m3 * m * m;
        double m55 = m5 * Math.Sqrt(m);
        double m7 = m5 * m * m;
        double m8 = m7 * m;
        double m95 = m8 * m * Math.Sqrt(m);
        double m11 = m8 * m3;

        double lNum = 0.39704170 * m55 + 8.52762600 * m11;
        double lDen = 0.00025546 + m3 + 5.43288900 * m5 + 5.56357900 * m7 + 0.78866060 * m8 + 0.00586685 * m95;
        double lSolar = lNum / lDen;

        // Exact Tout et al. (1996) Table 2 base coefficients (Z = 0.02)
        double m2 = m * m;
        double m25 = m2 * Math.Sqrt(m);
        double m65 = m55 * m;
        double m85 = m8 * Math.Sqrt(m);
        double m185 = m85 * m11 / m;
        double m19 = m11 * m8;
        double m195 = m19 * Math.Sqrt(m);

        double rNum = 1.71535900 * m25 + 6.59778800 * m65 + 10.08855000 * m11 + 1.01249500 * m19 + 0.07490166 * m195;
        double rDen = 0.01077422 + 3.08223400 * m2 + 17.84778000 * m85 + m185 + 0.00022582 * m195;
        double rSolar = rNum / rDen;

        // Smooth Pols/Tout metallicity shift (metal-poor stars are hotter/brighter & more compact)
        double lowMassW = 1.0 / (1.0 + Math.Pow(m / 3.0, 2.0));
        double lFactor = Math.Pow(10.0, -zeta * (0.28 * lowMassW + 0.05 * (1.0 - lowMassW)));
        double rFactor = Math.Pow(10.0, zeta * (0.10 * lowMassW + 0.06 * (1.0 - lowMassW)));

        return (Math.Max(lSolar * lFactor, 1e-5), Math.Max(rSolar * rFactor, 0.05));
    }

    /// <summary>
    /// Computes metallicity-dependent main-sequence lifetime <c>t_MS</c> in Gyr directly from
    /// Tout et al. (1996) <c>L_ZAMS(M, Z)</c> nuclear fuel-burning scaling with convective core
    /// growth, calibrated to Hurley, Pols &amp; Tout (2000) SSE (1 M_sun = 10.0 Gyr,
    /// 2 M_sun ≈ 1.14 Gyr, 5 M_sun ≈ 114 Myr, 10 M_sun ≈ 26.5 Myr, 20 M_sun ≈ 8.0 Myr, 100 M_sun ≈ 2.8 Myr).
    /// </summary>
    public static double ComputeMsLifetimeGyr(double initialMassSolar, double metallicityZ)
    {
        double m = Math.Clamp(initialMassSolar, 0.08, 120.0);
        double zClamped = Math.Clamp(metallicityZ, 1e-4, 0.03);
        (double lZams, _) = ComputeToutZams(m, zClamped);
        (double lSunZams, _) = ComputeToutZams(1.0, SolarMetallicityZ);

        double fCore = 1.0 + 1.85 * (1.0 - Math.Exp(-Math.Pow(Math.Max(m - 1.1, 0.0) / 10.0, 0.72)));
        double tGyr = 10.0 * (m / lZams) * lSunZams * fCore;
        return Math.Clamp(tGyr, 0.0028, 12000.0);
    }

    /// <summary>
    /// Evolves a star of initial mass <paramref name="initialMassSolar"/>, age <paramref name="ageGyr"/>,
    /// and chemical composition to its exact current evolutionary state and observable properties.
    /// </summary>
    public static StarStats EvolveStar(
        ulong seed,
        Vector3 localPosKpc,
        double initialMassSolar,
        double ageGyr,
        double metallicityFeH,
        double alphaOverFe,
        double birthDustTempK,
        int hostNebulaIndex)
    {
        double m0 = Math.Clamp(initialMassSolar, 0.02, 120.0);
        double safeAge = Math.Max(ageGyr, 0.0001);
        double z = Math.Clamp(SolarMetallicityZ * Math.Pow(10.0, metallicityFeH), 1e-4, 0.06);
        double zeta = Math.Log10(Math.Clamp(z, 1e-4, 0.03) / SolarMetallicityZ);

        double curMass = m0;
        double lum;
        double rad;
        double teff;
        double msLife;
        double tCoolGyr = 0.0;
        StellarEvolutionState state;

        if (m0 < 0.08)
        {
            // Brown dwarf cooling track (Burrows et al. 2001)
            state = StellarEvolutionState.BrownDwarf;
            msLife = 1e6;
            lum = 4.0e-5 * Math.Pow(m0 / 0.05, 2.64) * Math.Pow(Math.Max(safeAge, 0.005), -1.30);
            lum = Math.Clamp(lum, 1e-8, 0.01);
            rad = Math.Clamp(0.095 + 0.06 * Math.Exp(-safeAge * 2.5), 0.075, 0.25);
            teff = ComputeTeff(lum, rad);
        }
        else
        {
            (double lZams, double rZams) = ComputeToutZams(m0, z);
            msLife = ComputeMsLifetimeGyr(m0, z);

            // Hayashi (1961) / Stahler & Palla (2004) Kelvin-Helmholtz pre-MS contraction timescale (Gyr)
            double tKhGyr = Math.Clamp(0.031 * m0 * m0 / Math.Max(rZams * lZams, 1e-5), 0.00008, 0.35);
            // Post-MS nuclear phase durations (Hurley, Pols & Tout 2000 fractions of t_MS)
            double tHg = m0 < 8.0 ? 0.045 * msLife : 0.018 * msLife;
            double tRgb = m0 < 2.2 ? 0.080 * msLife : (m0 < 8.0 ? 0.025 * msLife : 0.0);
            double tCheb = m0 < 8.0 ? 0.060 * msLife : 0.095 * msLife;
            double tAgb = m0 < 8.0 ? 0.020 * msLife : 0.015 * msLife;

            double tMsEnd = msLife;
            double tHgEnd = tMsEnd + tHg;
            double tRgbEnd = tHgEnd + tRgb;
            double tChebEnd = tRgbEnd + tCheb;
            double tDeath = tChebEnd + tAgb;

            if (safeAge < tKhGyr)
            {
                // Protostar / T Tauri / Herbig Ae-Be contracting onto the ZAMS
                state = StellarEvolutionState.Protostar;
                double f = Math.Clamp(safeAge / tKhGyr, 0.05, 1.0);
                rad = rZams * (1.0 + 3.2 * Math.Pow(1.0 - f, 1.4));
                lum = lZams * (1.0 + 1.8 * Math.Pow(1.0 - f, 1.2));
                teff = ComputeTeff(lum, rad);
            }
            else if (safeAge <= tMsEnd)
            {
                // Main Sequence: smooth brightening & radius growth from Tout et al. (1996) ZAMS to TAMS
                // Calibrated so 1 M_sun at 4.6 Gyr gives L ≈ 1.0 L_sun, R ≈ 1.0 R_sun, Teff ≈ 5778 K
                state = StellarEvolutionState.MainSequence;
                double tau = Math.Clamp((safeAge - tKhGyr) / Math.Max(tMsEnd - tKhGyr, 1e-6), 0.0, 1.0);
                double lTamsFactor = 1.95 + 0.55 * Math.Tanh((m0 - 1.5) / 2.5);
                double rTamsFactor = 1.28 + 0.35 * Math.Tanh((m0 - 1.5) / 3.0);
                lum = lZams * (1.0 + (lTamsFactor - 1.0) * Math.Pow(tau, 1.05));
                rad = rZams * (1.0 + (rTamsFactor - 1.0) * Math.Pow(tau, 1.35));
                if (m0 >= 15.0)
                {
                    // Mild O/B main-sequence line-driven wind loss (scaled by Z^0.7)
                    double windLoss = 0.06 * (m0 / 40.0) * Math.Pow(z / SolarMetallicityZ, 0.7) * tau;
                    curMass = Math.Max(m0 * (1.0 - Math.Clamp(windLoss, 0.0, 0.35)), 0.5 * m0);
                }
                teff = ComputeTeff(lum, rad);
            }
            else if (m0 >= 8.0 && safeAge <= tDeath)
            {
                // Massive Supergiant branch (BSG -> YSG -> RSG, Hurley et al. 2000)
                state = StellarEvolutionState.Supergiant;
                double f = Math.Clamp((safeAge - tMsEnd) / Math.Max(tDeath - tMsEnd, 1e-5), 0.0, 1.0);
                double lTams = lZams * (1.95 + 0.55 * Math.Tanh((m0 - 1.5) / 2.5));
                lum = lTams * (1.3 + 2.4 * f);
                double targetTeff = f < 0.25
                    ? Lerp(ComputeTeff(lTams, rZams * 1.6), 9500.0, f / 0.25)
                    : (f < 0.50
                        ? Lerp(9500.0, 5200.0, (f - 0.25) / 0.25)
                        : Lerp(5200.0, 3550.0, (f - 0.50) / 0.50));
                teff = targetTeff;
                rad = Math.Clamp(Math.Sqrt(lum) * Math.Pow(SolarTeffK / Math.Max(teff, 2500.0), 2.0), rZams, 1450.0);
                curMass = Math.Max(m0 * (1.0 - 0.28 * f * Math.Pow(z / SolarMetallicityZ, 0.5)), 0.55 * m0);
            }
            else if (safeAge <= tHgEnd)
            {
                // Subgiant / Hertzsprung Gap
                state = StellarEvolutionState.Subgiant;
                double f = Math.Clamp((safeAge - tMsEnd) / Math.Max(tHg, 1e-6), 0.0, 1.0);
                double lTams = lZams * (1.95 + 0.55 * Math.Tanh((m0 - 1.5) / 2.5));
                double rTams = rZams * (1.28 + 0.35 * Math.Tanh((m0 - 1.5) / 3.0));
                double tTams = ComputeTeff(lTams, rTams);
                lum = lTams * (1.0 + 0.75 * f);
                teff = Lerp(tTams, 4950.0 - 250.0 * Math.Clamp(zeta, -1.0, 0.5), Math.Pow(f, 0.75));
                rad = Math.Sqrt(lum) * Math.Pow(SolarTeffK / Math.Max(teff, 2800.0), 2.0);
            }
            else if (safeAge <= tRgbEnd)
            {
                // Red Giant Branch (with Reimers 1975 wind mass loss)
                state = StellarEvolutionState.RedGiant;
                double f = Math.Clamp((safeAge - tHgEnd) / Math.Max(tRgb, 1e-6), 0.0, 1.0);
                double lBase = lZams * 3.4;
                double lTip = Math.Clamp(1800.0 * Math.Pow(m0 / 1.0, 0.35), 250.0, 4200.0);
                lum = lBase * Math.Pow(Math.Max(lTip / Math.Max(lBase, 0.1), 1.0), Math.Pow(f, 1.2));
                teff = Math.Clamp(4750.0 - 1150.0 * f - 300.0 * Math.Clamp(zeta, -1.0, 0.5), 3100.0, 5200.0);
                rad = Math.Sqrt(lum) * Math.Pow(SolarTeffK / teff, 2.0);
                // Reimers (1975) mass loss scaling
                double lossFrac = 0.14 * Math.Pow(f, 2.0) * Math.Pow(1.0 / Math.Max(m0, 0.8), 0.4);
                curMass = Math.Max(m0 * (1.0 - Math.Clamp(lossFrac, 0.0, 0.30)), 0.52);
            }
            else if (safeAge <= tChebEnd)
            {
                // Core Helium Burning (Horizontal Branch / Red Clump)
                state = StellarEvolutionState.CoreHeliumBurning;
                double f = Math.Clamp((safeAge - tRgbEnd) / Math.Max(tCheb, 1e-6), 0.0, 1.0);
                lum = m0 < 2.2
                    ? Math.Clamp(48.0 + 18.0 * f, 35.0, 90.0)
                    : Math.Clamp(55.0 * Math.Pow(m0 / 2.2, 2.2) * (1.0 + 0.35 * f), 45.0, 6500.0);
                teff = m0 < 2.2 && metallicityFeH < -0.8
                    ? Math.Clamp(6200.0 + 2800.0 * Math.Clamp(-metallicityFeH - 0.8, 0.0, 1.2), 5500.0, 10500.0)
                    : Math.Clamp(4800.0 - 250.0 * Math.Clamp(zeta, -1.0, 0.5), 4200.0, 5600.0);
                rad = Math.Sqrt(lum) * Math.Pow(SolarTeffK / teff, 2.0);
                curMass = Math.Max(m0 * 0.82, 0.52);
            }
            else if (safeAge <= tDeath)
            {
                // Asymptotic Giant Branch (AGB / TP-AGB)
                state = StellarEvolutionState.AsymptoticGiant;
                double f = Math.Clamp((safeAge - tChebEnd) / Math.Max(tAgb, 1e-6), 0.0, 1.0);
                lum = Math.Clamp(1200.0 * Math.Pow(m0, 0.95) * (1.0 + 2.6 * f), 800.0, 22000.0);
                teff = Math.Clamp(3450.0 - 550.0 * f - 200.0 * Math.Clamp(zeta, -1.0, 0.5), 2600.0, 3900.0);
                rad = Math.Sqrt(lum) * Math.Pow(SolarTeffK / teff, 2.0);
                double wdMass = ComputeCummingsWdMass(m0);
                curMass = Lerp(Math.Max(m0 * 0.80, wdMass), wdMass, Math.Pow(f, 1.6));
            }
            else
            {
                // Compact remnants post-death
                tCoolGyr = Math.Max(safeAge - tDeath, 0.0001);
                if (m0 < 8.0)
                {
                    // White Dwarf: Cummings et al. (2018) IFMR + Mestel / Hurley Eq. (90) + Nauenberg / Eq. (91)
                    state = StellarEvolutionState.WhiteDwarf;
                    double mWd = ComputeCummingsWdMass(m0);
                    curMass = mWd;
                    double tCoolMyr = tCoolGyr * 1000.0;
                    double aBaryon = mWd > 1.05 ? 17.0 : 15.0; // O/Ne vs C/O WD
                    lum = 635.0 * mWd * Math.Pow(Math.Clamp(z, 1e-4, 0.03), 0.4) *
                          Math.Pow(aBaryon * (tCoolMyr + 0.1), -1.4);
                    lum = Math.Clamp(lum, 1e-6, 120.0);
                    double ratio = ChandrasekharMassSolar / Math.Max(mWd, 0.1);
                    double radTerm = Math.Max(Math.Pow(ratio, 2.0 / 3.0) - Math.Pow(1.0 / ratio, 2.0 / 3.0), 0.0);
                    rad = Math.Max(MinWhiteDwarfRadiusSolar, 0.0115 * Math.Sqrt(radTerm));
                    teff = Math.Clamp(ComputeTeff(lum, rad), 3200.0, 95000.0);
                }
                else if (m0 < 20.0)
                {
                    // Neutron Star: Fryer et al. (2012) delayed core-collapse + Yakovlev & Pethick (2004) cooling
                    state = StellarEvolutionState.NeutronStar;
                    curMass = Math.Clamp(1.26 + 0.062 * (m0 - 8.0), 1.25, 2.05);
                    rad = NeutronStarRadiusSolar;
                    double tCoolMyr = tCoolGyr * 1000.0;
                    teff = Math.Clamp(1.1e6 * Math.Pow(tCoolMyr + 0.002, -0.32), 28000.0, 1.8e6);
                    lum = Math.Clamp(rad * rad * Math.Pow(teff / SolarTeffK, 4.0), 1e-5, 1.5);
                }
                else
                {
                    // Stellar Black Hole: Fryer et al. (2012) metallicity-dependent remnant mass
                    state = StellarEvolutionState.BlackHole;
                    double windRetention = Math.Clamp(1.0 - 0.55 * Math.Pow(z / SolarMetallicityZ, 0.6) * ((m0 - 20.0) / 80.0), 0.30, 1.0);
                    curMass = Math.Clamp(3.2 + (m0 - 20.0) * 0.58 * windRetention, 3.0, 68.0);
                    // Schwarzschild radius R_s = 2 G M / c^2 = 2.953 km * (M/M_sun)
                    rad = (2.953 * curMass) / 695700.0;
                    teff = 0.0;
                    lum = 0.0;
                }
            }
        }

        double logG = curMass > 0.0 && rad > 0.0
            ? Math.Log10(curMass / (rad * rad)) + SolarLogG
            : 0.0;
        double absMagV = ComputeAbsMagV(lum, teff, state);
        string spectralClass = ClassifySpectrum(teff, state, m0);
        Color starColor = ComputeStarColor(teff, state);
        (double angMomCgs, double rotPeriodDays, double vRotKmS, double spinAStar, Vector3 spinAxis) =
            ComputeRotation(seed, state, m0, curMass, rad, safeAge, tCoolGyr);

        return new StarStats(
            Seed: seed,
            LocalPosKpc: localPosKpc,
            InitialMassSolar: m0,
            CurrentMassSolar: curMass,
            LuminositySolar: lum,
            RadiusSolar: rad,
            EffectiveTempK: teff,
            LogG: logG,
            AbsoluteMagV: absMagV,
            AgeGyr: safeAge,
            MsLifetimeGyr: msLife,
            MetallicityFeH: metallicityFeH,
            AlphaOverFe: alphaOverFe,
            BirthDustTempK: birthDustTempK,
            State: state,
            SpectralClass: spectralClass,
            Color: starColor,
            HostNebulaIndex: hostNebulaIndex,
            AngularMomentumCgs: angMomCgs,
            RotationPeriodDays: rotPeriodDays,
            EquatorialVelocityKmS: vRotKmS,
            SpinAStar: spinAStar,
            SpinAxis: spinAxis
        );
    }

    /// <summary>
    /// Computes physically grounded rotation period, equatorial speed, angular momentum <c>J</c>
    /// (CGS <c>g cm^2/s</c>), dimensionless spin <c>a_* = cJ/(GM^2)</c>, and isotropic 3D spin axis
    /// across all stellar states and compact remnants.
    /// </summary>
    private static (double J_Cgs, double PeriodDays, double VrotKmS, double SpinAStar, Vector3 SpinAxis) ComputeRotation(
        ulong seed,
        StellarEvolutionState state,
        double initialMassSolar,
        double currentMassSolar,
        double radiusSolar,
        double ageGyr,
        double tCoolGyr)
    {
        ulong rng = DeterministicHash.Combine(seed, 0x524F544154494F4EUL);
        double cosT = 2.0 * NextU01(ref rng) - 1.0;
        double sinT = Math.Sqrt(Math.Max(0.0, 1.0 - cosT * cosT));
        double phi = 2.0 * Math.PI * NextU01(ref rng);
        var spinAxis = new Vector3(
            (float)(sinT * Math.Cos(phi)),
            (float)cosT,
            (float)(sinT * Math.Sin(phi))
        );

        double mG = Math.Max(currentMassSolar, 0.01) * SolarMassG;
        double rCm = Math.Max(radiusSolar, 1e-6) * SolarRadiusCm;
        double jUnitKerr = (G_Cgs * mG * mG) / C_Cgs;

        if (state == StellarEvolutionState.BlackHole)
        {
            // Fuller & Ma (2019) / GWTC-3 natal spin distribution: mostly low-moderate, tail of fast binary spins
            double spinA = NextU01(ref rng) < 0.85
                ? 0.01 + 0.27 * Math.Pow(NextU01(ref rng), 1.4)
                : 0.45 + 0.50 * Math.Pow(NextU01(ref rng), 0.9);
            spinA = Math.Clamp(spinA, 0.005, 0.998);
            return (spinA * jUnitKerr, 0.0, 0.0, spinA, spinAxis);
        }

        double vCritCmS = Math.Sqrt(G_Cgs * mG / rCm);
        double maxVRotCmS = 0.85 * vCritCmS;
        double k2;
        double periodSec;

        switch (state)
        {
            case StellarEvolutionState.NeutronStar:
            {
                // Lattimer & Schutz (2005) moment of inertia factor k^2 ~ 0.38
                k2 = 0.38;
                if (NextU01(ref rng) < 0.04)
                {
                    // Recycled millisecond pulsar (MSP)
                    periodSec = 0.0015 + 0.0135 * Math.Pow(NextU01(ref rng), 1.6);
                }
                else
                {
                    // Faucher-Giguère & Kaspi (2006) dipole spindown P(t) = sqrt(P0^2 + 2 α B^2 t)
                    double p0 = 0.010 + 0.140 * NextU01(ref rng);
                    double logB = 11.5 + 2.0 * NextU01(ref rng);
                    double bField = Math.Pow(10.0, logB);
                    double tSec = Math.Max(tCoolGyr, 1e-6) * SecondsPerGyr;
                    const double alphaDip = 1.0e-39; // s G^-2
                    periodSec = Math.Sqrt(p0 * p0 + 2.0 * alphaDip * bField * bField * tSec);
                }
                periodSec = Math.Clamp(periodSec, 0.0014, 25.0);
                break;
            }

            case StellarEvolutionState.WhiteDwarf:
            {
                // Hermes et al. (2017) / Fuller et al. (2019): log-normal ~1.5 d, ~5% fast merger/magnetic WDs
                k2 = 0.19;
                double pDays = NextU01(ref rng) < 0.05
                    ? 0.007 + 0.08 * Math.Pow(NextU01(ref rng), 1.5)
                    : 1.5 * Math.Pow(10.0, SampleNormal(ref rng) * 0.42);
                periodSec = Math.Clamp(pDays, 0.007, 12.0) * SecondsPerDay;
                break;
            }

            case StellarEvolutionState.Protostar:
                // Bouvier et al. (2014): disk-locked pre-MS rotation 1.5–10 d
                k2 = 0.205;
                periodSec = (1.5 + 8.5 * NextU01(ref rng)) * SecondsPerDay;
                break;

            case StellarEvolutionState.BrownDwarf:
                // Zapatero Osorio et al. (2006) / Tannock et al. (2021): rapid 1.5–18 hr rotation
                k2 = 0.205;
                periodSec = (0.06 + 0.69 * Math.Pow(NextU01(ref rng), 1.3)) * SecondsPerDay;
                break;

            case StellarEvolutionState.MainSequence:
                if (initialMassSolar <= 1.3)
                {
                    // Below Kraft (1967) break: Skumanich (1972) / Barnes (2007) magnetic braking (~25.4 d at 1 M_sun, 4.6 Gyr)
                    k2 = initialMassSolar < 0.35 ? 0.205 : 0.070;
                    double fMass = Math.Clamp(Math.Pow(Math.Max(initialMassSolar, 0.15), -0.45), 0.72, 2.2);
                    double pDays = 11.5 * Math.Pow(ageGyr + 0.03, 0.52) * fMass * Math.Pow(10.0, SampleNormal(ref rng) * 0.14);
                    periodSec = Math.Clamp(pDays, 0.3, 120.0) * SecondsPerDay;
                }
                else
                {
                    // Above Kraft (1967) break: fast radiative-envelope stars (Royer et al. 2007)
                    k2 = 0.075;
                    double vKmS = Math.Clamp(80.0 + 180.0 * Math.Pow(NextU01(ref rng), 1.2), 30.0, 320.0);
                    double vCmS = Math.Min(vKmS * 1e5, maxVRotCmS);
                    periodSec = (2.0 * Math.PI * rCm) / Math.Max(vCmS, 1e3);
                }
                break;

            case StellarEvolutionState.Supergiant:
                k2 = 0.12;
                {
                    double vKmS = 5.0 + 35.0 * Math.Pow(NextU01(ref rng), 1.4);
                    double vCmS = Math.Min(vKmS * 1e5, maxVRotCmS);
                    periodSec = (2.0 * Math.PI * rCm) / Math.Max(vCmS, 1e2);
                }
                break;

            default:
                // Subgiant / RedGiant / CoreHeliumBurning / AsymptoticGiant (Mosser et al. 2012)
                k2 = 0.12;
                {
                    double vKmS = 1.5 + 12.5 * Math.Pow(NextU01(ref rng), 1.5);
                    double vCmS = Math.Min(vKmS * 1e5, maxVRotCmS);
                    periodSec = (2.0 * Math.PI * rCm) / Math.Max(vCmS, 1e2);
                }
                break;
        }

        double omega = (2.0 * Math.PI) / Math.Max(periodSec, 1e-4);
        double vRotCmS = omega * rCm;
        if (vRotCmS > maxVRotCmS)
        {
            vRotCmS = maxVRotCmS;
            omega = vRotCmS / rCm;
            periodSec = (2.0 * Math.PI) / Math.Max(omega, 1e-12);
        }

        double inertiaCgs = k2 * mG * rCm * rCm;
        double angMomCgs = inertiaCgs * omega;
        double spinAStar = Math.Clamp(angMomCgs / Math.Max(jUnitKerr, 1e-12), 0.0, 0.998);
        return (angMomCgs, periodSec / SecondsPerDay, vRotCmS / 1e5, spinAStar, spinAxis);
    }

    /// <summary>
    /// Cummings et al. (2018) ApJ 866, 21 three-segment piecewise-linear white dwarf IFMR.
    /// </summary>
    public static double ComputeCummingsWdMass(double initialMassSolar)
    {
        double m = Math.Clamp(initialMassSolar, 0.5, 8.0);
        double mWd;
        if (m <= 2.85)
        {
            mWd = 0.080 * m + 0.489;
        }
        else if (m <= 3.60)
        {
            mWd = 0.187 * m + 0.184;
        }
        else
        {
            mWd = 0.107 * m + 0.471;
        }
        return Math.Clamp(mWd, 0.45, 1.38);
    }

    private static double ComputeTeff(double luminositySolar, double radiusSolar)
    {
        if (luminositySolar <= 0.0 || radiusSolar <= 0.0)
            return 0.0;
        return SolarTeffK * Math.Pow(luminositySolar / (radiusSolar * radiusSolar), 0.25);
    }

    /// <summary>
    /// Bolometric correction BC_V approximation calibrated to Pecaut &amp; Mamajek (2013)
    /// returning visual absolute magnitude M_V = 4.74 - 2.5 log10(L) - BC_V.
    /// </summary>
    private static double ComputeAbsMagV(double lum, double teff, StellarEvolutionState state)
    {
        if (state == StellarEvolutionState.BlackHole || lum <= 0.0)
            return 99.0;

        double mBol = SolarAbsBolMag - 2.5 * Math.Log10(Math.Max(lum, 1e-10));
        double logT = Math.Log10(Math.Clamp(teff, 1200.0, 100000.0));
        double bc;
        if (teff >= 3500.0 && teff <= 45000.0)
        {
            double d = logT - 3.82; // peaks near F/G stars
            bc = -0.05 - 5.4 * d * d;
        }
        else if (teff < 3500.0)
        {
            double d = (3500.0 - teff) / 1000.0;
            bc = -0.95 - 1.9 * d * d;
        }
        else
        {
            bc = -3.8 - 2.2 * Math.Log10(teff / 45000.0);
        }
        return mBol - Math.Clamp(bc, -9.0, 0.0);
    }

    private static string ClassifySpectrum(double teff, StellarEvolutionState state, double m0)
    {
        if (state == StellarEvolutionState.BlackHole)
            return "BH";
        if (state == StellarEvolutionState.NeutronStar)
            return "NS";
        if (state == StellarEvolutionState.WhiteDwarf)
            return teff > 18000.0 ? "DA/DB" : (teff > 9000.0 ? "DA" : "DC");
        if (state == StellarEvolutionState.BrownDwarf)
            return teff >= 1400.0 ? "L" : (teff >= 600.0 ? "T" : "Y");

        string letter;
        double sub;
        if (teff >= 30000.0) { letter = "O"; sub = Math.Clamp((50000.0 - teff) / 20000.0 * 9.5, 2.0, 9.5); }
        else if (teff >= 10000.0) { letter = "B"; sub = Math.Clamp((30000.0 - teff) / 20000.0 * 9.5, 0.0, 9.5); }
        else if (teff >= 7500.0) { letter = "A"; sub = Math.Clamp((10000.0 - teff) / 2500.0 * 9.5, 0.0, 9.5); }
        else if (teff >= 6000.0) { letter = "F"; sub = Math.Clamp((7500.0 - teff) / 1500.0 * 9.5, 0.0, 9.5); }
        else if (teff >= 5200.0) { letter = "G"; sub = Math.Clamp((6000.0 - teff) / 800.0 * 9.5, 0.0, 9.5); }
        else if (teff >= 3700.0) { letter = "K"; sub = Math.Clamp((5200.0 - teff) / 1500.0 * 9.5, 0.0, 9.5); }
        else { letter = "M"; sub = Math.Clamp((3700.0 - teff) / 1400.0 * 9.5, 0.0, 9.5); }

        string lumClass = state switch
        {
            StellarEvolutionState.Supergiant => m0 >= 25.0 ? "Ia" : "Ib",
            StellarEvolutionState.AsymptoticGiant => "II",
            StellarEvolutionState.RedGiant => "III",
            StellarEvolutionState.CoreHeliumBurning => "III",
            StellarEvolutionState.Subgiant => "IV",
            StellarEvolutionState.Protostar => "PMS",
            _ => "V"
        };

        return $"{letter}{(int)Math.Round(sub)}{lumClass}";
    }

    // Harre & Heller (2021) / Pecaut & Mamajek (2013) sRGB chromaticity stops aligned to ClassifySpectrum Teff boundaries
    private static readonly (double Teff, float R, float G, float B)[] SpectralColorStops =
    [
        (2200.0,  1.00f, 0.28f, 0.12f), // M9 — deep crimson-red
        (3000.0,  1.00f, 0.42f, 0.18f), // M5 — vivid red-orange
        (3700.0,  1.00f, 0.60f, 0.26f), // M0/K9 — warm orange-red
        (4500.0,  1.00f, 0.74f, 0.40f), // K4 — rich amber-orange
        (5200.0,  1.00f, 0.85f, 0.56f), // K0/G9 — warm golden-yellow
        (5778.0,  1.00f, 0.92f, 0.74f), // G2 Sun — solar yellow-white
        (6000.0,  1.00f, 0.95f, 0.82f), // F9/G0 — warm ivory
        (6800.0,  0.99f, 0.97f, 0.92f), // F4 — pale yellow-white
        (7500.0,  0.95f, 0.97f, 1.00f), // A9/F0 — crisp white
        (9500.0,  0.80f, 0.88f, 1.00f), // A0 — icy blue-white
        (15000.0, 0.66f, 0.79f, 1.00f), // B5 — bright blue-white
        (25000.0, 0.58f, 0.74f, 1.00f), // B1 — vivid blue
        (35000.0, 0.52f, 0.69f, 1.00f), // O6 — sapphire blue
        (48000.0, 0.46f, 0.64f, 1.00f)  // O2 — deep electric blue
    ];

    // Burrows et al. (2001) L / T / Y brown dwarf sRGB chromaticity stops
    private static readonly (double Teff, float R, float G, float B)[] BrownDwarfColorStops =
    [
        (450.0,  0.44f, 0.14f, 0.34f), // Y dwarf — deep muted magenta-plum
        (950.0,  0.68f, 0.16f, 0.32f), // T dwarf — ruby-magenta
        (1600.0, 0.88f, 0.22f, 0.14f), // L dwarf — deep crimson
        (2300.0, 0.98f, 0.32f, 0.15f)  // L/M boundary — red-orange
    ];

    private static Color SampleColorStops((double Teff, float R, float G, float B)[] stops, double teff)
    {
        if (teff <= stops[0].Teff)
            return new Color(stops[0].R, stops[0].G, stops[0].B, 1.0f);
        int last = stops.Length - 1;
        if (teff >= stops[last].Teff)
            return new Color(stops[last].R, stops[last].G, stops[last].B, 1.0f);

        for (int i = 0; i < last; i++)
        {
            var lo = stops[i];
            var hi = stops[i + 1];
            if (teff <= hi.Teff)
            {
                float t = (float)Math.Clamp((teff - lo.Teff) / Math.Max(hi.Teff - lo.Teff, 1e-6), 0.0, 1.0);
                return new Color(
                    lo.R + (hi.R - lo.R) * t,
                    lo.G + (hi.G - lo.G) * t,
                    lo.B + (hi.B - lo.B) * t,
                    1.0f
                );
            }
        }
        return new Color(stops[last].R, stops[last].G, stops[last].B, 1.0f);
    }

    /// <summary>
    /// Exact IEC 61966-2-1 sRGB-to-linear transfer function for a single channel in [0, 1].
    /// </summary>
    public static float SrgbChannelToLinear(float c)
    {
        float clamped = Math.Clamp(c, 0.0f, 1.0f);
        return clamped <= 0.04045f
            ? clamped / 12.92f
            : MathF.Pow((clamped + 0.055f) / 1.055f, 2.4f);
    }

    /// <summary>
    /// Converts an sRGB <see cref="Color"/> to linear RGB for physically accurate 3D shader/MultiMesh rendering.
    /// </summary>
    public static Color SrgbToLinear(Color c) =>
        new(SrgbChannelToLinear(c.R), SrgbChannelToLinear(c.G), SrgbChannelToLinear(c.B), c.A);

    private static Color ComputeStarColor(double teff, StellarEvolutionState state)
    {
        if (state == StellarEvolutionState.BlackHole)
            return new Color(1.00f, 0.56f, 0.20f, 1.0f);
        if (state == StellarEvolutionState.NeutronStar)
            return new Color(0.48f, 0.82f, 1.00f, 1.0f);
        if (state == StellarEvolutionState.BrownDwarf)
            return SampleColorStops(BrownDwarfColorStops, teff);

        return SampleColorStops(SpectralColorStops, Math.Clamp(teff, 2200.0, 48000.0));
    }

    public static string GetStateDisplayName(StellarEvolutionState state) => state switch
    {
        StellarEvolutionState.Protostar => "Protostar (Pre-MS)",
        StellarEvolutionState.BrownDwarf => "Brown Dwarf",
        StellarEvolutionState.MainSequence => "Main Sequence",
        StellarEvolutionState.Subgiant => "Subgiant (HG)",
        StellarEvolutionState.RedGiant => "Red Giant (RGB)",
        StellarEvolutionState.CoreHeliumBurning => "Core He-Burning (HB/RC)",
        StellarEvolutionState.AsymptoticGiant => "Asymptotic Giant (AGB)",
        StellarEvolutionState.Supergiant => "Supergiant",
        StellarEvolutionState.WhiteDwarf => "White Dwarf",
        StellarEvolutionState.NeutronStar => "Neutron Star",
        StellarEvolutionState.BlackHole => "Black Hole",
        _ => state.ToString()
    };

    public static string FormatRotationPeriod(double periodDays)
    {
        double sec = periodDays * SecondsPerDay;
        if (sec < 1.0)
            return $"{sec * 1000.0:F1} ms";
        if (sec < 120.0)
            return $"{sec:F2} s";
        if (sec < 3600.0)
            return $"{sec / 60.0:F1} min";
        if (periodDays < 2.0)
            return $"{periodDays * 24.0:F2} hr";
        return $"{periodDays:F2} d";
    }

    /// <summary>
    /// Computes bulk elemental composition (Planck 2020 Y_p = 0.247, Peimbert et al. 2007 ΔY/ΔZ = 2.0)
    /// and schematic core/envelope structure for the star's current evolutionary phase.
    /// </summary>
    public static StarInteriorSummary ComputeCompositionAndInterior(StarStats star)
    {
        double z = Math.Clamp(SolarMetallicityZ * Math.Pow(10.0, star.MetallicityFeH), 1e-4, 0.06);
        double y = Math.Clamp(0.247 + 2.0 * z, 0.247, 0.38);
        double x = Math.Max(1.0 - y - z, 0.55);
        double norm = x + y + z;
        x /= norm;
        y /= norm;
        z /= norm;

        switch (star.State)
        {
            case StellarEvolutionState.BlackHole:
                return new StarInteriorSummary([], "Kerr Singularity", "Event Horizon", 0.0);

            case StellarEvolutionState.NeutronStar:
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Neutrons, "n", 0.91),
                        new(CompositionComponent.Hydrogen, "p/e\u207b", 0.06),
                        new(CompositionComponent.IronCrust, "Fe", 0.03)
                    ],
                    "Degenerate n-Core",
                    "Fe Lattice Crust",
                    0.0
                );

            case StellarEvolutionState.WhiteDwarf:
                if (star.CurrentMassSolar < 0.48)
                {
                    return new StarInteriorSummary(
                        [
                            new(CompositionComponent.Helium, "He", 0.97),
                            new(CompositionComponent.Hydrogen, "H", 0.02),
                            new(CompositionComponent.Metals, "Z", 0.01)
                        ],
                        "He Degenerate Core",
                        "Thin H/He Envelope",
                        0.0
                    );
                }
                if (star.CurrentMassSolar > 1.05)
                {
                    return new StarInteriorSummary(
                        [
                            new(CompositionComponent.NeonMagnesium, "O/Ne/Mg", 0.86),
                            new(CompositionComponent.CarbonOxygen, "C/O", 0.12),
                            new(CompositionComponent.Helium, "He", 0.02)
                        ],
                        "O/Ne Degenerate Core",
                        "Thin He/H Layer",
                        0.0
                    );
                }
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.CarbonOxygen, "C/O", 0.96),
                        new(CompositionComponent.Helium, "He", 0.03),
                        new(CompositionComponent.Hydrogen, "H", 0.01)
                    ],
                    "C/O Degenerate Core",
                    "Thin He/H Layer",
                    0.0
                );

            case StellarEvolutionState.BrownDwarf:
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Hydrogen, "H", x),
                        new(CompositionComponent.Helium, "He", y),
                        new(CompositionComponent.Metals, "Z", z)
                    ],
                    "Convective Core (No H-Fus)",
                    "Molecular Envelope",
                    x
                );

            case StellarEvolutionState.Protostar:
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Hydrogen, "H", x),
                        new(CompositionComponent.Helium, "He", y),
                        new(CompositionComponent.Metals, "Z", z)
                    ],
                    "Contracting Core",
                    "Fully Convective",
                    x
                );

            case StellarEvolutionState.MainSequence:
            {
                double tau = Math.Clamp(star.AgeGyr / Math.Max(star.MsLifetimeGyr, 1e-5), 0.0, 1.0);
                double coreH = x * (1.0 - 0.92 * Math.Pow(tau, 1.3));
                double burned = Math.Clamp((x - coreH) * 0.22, 0.0, x * 0.28);
                double xb = x - burned;
                double yb = y + burned;
                string coreLbl = star.InitialMassSolar < 0.35
                    ? "Fully Convective"
                    : (star.InitialMassSolar > 1.3 ? "Convective Core (CNO)" : "Radiative Core (pp)");
                string envLbl = star.InitialMassSolar > 1.3 ? "Radiative Envelope" : "Convective Envelope";
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Hydrogen, "H", xb),
                        new(CompositionComponent.Helium, "He", yb),
                        new(CompositionComponent.Metals, "Z", z)
                    ],
                    coreLbl,
                    envLbl,
                    coreH
                );
            }

            case StellarEvolutionState.Subgiant:
            case StellarEvolutionState.RedGiant:
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Hydrogen, "H", Math.Max(x - 0.16, 0.35)),
                        new(CompositionComponent.Helium, "He", y + 0.16),
                        new(CompositionComponent.Metals, "Z", z)
                    ],
                    "Inert He Core + H Shell",
                    "Deep Convective Env.",
                    0.0
                );

            case StellarEvolutionState.CoreHeliumBurning:
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Hydrogen, "H", Math.Max(x - 0.22, 0.30)),
                        new(CompositionComponent.Helium, "He", y + 0.14),
                        new(CompositionComponent.CarbonOxygen, "C/O", 0.08),
                        new(CompositionComponent.Metals, "Z", z)
                    ],
                    "He-Burning -> C/O Core",
                    "Convective Envelope",
                    0.0
                );

            case StellarEvolutionState.AsymptoticGiant:
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Hydrogen, "H", Math.Max(x - 0.30, 0.22)),
                        new(CompositionComponent.Helium, "He", y + 0.09),
                        new(CompositionComponent.CarbonOxygen, "C/O", 0.21),
                        new(CompositionComponent.Metals, "Z", z)
                    ],
                    "C/O Core + He/H Shells",
                    "Pulsating Envelope",
                    0.0
                );

            default: // Supergiant (onion-shell massive star)
                return new StarInteriorSummary(
                    [
                        new(CompositionComponent.Hydrogen, "H", Math.Max(x - 0.32, 0.25)),
                        new(CompositionComponent.Helium, "He", y + 0.14),
                        new(CompositionComponent.CarbonOxygen, "C/O", 0.13),
                        new(CompositionComponent.NeonMagnesium, "Ne/Si", 0.05),
                        new(CompositionComponent.Metals, "Z", z)
                    ],
                    "Multi-Shell Onion Core",
                    "Extended Supergiant Env.",
                    0.0
                );
        }
    }

    public static double ComputeEscapeVelocityKmS(double massSolar, double radiusSolar, StellarEvolutionState state)
    {
        if (state == StellarEvolutionState.BlackHole)
            return C_Cgs / 1e5;
        if (massSolar <= 0.0 || radiusSolar <= 0.0)
            return 0.0;
        double mG = massSolar * SolarMassG;
        double rCm = radiusSolar * SolarRadiusCm;
        return Math.Sqrt(2.0 * G_Cgs * mG / rCm) / 1e5;
    }

    public static double ComputeMeanDensityGCm3(double massSolar, double radiusSolar)
    {
        if (massSolar <= 0.0 || radiusSolar <= 0.0)
            return 0.0;
        double mG = massSolar * SolarMassG;
        double rCm = radiusSolar * SolarRadiusCm;
        double volCm3 = (4.0 / 3.0) * Math.PI * rCm * rCm * rCm;
        return mG / Math.Max(volCm3, 1e-30);
    }

    /// <summary>
    /// Kopparapu et al. (2013) ApJ 765, 131 Eqs. (2)–(3) conservative habitable zone
    /// (Runaway Greenhouse inner edge to Maximum Greenhouse outer edge).
    /// Returns <c>null</c> for compact remnants and ultra-faint brown dwarfs.
    /// </summary>
    public static (double InnerAu, double OuterAu)? ComputeHabitableZoneAu(StarStats star)
    {
        if (star.State is StellarEvolutionState.BlackHole or StellarEvolutionState.NeutronStar or
            StellarEvolutionState.WhiteDwarf or StellarEvolutionState.BrownDwarf)
        {
            return null;
        }
        if (star.LuminositySolar <= 1e-5 || star.EffectiveTempK < 1800.0)
            return null;

        double tStar = Math.Clamp(star.EffectiveTempK - 5780.0, -3180.0, 1420.0);
        double sIn = 1.107 + 1.332e-4 * tStar + 1.580e-8 * tStar * tStar - 8.308e-12 * tStar * tStar * tStar - 1.931e-15 * tStar * tStar * tStar * tStar;
        double sOut = 0.356 + 6.171e-5 * tStar + 1.698e-9 * tStar * tStar - 3.198e-12 * tStar * tStar * tStar - 5.575e-16 * tStar * tStar * tStar * tStar;
        double dIn = Math.Sqrt(star.LuminositySolar / Math.Max(sIn, 0.05));
        double dOut = Math.Sqrt(star.LuminositySolar / Math.Max(sOut, 0.05));
        return (dIn, dOut);
    }

    /// <summary>
    /// Exact Bardeen, Press &amp; Teukolsky (1972) Eq. (2.21) prograde ISCO radius in units of <c>r_g</c>.
    /// </summary>
    public static double ComputeProgradeIscoRg(double spinAStar)
    {
        double a = Math.Clamp(spinAStar, 0.0, 0.998);
        double z1 = 1.0 + Math.Cbrt(1.0 - a * a) * (Math.Cbrt(1.0 + a) + Math.Cbrt(1.0 - a));
        double z2 = Math.Sqrt(3.0 * a * a + z1 * z1);
        return 3.0 + z2 - Math.Sqrt(Math.Max(0.0, (3.0 - z1) * (3.0 + z1 + 2.0 * z2)));
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double SmoothStep(double e0, double e1, double x)
    {
        double t = Math.Clamp((x - e0) / Math.Max(e1 - e0, 1e-6), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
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
