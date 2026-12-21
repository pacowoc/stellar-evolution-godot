using System;
using Godot;
using StellarEvolution.UI.Utils;
using StellarEvolution.UniverseMap;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Accretion state of a galaxy's central massive black hole (Narayan &amp; Yi 1995; Ho 2008).
/// </summary>
public enum SmbhAccretionRegime
{
    QuiescentAdaf = 0,
    Liner = 1,
    Seyfert = 2,
    LuminousQuasar = 3
}

/// <summary>
/// Complete relativistic and observational state of a galaxy's central supermassive,
/// intermediate-mass, or ultramassive black hole.
/// </summary>
public readonly record struct SmbhStats(
    ulong Seed,
    string Name,
    string Classification,
    double MassSolar,
    double SpinAStar,
    double AngularMomentumCgs,
    double SchwarzschildRadiusKm,
    double EventHorizonRadiusKm,
    double IscoRadiusRg,
    double IscoRadiusKm,
    double ShadowRadiusKm,
    double RadiativeEfficiency,
    double EddingtonLuminosityErgS,
    double EddingtonRatio,
    double BolometricLuminosityErgS,
    double AccretionRateSolarPerYr,
    double PeakDiskTempK,
    double BulgeVelocityDispersionKmS,
    double SphereOfInfluencePc,
    bool HasRelativisticJet,
    SmbhAccretionRegime Regime,
    Basis SpinOrientation,
    Color DiskInnerColor,
    Color DiskOuterColor,
    float DiskIntensity
);

/// <summary>
/// Deterministic scientific model of a galaxy's central black hole grounded in peer-reviewed
/// relations:
/// <list type="bullet">
///   <item>Mass scaling: Kormendy &amp; Ho (2013) Eq. (10) <c>M_BH - M_bulge</c>; Reines &amp; Volonteri (2015)
///         Eq. (4) for bulgeless/irregular galaxies; King (2016) viscous accretion upper limit.</item>
///   <item>Kerr geometry: Thorne (1974) spin limit <c>a_* &lt;= 0.998</c>; Bardeen, Press &amp; Teukolsky (1972)
///         Eq. (2.21) <c>R_ISCO(a_*)</c>; Novikov &amp; Thorne (1973) radiative efficiency <c>η(a_*)</c>;
///         EHT Collaboration (2019) black-hole shadow <c>√27 r_g</c>.</item>
///   <item>Accretion physics: Shakura &amp; Sunyaev (1973) peak disk temperature; Narayan &amp; Yi (1995) ADAF;
///         Ho (2008) low-luminosity AGN; Blandford &amp; Znajek (1977) spin-powered jets.</item>
///   <item>Sphere of influence: Peebles (1972) <c>R_infl = G M_BH / σ²</c> with Kormendy &amp; Ho (2013)
///         <c>M_BH - σ</c> relation.</item>
/// </list>
/// </summary>
public static class SupermassiveBlackHoleModel
{
    private const double G_Cgs = 6.67430e-8;
    private const double C_Cgs = 2.99792458e10;
    private const double SolarMassG = 1.98847e33;
    private const double StefanBoltzmannCgs = 5.670374419e-5;
    private const double SecondsPerJulianYear = 31_557_600.0;
    private const double SchwarzschildKmPerSolarMass = 2.95325;
    private const double EddingtonErgSPerSolarMass = 1.257e38;
    private const double MaxViscousMassSolar = 6.6e10; // King (2016)
    private const double KmPerAu = 149_597_870.7;
    private const double KmPerMpc = 3.085677581491367e10; // milliparsec (10^-3 pc)

    public static SmbhStats GenerateForGalaxy(GalaxySceneSnapshot snapshot)
    {
        ulong seed = DeterministicHash.Combine(snapshot.Seed, 0xB1AC401E5EED7777UL);
        ulong state = seed;

        double mStar = Math.Max(snapshot.StellarMassSolar, 1e6);
        double bToT = Math.Clamp(snapshot.Structure.BulgeToTotal, 0.0, 1.0);
        bool isIrregular = snapshot.Morphology == "Irregular (Irr)";
        bool hasDisk = !isIrregular && (1.0 - bToT) > 0.01 && snapshot.Structure.DiskScaleLengthKpc > 0.01;
        double mBulge = mStar * bToT;

        // 1. Black hole mass: Kormendy & Ho (2013) Eq. (10) or Reines & Volonteri (2015) Eq. (4)
        double mBh;
        if (!isIrregular && bToT >= 0.08 && mBulge >= 1e7)
        {
            double pseudoFactor = bToT < 0.25 ? 0.35 : 1.0;
            double scatterDex = SampleNormal(ref state) * 0.28;
            mBh = 0.49e9 * Math.Pow(mBulge / 1e11, 1.16) * pseudoFactor * Math.Pow(10.0, scatterDex);
        }
        else
        {
            double scatterDex = SampleNormal(ref state) * 0.35;
            double logMbh = 7.45 + 1.05 * Math.Log10(mStar / 1e11) + scatterDex;
            mBh = Math.Pow(10.0, logMbh);
        }
        mBh = Math.Clamp(mBh, 1e3, MaxViscousMassSolar);

        string classification = mBh < 1e5
            ? "Intermediate-Mass Black Hole"
            : (mBh >= 1e10 ? "Ultramassive Black Hole" : "Supermassive Black Hole");
        string name = $"{snapshot.Name} A*";

        // 2. Dimensionless Kerr spin a_* capped at Thorne (1974) limit 0.998
        double spin = hasDisk
            ? 0.62 + (0.998 - 0.62) * Math.Pow(NextU01(ref state), 0.72)
            : 0.25 + (0.960 - 0.25) * Math.Pow(NextU01(ref state), 0.85);
        spin = Math.Clamp(spin, 0.15, 0.998);

        // 3. Relativistic radii (Bardeen, Press & Teukolsky 1972 Eq. 2.21; EHT 2019)
        double z1 = 1.0 + Math.Cbrt(1.0 - spin * spin) * (Math.Cbrt(1.0 + spin) + Math.Cbrt(1.0 - spin));
        double z2 = Math.Sqrt(3.0 * spin * spin + z1 * z1);
        double rIscoRg = 3.0 + z2 - Math.Sqrt(Math.Max(0.0, (3.0 - z1) * (3.0 + z1 + 2.0 * z2)));
        double efficiency = 1.0 - Math.Sqrt(Math.Max(1e-6, 1.0 - 2.0 / (3.0 * rIscoRg)));

        double rsKm = SchwarzschildKmPerSolarMass * mBh;
        double rgKm = 0.5 * rsKm;
        double rPlusKm = rgKm * (1.0 + Math.Sqrt(Math.Max(0.0, 1.0 - spin * spin)));
        double rIscoKm = rIscoRg * rgKm;
        double rShadowKm = Math.Sqrt(27.0) * rgKm;

        // 4. Accretion regime & Eddington ratio driven by galaxy SFR / gas supply
        double sfActivity = Math.Clamp(Math.Log10(1.0 + Math.Max(snapshot.StarFormationRate, 0.0) * 6.0) / 1.5, 0.0, 1.0);
        double uRegime = NextU01(ref state);
        SmbhAccretionRegime regime;
        double eddRatio;
        if (sfActivity > 0.72 && uRegime < 0.07)
        {
            regime = SmbhAccretionRegime.LuminousQuasar;
            eddRatio = Math.Pow(10.0, -1.0 + 0.875 * NextU01(ref state)); // 0.1 - 0.75
        }
        else if (sfActivity > 0.45 && uRegime < 0.24)
        {
            regime = SmbhAccretionRegime.Seyfert;
            eddRatio = Math.Pow(10.0, -2.0 + 1.0 * NextU01(ref state)); // 0.01 - 0.1
        }
        else if (sfActivity > 0.20 && uRegime < 0.50)
        {
            regime = SmbhAccretionRegime.Liner;
            eddRatio = Math.Pow(10.0, -4.0 + 2.0 * NextU01(ref state)); // 1e-4 - 1e-2
        }
        else
        {
            regime = SmbhAccretionRegime.QuiescentAdaf;
            eddRatio = Math.Pow(10.0, -8.0 + 4.0 * NextU01(ref state)); // 1e-8 - 1e-4
        }

        double lEdd = EddingtonErgSPerSolarMass * mBh;
        double lBol = eddRatio * lEdd;
        double mDotGS = lBol / Math.Max(efficiency * C_Cgs * C_Cgs, 1e-12);
        double mDotSolarYr = mDotGS * SecondsPerJulianYear / SolarMassG;

        // Shakura & Sunyaev (1973) peak inner thin-disk effective temperature
        double mBhG = mBh * SolarMassG;
        double rIscoCm = rIscoKm * 1e5;
        double fluxTerm = (3.0 * G_Cgs * mBhG * mDotGS) / (8.0 * Math.PI * StefanBoltzmannCgs * rIscoCm * rIscoCm * rIscoCm);
        double tPeakK = Math.Clamp(0.488 * Math.Pow(Math.Max(fluxTerm, 0.0), 0.25), 50.0, 5e6);

        // 5. Kormendy & Ho (2013) M_BH - σ & Peebles (1972) gravitational sphere of influence
        double sigmaKmS = Math.Clamp(200.0 * Math.Pow(mBh / 3.09e8, 1.0 / 4.38), 20.0, 480.0);
        double rInflPc = 4.30091e-3 * mBh / (sigmaKmS * sigmaKmS);

        // 6. Blandford & Znajek (1977) relativistic jet condition
        bool radioMode = !hasDisk && mBh > 5e8 && eddRatio < 1e-2;
        bool radioLoudAgn = eddRatio > 0.05 && NextU01(ref state) < 0.35;
        bool hasJet = spin > 0.72 && (radioMode || radioLoudAgn);

        // 7. Accretion disk visual palette & spin axis orientation
        (Color innerCol, Color outerCol, float intensity) = regime switch
        {
            SmbhAccretionRegime.LuminousQuasar => (
                new Color(0.82f, 0.92f, 1.00f, 1.0f),
                new Color(1.00f, 0.62f, 0.24f, 1.0f),
                2.6f
            ),
            SmbhAccretionRegime.Seyfert => (
                new Color(1.00f, 0.93f, 0.78f, 1.0f),
                new Color(0.98f, 0.46f, 0.16f, 1.0f),
                2.0f
            ),
            SmbhAccretionRegime.Liner => (
                new Color(1.00f, 0.80f, 0.48f, 1.0f),
                new Color(0.86f, 0.32f, 0.10f, 1.0f),
                1.5f
            ),
            _ => (
                new Color(1.00f, 0.72f, 0.36f, 1.0f),
                new Color(0.68f, 0.22f, 0.06f, 1.0f),
                1.15f
            )
        };

        Basis orientation;
        if (hasDisk)
        {
            float tiltX = (float)((NextU01(ref state) - 0.5) * 2.0 * (12.0 * (Math.PI / 180.0)));
            float tiltZ = (float)((NextU01(ref state) - 0.5) * 2.0 * (12.0 * (Math.PI / 180.0)));
            float yaw = (float)(NextU01(ref state) * MathF.Tau);
            orientation = Basis.FromEuler(new Vector3(tiltX, yaw, tiltZ), EulerOrder.Yxz);
        }
        else
        {
            float pitch = (float)((NextU01(ref state) - 0.5) * MathF.PI);
            float yaw = (float)(NextU01(ref state) * MathF.Tau);
            float roll = (float)((NextU01(ref state) - 0.5) * MathF.PI);
            orientation = Basis.FromEuler(new Vector3(pitch, yaw, roll), EulerOrder.Yxz);
        }

        double angularMomentumCgs = spin * G_Cgs * mBhG * mBhG / C_Cgs;

        return new SmbhStats(
            Seed: seed,
            Name: name,
            Classification: classification,
            MassSolar: mBh,
            SpinAStar: spin,
            AngularMomentumCgs: angularMomentumCgs,
            SchwarzschildRadiusKm: rsKm,
            EventHorizonRadiusKm: rPlusKm,
            IscoRadiusRg: rIscoRg,
            IscoRadiusKm: rIscoKm,
            ShadowRadiusKm: rShadowKm,
            RadiativeEfficiency: efficiency,
            EddingtonLuminosityErgS: lEdd,
            EddingtonRatio: eddRatio,
            BolometricLuminosityErgS: lBol,
            AccretionRateSolarPerYr: mDotSolarYr,
            PeakDiskTempK: tPeakK,
            BulgeVelocityDispersionKmS: sigmaKmS,
            SphereOfInfluencePc: rInflPc,
            HasRelativisticJet: hasJet,
            Regime: regime,
            SpinOrientation: orientation,
            DiskInnerColor: innerCol,
            DiskOuterColor: outerCol,
            DiskIntensity: intensity
        );
    }

    public static string GetRegimeDisplayName(SmbhAccretionRegime regime) => regime switch
    {
        SmbhAccretionRegime.LuminousQuasar => "Luminous Quasar (Thin Disk)",
        SmbhAccretionRegime.Seyfert => "Seyfert AGN (Thin Disk)",
        SmbhAccretionRegime.Liner => "LINER (Low-Luminosity AGN)",
        _ => "Quiescent ADAF"
    };

    public static string FormatRelativisticRadius(double km)
    {
        if (km >= KmPerMpc * 0.5)
        {
            return $"{km / KmPerMpc:F3} mpc";
        }
        if (km >= KmPerAu * 0.05)
        {
            return $"{km / KmPerAu:F2} AU";
        }
        return $"{km:N0} km";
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
