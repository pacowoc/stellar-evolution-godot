using System;
using Godot;
using StellarEvolution.GalaxyView;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Independent OS-style inspection window for a single celestial object (star, remnant,
/// nebula, or central supermassive black hole) inside Galaxy View. Keyed by a unique
/// <see cref="WindowId"/> so multiple objects can stay open or docked simultaneously.
/// </summary>
public partial class ObjectInspectionWindow : FloatingWindowPanel
{
    public string WindowId { get; }
    public string WindowTitle { get; private set; } = "Object";
    public SidebarWindowCategory WindowCategory { get; private set; } = SidebarWindowCategory.Other;

    public event Action<ObjectInspectionWindow>? GoToRequested;
    public event Action<ObjectInspectionWindow>? MinimizeRequested;
    public event Action<ObjectInspectionWindow>? CloseRequested;

    private Button _goButton = null!;
    private Label _typeLabel = null!;
    private Label _nameLabel = null!;
    private MathLabel _heroLabel = null!;
    private MathLabel _subLabel = null!;
    private ScrollContainer _scroll = null!;
    private StarDiagramsControl _starDiagrams = null!;
    private HSeparator _diagramsSep = null!;
    private VBoxContainer _rowsBox = null!;

    public ObjectInspectionWindow(string windowId)
    {
        WindowId = windowId;
        Name = $"ObjectWindow_{windowId.Replace(':', '_')}";
        MinWindowSize = new Vector2(248.0f, 210.0f);
        BuildUi();
    }

    private void BuildUi()
    {
        var root = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
        AddChild(root);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", ExponentialTheme.HeaderSeparation);
        RegisterDragHandle(header);
        root.AddChild(header);

        var titleBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        titleBox.AddThemeConstantOverride("separation", ExponentialTheme.TitleSeparation);
        header.AddChild(titleBox);

        _typeLabel = ExponentialTheme.CreateLabel("", ExponentialTheme.FontSizeCaption, ExponentialTheme.TextMuted);
        _typeLabel.MouseFilter = MouseFilterEnum.Ignore;
        titleBox.AddChild(_typeLabel);

        _nameLabel = ExponentialTheme.CreateLabel("", ExponentialTheme.FontSizeTitle, ExponentialTheme.TextPrimary);
        _nameLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _nameLabel.MouseFilter = MouseFilterEnum.Ignore;
        titleBox.AddChild(_nameLabel);

        var headerButtons = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ShrinkBegin
        };
        headerButtons.AddThemeConstantOverride("separation", 2);
        _goButton = ExponentialTheme.CreateGoButton(() => GoToRequested?.Invoke(this), "Go to object");
        headerButtons.AddChild(_goButton);
        headerButtons.AddChild(ExponentialTheme.CreateMinimizeButton(() => MinimizeRequested?.Invoke(this)));
        headerButtons.AddChild(ExponentialTheme.CreateCloseButton(() => CloseRequested?.Invoke(this)));
        header.AddChild(headerButtons);
        root.AddChild(ExponentialTheme.CreateHairlineSeparator());

        var inset = new PanelContainer();
        ExponentialTheme.ApplyInsetStyle(inset);
        root.AddChild(inset);

        var insetBox = new VBoxContainer();
        insetBox.AddThemeConstantOverride("separation", ExponentialTheme.InsetSeparation);
        inset.AddChild(insetBox);

        _heroLabel = ExponentialTheme.CreateMathLabel(
            "",
            ExponentialTheme.FontSizeHero,
            ExponentialTheme.TextPrimary,
            alignment: HorizontalAlignment.Center
        );
        _heroLabel.ClipWidth = true;
        insetBox.AddChild(_heroLabel);

        _subLabel = ExponentialTheme.CreateMathLabel(
            "",
            ExponentialTheme.FontSizeBody,
            ExponentialTheme.TextSecondary,
            alignment: HorizontalAlignment.Center
        );
        _subLabel.ClipWidth = true;
        insetBox.AddChild(_subLabel);

        root.AddChild(ExponentialTheme.CreateHairlineSeparator());

        _scroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            CustomMinimumSize = new Vector2(0.0f, 80.0f)
        };
        ExponentialTheme.ApplyScrollbarTheme(_scroll);
        root.AddChild(_scroll);

        var scrollContent = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        scrollContent.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
        _scroll.AddChild(scrollContent);

        _starDiagrams = new StarDiagramsControl();
        scrollContent.AddChild(_starDiagrams);

        _diagramsSep = ExponentialTheme.CreateHairlineSeparator();
        _diagramsSep.Visible = false;
        scrollContent.AddChild(_diagramsSep);

        _rowsBox = new VBoxContainer();
        _rowsBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
        scrollContent.AddChild(_rowsBox);
    }

    public void PopulateStar(StarStats star, GalacticNebula? hostNebula)
    {
        _typeLabel.Text = StellarEvolutionModel.GetStateDisplayName(star.State).ToUpperInvariant();
        _nameLabel.Text = CelestialNameGenerator.Generate(star.Seed);
        _heroLabel.Text = star.State == StellarEvolutionState.BlackHole
            ? $"M = {star.CurrentMassSolar:F2} M_\u2609"
            : $"{star.SpectralClass}  \u00b7  M = {star.CurrentMassSolar:F2} M_\u2609";
        _subLabel.Text = star.State == StellarEvolutionState.BlackHole
            ? $"R_s = {star.RadiusSolar * 695700.0:F1} km  \u00b7  a_* = {star.SpinAStar:F3}"
            : $"T_{{eff}} = {star.EffectiveTempK:N0} K  \u00b7  L = {AstronomicalUnits.FormatScientificMath(star.LuminositySolar, 2)} L_\u2609";

        ClearRows();
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Initial Mass  M_0").Text = $"{star.InitialMassSolar:F3} M_\u2609";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Radius  R").Text = star.RadiusSolar < 0.01
            ? $"{star.RadiusSolar * 695700.0:F0} km"
            : $"{star.RadiusSolar:F2} R_\u2609";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Surface Grav.  log g").Text = $"{star.LogG:F2}";
        double vEsc = StellarEvolutionModel.ComputeEscapeVelocityKmS(star.CurrentMassSolar, star.RadiusSolar, star.State);
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Escape Vel.  v_{esc}").Text = star.State == StellarEvolutionState.BlackHole
            ? "c (299,792 km/s)"
            : (vEsc >= 100_000.0 ? $"{AstronomicalUnits.FormatScientificMath(vEsc, 2)} km/s" : $"{vEsc:N0} km/s");
        if (star.State != StellarEvolutionState.BlackHole)
        {
            double rho = StellarEvolutionModel.ComputeMeanDensityGCm3(star.CurrentMassSolar, star.RadiusSolar);
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Mean Density  \u03c1").Text = $"{AstronomicalUnits.FormatScientificMath(rho, 2)} g/cm^3";
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Abs. Mag  M_V").Text = $"{star.AbsoluteMagV:F2}";
            (double InnerAu, double OuterAu)? hz = StellarEvolutionModel.ComputeHabitableZoneAu(star);
            if (hz.HasValue)
            {
                ExponentialTheme.AddKeyValueRow(_rowsBox, "Habitable Zone").Text = $"{hz.Value.InnerAu:F2} \u2013 {hz.Value.OuterAu:F2} AU";
            }
        }
        if (star.State == StellarEvolutionState.BlackHole)
        {
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Kerr Spin  a_*").Text = $"{star.SpinAStar:F3}";
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(star.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
        }
        else if (star.State == StellarEvolutionState.NeutronStar)
        {
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Spin Period  P").Text = $"{StellarEvolutionModel.FormatRotationPeriod(star.RotationPeriodDays)}  (a_* = {star.SpinAStar:F3})";
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Equat. Vel.  v_{rot}").Text = $"{star.EquatorialVelocityKmS:F0} km/s";
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(star.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
        }
        else
        {
            string vStr = star.EquatorialVelocityKmS < 10.0
                ? $"{star.EquatorialVelocityKmS:F2} km/s"
                : $"{star.EquatorialVelocityKmS:F1} km/s";
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Rotation  P / v_{rot}").Text = $"{StellarEvolutionModel.FormatRotationPeriod(star.RotationPeriodDays)}  /  {vStr}";
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(star.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
        }
        string lifeStr = star.MsLifetimeGyr > 500.0 ? ">500 Gyr" : $"{star.MsLifetimeGyr:F3} Gyr";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Age / t_{MS}").Text = $"{star.AgeGyr:F3} / {lifeStr}";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Metallicity  [Fe/H]").Text = $"{star.MetallicityFeH:+0.00;-0.00} dex";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Alpha Ratio  [\u03b1/Fe]").Text = $"{star.AlphaOverFe:+0.00;-0.00} dex";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Birth Dust  T_d").Text = $"{star.BirthDustTempK:F1} K";
        if (hostNebula.HasValue)
        {
            ExponentialTheme.AddKeyValueRow(_rowsBox, "Host Nebula").Text = hostNebula.Value.Name;
        }

        _starDiagrams.SetStar(star);
        _diagramsSep.Visible = true;
        WindowTitle = _nameLabel.Text;
        _goButton.TooltipText = $"Go to {WindowTitle}";
        WindowCategory = star.State == StellarEvolutionState.BlackHole
            ? SidebarWindowCategory.BlackHoles
            : SidebarWindowCategory.Stars;
        ApplyDefaultSize(
            star.State == StellarEvolutionState.BlackHole
                ? ExponentialTheme.DefaultPanelWidth
                : ExponentialTheme.StarPanelWidth,
            hasDiagrams: true
        );
    }

    public void PopulateNebula(GalacticNebula nebula)
    {
        _typeLabel.Text = GalacticIsmModel.GetNebulaTypeDisplayName(nebula.Type).ToUpperInvariant();
        _nameLabel.Text = nebula.Name;
        _heroLabel.Text = $"M = {AstronomicalUnits.FormatSolarMassMath(nebula.MassSolar, 2)}";
        _subLabel.Text = $"T_d = {nebula.DustTempK:F1} K  \u00b7  U = {nebula.RadiationFieldU:F1} G_0";

        ClearRows();
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Radius  R").Text = $"{nebula.RadiusKpc * 1000.0:F0} pc";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Age").Text = nebula.AgeGyr < 0.01
            ? $"{nebula.AgeGyr * 1000.0:F2} Myr"
            : $"{nebula.AgeGyr:F2} Gyr";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Metallicity  [Fe/H]").Text = $"{nebula.MetallicityFeH:+0.00;-0.00} dex";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Alpha Ratio  [\u03b1/Fe]").Text = $"{nebula.AlphaOverFe:+0.00;-0.00} dex";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "IMF Turnover  m_c").Text = $"{nebula.ImfTurnoverMassSolar:F2} M_\u2609";

        _starDiagrams.Clear();
        _diagramsSep.Visible = false;
        WindowTitle = nebula.Name;
        _goButton.TooltipText = $"Go to {WindowTitle}";
        WindowCategory = SidebarWindowCategory.Nebulae;
        ApplyDefaultSize(ExponentialTheme.DefaultPanelWidth, hasDiagrams: false);
    }

    public void PopulateSmbh(SmbhStats smbh)
    {
        _typeLabel.Text = smbh.Classification.ToUpperInvariant();
        _nameLabel.Text = smbh.Name;
        _heroLabel.Text = $"M_{{BH}} = {AstronomicalUnits.FormatSolarMassMath(smbh.MassSolar, 2)}";
        _subLabel.Text = $"a_* = {smbh.SpinAStar:F3}  \u00b7  R_s = {SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.SchwarzschildRadiusKm)}";

        ClearRows();
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Accretion Regime").Text = SupermassiveBlackHoleModel.GetRegimeDisplayName(smbh.Regime);
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Event Horizon  r_+").Text = SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.EventHorizonRadiusKm);
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "ISCO Radius  R_{ISCO}").Text = $"{smbh.IscoRadiusRg:F2} r_g ({SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.IscoRadiusKm)})";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Shadow Rad.  R_{sh}").Text = SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.ShadowRadiusKm);
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Rad. Efficiency  \u03b7").Text = $"{smbh.RadiativeEfficiency * 100.0:F1}%";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Eddington Lum.  L_{Edd}").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.EddingtonLuminosityErgS, 2)} erg/s";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Bol. Lum.  L_{bol}").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.BolometricLuminosityErgS, 2)} erg/s";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Eddington Ratio  \u03bb_{Edd}").Text = AstronomicalUnits.FormatScientificMath(smbh.EddingtonRatio, 2);
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Accretion Rate  M\u0307").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.AccretionRateSolarPerYr, 2)} M_\u2609/yr";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Peak Disk Temp.  T_{pk}").Text = smbh.PeakDiskTempK >= 100_000.0
            ? $"{AstronomicalUnits.FormatScientificMath(smbh.PeakDiskTempK, 2)} K"
            : $"{smbh.PeakDiskTempK:N0} K";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Influence Rad.  R_{infl}").Text = $"{smbh.SphereOfInfluencePc:F2} pc (\u03c3={smbh.BulgeVelocityDispersionKmS:F0} km/s)";
        ExponentialTheme.AddKeyValueRow(_rowsBox, "Relativistic Jet").Text = smbh.HasRelativisticJet ? "Active (Blandford\u2013Znajek)" : "None / Dormant";

        _starDiagrams.SetSmbh(smbh);
        _diagramsSep.Visible = true;
        WindowTitle = smbh.Name;
        _goButton.TooltipText = $"Go to {WindowTitle}";
        WindowCategory = SidebarWindowCategory.BlackHoles;
        ApplyDefaultSize(ExponentialTheme.DefaultPanelWidth, hasDiagrams: true);
    }

    private void ApplyDefaultSize(float width, bool hasDiagrams)
    {
        float vpH = GetViewport()?.GetVisibleRect().Size.Y ?? 720.0f;
        float targetH = hasDiagrams
            ? Math.Clamp(vpH - 120.0f, 360.0f, 580.0f)
            : Math.Clamp(vpH - 260.0f, 240.0f, 330.0f);
        SetPreferredSize(width, targetH, respectUserResize: true);
    }

    private void ClearRows()
    {
        foreach (Node child in _rowsBox.GetChildren())
        {
            _rowsBox.RemoveChild(child);
            child.QueueFree();
        }
    }
}
