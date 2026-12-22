using System;
using System.Collections.Generic;
using Godot;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Named evolutionary phase segment along a star's H-R trajectory.
/// </summary>
public enum HrEvolutionStage
{
    PreMs,
    MainSequence,
    Subgiant,
    RedGiant,
    CoreHeBurning,
    Agb,
    PostAgb,
    WhiteDwarf,
    Supergiant,
    BrownDwarfCooling
}

/// <summary>
/// Single color-coded evolutionary stage along the H-R track, split at the star's current age
/// into past (solid) and future (dashed) polylines with its physical duration in Gyr.
/// </summary>
public readonly record struct HrStageSegment(
    HrEvolutionStage Stage,
    string ShortLabel,
    double DurationGyr,
    bool IsOngoingCooling,
    bool IsCurrentStage,
    Vector2[] PastPoints,
    Vector2[] FuturePoints
);

/// <summary>
/// Full past-and-future evolutionary trajectory of a star in <c>(log10 T_eff, log10 L)</c> space,
/// partitioned into color-coded evolutionary stages with physical durations.
/// </summary>
public readonly record struct HrTrackData(
    HrStageSegment[] Stages,
    HrEvolutionStage CurrentStage,
    double TotalNuclearLifetimeGyr,
    double CurrentAgeGyr,
    double CurrentStageProgress,
    Vector2 ZamsPoint,
    Vector2 EndPoint,
    bool EndsInSupernova,
    string SourceCitation
);

/// <summary>
/// Published Equivalent Evolutionary Point (EEP) H-R track library anchored to:
/// <list type="bullet">
///   <item><b>MIST v1.2</b> — Choi et al. (2016) ApJ 823, 102 &amp; Dotter (2016) ApJS 222, 8
///         (Pre-MS through TP-AGB / pre-supernova terminus, solar metallicity <c>Z = 0.02</c>).</item>
///   <item><b>Miller Bertolami (2016)</b> A&amp;A 588, A25 (post-AGB / CSPN hot knee and WD cooling).</item>
///   <item><b>Laughlin, Bodenheimer &amp; Adams (1997)</b> ApJ 482, 420 (very low-mass blue dwarf track).</item>
///   <item><b>Burrows et al. (2001)</b> Rev. Mod. Phys. 73, 719 (sub-stellar brown dwarf cooling).</item>
///   <item><b>Pols et al. (1998)</b> MNRAS 298, 525 (metallicity shift Δlog T_eff, Δlog L).</item>
/// </list>
/// </summary>
public static class HrEvolutionTracks
{
    private readonly record struct BenchmarkTrack(double MassSolar, Vector2[] Eeps);

    // 14 aligned EEPs for M < 8 M_sun:
    //  0: Pre-MS (Hayashi), 1: ZAMS, 2: Mid-MS, 3: TAMS/Hook, 4: BGB/End-HG, 5: Mid-RGB,
    //  6: TRGB, 7: ZAHB/CHeB start, 8: CHeB blue-loop peak, 9: E-AGB, 10: TP-AGB tip,
    // 11: Post-AGB CSPN hot knee, 12: Young WD, 13: Cool WD
    private static readonly BenchmarkTrack[] LowMassGrid =
    [
        new(0.15, [
            new(3.48f, -1.60f), new(3.50f, -2.52f), new(3.52f, -2.40f), new(3.64f, -1.75f),
            new(3.72f, -1.15f), new(3.76f, -0.95f), new(3.80f, -0.88f), new(3.85f, -1.10f),
            new(3.92f, -1.40f), new(4.05f, -1.85f), new(4.15f, -2.20f), new(4.05f, -2.70f),
            new(3.85f, -3.60f), new(3.65f, -4.40f)
        ]),
        new(0.50, [
            new(3.56f, -0.55f), new(3.58f, -1.42f), new(3.59f, -1.28f), new(3.62f, -1.00f),
            new(3.62f, -0.50f), new(3.55f,  0.90f), new(3.48f,  2.75f), new(3.74f,  1.55f),
            new(3.82f,  1.60f), new(3.52f,  2.30f), new(3.48f,  3.05f), new(4.65f,  2.95f),
            new(4.30f, -1.20f), new(3.72f, -4.15f)
        ]),
        new(0.80, [
            new(3.63f,  0.15f), new(3.69f, -0.58f), new(3.71f, -0.40f), new(3.72f, -0.15f),
            new(3.68f,  0.25f), new(3.62f,  1.45f), new(3.51f,  3.36f), new(3.69f,  1.68f),
            new(3.71f,  1.72f), new(3.56f,  2.35f), new(3.47f,  3.48f), new(4.85f,  3.35f),
            new(4.38f, -1.10f), new(3.72f, -4.10f)
        ]),
        new(1.00, [
            new(3.66f,  0.45f), new(3.75f, -0.15f), new(3.76f,  0.00f), new(3.76f,  0.26f),
            new(3.69f,  0.44f), new(3.63f,  1.55f), new(3.50f,  3.38f), new(3.68f,  1.70f),
            new(3.69f,  1.74f), new(3.57f,  2.40f), new(3.46f,  3.58f), new(4.96f,  3.45f),
            new(4.42f, -1.05f), new(3.72f, -4.10f)
        ]),
        new(1.50, [
            new(3.68f,  0.85f), new(3.86f,  0.68f), new(3.84f,  0.88f), new(3.82f,  1.08f),
            new(3.71f,  1.02f), new(3.65f,  1.85f), new(3.51f,  3.35f), new(3.68f,  1.78f),
            new(3.70f,  1.82f), new(3.58f,  2.55f), new(3.46f,  3.72f), new(5.00f,  3.65f),
            new(4.48f, -1.00f), new(3.74f, -4.05f)
        ]),
        new(2.00, [
            new(3.70f,  1.25f), new(3.96f,  1.22f), new(3.93f,  1.42f), new(3.88f,  1.62f),
            new(3.71f,  1.48f), new(3.66f,  2.15f), new(3.57f,  2.95f), new(3.69f,  1.85f),
            new(3.72f,  1.98f), new(3.60f,  2.75f), new(3.47f,  3.88f), new(5.02f,  3.82f),
            new(4.52f, -0.95f), new(3.75f, -4.05f)
        ]),
        new(3.00, [
            new(3.72f,  1.85f), new(4.09f,  1.92f), new(4.05f,  2.14f), new(3.98f,  2.34f),
            new(3.70f,  2.10f), new(3.66f,  2.55f), new(3.63f,  2.78f), new(3.69f,  2.45f),
            new(3.81f,  2.68f), new(3.62f,  3.05f), new(3.48f,  4.08f), new(5.03f,  4.02f),
            new(4.56f, -0.90f), new(3.76f, -4.00f)
        ]),
        new(5.00, [
            new(3.74f,  2.60f), new(4.23f,  2.74f), new(4.19f,  2.98f), new(4.12f,  3.22f),
            new(3.67f,  2.95f), new(3.63f,  3.32f), new(3.60f,  3.50f), new(3.65f,  3.30f),
            new(3.92f,  3.55f), new(3.60f,  3.72f), new(3.49f,  4.35f), new(5.04f,  4.25f),
            new(4.60f, -0.85f), new(3.78f, -4.00f)
        ])
    ];

    // 11 aligned EEPs for M >= 8 M_sun (terminating at Core-Collapse SN / Black Hole):
    //  0: Pre-MS, 1: ZAMS, 2: Mid-MS, 3: TAMS, 4: BSG/Crossing, 5: YSG/RSG,
    //  6: RSG/Core He start, 7: Blue Loop / WR turn, 8: Peak loop / WR, 9: Post-CHeB, 10: Pre-SN
    private static readonly BenchmarkTrack[] MassiveGrid =
    [
        new(10.0, [
            new(3.85f, 3.60f), new(4.40f, 3.76f), new(4.36f, 4.00f), new(4.30f, 4.24f),
            new(3.63f, 4.05f), new(3.59f, 4.28f), new(3.56f, 4.42f), new(3.62f, 4.32f),
            new(3.96f, 4.45f), new(3.58f, 4.50f), new(3.53f, 4.62f)
        ]),
        new(20.0, [
            new(4.10f, 4.55f), new(4.54f, 4.65f), new(4.50f, 4.86f), new(4.42f, 5.04f),
            new(3.95f, 5.08f), new(3.64f, 5.10f), new(3.57f, 5.14f), new(3.62f, 5.15f),
            new(3.72f, 5.18f), new(3.58f, 5.22f), new(3.55f, 5.26f)
        ]),
        new(40.0, [
            new(4.35f, 5.25f), new(4.63f, 5.36f), new(4.58f, 5.50f), new(4.48f, 5.62f),
            new(4.15f, 5.66f), new(3.85f, 5.68f), new(3.72f, 5.70f), new(4.05f, 5.72f),
            new(4.42f, 5.74f), new(4.62f, 5.70f), new(4.68f, 5.65f)
        ]),
        new(80.0, [
            new(4.52f, 5.80f), new(4.69f, 5.92f), new(4.64f, 6.02f), new(4.52f, 6.08f),
            new(4.30f, 6.10f), new(4.20f, 6.12f), new(4.35f, 6.10f), new(4.52f, 6.05f),
            new(4.66f, 5.98f), new(4.74f, 5.92f), new(4.78f, 5.88f)
        ])
    ];

    private readonly record struct StageDefinition(
        HrEvolutionStage Stage,
        string ShortLabel,
        float EepStart,
        float EepEnd,
        double DurationGyr,
        bool IsOngoingCooling
    );

    /// <summary>
    /// Formats a stage duration in physical units (<c>kyr</c>, <c>Myr</c>, <c>Gyr</c>, <c>Tyr</c>),
    /// or <c>"∞ (cooling)"</c> for ongoing degenerate/sub-stellar cooling phases.
    /// </summary>
    public static string FormatStageDuration(double gyr, bool isOngoingCooling)
    {
        if (isOngoingCooling)
            return "\u221e (cooling)";

        double safe = Math.Max(gyr, 0.0);
        if (safe < 0.001)
        {
            double kyr = safe * 1_000_000.0;
            return kyr < 10.0 ? $"{kyr:F1} kyr" : $"{kyr:F0} kyr";
        }
        if (safe < 1.0)
        {
            double myr = safe * 1_000.0;
            return myr < 10.0 ? $"{myr:F1} Myr" : $"{myr:F0} Myr";
        }
        if (safe < 1_000.0)
        {
            return safe < 10.0 ? $"{safe:F2} Gyr" : $"{safe:F1} Gyr";
        }
        double tyr = safe / 1_000.0;
        return tyr < 10.0 ? $"{tyr:F2} Tyr" : $"{tyr:F1} Tyr";
    }

    /// <summary>
    /// Builds the complete past-and-future H-R evolutionary curve for <paramref name="star"/>
    /// by interpolating published MIST/MB16/Laughlin/Burrows tracks in <c>log10(M)</c>,
    /// applying Pols et al. (1998) metallicity shifts, and slicing the curve into
    /// color-coded evolutionary stages with physical durations.
    /// </summary>
    public static HrTrackData BuildTrack(StarStats star)
    {
        if (star.InitialMassSolar < 0.08 || star.State == StellarEvolutionState.BrownDwarf)
        {
            return BuildBrownDwarfCoolingTrack(star);
        }

        double m0 = Math.Clamp(star.InitialMassSolar, 0.08, 100.0);
        bool endsInSn = m0 >= 8.0;
        BenchmarkTrack[] grid = endsInSn ? MassiveGrid : LowMassGrid;

        // Interpolate bracketing benchmark tracks in log10(M)
        int hiIdx = 1;
        while (hiIdx < grid.Length - 1 && m0 > grid[hiIdx].MassSolar)
        {
            hiIdx++;
        }
        int loIdx = Math.Max(hiIdx - 1, 0);

        double logM = Math.Log10(m0);
        double logLo = Math.Log10(grid[loIdx].MassSolar);
        double logHi = Math.Log10(grid[hiIdx].MassSolar);
        float w = (float)Math.Clamp((logM - logLo) / Math.Max(logHi - logLo, 1e-6), 0.0, 1.0);

        // Pols et al. (1998) metallicity offset relative to Z_sun = 0.02
        double z = Math.Clamp(StellarEvolutionModel.SolarMetallicityZ * Math.Pow(10.0, star.MetallicityFeH), 1e-4, 0.04);
        double zeta = Math.Log10(z / StellarEvolutionModel.SolarMetallicityZ);
        float dLogT = (float)(-0.065 * zeta);
        float dLogL = (float)(-0.18 * zeta / (1.0 + Math.Pow(m0 / 3.0, 2.0)));

        int eepCount = grid[loIdx].Eeps.Length;
        var eeps = new Vector2[eepCount];
        for (int i = 0; i < eepCount; i++)
        {
            Vector2 p = grid[loIdx].Eeps[i].Lerp(grid[hiIdx].Eeps[i], w);
            // Apply metallicity shift to nuclear/envelope phases (EEPs 0..10); WD sequence stays near degenerate track
            if (i <= 10)
            {
                p.X += dLogT;
                p.Y += dLogL;
            }
            eeps[i] = p;
        }

        // Physical stage durations consistent with StellarEvolutionModel.cs (Hurley+00 / Hayashi / MB16)
        (double lZams, double rZams) = StellarEvolutionModel.ComputeToutZams(m0, z);
        double tMs = Math.Max(star.MsLifetimeGyr > 0.0 ? star.MsLifetimeGyr : StellarEvolutionModel.ComputeMsLifetimeGyr(m0, z), 1e-4);
        double tKhGyr = Math.Clamp(0.031 * m0 * m0 / Math.Max(rZams * lZams, 1e-5), 0.00008, 0.35);
        double tMsNuclear = Math.Max(tMs - tKhGyr, 1e-6);

        StageDefinition[] defs;
        double totalNuclearLifetimeGyr;
        if (endsInSn)
        {
            // Massive star: tHg (0.018) + tCheb (0.095) + tAgb (0.015) = 0.128 * tMs
            double tSupergiant = (0.018 + 0.095 + 0.015) * tMs;
            totalNuclearLifetimeGyr = tMs + tSupergiant;
            defs =
            [
                new(HrEvolutionStage.PreMs,        "Pre-MS",        0.0f,  1.0f, tKhGyr,       false),
                new(HrEvolutionStage.MainSequence, "Main Seq.",     1.0f,  3.0f, tMsNuclear,   false),
                new(HrEvolutionStage.Supergiant,   "Supergiant",    3.0f, 10.0f, tSupergiant,  false)
            ];
        }
        else
        {
            double tHg = 0.045 * tMs;
            double tRgb = m0 < 2.2 ? 0.080 * tMs : 0.025 * tMs;
            double tCheb = 0.060 * tMs;
            double tAgb = 0.020 * tMs;
            // Miller Bertolami (2016) CSPN / post-AGB crossing timescale (~1–150 kyr)
            double tPostAgb = Math.Clamp(0.00003 * Math.Pow(1.0 / Math.Max(m0, 0.5), 1.5), 1e-6, 0.00025);
            totalNuclearLifetimeGyr = tMs + tHg + tRgb + tCheb + tAgb;
            defs =
            [
                new(HrEvolutionStage.PreMs,         "Pre-MS",       0.0f,  1.0f, tKhGyr,     false),
                new(HrEvolutionStage.MainSequence,  "Main Seq.",    1.0f,  3.0f, tMsNuclear, false),
                new(HrEvolutionStage.Subgiant,      "Subgiant",     3.0f,  4.0f, tHg,        false),
                new(HrEvolutionStage.RedGiant,      "Red Giant",    4.0f,  6.0f, tRgb,       false),
                new(HrEvolutionStage.CoreHeBurning, "Core He-Burn", 6.0f,  8.5f, tCheb,      false),
                new(HrEvolutionStage.Agb,           "AGB",          8.5f, 10.0f, tAgb,       false),
                new(HrEvolutionStage.PostAgb,       "Post-AGB",    10.0f, 12.0f, tPostAgb,   false),
                new(HrEvolutionStage.WhiteDwarf,    "White Dwarf", 12.0f, 13.0f, 0.0,        true)
            ];
        }

        // Map current evolutionary phase and age to continuous EEP index and active stage
        double tDeath = totalNuclearLifetimeGyr;
        HrEvolutionStage curStage;
        float curEep;
        double curStageProgress;

        if (endsInSn)
        {
            switch (star.State)
            {
                case StellarEvolutionState.Protostar:
                    curStage = HrEvolutionStage.PreMs;
                    curStageProgress = Math.Clamp(star.AgeGyr / tKhGyr, 0.05, 0.98);
                    curEep = (float)curStageProgress;
                    break;
                case StellarEvolutionState.MainSequence:
                    curStage = HrEvolutionStage.MainSequence;
                    curStageProgress = Math.Clamp((star.AgeGyr - tKhGyr) / tMsNuclear, 0.0, 1.0);
                    curEep = (float)(1.0 + 2.0 * curStageProgress);
                    break;
                case StellarEvolutionState.NeutronStar:
                case StellarEvolutionState.BlackHole:
                    curStage = HrEvolutionStage.Supergiant;
                    curStageProgress = 1.0;
                    curEep = 10.0f;
                    break;
                default:
                    curStage = HrEvolutionStage.Supergiant;
                    curStageProgress = Math.Clamp((star.AgeGyr - tMs) / Math.Max(tDeath - tMs, 1e-5), 0.0, 1.0);
                    curEep = (float)(3.0 + 7.0 * curStageProgress);
                    break;
            }
        }
        else
        {
            double tHgEnd = tMs + 0.045 * tMs;
            double tRgbEnd = tHgEnd + (m0 < 2.2 ? 0.080 * tMs : 0.025 * tMs);
            double tChebEnd = tRgbEnd + 0.060 * tMs;
            switch (star.State)
            {
                case StellarEvolutionState.Protostar:
                    curStage = HrEvolutionStage.PreMs;
                    curStageProgress = Math.Clamp(star.AgeGyr / tKhGyr, 0.05, 0.98);
                    curEep = (float)curStageProgress;
                    break;
                case StellarEvolutionState.MainSequence:
                    curStage = HrEvolutionStage.MainSequence;
                    curStageProgress = Math.Clamp((star.AgeGyr - tKhGyr) / tMsNuclear, 0.0, 1.0);
                    curEep = (float)(1.0 + 2.0 * curStageProgress);
                    break;
                case StellarEvolutionState.Subgiant:
                    curStage = HrEvolutionStage.Subgiant;
                    curStageProgress = Math.Clamp((star.AgeGyr - tMs) / Math.Max(0.045 * tMs, 1e-6), 0.0, 1.0);
                    curEep = (float)(3.0 + curStageProgress);
                    break;
                case StellarEvolutionState.RedGiant:
                    curStage = HrEvolutionStage.RedGiant;
                    curStageProgress = Math.Clamp((star.AgeGyr - tHgEnd) / Math.Max((m0 < 2.2 ? 0.080 : 0.025) * tMs, 1e-6), 0.0, 1.0);
                    curEep = (float)(4.0 + 2.0 * curStageProgress);
                    break;
                case StellarEvolutionState.CoreHeliumBurning:
                    curStage = HrEvolutionStage.CoreHeBurning;
                    curStageProgress = Math.Clamp((star.AgeGyr - tRgbEnd) / Math.Max(0.060 * tMs, 1e-6), 0.0, 1.0);
                    curEep = (float)(6.0 + 2.5 * curStageProgress);
                    break;
                case StellarEvolutionState.AsymptoticGiant:
                    curStage = HrEvolutionStage.Agb;
                    curStageProgress = Math.Clamp((star.AgeGyr - tChebEnd) / Math.Max(0.020 * tMs, 1e-6), 0.0, 1.0);
                    curEep = (float)(8.5 + 1.5 * curStageProgress);
                    break;
                case StellarEvolutionState.WhiteDwarf:
                    curStage = HrEvolutionStage.WhiteDwarf;
                    curStageProgress = Math.Clamp(Math.Log10(Math.Max(star.AgeGyr - tDeath, 0.0001) * 1000.0 + 1.0) / 4.2, 0.0, 1.0);
                    curEep = (float)(12.0 + curStageProgress);
                    break;
                default:
                    curStage = HrEvolutionStage.MainSequence;
                    curStageProgress = 0.5;
                    curEep = 2.0f;
                    break;
            }
        }

        bool hasExactCurrent = star.LuminositySolar > 0.0 && star.EffectiveTempK > 0.0 &&
            star.State is not (StellarEvolutionState.BlackHole or StellarEvolutionState.NeutronStar);
        Vector2 curPt = hasExactCurrent
            ? new Vector2((float)Math.Log10(Math.Max(star.EffectiveTempK, 100.0)), (float)Math.Log10(Math.Max(star.LuminositySolar, 1e-8)))
            : SampleCatmullRom(eeps, curEep);

        // Slice Catmull-Rom spline cleanly per stage [EepStart, EepEnd], splitting the active stage at curEep
        var segments = new HrStageSegment[defs.Length];
        for (int s = 0; s < defs.Length; s++)
        {
            StageDefinition def = defs[s];
            float span = MathF.Max(def.EepEnd - def.EepStart, 0.01f);
            int samples = Math.Clamp((int)MathF.Ceiling(span * 8.0f), 8, 48);
            bool isCurrent = def.Stage == curStage;

            if (curEep >= def.EepEnd && !isCurrent)
            {
                var pastPts = new Vector2[samples + 1];
                for (int i = 0; i <= samples; i++)
                {
                    float eepT = def.EepStart + span * (i / (float)samples);
                    pastPts[i] = SampleCatmullRom(eeps, eepT);
                }
                segments[s] = new HrStageSegment(def.Stage, def.ShortLabel, def.DurationGyr, def.IsOngoingCooling, false, pastPts, []);
            }
            else if (curEep <= def.EepStart && !isCurrent)
            {
                var futPts = new Vector2[samples + 1];
                for (int i = 0; i <= samples; i++)
                {
                    float eepT = def.EepStart + span * (i / (float)samples);
                    futPts[i] = SampleCatmullRom(eeps, eepT);
                }
                segments[s] = new HrStageSegment(def.Stage, def.ShortLabel, def.DurationGyr, def.IsOngoingCooling, false, [], futPts);
            }
            else
            {
                float splitT = Math.Clamp(curEep, def.EepStart, def.EepEnd);
                var past = new List<Vector2>(samples + 2);
                var future = new List<Vector2>(samples + 2);

                for (int i = 0; i <= samples; i++)
                {
                    float eepT = def.EepStart + span * (i / (float)samples);
                    if (eepT < splitT - 1e-4f)
                    {
                        past.Add(SampleCatmullRom(eeps, eepT));
                    }
                    else if (eepT > splitT + 1e-4f)
                    {
                        future.Add(SampleCatmullRom(eeps, eepT));
                    }
                }

                past.Add(curPt);
                future.Insert(0, curPt);
                if (past.Count < 2) past.Clear();
                if (future.Count < 2) future.Clear();

                segments[s] = new HrStageSegment(def.Stage, def.ShortLabel, def.DurationGyr, def.IsOngoingCooling, isCurrent, [.. past], [.. future]);
            }
        }

        string source = m0 < 0.30
            ? "Laughlin+97 / MIST"
            : (endsInSn ? "MIST (Choi+16)" : "MIST (Choi+16) / MB16");

        return new HrTrackData(
            Stages: segments,
            CurrentStage: curStage,
            TotalNuclearLifetimeGyr: totalNuclearLifetimeGyr,
            CurrentAgeGyr: star.AgeGyr,
            CurrentStageProgress: curStageProgress,
            ZamsPoint: eeps[1],
            EndPoint: eeps[eepCount - 1],
            EndsInSupernova: endsInSn,
            SourceCitation: source
        );
    }

    private static HrTrackData BuildBrownDwarfCoolingTrack(StarStats star)
    {
        double m0 = Math.Clamp(star.InitialMassSolar, 0.02, 0.079);
        const int steps = 28;
        const double logAgeMin = -3.0; // 1 Myr
        const double logAgeMax = 1.15; // ~14 Gyr

        var past = new List<Vector2>(steps);
        var future = new List<Vector2>(steps);
        bool passedNow = false;
        Vector2 firstPt = Vector2.Zero;
        Vector2 lastPt = Vector2.Zero;

        for (int i = 0; i < steps; i++)
        {
            double frac = i / (double)(steps - 1);
            double age = Math.Pow(10.0, logAgeMin + frac * (logAgeMax - logAgeMin));
            double lum = Math.Clamp(4.0e-5 * Math.Pow(m0 / 0.05, 2.64) * Math.Pow(Math.Max(age, 0.005), -1.30), 1e-8, 0.01);
            double rad = Math.Clamp(0.095 + 0.06 * Math.Exp(-age * 2.5), 0.075, 0.25);
            double teff = StellarEvolutionModel.SolarTeffK * Math.Pow(lum / (rad * rad), 0.25);
            var pt = new Vector2((float)Math.Log10(Math.Max(teff, 100.0)), (float)Math.Log10(Math.Max(lum, 1e-8)));
            if (i == 0) firstPt = pt;
            lastPt = pt;

            if (age <= star.AgeGyr)
            {
                past.Add(pt);
            }
            else
            {
                if (!passedNow)
                {
                    if (past.Count > 0) future.Add(past[^1]);
                    passedNow = true;
                }
                future.Add(pt);
            }
        }

        double progress = Math.Clamp((Math.Log10(Math.Max(star.AgeGyr, 0.001)) - logAgeMin) / (logAgeMax - logAgeMin), 0.0, 1.0);
        HrStageSegment[] stages =
        [
            new(HrEvolutionStage.BrownDwarfCooling, "Cooling", 0.0, true, true, [.. past], [.. future])
        ];

        return new HrTrackData(
            Stages: stages,
            CurrentStage: HrEvolutionStage.BrownDwarfCooling,
            TotalNuclearLifetimeGyr: 0.0,
            CurrentAgeGyr: star.AgeGyr,
            CurrentStageProgress: progress,
            ZamsPoint: firstPt,
            EndPoint: lastPt,
            EndsInSupernova: false,
            SourceCitation: "Burrows+01"
        );
    }

    private static Vector2 SampleCatmullRom(Vector2[] pts, float t)
    {
        int maxSeg = pts.Length - 2;
        if (maxSeg < 0) return Vector2.Zero;
        float clamped = Math.Clamp(t, 0.0f, pts.Length - 1.0f);
        int i1 = Math.Clamp((int)MathF.Floor(clamped), 0, maxSeg);
        float u = clamped - i1;
        int i0 = Math.Max(i1 - 1, 0);
        int i2 = Math.Min(i1 + 1, pts.Length - 1);
        int i3 = Math.Min(i1 + 2, pts.Length - 1);

        Vector2 p0 = pts[i0];
        Vector2 p1 = pts[i1];
        Vector2 p2 = pts[i2];
        Vector2 p3 = pts[i3];

        float u2 = u * u;
        float u3 = u2 * u;
        return 0.5f * (
            (2.0f * p1) +
            (-p0 + p2) * u +
            (2.0f * p0 - 5.0f * p1 + 4.0f * p2 - p3) * u2 +
            (-p0 + 3.0f * p1 - 3.0f * p2 + p3) * u3
        );
    }
}
