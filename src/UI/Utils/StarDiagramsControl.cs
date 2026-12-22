using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.GalaxyView;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Custom Exponential Idle-styled vector diagram control rendering:
/// <list type="bullet">
///   <item>Bulk elemental composition bar &amp; concentric interior cutaway for stars/WDs/NSs.</item>
///   <item>Live Hertzsprung–Russell (H-R) diagram with metallicity-matched ZAMS, reference loci,
///         Sun marker, and the selected star's own evolutionary track.</item>
///   <item>Scaled Kerr spacetime geometry cross-section (<c>r_+</c>, ergosphere, <c>R_sh</c>,
///         <c>R_ISCO</c>) for stellar-mass black holes and central SMBHs.</item>
/// </list>
/// All colors and fonts are sourced strictly from <see cref="ExponentialTheme"/>.
/// </summary>
public partial class StarDiagramsControl : Control
{
    private enum DiagramMode
    {
        None,
        Star,
        KerrBlackHole
    }

    private const float LogTeffMax = 5.05f; // ~112,000 K (left — shows CSPN & WR knees)
    private const float LogTeffMin = 3.25f; // ~1,800 K (right)
    private const float LogLumMin = -5.2f;
    private const float LogLumMax = 6.3f;

    private DiagramMode _mode = DiagramMode.None;
    private StarStats _star;
    private StarInteriorSummary _interior;
    private Vector2[] _zamsPoints = [];
    private HrTrackData _hrTrack;

    private double _bhSpinAStar;
    private double _bhIscoRg;
    private string _bhTitle = "KERR SPACETIME GEOMETRY";

    public StarDiagramsControl()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        ClipContents = true;
        Visible = false;
    }

    public void SetStar(StarStats star)
    {
        _star = star;
        if (star.State == StellarEvolutionState.BlackHole)
        {
            _mode = DiagramMode.KerrBlackHole;
            _bhSpinAStar = star.SpinAStar;
            _bhIscoRg = StellarEvolutionModel.ComputeProgradeIscoRg(star.SpinAStar);
            _bhTitle = "KERR SPACETIME GEOMETRY";
            CustomMinimumSize = new Vector2(0.0f, 148.0f);
        }
        else
        {
            _mode = DiagramMode.Star;
            _interior = StellarEvolutionModel.ComputeCompositionAndInterior(star);
            BuildZamsCurve(star.MetallicityFeH);
            _hrTrack = HrEvolutionTracks.BuildTrack(star);
            CustomMinimumSize = new Vector2(0.0f, 524.0f);
        }

        Visible = true;
        QueueRedraw();
    }

    public void SetSmbh(SmbhStats smbh)
    {
        _mode = DiagramMode.KerrBlackHole;
        _bhSpinAStar = smbh.SpinAStar;
        _bhIscoRg = smbh.IscoRadiusRg;
        _bhTitle = "KERR SPACETIME GEOMETRY";
        CustomMinimumSize = new Vector2(0.0f, 148.0f);
        Visible = true;
        QueueRedraw();
    }

    public void Clear()
    {
        _mode = DiagramMode.None;
        Visible = false;
        QueueRedraw();
    }

    private void BuildZamsCurve(double metallicityFeH)
    {
        double z = Math.Clamp(StellarEvolutionModel.SolarMetallicityZ * Math.Pow(10.0, metallicityFeH), 1e-4, 0.03);
        const int count = 34;
        var pts = new Vector2[count];
        double logMMin = Math.Log10(0.1);
        double logMMax = Math.Log10(100.0);

        for (int i = 0; i < count; i++)
        {
            double frac = i / (double)(count - 1);
            double m = Math.Pow(10.0, logMMin + frac * (logMMax - logMMin));
            (double lZams, double rZams) = StellarEvolutionModel.ComputeToutZams(m, z);
            double teff = StellarEvolutionModel.SolarTeffK * Math.Pow(lZams / Math.Max(rZams * rZams, 1e-6), 0.25);
            pts[i] = new Vector2((float)Math.Log10(Math.Max(teff, 100.0)), (float)Math.Log10(Math.Max(lZams, 1e-8)));
        }
        _zamsPoints = pts;
    }

    public override void _Draw()
    {
        float w = Size.X;
        if (w < 60.0f || _mode == DiagramMode.None)
            return;

        if (_mode == DiagramMode.KerrBlackHole)
        {
            DrawKerrDiagram(w);
        }
        else
        {
            DrawCompositionSection(w, 0.0f);
            DrawHrDiagram(w, 110.0f, 414.0f);
        }
    }

    private void DrawCompositionSection(float w, float topY)
    {
        Font font = ExponentialTheme.RegularFont;
        const int capSize = ExponentialTheme.FontSizeCaption;

        DrawString(font, new Vector2(0.0f, topY + 11.0f), "COMPOSITION & INTERIOR", HorizontalAlignment.Left, w, capSize, ExponentialTheme.TextMuted);

        // Left: concentric interior cutaway circle
        var center = new Vector2(36.0f, topY + 56.0f);
        const float outerR = 32.0f;

        Color envColor = ExponentialTheme.CompHydrogen;
        Color coreColor = ExponentialTheme.CompHelium;
        Color shellColor = ExponentialTheme.CompCarbonOxygen;
        bool hasMidShell = false;

        switch (_star.State)
        {
            case StellarEvolutionState.NeutronStar:
                envColor = ExponentialTheme.CompCrust;
                coreColor = ExponentialTheme.CompNeutrons;
                break;
            case StellarEvolutionState.WhiteDwarf:
                envColor = ExponentialTheme.CompHydrogen;
                coreColor = _star.CurrentMassSolar < 0.48
                    ? ExponentialTheme.CompHelium
                    : (_star.CurrentMassSolar > 1.05 ? ExponentialTheme.CompNeonMagnesium : ExponentialTheme.CompCarbonOxygen);
                break;
            case StellarEvolutionState.RedGiant:
            case StellarEvolutionState.Subgiant:
                envColor = ExponentialTheme.CompHydrogen;
                shellColor = ExponentialTheme.CompHelium;
                coreColor = ExponentialTheme.CompHelium;
                hasMidShell = true;
                break;
            case StellarEvolutionState.CoreHeliumBurning:
            case StellarEvolutionState.AsymptoticGiant:
                envColor = ExponentialTheme.CompHydrogen;
                shellColor = ExponentialTheme.CompHelium;
                coreColor = ExponentialTheme.CompCarbonOxygen;
                hasMidShell = true;
                break;
            case StellarEvolutionState.Supergiant:
                envColor = ExponentialTheme.CompHydrogen;
                shellColor = ExponentialTheme.CompCarbonOxygen;
                coreColor = ExponentialTheme.CompNeonMagnesium;
                hasMidShell = true;
                break;
            case StellarEvolutionState.BrownDwarf:
            case StellarEvolutionState.Protostar:
                envColor = ExponentialTheme.CompHydrogen;
                coreColor = ExponentialTheme.CompHelium;
                break;
            default: // MainSequence
                envColor = ExponentialTheme.CompHydrogen;
                coreColor = ExponentialTheme.CompHelium;
                break;
        }

        // Draw outer envelope and subtle shell/core rings
        DrawCircle(center, outerR, envColor.Darkened(0.28f));
        DrawArc(center, outerR, 0.0f, MathF.Tau, 40, ExponentialTheme.InsetBorder, 1.0f, true);

        if (_star.State == StellarEvolutionState.WhiteDwarf)
        {
            DrawCircle(center, outerR * 0.88f, coreColor);
        }
        else if (_star.State == StellarEvolutionState.NeutronStar)
        {
            DrawCircle(center, outerR * 0.86f, coreColor);
            DrawArc(center, outerR * 0.86f, 0.0f, MathF.Tau, 32, ExponentialTheme.CompCrust, 1.5f, true);
        }
        else if (hasMidShell)
        {
            DrawCircle(center, outerR * 0.44f, shellColor.Darkened(0.12f));
            DrawCircle(center, outerR * 0.24f, coreColor);
        }
        else
        {
            float coreFrac = _star.State == StellarEvolutionState.MainSequence
                ? (float)Math.Clamp(0.32 + 0.14 * (1.0 - _interior.CoreHydrogenFraction / 0.72), 0.28, 0.48)
                : 0.30f;
            DrawCircle(center, outerR * coreFrac, coreColor.Darkened(0.10f));
        }
        DrawArc(center, outerR * 0.65f, 0.0f, MathF.Tau, 32, ExponentialTheme.DiagramGrid, 1.0f, true);

        // Right: stacked horizontal mass-fraction bar + 2-column swatch legend
        float barX = 82.0f;
        float barW = MathF.Max(w - barX, 60.0f);
        float barY = topY + 22.0f;
        const float barH = 16.0f;

        DrawRect(new Rect2(barX, barY, barW, barH), ExponentialTheme.InsetBackground, filled: true);
        float curX = barX;
        CompositionSlice[] comp = _interior.Composition;
        for (int i = 0; i < comp.Length; i++)
        {
            float segW = (i == comp.Length - 1)
                ? (barX + barW - curX)
                : MathF.Max(barW * (float)comp[i].Fraction, 1.5f);
            if (segW > 0.2f)
            {
                DrawRect(new Rect2(curX, barY, segW, barH), ExponentialTheme.GetCompositionColor(comp[i].Component), filled: true);
                curX += segW;
            }
        }
        DrawRect(new Rect2(barX, barY, barW, barH), ExponentialTheme.InsetBorder, filled: false, width: 1.0f);

        // Legend swatches in 2 columns
        float colW = barW * 0.5f;
        for (int i = 0; i < comp.Length; i++)
        {
            int col = i % 2;
            int row = i / 2;
            float lx = barX + col * colW;
            float ly = barY + barH + 13.0f + row * 14.0f;
            Color swCol = ExponentialTheme.GetCompositionColor(comp[i].Component);
            DrawRect(new Rect2(lx, ly - 7.5f, 8.0f, 8.0f), swCol, filled: true);
            string lbl = $"{comp[i].Symbol}  {comp[i].Fraction * 100.0:F1}%";
            DrawString(font, new Vector2(lx + 12.0f, ly), lbl, HorizontalAlignment.Left, colW - 12.0f, capSize, ExponentialTheme.TextSecondary);
        }

        // Core / envelope footer caption
        string footer = _star.State == StellarEvolutionState.MainSequence
            ? $"Core H: {_interior.CoreHydrogenFraction * 100.0:F1}%  \u00b7  {_interior.CoreLabel}"
            : $"{_interior.CoreLabel}  \u00b7  {_interior.EnvelopeLabel}";
        DrawString(font, new Vector2(barX, topY + 91.0f), footer, HorizontalAlignment.Left, barW, capSize, ExponentialTheme.TextMuted);
    }

    private void DrawHrDiagram(float w, float topY, float sectionH)
    {
        Font font = ExponentialTheme.RegularFont;
        const int capSize = ExponentialTheme.FontSizeCaption;

        DrawString(font, new Vector2(0.0f, topY + 11.0f), "HERTZSPRUNG\u2013RUSSELL DIAGRAM", HorizontalAlignment.Left, w * 0.65f, capSize, ExponentialTheme.TextMuted);
        string srcLbl = string.IsNullOrEmpty(_hrTrack.SourceCitation) ? "MIST (Choi+16)" : _hrTrack.SourceCitation;
        DrawString(font, new Vector2(w * 0.5f, topY + 11.0f), srcLbl, HorizontalAlignment.Right, w * 0.5f, capSize, ExponentialTheme.TextFooter);

        float plotX = 34.0f;
        float plotY = topY + 26.0f;
        float plotW = MathF.Max(w - plotX - 6.0f, 100.0f);
        float plotH = MathF.Max(sectionH - 150.0f, 180.0f);
        var rect = new Rect2(plotX, plotY, plotW, plotH);

        DrawRect(rect, ExponentialTheme.InsetBackground, filled: true);

        // Local coordinate mapping (inverted log Teff axis: hot left, cool right)
        Vector2 ToPlot(float logT, float logL)
        {
            float tx = (LogTeffMax - logT) / (LogTeffMax - LogTeffMin);
            float ty = (LogLumMax - logL) / (LogLumMax - LogLumMin);
            return new Vector2(plotX + tx * plotW, plotY + ty * plotH);
        }

        // Subtle reference regions: Supergiants (I), Giants (III), White Dwarfs (WD), Brown Dwarfs (BD)
        DrawRect(new Rect2(plotX + plotW * 0.08f, plotY + plotH * 0.05f, plotW * 0.84f, plotH * 0.14f), ExponentialTheme.DiagramRegionFill, true);
        DrawString(font, new Vector2(plotX + plotW * 0.12f, plotY + plotH * 0.14f), "I  Supergiants", HorizontalAlignment.Left, 110.0f, 9, ExponentialTheme.TextFooter);

        DrawRect(new Rect2(plotX + plotW * 0.58f, plotY + plotH * 0.25f, plotW * 0.34f, plotH * 0.22f), ExponentialTheme.DiagramRegionFill, true);
        DrawString(font, new Vector2(plotX + plotW * 0.62f, plotY + plotH * 0.38f), "III  Giants", HorizontalAlignment.Left, 90.0f, 9, ExponentialTheme.TextFooter);

        DrawRect(new Rect2(plotX + plotW * 0.14f, plotY + plotH * 0.68f, plotW * 0.36f, plotH * 0.24f), ExponentialTheme.DiagramRegionFill, true);
        DrawString(font, new Vector2(plotX + plotW * 0.22f, plotY + plotH * 0.82f), "WD", HorizontalAlignment.Left, 44.0f, 9, ExponentialTheme.TextFooter);

        DrawRect(new Rect2(plotX + plotW * 0.84f, plotY + plotH * 0.78f, plotW * 0.14f, plotH * 0.18f), ExponentialTheme.DiagramRegionFill, true);
        DrawString(font, new Vector2(plotX + plotW * 0.85f, plotY + plotH * 0.89f), "BD", HorizontalAlignment.Left, 34.0f, 9, ExponentialTheme.TextFooter);

        // Horizontal log L gridlines & left ticks
        int[] lumTicks = [6, 4, 2, 0, -2, -4];
        foreach (int ll in lumTicks)
        {
            Vector2 pL = ToPlot(LogTeffMax, ll);
            Vector2 pR = ToPlot(LogTeffMin, ll);
            DrawLine(pL, pR, ExponentialTheme.DiagramGrid, 1.0f);
            string txt = ll > 0 ? $"+{ll}" : $"{ll}";
            DrawString(font, new Vector2(0.0f, pL.Y + 3.5f), txt, HorizontalAlignment.Right, plotX - 5.0f, 10, ExponentialTheme.TextMuted);
        }

        // Spectral type markers across top
        (string cls, float logT)[] spectralMarks =
        [
            ("O", 4.52f), ("B", 4.24f), ("A", 3.94f), ("F", 3.82f),
            ("G", 3.75f), ("K", 3.64f), ("M", 3.49f)
        ];
        foreach ((string cls, float logT) in spectralMarks)
        {
            Vector2 pTop = ToPlot(logT, LogLumMax);
            Vector2 pBot = ToPlot(logT, LogLumMin);
            DrawLine(pTop, pBot, ExponentialTheme.DiagramGrid, 1.0f);
            DrawString(font, new Vector2(pTop.X - 7.0f, plotY - 3.0f), cls, HorizontalAlignment.Center, 14.0f, 10, ExponentialTheme.TextMuted);
        }

        // Temperature ticks along bottom
        (string lbl, float logT)[] tempTicks = [("100k", 5.0f), ("30k", 4.477f), ("10k", 4.0f), ("5.8k", 3.762f), ("3k", 3.477f)];
        foreach ((string lbl, float logT) in tempTicks)
        {
            Vector2 pBot = ToPlot(logT, LogLumMin);
            DrawString(font, new Vector2(pBot.X - 18.0f, plotY + plotH + 12.0f), lbl, HorizontalAlignment.Center, 36.0f, 9, ExponentialTheme.TextFooter);
        }

        // Metallicity-matched ZAMS polyline
        if (_zamsPoints.Length >= 2)
        {
            var screenPts = new List<Vector2>(_zamsPoints.Length);
            for (int i = 0; i < _zamsPoints.Length; i++)
            {
                Vector2 p = ToPlot(_zamsPoints[i].X, _zamsPoints[i].Y);
                if (rect.HasPoint(p)) screenPts.Add(p);
            }
            if (screenPts.Count >= 2)
            {
                DrawPolyline([.. screenPts], ExponentialTheme.DiagramZams, 1.4f, true);
            }
        }

        // Sun reference marker
        Vector2 sunP = ToPlot(3.762f, 0.0f);
        DrawArc(sunP, 3.2f, 0.0f, MathF.Tau, 16, ExponentialTheme.DiagramSunRef, 1.1f, true);
        DrawCircle(sunP, 1.1f, ExponentialTheme.DiagramSunRef);

        // Helper to clamp mapped points safely inside the plot frame
        Vector2 ToClampedPlot(Vector2 pt)
        {
            Vector2 p = ToPlot(pt.X, pt.Y);
            p.X = Math.Clamp(p.X, plotX + 2.0f, plotX + plotW - 2.0f);
            p.Y = Math.Clamp(p.Y, plotY + 2.0f, plotY + plotH - 2.0f);
            return p;
        }

        // Color-coded evolutionary stage segments (solid = past, dashed = future)
        HrStageSegment[] stages = _hrTrack.Stages ?? [];
        for (int s = 0; s < stages.Length; s++)
        {
            HrStageSegment seg = stages[s];
            Color stageCol = ExponentialTheme.GetStageColor(seg.Stage);

            if (seg.FuturePoints != null && seg.FuturePoints.Length >= 2)
            {
                var futScreen = new Vector2[seg.FuturePoints.Length];
                for (int i = 0; i < seg.FuturePoints.Length; i++)
                {
                    futScreen[i] = ToClampedPlot(seg.FuturePoints[i]);
                }
                Color futCol = stageCol with { A = stageCol.A * 0.82f };
                DrawDashedPolyline(futScreen, futCol, 2.0f, 5.0f, 3.5f);
            }

            if (seg.PastPoints != null && seg.PastPoints.Length >= 2)
            {
                var pastScreen = new Vector2[seg.PastPoints.Length];
                for (int i = 0; i < seg.PastPoints.Length; i++)
                {
                    pastScreen[i] = ToClampedPlot(seg.PastPoints[i]);
                }
                DrawPolyline(pastScreen, stageCol, 2.6f, true);
            }
        }

        // Mark ZAMS entry & endpoint (SN / WD) on the evolutionary curve
        if (stages.Length > 0)
        {
            Vector2 zamsP = ToClampedPlot(_hrTrack.ZamsPoint);
            DrawCircle(zamsP, 2.6f, ExponentialTheme.DiagramZams);

            Vector2 endP = ToClampedPlot(_hrTrack.EndPoint);
            if (_hrTrack.EndsInSupernova)
            {
                DrawCircle(endP, 3.4f, ExponentialTheme.DiagramSnMarker);
                DrawString(font, new Vector2(endP.X + 6.0f, endP.Y + 3.5f), "SN", HorizontalAlignment.Left, 28.0f, 9, ExponentialTheme.DiagramSnMarker);
            }
            else if (_star.InitialMassSolar >= 0.08)
            {
                DrawCircle(endP, 2.8f, ExponentialTheme.StageWhiteDwarf);
                DrawString(font, new Vector2(endP.X + 5.0f, endP.Y + 3.5f), "WD", HorizontalAlignment.Left, 28.0f, 9, ExponentialTheme.StageWhiteDwarf);
            }
        }

        // Current star position marker
        if (_star.LuminositySolar > 0.0 && _star.EffectiveTempK > 0.0)
        {
            float rawLogT = (float)Math.Log10(Math.Max(_star.EffectiveTempK, 100.0));
            float rawLogL = (float)Math.Log10(Math.Max(_star.LuminositySolar, 1e-8));
            bool clippedHot = rawLogT > LogTeffMax;

            Vector2 starP = ToPlot(
                Math.Clamp(rawLogT, LogTeffMin, LogTeffMax),
                Math.Clamp(rawLogL, LogLumMin, LogLumMax)
            );
            DrawLine(new Vector2(plotX, starP.Y), new Vector2(plotX + plotW, starP.Y), ExponentialTheme.DiagramAxis, 0.7f);
            DrawLine(new Vector2(starP.X, plotY), new Vector2(starP.X, plotY + plotH), ExponentialTheme.DiagramAxis, 0.7f);
            DrawCircle(starP, 4.8f, _star.Color);
            DrawArc(starP, 7.6f, 0.0f, MathF.Tau, 24, ExponentialTheme.ReticleSelected, 1.6f, true);

            if (clippedHot)
            {
                DrawString(font, new Vector2(starP.X + 10.0f, starP.Y + 3.5f), "\u2190 hotter", HorizontalAlignment.Left, 64.0f, 9, ExponentialTheme.ReticleSelected);
            }
        }

        DrawRect(rect, ExponentialTheme.InsetBorder, filled: false, width: 1.0f);

        // Log-weighted lifetime stage timeline bar
        float barX = plotX;
        float barY = plotY + plotH + 20.0f;
        float barW = plotW;
        const float barH = 10.0f;

        if (stages.Length > 0)
        {
            DrawRect(new Rect2(barX, barY, barW, barH), ExponentialTheme.InsetBackground, filled: true);

            double[] weights = new double[stages.Length];
            double totalWeight = 0.0;
            for (int i = 0; i < stages.Length; i++)
            {
                double wVal = stages[i].IsOngoingCooling
                    ? 6.2
                    : Math.Max(Math.Log10(Math.Max(stages[i].DurationGyr, 1e-6) * 1e6 + 1.0), 0.55);
                weights[i] = wVal;
                totalWeight += wVal;
            }

            float curX = barX;
            float tickX = barX;
            bool hasTick = false;
            for (int i = 0; i < stages.Length; i++)
            {
                float segW = (i == stages.Length - 1)
                    ? (barX + barW - curX)
                    : MathF.Max((float)(weights[i] / Math.Max(totalWeight, 1e-6)) * barW, 2.0f);
                Color stageCol = ExponentialTheme.GetStageColor(stages[i].Stage);
                DrawRect(new Rect2(curX, barY, segW, barH), stageCol, filled: true);
                if (i > 0)
                {
                    DrawLine(new Vector2(curX, barY), new Vector2(curX, barY + barH), ExponentialTheme.InsetBackground, 1.0f);
                }
                if (stages[i].IsCurrentStage)
                {
                    tickX = curX + segW * (float)Math.Clamp(_hrTrack.CurrentStageProgress, 0.0, 1.0);
                    hasTick = true;
                }
                curX += segW;
            }
            DrawRect(new Rect2(barX, barY, barW, barH), ExponentialTheme.InsetBorder, filled: false, width: 1.0f);

            if (hasTick)
            {
                DrawLine(new Vector2(tickX, barY - 2.5f), new Vector2(tickX, barY + barH + 2.5f), ExponentialTheme.TextPrimary, 2.0f);
            }
        }

        // 2-column color-coded stage & duration legend
        int colCount = stages.Length <= 2 ? 1 : 2;
        float colGap = 14.0f;
        float colW = colCount == 1 ? barW : (barW - colGap) * 0.5f;
        int rowCount = (stages.Length + colCount - 1) / colCount;
        float legStartY = barY + barH + 17.0f;
        const float rowStep = 14.5f;

        for (int i = 0; i < stages.Length; i++)
        {
            HrStageSegment seg = stages[i];
            int col = colCount == 1 ? 0 : (i / rowCount);
            int row = colCount == 1 ? i : (i % rowCount);
            float lx = barX + col * (colW + colGap);
            float ly = legStartY + row * rowStep;

            Color swCol = ExponentialTheme.GetStageColor(seg.Stage);
            DrawRect(new Rect2(lx, ly - 5.5f, 10.0f, 4.5f), swCol, filled: true);

            string nameText = seg.IsCurrentStage ? $"\u25b8 {seg.ShortLabel}" : seg.ShortLabel;
            Color nameCol = seg.IsCurrentStage ? ExponentialTheme.TextPrimary : ExponentialTheme.TextSecondary;
            Color durCol = seg.IsCurrentStage ? ExponentialTheme.TextPrimary : ExponentialTheme.TextMuted;
            string durText = HrEvolutionTracks.FormatStageDuration(seg.DurationGyr, seg.IsOngoingCooling);

            float durReserve = 72.0f;
            float nameW = MathF.Max(colW - 14.0f - durReserve, 40.0f);
            DrawString(font, new Vector2(lx + 14.0f, ly), nameText, HorizontalAlignment.Left, nameW, capSize, nameCol);
            DrawString(font, new Vector2(lx + colW - durReserve, ly), durText, HorizontalAlignment.Right, durReserve, capSize, durCol);
        }

        // Compact style hint row
        float hintY = legStartY + Math.Max(rowCount, 1) * rowStep + 5.0f;
        DrawString(
            font,
            new Vector2(plotX, hintY),
            "\u2501 solid = past  \u00b7  \u2504 dashed = future  \u00b7  bar \u221d log \u0394t  \u00b7  blue ZAMS  \u00b7  \u2609 Sun",
            HorizontalAlignment.Left,
            plotW,
            9,
            ExponentialTheme.TextFooter
        );
    }

    private void DrawDashedPolyline(Vector2[] pts, Color color, float width, float dashLen, float gapLen)
    {
        float cycle = dashLen + gapLen;
        float distAcc = 0.0f;
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i];
            Vector2 b = pts[i + 1];
            float segLen = a.DistanceTo(b);
            if (segLen < 0.01f) continue;

            Vector2 dir = (b - a) / segLen;
            float pos = 0.0f;
            while (pos < segLen)
            {
                float mod = distAcc % cycle;
                float step = MathF.Min(segLen - pos, mod < dashLen ? dashLen - mod : cycle - mod);
                if (mod < dashLen)
                {
                    DrawLine(a + dir * pos, a + dir * (pos + step), color, width, true);
                }
                pos += step;
                distAcc += step;
            }
        }
    }

    private void DrawKerrDiagram(float w)
    {
        Font font = ExponentialTheme.RegularFont;
        const int capSize = ExponentialTheme.FontSizeCaption;

        DrawString(font, new Vector2(0.0f, 11.0f), _bhTitle, HorizontalAlignment.Left, w * 0.65f, capSize, ExponentialTheme.TextMuted);
        DrawString(font, new Vector2(w * 0.5f, 11.0f), $"a_* = {_bhSpinAStar:F3}", HorizontalAlignment.Right, w * 0.5f, capSize, ExponentialTheme.TextSecondary);

        float boxY = 20.0f;
        float boxH = 122.0f;
        DrawRect(new Rect2(0.0f, boxY, w, boxH), ExponentialTheme.InsetBackground, filled: true);
        DrawRect(new Rect2(0.0f, boxY, w, boxH), ExponentialTheme.InsetBorder, filled: false, width: 1.0f);

        var center = new Vector2(w * 0.34f, boxY + boxH * 0.5f);
        const float maxRg = 6.5f;
        float pxPerRg = (boxH * 0.43f) / maxRg;

        double a = Math.Clamp(_bhSpinAStar, 0.0, 0.998);
        float rPlusRg = (float)(1.0 + Math.Sqrt(Math.Max(0.0, 1.0 - a * a)));
        float rShadowRg = MathF.Sqrt(27.0f);
        float rIscoRg = (float)_bhIscoRg;

        // Vertical spin axis J
        DrawLine(new Vector2(center.X, boxY + 8.0f), new Vector2(center.X, boxY + boxH - 8.0f), ExponentialTheme.DiagramAxis, 1.0f);
        DrawString(font, new Vector2(center.X + 4.0f, boxY + 16.0f), "J", HorizontalAlignment.Left, 16.0f, 9, ExponentialTheme.TextSecondary);

        // Shadow radius R_sh = sqrt(27) r_g
        DrawArc(center, rShadowRg * pxPerRg, 0.0f, MathF.Tau, 56, ExponentialTheme.DiagramShadow, 1.0f, true);

        // Prograde ISCO orbit ring
        DrawArc(center, rIscoRg * pxPerRg, 0.0f, MathF.Tau, 56, ExponentialTheme.DiagramIsco, 1.6f, true);

        // Oblate Kerr ergosphere (equator = 2 r_g, poles = r_+)
        var ergoPts = new Vector2[49];
        for (int i = 0; i <= 48; i++)
        {
            float th = (i / 48.0f) * MathF.Tau;
            float cosT = MathF.Cos(th);
            float rErgo = 1.0f + MathF.Sqrt(MathF.Max(0.0f, 1.0f - (float)(a * a) * cosT * cosT));
            ergoPts[i] = center + new Vector2(MathF.Sin(th) * rErgo * pxPerRg, -cosT * rErgo * pxPerRg);
        }
        DrawPolyline(ergoPts, ExponentialTheme.DiagramErgosphere, 1.3f, true);

        // Event horizon core + photon ring hint
        DrawCircle(center, rPlusRg * pxPerRg, ExponentialTheme.DiagramHorizon);
        DrawArc(center, rPlusRg * pxPerRg, 0.0f, MathF.Tau, 36, ExponentialTheme.DiagramPhotonRing, 1.2f, true);

        // Right-side legend
        float lx = w * 0.62f;
        float lw = w - lx - 10.0f;
        (Color col, string text)[] legend =
        [
            (ExponentialTheme.DiagramPhotonRing, $"Horizon  r_+ = {rPlusRg:F2} r_g"),
            (ExponentialTheme.DiagramErgosphere, "Ergosphere  r_e = 2.00 r_g"),
            (ExponentialTheme.DiagramIsco, $"ISCO  R = {rIscoRg:F2} r_g"),
            (ExponentialTheme.DiagramShadow, $"Shadow  R_sh = {rShadowRg:F2} r_g")
        ];
        for (int i = 0; i < legend.Length; i++)
        {
            float ly = boxY + 30.0f + i * 21.0f;
            DrawRect(new Rect2(lx, ly - 7.0f, 8.0f, 8.0f), legend[i].col, filled: true);
            DrawString(font, new Vector2(lx + 13.0f, ly), legend[i].text, HorizontalAlignment.Left, lw - 13.0f, 10, ExponentialTheme.TextSecondary);
        }
    }
}
