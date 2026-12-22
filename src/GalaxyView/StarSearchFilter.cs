using System;
using System.Collections.Generic;
using System.Globalization;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Sort ordering for active-star search results.
/// </summary>
public enum StarSortMode
{
    Distance,
    Brightness,
    Mass,
    Temperature,
    Luminosity,
    Age
}

/// <summary>
/// Parsed search query combining free-text scientific condition expressions with
/// optional structured spectral/state/habitable-zone overrides.
/// </summary>
public sealed class StarSearchQuery
{
    internal enum NumericOp
    {
        Greater,
        GreaterOrEqual,
        Less,
        LessOrEqual,
        Equal,
        NotEqual,
        Range
    }

    internal enum NumericField
    {
        Mass,
        InitialMass,
        Temperature,
        Luminosity,
        Radius,
        AbsoluteMagV,
        Age,
        MetallicityFeH,
        AlphaOverFe,
        LogG,
        SpinAStar,
        RotationPeriodDays,
        EquatorialVelocityKmS,
        DistancePc
    }

    internal readonly record struct NumericCondition(
        NumericField Field,
        NumericOp Op,
        double ValueA,
        double ValueB
    );

    internal readonly record struct SpecCondition(string Value);
    internal readonly record struct NameCondition(string Value);

    public required string RawText { get; init; }
    public required string? SpectralBucket { get; init; }
    public required StellarEvolutionState? StateFilter { get; init; }
    public required bool HabitableZoneOnly { get; init; }
    public required StarSortMode SortMode { get; init; }
    public required int InvalidTokenCount { get; init; }

    internal NumericCondition[] NumericConditions { get; init; } = [];
    internal SpecCondition[] SpecConditions { get; init; } = [];
    internal StellarEvolutionState?[] ExactStateConditions { get; init; } = [];
    internal string[] StateTextConditions { get; init; } = [];
    internal bool? HzCondition { get; init; }
    internal NameCondition[] NameConditions { get; init; } = [];
    internal string[] BareTokens { get; init; } = [];

    public bool HasActiveFilter =>
        NumericConditions.Length > 0 ||
        SpecConditions.Length > 0 ||
        ExactStateConditions.Length > 0 ||
        StateTextConditions.Length > 0 ||
        HzCondition.HasValue ||
        NameConditions.Length > 0 ||
        BareTokens.Length > 0 ||
        !string.IsNullOrEmpty(SpectralBucket) ||
        StateFilter.HasValue ||
        HabitableZoneOnly;
}

/// <summary>
/// Parses and evaluates condition queries against live streamed <see cref="StarStats"/> entries.
/// Supports numeric comparisons (<c>m&gt;2</c>, <c>t&lt;4500</c>, <c>mv&lt;=0</c>, <c>l:10..1000</c>),
/// categorical filters (<c>spec:G</c>, <c>state:wd</c>, <c>hz</c>, <c>name:vel</c>), and bare tokens.
/// </summary>
public static class StarSearchFilter
{
    public static StarSearchQuery Parse(
        string text,
        string? spectralBucket,
        StellarEvolutionState? stateFilter,
        bool hzOnly,
        StarSortMode sortMode)
    {
        var numeric = new List<StarSearchQuery.NumericCondition>();
        var spec = new List<StarSearchQuery.SpecCondition>();
        var exactStates = new List<StellarEvolutionState?>();
        var stateTexts = new List<string>();
        bool? hzCond = null;
        var names = new List<StarSearchQuery.NameCondition>();
        var bare = new List<string>();
        int invalidCount = 0;

        string[] tokens = Tokenize(text);
        for (int i = 0; i < tokens.Length; i++)
        {
            string tok = tokens[i].Trim();
            if (tok.Length == 0)
                continue;

            string lower = tok.ToLowerInvariant();
            if (lower is "hz" or "hz:yes" or "hz:true" or "hz:1")
            {
                hzCond = true;
                continue;
            }
            if (lower is "hz:no" or "hz:false" or "hz:0")
            {
                hzCond = false;
                continue;
            }

            if (TryParseCategorical(tok, spec, exactStates, stateTexts, names, ref invalidCount))
                continue;

            if (TryParseNumeric(tok, out StarSearchQuery.NumericCondition cond, out bool looksNumeric))
            {
                numeric.Add(cond);
                continue;
            }

            if (looksNumeric)
            {
                invalidCount++;
                continue;
            }

            bare.Add(tok);
        }

        string? cleanBucket = string.IsNullOrWhiteSpace(spectralBucket) ? null : spectralBucket.Trim().ToUpperInvariant();

        return new StarSearchQuery
        {
            RawText = text ?? string.Empty,
            SpectralBucket = cleanBucket,
            StateFilter = stateFilter,
            HabitableZoneOnly = hzOnly,
            SortMode = sortMode,
            InvalidTokenCount = invalidCount,
            NumericConditions = [.. numeric],
            SpecConditions = [.. spec],
            ExactStateConditions = [.. exactStates],
            StateTextConditions = [.. stateTexts],
            HzCondition = hzCond,
            NameConditions = [.. names],
            BareTokens = [.. bare]
        };
    }

    public static bool Matches(in StarStats star, float distancePc, StarSearchQuery query)
    {
        // Structured UI filters first (cheapest checks)
        if (query.StateFilter.HasValue && star.State != query.StateFilter.Value)
            return false;

        if (query.SpectralBucket != null && !MatchesSpectralBucket(star, query.SpectralBucket))
            return false;

        bool? hasHz = null;
        if (query.HabitableZoneOnly || query.HzCondition.HasValue)
        {
            hasHz = StellarEvolutionModel.ComputeHabitableZoneAu(star).HasValue;
            if (query.HabitableZoneOnly && !hasHz.Value)
                return false;
            if (query.HzCondition.HasValue && hasHz.Value != query.HzCondition.Value)
                return false;
        }

        // Numeric condition expressions
        for (int i = 0; i < query.NumericConditions.Length; i++)
        {
            StarSearchQuery.NumericCondition c = query.NumericConditions[i];
            double val = GetNumericFieldValue(star, distancePc, c.Field);
            if (!EvaluateNumeric(val, c))
                return false;
        }

        // Categorical predicates
        for (int i = 0; i < query.SpecConditions.Length; i++)
        {
            if (!star.SpectralClass.Contains(query.SpecConditions[i].Value, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        for (int i = 0; i < query.ExactStateConditions.Length; i++)
        {
            StellarEvolutionState? target = query.ExactStateConditions[i];
            if (target.HasValue && star.State != target.Value)
                return false;
        }

        if (query.StateTextConditions.Length > 0)
        {
            string display = StellarEvolutionModel.GetStateDisplayName(star.State);
            for (int i = 0; i < query.StateTextConditions.Length; i++)
            {
                if (!display.Contains(query.StateTextConditions[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        string? cachedName = null;
        if (query.NameConditions.Length > 0)
        {
            cachedName = CelestialNameGenerator.Generate(star.Seed);
            for (int i = 0; i < query.NameConditions.Length; i++)
            {
                if (!cachedName.Contains(query.NameConditions[i].Value, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        // Bare tokens (shorthand bucket/state, spectral class, state name, or lazy star name fallback)
        if (query.BareTokens.Length > 0)
        {
            string stateDisplay = StellarEvolutionModel.GetStateDisplayName(star.State);
            for (int i = 0; i < query.BareTokens.Length; i++)
            {
                string tok = query.BareTokens[i];
                string upper = tok.ToUpperInvariant();

                if (IsSpectralShorthand(upper) && MatchesSpectralBucket(star, upper))
                    continue;

                if (TryParseStateShorthand(tok, out StellarEvolutionState shorthandState) && star.State == shorthandState)
                    continue;

                if (star.SpectralClass.Contains(tok, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (stateDisplay.Contains(tok, StringComparison.OrdinalIgnoreCase))
                    continue;

                cachedName ??= CelestialNameGenerator.Generate(star.Seed);
                if (cachedName.Contains(tok, StringComparison.OrdinalIgnoreCase))
                    continue;

                return false;
            }
        }

        return true;
    }

    public static int CompareEntries(ActiveStarEntry a, ActiveStarEntry b, StarSortMode mode)
    {
        return mode switch
        {
            StarSortMode.Distance => a.DistancePc.CompareTo(b.DistancePc),
            StarSortMode.Brightness => CompareBrightness(a.Star, b.Star),
            StarSortMode.Mass => b.Star.CurrentMassSolar.CompareTo(a.Star.CurrentMassSolar),
            StarSortMode.Temperature => b.Star.EffectiveTempK.CompareTo(a.Star.EffectiveTempK),
            StarSortMode.Luminosity => b.Star.LuminositySolar.CompareTo(a.Star.LuminositySolar),
            StarSortMode.Age => b.Star.AgeGyr.CompareTo(a.Star.AgeGyr),
            _ => a.DistancePc.CompareTo(b.DistancePc)
        };
    }

    private static int CompareBrightness(StarStats a, StarStats b)
    {
        bool aBh = a.State == StellarEvolutionState.BlackHole;
        bool bBh = b.State == StellarEvolutionState.BlackHole;
        if (aBh && bBh) return 0;
        if (aBh) return 1;
        if (bBh) return -1;
        return a.AbsoluteMagV.CompareTo(b.AbsoluteMagV);
    }

    private static string[] Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var tokens = new List<string>();
        int i = 0;
        int n = text.Length;
        while (i < n)
        {
            while (i < n && (char.IsWhiteSpace(text[i]) || text[i] == ','))
                i++;
            if (i >= n)
                break;

            if (text[i] == '"' || text[i] == '\'')
            {
                char quote = text[i++];
                int start = i;
                while (i < n && text[i] != quote)
                    i++;
                tokens.Add(text[start..i]);
                if (i < n) i++;
            }
            else
            {
                int start = i;
                while (i < n && !char.IsWhiteSpace(text[i]) && text[i] != ',')
                    i++;
                tokens.Add(text[start..i]);
            }
        }
        return [.. tokens];
    }

    private static bool TryParseCategorical(
        string tok,
        List<StarSearchQuery.SpecCondition> spec,
        List<StellarEvolutionState?> exactStates,
        List<string> stateTexts,
        List<StarSearchQuery.NameCondition> names,
        ref int invalidCount)
    {
        int colon = tok.IndexOf(':');
        if (colon <= 0)
            return false;

        string key = tok[..colon].ToLowerInvariant();
        string val = tok[(colon + 1)..].Trim();
        if (key is "spec" or "class" or "sp")
        {
            if (val.Length == 0) { invalidCount++; return true; }
            spec.Add(new StarSearchQuery.SpecCondition(val));
            return true;
        }
        if (key is "state" or "type" or "stage")
        {
            if (val.Length == 0) { invalidCount++; return true; }
            if (TryParseStateShorthand(val, out StellarEvolutionState st))
                exactStates.Add(st);
            else
                stateTexts.Add(val);
            return true;
        }
        if (key is "name")
        {
            if (val.Length == 0) { invalidCount++; return true; }
            names.Add(new StarSearchQuery.NameCondition(val));
            return true;
        }

        return false;
    }

    private static bool TryParseNumeric(
        string tok,
        out StarSearchQuery.NumericCondition condition,
        out bool looksNumeric)
    {
        condition = default;
        looksNumeric = false;

        string opStr;
        StarSearchQuery.NumericOp op;
        int opIdx = -1;
        int opLen = 0;

        if ((opIdx = tok.IndexOf(">=", StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.GreaterOrEqual; opLen = 2; opStr = ">="; }
        else if ((opIdx = tok.IndexOf("<=", StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.LessOrEqual; opLen = 2; opStr = "<="; }
        else if ((opIdx = tok.IndexOf("==", StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.Equal; opLen = 2; opStr = "=="; }
        else if ((opIdx = tok.IndexOf("!=", StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.NotEqual; opLen = 2; opStr = "!="; }
        else if ((opIdx = tok.IndexOf('>', StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.Greater; opLen = 1; opStr = ">"; }
        else if ((opIdx = tok.IndexOf('<', StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.Less; opLen = 1; opStr = "<"; }
        else if ((opIdx = tok.IndexOf('=', StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.Equal; opLen = 1; opStr = "="; }
        else if ((opIdx = tok.IndexOf(':', StringComparison.Ordinal)) > 0) { op = StarSearchQuery.NumericOp.Equal; opLen = 1; opStr = ":"; }
        else return false;

        _ = opStr;
        string key = tok[..opIdx].Trim().ToLowerInvariant();
        if (!TryMapNumericField(key, out StarSearchQuery.NumericField field))
            return false;

        looksNumeric = true;
        string rhs = tok[(opIdx + opLen)..].Trim();
        if (rhs.Length == 0)
            return false;

        int dots = rhs.IndexOf("..", StringComparison.Ordinal);
        if (dots >= 0 && (op == StarSearchQuery.NumericOp.Equal))
        {
            string sMin = rhs[..dots].Trim();
            string sMax = rhs[(dots + 2)..].Trim();
            if (TryParseDouble(sMin, out double a) && TryParseDouble(sMax, out double b))
            {
                if (a > b) (a, b) = (b, a);
                condition = new StarSearchQuery.NumericCondition(field, StarSearchQuery.NumericOp.Range, a, b);
                return true;
            }
            return false;
        }

        if (!TryParseDouble(rhs, out double val))
            return false;

        condition = new StarSearchQuery.NumericCondition(field, op, val, val);
        return true;
    }

    private static bool TryParseDouble(string s, out double value) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    private static bool TryMapNumericField(string key, out StarSearchQuery.NumericField field)
    {
        switch (key)
        {
            case "m":
            case "mass":
                field = StarSearchQuery.NumericField.Mass;
                return true;
            case "m0":
            case "initmass":
                field = StarSearchQuery.NumericField.InitialMass;
                return true;
            case "t":
            case "teff":
            case "temp":
                field = StarSearchQuery.NumericField.Temperature;
                return true;
            case "l":
            case "lum":
                field = StarSearchQuery.NumericField.Luminosity;
                return true;
            case "r":
            case "rad":
            case "radius":
                field = StarSearchQuery.NumericField.Radius;
                return true;
            case "mv":
            case "mag":
                field = StarSearchQuery.NumericField.AbsoluteMagV;
                return true;
            case "age":
                field = StarSearchQuery.NumericField.Age;
                return true;
            case "feh":
            case "metal":
            case "z":
                field = StarSearchQuery.NumericField.MetallicityFeH;
                return true;
            case "afe":
            case "alpha":
                field = StarSearchQuery.NumericField.AlphaOverFe;
                return true;
            case "logg":
            case "g":
                field = StarSearchQuery.NumericField.LogG;
                return true;
            case "spin":
            case "a":
            case "astar":
                field = StarSearchQuery.NumericField.SpinAStar;
                return true;
            case "p":
            case "period":
                field = StarSearchQuery.NumericField.RotationPeriodDays;
                return true;
            case "vrot":
                field = StarSearchQuery.NumericField.EquatorialVelocityKmS;
                return true;
            case "d":
            case "dist":
            case "distance":
                field = StarSearchQuery.NumericField.DistancePc;
                return true;
            default:
                field = default;
                return false;
        }
    }

    private static double GetNumericFieldValue(in StarStats star, float distancePc, StarSearchQuery.NumericField field) => field switch
    {
        StarSearchQuery.NumericField.Mass => star.CurrentMassSolar,
        StarSearchQuery.NumericField.InitialMass => star.InitialMassSolar,
        StarSearchQuery.NumericField.Temperature => star.EffectiveTempK,
        StarSearchQuery.NumericField.Luminosity => star.LuminositySolar,
        StarSearchQuery.NumericField.Radius => star.RadiusSolar,
        StarSearchQuery.NumericField.AbsoluteMagV => star.AbsoluteMagV,
        StarSearchQuery.NumericField.Age => star.AgeGyr,
        StarSearchQuery.NumericField.MetallicityFeH => star.MetallicityFeH,
        StarSearchQuery.NumericField.AlphaOverFe => star.AlphaOverFe,
        StarSearchQuery.NumericField.LogG => star.LogG,
        StarSearchQuery.NumericField.SpinAStar => star.SpinAStar,
        StarSearchQuery.NumericField.RotationPeriodDays => star.RotationPeriodDays,
        StarSearchQuery.NumericField.EquatorialVelocityKmS => star.EquatorialVelocityKmS,
        StarSearchQuery.NumericField.DistancePc => distancePc,
        _ => 0.0
    };

    private static bool EvaluateNumeric(double value, StarSearchQuery.NumericCondition c) => c.Op switch
    {
        StarSearchQuery.NumericOp.Greater => value > c.ValueA,
        StarSearchQuery.NumericOp.GreaterOrEqual => value >= c.ValueA,
        StarSearchQuery.NumericOp.Less => value < c.ValueA,
        StarSearchQuery.NumericOp.LessOrEqual => value <= c.ValueA,
        StarSearchQuery.NumericOp.Equal => Math.Abs(value - c.ValueA) <= Math.Max(Math.Abs(c.ValueA) * 1e-4, 1e-6),
        StarSearchQuery.NumericOp.NotEqual => Math.Abs(value - c.ValueA) > Math.Max(Math.Abs(c.ValueA) * 1e-4, 1e-6),
        StarSearchQuery.NumericOp.Range => value >= c.ValueA && value <= c.ValueB,
        _ => false
    };

    private static bool IsSpectralShorthand(string upper) =>
        upper is "O" or "B" or "A" or "F" or "G" or "K" or "M" or "L" or "T" or "Y" or "WD" or "NS" or "BH" or "BD";

    private static bool MatchesSpectralBucket(in StarStats star, string bucketUpper)
    {
        return bucketUpper switch
        {
            "WD" => star.State == StellarEvolutionState.WhiteDwarf,
            "NS" => star.State == StellarEvolutionState.NeutronStar,
            "BH" => star.State == StellarEvolutionState.BlackHole,
            "BD" => star.State == StellarEvolutionState.BrownDwarf,
            _ => star.State != StellarEvolutionState.WhiteDwarf &&
                 star.State != StellarEvolutionState.NeutronStar &&
                 star.State != StellarEvolutionState.BlackHole &&
                 star.SpectralClass.StartsWith(bucketUpper, StringComparison.OrdinalIgnoreCase)
        };
    }

    private static bool TryParseStateShorthand(string text, out StellarEvolutionState state)
    {
        switch (text.ToLowerInvariant())
        {
            case "ms":
            case "main":
            case "mainsequence":
                state = StellarEvolutionState.MainSequence;
                return true;
            case "pms":
            case "proto":
            case "protostar":
                state = StellarEvolutionState.Protostar;
                return true;
            case "sg":
            case "subgiant":
            case "hg":
                state = StellarEvolutionState.Subgiant;
                return true;
            case "rg":
            case "rgb":
            case "giant":
            case "redgiant":
                state = StellarEvolutionState.RedGiant;
                return true;
            case "hb":
            case "rc":
            case "cheb":
            case "clump":
                state = StellarEvolutionState.CoreHeliumBurning;
                return true;
            case "agb":
                state = StellarEvolutionState.AsymptoticGiant;
                return true;
            case "super":
            case "supergiant":
                state = StellarEvolutionState.Supergiant;
                return true;
            case "wd":
            case "whitedwarf":
                state = StellarEvolutionState.WhiteDwarf;
                return true;
            case "ns":
            case "neutron":
            case "neutronstar":
            case "pulsar":
                state = StellarEvolutionState.NeutronStar;
                return true;
            case "bh":
            case "blackhole":
                state = StellarEvolutionState.BlackHole;
                return true;
            case "bd":
            case "browndwarf":
                state = StellarEvolutionState.BrownDwarf;
                return true;
            default:
                state = default;
                return false;
        }
    }
}
