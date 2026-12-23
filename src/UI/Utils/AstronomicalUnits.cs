using System;
using Godot;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Supported astronomical and simulation length units.
/// At the galaxy cluster level, 1 simulation length unit equals 100 Mpc.
/// </summary>
public enum LengthUnit
{
    Meter,
    Kilometer,
    EarthRadius,
    SolarRadius,
    AstronomicalUnit,
    LightYear,
    Parsec,
    Kiloparsec,
    Megaparsec,
    Gigaparsec,
    GalaxyClusterUnit
}

/// <summary>
/// Exact IAU/SI length constants and back-and-forth conversion utilities.
/// At the galaxy cluster level, <see cref="MpcPerGalaxyClusterUnit"/> = 100 Mpc per world length unit.
/// </summary>
public static class AstronomicalUnits
{
    // ------------------------------------------------------------
    // Base SI / IAU constants (all double precision)
    // ------------------------------------------------------------

    public const double MetersPerKilometer = 1_000.0;
    public const double MetersPerEarthRadius = 6_378_100.0;          // IAU 2015 nominal equatorial R⊕
    public const double MetersPerSolarRadius = 6.957e8;              // IAU 2015 nominal R☉
    public const double MetersPerAU = 149_597_870_700.0;             // IAU 2012 exact
    public const double MetersPerLightYear = 9_460_730_472_580_800.0; // IAU Julian year (365.25 d) exact
    public const double AuPerParsec = 648_000.0 / Math.PI;           // IAU 2015 exact
    public const double MetersPerParsec = MetersPerAU * AuPerParsec;

    public const double LightYearsPerParsec = MetersPerParsec / MetersPerLightYear;
    public const double ParsecsPerLightYear = 1.0 / LightYearsPerParsec;

    public const double ParsecsPerKpc = 1e3;
    public const double ParsecsPerMpc = 1e6;
    public const double ParsecsPerGpc = 1e9;

    // Galaxy cluster map scale: 1 length unit = 100 Mpc
    public const double MpcPerGalaxyClusterUnit = 100.0;
    public const double ParsecsPerGalaxyClusterUnit = MpcPerGalaxyClusterUnit * ParsecsPerMpc;
    public const double MetersPerGalaxyClusterUnit = ParsecsPerGalaxyClusterUnit * MetersPerParsec;

    // Cosmological / astrophysical constants
    public const double UniverseAgeGyr = 13.0;
    public const double KilogramsPerSolarMass = 1.98847e30;
    public const double KelvinPerKeV = 1.160451812e7;
    public const double ErgPerSecondPerSolarLuminosity = 3.828e33;

    // ------------------------------------------------------------
    // General unit converters
    // ------------------------------------------------------------

    public static double ConvertLength(double value, LengthUnit from, LengthUnit to)
    {
        if (from == to)
            return value;

        return FromMeters(ToMeters(value, from), to);
    }

    public static Vector3 ConvertVector(Vector3 value, LengthUnit from, LengthUnit to)
    {
        if (from == to)
            return value;

        float factor = (float)ConvertLength(1.0, from, to);
        return value * factor;
    }

    public static double ToMeters(double value, LengthUnit unit) => unit switch
    {
        LengthUnit.Meter => value,
        LengthUnit.Kilometer => value * MetersPerKilometer,
        LengthUnit.EarthRadius => value * MetersPerEarthRadius,
        LengthUnit.SolarRadius => value * MetersPerSolarRadius,
        LengthUnit.AstronomicalUnit => value * MetersPerAU,
        LengthUnit.LightYear => value * MetersPerLightYear,
        LengthUnit.Parsec => value * MetersPerParsec,
        LengthUnit.Kiloparsec => value * MetersPerParsec * ParsecsPerKpc,
        LengthUnit.Megaparsec => value * MetersPerParsec * ParsecsPerMpc,
        LengthUnit.Gigaparsec => value * MetersPerParsec * ParsecsPerGpc,
        LengthUnit.GalaxyClusterUnit => value * MetersPerGalaxyClusterUnit,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length unit.")
    };

    public static double FromMeters(double meters, LengthUnit unit) => unit switch
    {
        LengthUnit.Meter => meters,
        LengthUnit.Kilometer => meters / MetersPerKilometer,
        LengthUnit.EarthRadius => meters / MetersPerEarthRadius,
        LengthUnit.SolarRadius => meters / MetersPerSolarRadius,
        LengthUnit.AstronomicalUnit => meters / MetersPerAU,
        LengthUnit.LightYear => meters / MetersPerLightYear,
        LengthUnit.Parsec => meters / MetersPerParsec,
        LengthUnit.Kiloparsec => meters / (MetersPerParsec * ParsecsPerKpc),
        LengthUnit.Megaparsec => meters / (MetersPerParsec * ParsecsPerMpc),
        LengthUnit.Gigaparsec => meters / (MetersPerParsec * ParsecsPerGpc),
        LengthUnit.GalaxyClusterUnit => meters / MetersPerGalaxyClusterUnit,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length unit.")
    };

    public static double ToParsecs(double value, LengthUnit unit) =>
        FromMeters(ToMeters(value, unit), LengthUnit.Parsec);

    public static double FromParsecs(double parsecs, LengthUnit unit) =>
        FromMeters(ToMeters(parsecs, LengthUnit.Parsec), unit);

    public static string GetSymbol(LengthUnit unit) => unit switch
    {
        LengthUnit.Meter => "m",
        LengthUnit.Kilometer => "km",
        LengthUnit.EarthRadius => "R\u2295",
        LengthUnit.SolarRadius => "R\u2609",
        LengthUnit.AstronomicalUnit => "AU",
        LengthUnit.LightYear => "ly",
        LengthUnit.Parsec => "pc",
        LengthUnit.Kiloparsec => "kpc",
        LengthUnit.Megaparsec => "Mpc",
        LengthUnit.Gigaparsec => "Gpc",
        LengthUnit.GalaxyClusterUnit => "u",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unsupported length unit.")
    };

    // ------------------------------------------------------------
    // Galaxy cluster level (1 unit = 100 Mpc)
    // ------------------------------------------------------------

    public static double ClusterUnitsToMpc(double units) => units * MpcPerGalaxyClusterUnit;
    public static double MpcToClusterUnits(double mpc) => mpc / MpcPerGalaxyClusterUnit;

    public static Vector3 ClusterUnitsToMpc(Vector3 units) => units * (float)MpcPerGalaxyClusterUnit;
    public static Vector3 MpcToClusterUnits(Vector3 mpc) => mpc / (float)MpcPerGalaxyClusterUnit;

    public static double ClusterUnitsToGpc(double units) => MpcToGpc(ClusterUnitsToMpc(units));
    public static double GpcToClusterUnits(double gpc) => MpcToClusterUnits(GpcToMpc(gpc));

    public static Vector3 ClusterUnitsToGpc(Vector3 units) => units * (float)(MpcPerGalaxyClusterUnit / 1000.0);
    public static Vector3 GpcToClusterUnits(Vector3 gpc) => gpc / (float)(MpcPerGalaxyClusterUnit / 1000.0);

    public static double ClusterUnitsToKpc(double units) => MpcToKpc(ClusterUnitsToMpc(units));
    public static double KpcToClusterUnits(double kpc) => MpcToClusterUnits(KpcToMpc(kpc));

    public static double ClusterUnitsToParsecs(double units) => units * ParsecsPerGalaxyClusterUnit;
    public static double ParsecsToClusterUnits(double parsecs) => parsecs / ParsecsPerGalaxyClusterUnit;

    public static double ClusterUnitsToLightYears(double units) => MpcToLy(ClusterUnitsToMpc(units));
    public static double LightYearsToClusterUnits(double ly) => MpcToClusterUnits(LyToMpc(ly));

    public static double ClusterUnitsToMly(double units) => MpcToMly(ClusterUnitsToMpc(units));
    public static double MlyToClusterUnits(double mly) => MpcToClusterUnits(MlyToMpc(mly));

    // ------------------------------------------------------------
    // Parsec prefixes
    // ------------------------------------------------------------

    public static double PcToKpc(double pc) => pc / 1e3;
    public static double KpcToPc(double kpc) => kpc * 1e3;

    public static double PcToMpc(double pc) => pc / 1e6;
    public static double MpcToPc(double mpc) => mpc * 1e6;

    public static double PcToGpc(double pc) => pc / 1e9;
    public static double GpcToPc(double gpc) => gpc * 1e9;

    public static double KpcToMpc(double kpc) => kpc / 1e3;
    public static double MpcToKpc(double mpc) => mpc * 1e3;

    public static double MpcToGpc(double mpc) => mpc / 1e3;
    public static double GpcToMpc(double gpc) => gpc * 1e3;

    // ------------------------------------------------------------
    // Parsec <-> Light-year
    // ------------------------------------------------------------

    public static double PcToLy(double pc) => pc * LightYearsPerParsec;
    public static double LyToPc(double ly) => ly * ParsecsPerLightYear;

    public static double KpcToKly(double kpc) => kpc * LightYearsPerParsec;
    public static double KlyToKpc(double kly) => kly * ParsecsPerLightYear;

    public static double MpcToMly(double mpc) => mpc * LightYearsPerParsec;
    public static double MlyToMpc(double mly) => mly * ParsecsPerLightYear;

    public static double MpcToLy(double mpc) => mpc * ParsecsPerMpc * LightYearsPerParsec;
    public static double LyToMpc(double ly) => (ly * ParsecsPerLightYear) / ParsecsPerMpc;

    public static double GpcToGly(double gpc) => gpc * LightYearsPerParsec;
    public static double GlyToGpc(double gly) => gly * ParsecsPerLightYear;

    // ------------------------------------------------------------
    // Solar system / stellar / metric
    // ------------------------------------------------------------

    public static double AuToPc(double au) => au / AuPerParsec;
    public static double PcToAu(double pc) => pc * AuPerParsec;

    public static double AuToLy(double au) => (au * MetersPerAU) / MetersPerLightYear;
    public static double LyToAu(double ly) => (ly * MetersPerLightYear) / MetersPerAU;

    public static double AuToKm(double au) => (au * MetersPerAU) / MetersPerKilometer;
    public static double KmToAu(double km) => (km * MetersPerKilometer) / MetersPerAU;

    public static double AuToMeters(double au) => au * MetersPerAU;
    public static double MetersToAu(double meters) => meters / MetersPerAU;

    public static double SolarRadiiToAu(double solarRadii) => (solarRadii * MetersPerSolarRadius) / MetersPerAU;
    public static double AuToSolarRadii(double au) => (au * MetersPerAU) / MetersPerSolarRadius;

    public static double SolarRadiiToKm(double solarRadii) => (solarRadii * MetersPerSolarRadius) / MetersPerKilometer;
    public static double KmToSolarRadii(double km) => (km * MetersPerKilometer) / MetersPerSolarRadius;

    public static double EarthRadiiToKm(double earthRadii) => (earthRadii * MetersPerEarthRadius) / MetersPerKilometer;
    public static double KmToEarthRadii(double km) => (km * MetersPerKilometer) / MetersPerEarthRadius;

    public static double EarthRadiiToSolarRadii(double earthRadii) =>
        (earthRadii * MetersPerEarthRadius) / MetersPerSolarRadius;

    public static double SolarRadiiToEarthRadii(double solarRadii) =>
        (solarRadii * MetersPerSolarRadius) / MetersPerEarthRadius;

    public static double KmToMeters(double km) => km * MetersPerKilometer;
    public static double MetersToKm(double meters) => meters / MetersPerKilometer;

    public static double PcToMeters(double pc) => pc * MetersPerParsec;
    public static double MetersToPc(double meters) => meters / MetersPerParsec;

    public static double LyToMeters(double ly) => ly * MetersPerLightYear;
    public static double MetersToLy(double meters) => meters / MetersPerLightYear;

    // ------------------------------------------------------------
    // Time, mass, temperature & luminosity
    // ------------------------------------------------------------

    public static double GyrToMyr(double gyr) => gyr * 1_000.0;
    public static double MyrToGyr(double myr) => myr / 1_000.0;

    public static double GyrToYears(double gyr) => gyr * 1e9;
    public static double YearsToGyr(double years) => years / 1e9;

    public static double KeVToKelvin(double keV) => keV * KelvinPerKeV;
    public static double KelvinToKeV(double kelvin) => kelvin / KelvinPerKeV;

    public static double SolarMassToKg(double solarMasses) => solarMasses * KilogramsPerSolarMass;
    public static double KgToSolarMass(double kg) => kg / KilogramsPerSolarMass;

    public static double ErgSToSolarLuminosity(double ergPerSec) => ergPerSec / ErgPerSecondPerSolarLuminosity;
    public static double SolarLuminosityToErgS(double solarLuminosities) => solarLuminosities * ErgPerSecondPerSolarLuminosity;

    // ------------------------------------------------------------
    // Formatting helpers
    // ------------------------------------------------------------

    public static string FormatScientific(double value, int decimals = 2)
    {
        if (value == 0.0 || double.IsNaN(value) || double.IsInfinity(value))
            return value.ToString($"F{decimals}");

        int exp = (int)Math.Floor(Math.Log10(Math.Abs(value)));
        double mantissa = value / Math.Pow(10.0, exp);
        return $"{mantissa.ToString($"F{decimals}")}e{exp}";
    }

    public static string FormatSolarMass(double solarMasses, int decimals = 2) =>
        $"{FormatScientific(solarMasses, decimals)} M\u2609";

    public static string FormatTemperatureKeV(double keV) =>
        $"{keV:F2} keV ({FormatScientific(KeVToKelvin(keV), 2)} K)";

    public static string FormatScientificMath(double value, int decimals = 2)
    {
        if (value == 0.0 || double.IsNaN(value) || double.IsInfinity(value))
            return value.ToString($"F{decimals}");

        int exp = (int)Math.Floor(Math.Log10(Math.Abs(value)));
        double mantissa = value / Math.Pow(10.0, exp);
        return $"{mantissa.ToString($"F{decimals}")} \u00d7 10^{{{exp}}}";
    }

    public static string FormatSolarMassMath(double solarMasses, int decimals = 2) =>
        $"{FormatScientificMath(solarMasses, decimals)} M_\u2609";

    public static string FormatTemperatureKeVMath(double keV) =>
        $"{keV:F2} keV ({FormatScientificMath(KeVToKelvin(keV), 2)} K)";

    public static string FormatParsecScale(double mpc, int decimals = 2)
    {
        double abs = Math.Abs(mpc);
        string fmt = $"F{decimals}";

        if (abs >= 1000.0)
            return $"{MpcToGpc(mpc).ToString(fmt)} Gpc";
        if (abs >= 1.0)
            return $"{mpc.ToString(fmt)} Mpc";
        if (abs >= 1e-3)
            return $"{MpcToKpc(mpc).ToString(fmt)} kpc";
        if (abs >= 1e-6 || abs == 0.0)
            return $"{MpcToPc(mpc).ToString(fmt)} pc";

        return $"{MpcToPc(mpc):0.##e+0} pc";
    }

    public static string FormatLightYearScale(double mly, int decimals = 2)
    {
        double abs = Math.Abs(mly);
        string fmt = $"F{decimals}";

        if (abs >= 1000.0)
            return $"{(mly / 1000.0).ToString(fmt)} Gly";
        if (abs >= 1.0)
            return $"{mly.ToString(fmt)} Mly";
        if (abs >= 1e-3)
            return $"{(mly * 1000.0).ToString(fmt)} kly";

        return $"{(mly * 1e6).ToString(fmt)} ly";
    }

    public static string FormatVectorMpc(Vector3 mpc, int decimals = 1)
    {
        string fmt = $"F{decimals}";
        return $"({mpc.X.ToString(fmt)}, {mpc.Y.ToString(fmt)}, {mpc.Z.ToString(fmt)}) Mpc";
    }

    public static string FormatSpeedParsecScale(double mpcPerSec, int decimals = 2)
    {
        double abs = Math.Abs(mpcPerSec);
        if (abs <= 0.0 || double.IsNaN(abs) || double.IsInfinity(abs))
            return "0.0 km/s";

        string fmt = $"F{decimals}";
        if (abs >= 1000.0)
            return $"{MpcToGpc(mpcPerSec).ToString(fmt)} Gpc/s";
        if (abs >= 1.0)
            return $"{mpcPerSec.ToString(fmt)} Mpc/s";
        if (abs >= 1e-3)
            return $"{MpcToKpc(mpcPerSec).ToString(fmt)} kpc/s";
        if (abs >= 1e-8)
            return $"{MpcToPc(mpcPerSec).ToString(fmt)} pc/s";
        if (abs >= 1e-11)
        {
            double auPerSec = mpcPerSec * ParsecsPerMpc * AuPerParsec;
            return $"{auPerSec.ToString(fmt)} AU/s";
        }

        double kmPerSec = mpcPerSec * ParsecsPerMpc * (MetersPerParsec / MetersPerKilometer);
        return $"{kmPerSec:F1} km/s";
    }
}
