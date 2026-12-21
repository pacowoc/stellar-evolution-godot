using System;
using Godot;
using StellarEvolution.UI.Utils;
using StellarEvolution.UniverseMap;
using StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

namespace StellarEvolution.UI;

/// <summary>
/// Minimalist, Exponential Idle-styled pop-out panel displaying detailed
/// metadata for the currently selected <see cref="GalaxyCluster"/> or member
/// <see cref="Galaxy"/>. All visual styling is sourced from <see cref="ExponentialTheme"/>.
/// </summary>
public partial class ClusterInfoPanel : PanelContainer
{
    [Export] private GalaxyClusterChunkManager? _chunkManager;
    [Export] private GalaxyDotFieldManager? _galaxyManager;

    private Label _classLabel = null!;
    private Label _nameLabel = null!;
    private Label _distanceHeroLabel = null!;
    private Label _distanceSubLabel = null!;
    private MathLabel _signatureLabel = null!;
    private Label _idLabel = null!;
    private Label _footerLabel = null!;

    private VBoxContainer _clusterBody = null!;
    private MathLabel _compositionValue = null!;
    private MathLabel _formationZValue = null!;
    private MathLabel _feHValue = null!;
    private MathLabel _sigmaValue = null!;
    private MathLabel _icmTempValue = null!;
    private MathLabel _xrayLumValue = null!;
    private MathLabel _richnessValue = null!;
    private MathLabel _radiusValue = null!;
    private MathLabel _elongationValue = null!;
    private MathLabel _volumeValue = null!;
    private MathLabel _chunkCellValue = null!;
    private MathLabel _worldPosValue = null!;

    private VBoxContainer _galaxyBody = null!;
    private MathLabel _galaxyColorValue = null!;
    private MathLabel _galaxyFeHValue = null!;
    private MathLabel _galaxySfrValue = null!;
    private MathLabel _galaxyEffRadiusValue = null!;
    private MathLabel _galaxySpeedValue = null!;
    private MathLabel _galaxyClusterRadiusValue = null!;
    private MathLabel _galaxyMotherValue = null!;

    private GalaxyCluster? _selectedCluster;
    private Galaxy? _selectedGalaxy;
    private Tween? _activeTween;
    private UiSidebar? _sidebar;
    private const string SidebarId = "cluster_info";

    private bool _isDragging;
    private Vector2 _dragOffset = Vector2.Zero;
    private float _restPositionY;
    private bool _hasRestPositionY;
    private bool _galaxyManagerConnected;

    public override void _Ready()
    {
        BuildLayout();

        // Top-right anchoring with fixed width
        AnchorLeft = 1.0f;
        AnchorRight = 1.0f;
        AnchorTop = 0.0f;
        AnchorBottom = 0.0f;
        OffsetLeft = -(ExponentialTheme.DefaultPanelWidth + ExponentialTheme.DefaultPanelMargin);
        OffsetRight = -ExponentialTheme.DefaultPanelMargin;
        OffsetTop = ExponentialTheme.DefaultPanelMargin;
        OffsetBottom = ExponentialTheme.DefaultPanelMargin;
        CustomMinimumSize = new Vector2(ExponentialTheme.DefaultPanelWidth, 0.0f);

        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
        Visible = false;

        _sidebar = new UiSidebar { Name = "ClusterUiSidebar" };
        GetParent()?.CallDeferred(Node.MethodName.AddChild, _sidebar);

        if (_chunkManager == null)
        {
            _chunkManager = GetTree()?.Root.FindChild(
                "GalaxyClusterChunkManager",
                recursive: true,
                owned: false
            ) as GalaxyClusterChunkManager;
        }

        if (_chunkManager != null)
        {
            _chunkManager.ClusterSelected += ShowCluster;
            _chunkManager.GenerationContextChanged += OnGenerationContextChanged;
        }
        else
        {
            GD.PushWarning("ClusterInfoPanel: GalaxyClusterChunkManager reference not found.");
        }

        if (!TryConnectGalaxyManager())
        {
            GD.PushWarning("ClusterInfoPanel: GalaxyDotFieldManager reference not found; will retry when available.");
        }
    }

    private bool TryConnectGalaxyManager()
    {
        if (_galaxyManagerConnected)
            return true;

        if (_galaxyManager == null || !IsInstanceValid(_galaxyManager))
        {
            _galaxyManager = GetTree()?.Root.FindChild(
                "GalaxyDotFieldManager",
                recursive: true,
                owned: false
            ) as GalaxyDotFieldManager;
        }

        if (_galaxyManager == null || !IsInstanceValid(_galaxyManager))
            return false;

        _galaxyManager.ClusterInspectionEntered += OnClusterInspectionEntered;
        _galaxyManager.ClusterInspectionExited += OnClusterInspectionExited;
        _galaxyManager.GalaxySelected += ShowGalaxy;
        _galaxyManager.GalaxyDeselected += OnGalaxyDeselected;
        _galaxyManagerConnected = true;
        return true;
    }

    public override void _ExitTree()
    {
        if (_chunkManager != null && IsInstanceValid(_chunkManager))
        {
            _chunkManager.ClusterSelected -= ShowCluster;
            _chunkManager.GenerationContextChanged -= OnGenerationContextChanged;
        }

        if (_galaxyManagerConnected && _galaxyManager != null && IsInstanceValid(_galaxyManager))
        {
            _galaxyManager.ClusterInspectionEntered -= OnClusterInspectionEntered;
            _galaxyManager.ClusterInspectionExited -= OnClusterInspectionExited;
            _galaxyManager.GalaxySelected -= ShowGalaxy;
            _galaxyManager.GalaxyDeselected -= OnGalaxyDeselected;
            _galaxyManagerConnected = false;
        }

        KillTween();
    }

    public override void _Process(double delta)
    {
        if (!_galaxyManagerConnected)
        {
            TryConnectGalaxyManager();
        }

        if (Visible && (_selectedGalaxy != null || _selectedCluster != null))
        {
            UpdateCameraDistance();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo)
            return;

        bool isMinimized = _sidebar != null && _sidebar.IsMinimized(SidebarId);
        if (keyEvent.Keycode == Key.H && (_selectedCluster != null || _selectedGalaxy != null))
        {
            if (isMinimized)
            {
                _sidebar!.RestorePanel(SidebarId);
            }
            else if (Visible)
            {
                MinimizeToSidebar();
            }
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!Visible && !isMinimized)
            return;

        if (keyEvent.Keycode == Key.Backspace && _selectedGalaxy != null)
        {
            if (_galaxyManager != null && IsInstanceValid(_galaxyManager))
            {
                _galaxyManager.ClearGalaxySelection();
            }
            else
            {
                OnGalaxyDeselected();
            }
            GetViewport().SetInputAsHandled();
        }
        else if (keyEvent.Keycode == Key.Escape)
        {
            HidePanel();
            GetViewport().SetInputAsHandled();
        }
    }

    public void ShowCluster(GalaxyCluster cluster)
    {
        _selectedCluster = cluster;
        _selectedGalaxy = null;
        PopulateClusterFields(cluster);
        if (_sidebar != null && _sidebar.IsMinimized(SidebarId))
        {
            _sidebar.UpdateMinimizedTitle(SidebarId, GetSidebarTitle());
        }
        else
        {
            AnimateOpenOrPulse();
        }
    }

    public void ShowGalaxy(Galaxy galaxy)
    {
        _selectedCluster = galaxy.MotherCluster;
        _selectedGalaxy = galaxy;
        PopulateGalaxyFields(galaxy);
        if (_sidebar != null && _sidebar.IsMinimized(SidebarId))
        {
            _sidebar.UpdateMinimizedTitle(SidebarId, GetSidebarTitle());
        }
        else
        {
            AnimateOpenOrPulse();
        }
    }

    private string GetSidebarTitle() =>
        _selectedGalaxy != null ? _selectedGalaxy.Name : (_selectedCluster?.Name ?? "Cluster Info");

    public void MinimizeToSidebar()
    {
        if (_sidebar == null)
            return;

        KillTween();
        _isDragging = false;
        _sidebar.MinimizePanel(
            SidebarId,
            GetSidebarTitle(),
            this,
            onRestored: () =>
            {
                Color mod = Modulate;
                mod.A = 1.0f;
                Modulate = mod;
                UpdateCameraDistance();
            }
        );
    }

    public void HidePanel()
    {
        bool isMinimized = _sidebar != null && _sidebar.IsMinimized(SidebarId);
        if (!Visible && !isMinimized)
            return;

        KillTween();
        _isDragging = false;
        _sidebar?.RemoveMinimized(SidebarId);

        if (_galaxyManager != null && IsInstanceValid(_galaxyManager) && _galaxyManager.IsInspectingCluster)
        {
            _galaxyManager.ExitClusterInspection();
        }

        if (_chunkManager != null && IsInstanceValid(_chunkManager))
        {
            _chunkManager.ClearSelection();
        }

        if (isMinimized)
        {
            Visible = false;
            _selectedCluster = null;
            _selectedGalaxy = null;
            return;
        }

        _activeTween = CreateTween();
        _activeTween.TweenProperty(this, "modulate:a", 0.0f, ExponentialTheme.FadeOutDuration)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.In);
        _activeTween.TweenCallback(Callable.From(() =>
        {
            Visible = false;
            _selectedCluster = null;
            _selectedGalaxy = null;
            if (_hasRestPositionY)
            {
                Vector2 pos = Position;
                pos.Y = _restPositionY;
                Position = pos;
            }
        }));
    }

    private void OnClusterInspectionEntered(GalaxyCluster cluster)
    {
        if (_selectedGalaxy == null)
        {
            _selectedCluster = cluster;
            UpdateFooterText();
        }
    }

    private void OnClusterInspectionExited()
    {
        _selectedGalaxy = null;
        if (_selectedCluster != null && Visible)
        {
            PopulateClusterFields(_selectedCluster);
        }
        else
        {
            UpdateFooterText();
        }
    }

    private void OnGalaxyDeselected()
    {
        _selectedGalaxy = null;
        if (_selectedCluster != null && Visible)
        {
            PopulateClusterFields(_selectedCluster);
        }
    }

    private void AnimateOpenOrPulse()
    {
        bool wasVisible = Visible;
        KillTween();

        if (!wasVisible)
        {
            Visible = true;
            _restPositionY = Position.Y;
            _hasRestPositionY = true;

            Color mod = Modulate;
            mod.A = 0.0f;
            Modulate = mod;

            Vector2 pos = Position;
            pos.Y = _restPositionY + ExponentialTheme.SettleOffsetY;
            Position = pos;

            _activeTween = CreateTween().SetParallel(true);
            _activeTween.TweenProperty(this, "modulate:a", 1.0f, ExponentialTheme.FadeInDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            _activeTween.TweenProperty(this, "position:y", _restPositionY, ExponentialTheme.FadeInDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }
        else
        {
            if (_hasRestPositionY && !_isDragging)
            {
                Vector2 pos = Position;
                pos.Y = _restPositionY;
                Position = pos;
            }

            Color mod = Modulate;
            mod.A = ExponentialTheme.PulseStartAlpha;
            Modulate = mod;

            _activeTween = CreateTween();
            _activeTween.TweenProperty(this, "modulate:a", 1.0f, ExponentialTheme.PulseDuration)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
        }
    }

    private void KillTween()
    {
        if (_activeTween != null && _activeTween.IsValid())
        {
            _activeTween.Kill();
        }
        _activeTween = null;
    }

    private void OnGenerationContextChanged(GenerationContext context)
    {
        if (Visible)
        {
            HidePanel();
        }
        else
        {
            _selectedCluster = null;
            _selectedGalaxy = null;
        }
    }

    private void PopulateClusterFields(GalaxyCluster cluster)
    {
        _clusterBody.Visible = true;
        _galaxyBody.Visible = false;

        GenerationContext ctx = _chunkManager?.Context ?? cluster.Context;
        float regionSize = ctx.GetSafeRegionSize();
        float chunkSize = ctx.GetSafeChunkSize();
        GalaxyClusterProperties p = cluster.GetProperties(ctx);

        double radiusMpc = AstronomicalUnits.ClusterUnitsToMpc(cluster.Radius / regionSize);
        double majorAxisMpc = radiusMpc * cluster.Elongation;
        double volumeMpc3 = (4.0 / 3.0) * Math.PI * radiusMpc * radiusMpc * majorAxisMpc;
        Vector3 worldPos = cluster.GetWorldPosition(chunkSize);

        _classLabel.Text = $"{p.Classification}  \u00b7  {p.DynamicalState}";
        _nameLabel.Text = cluster.Name;
        _signatureLabel.Text =
            $"M = {AstronomicalUnits.FormatSolarMassMath(p.MassSolar, 2)}  \u00b7  t = {p.AgeGyr:F2} Gyr  \u00b7  Z = {p.MetallicitySolar:F2} Z_\u2609";
        _idLabel.Text = $"id = 0x{cluster.Seed:X16}";

        _compositionValue.Text =
            $"DM {p.DarkMatterFraction * 100.0:F1}%  \u00b7  Gas {p.GasFraction * 100.0:F1}%  \u00b7  \u2605 {p.StellarFraction * 100.0:F1}%";
        _formationZValue.Text = $"{p.FormationRedshift:F2}";
        _feHValue.Text = $"{p.MetallicityFeH:+0.00;-0.00} dex";
        _sigmaValue.Text = $"{p.VelocityDispersionKmS:F0} km/s";
        _icmTempValue.Text = AstronomicalUnits.FormatTemperatureKeVMath(p.IcmTemperatureKeV);
        _xrayLumValue.Text = $"{AstronomicalUnits.FormatScientificMath(p.XRayLuminosityErgS, 2)} erg/s";
        _richnessValue.Text = $"~{p.EstimatedGalaxyCount:N0}";

        _radiusValue.Text =
            $"{AstronomicalUnits.FormatParsecScale(radiusMpc, 2)} / {AstronomicalUnits.FormatParsecScale(p.VirialRadiusMpc, 2)}";
        _elongationValue.Text =
            $"{cluster.Elongation:F2}  (a = {AstronomicalUnits.FormatParsecScale(majorAxisMpc, 2)})";
        _volumeValue.Text = volumeMpc3 >= 10_000.0
            ? $"{AstronomicalUnits.FormatScientificMath(volumeMpc3, 2)} Mpc^3"
            : $"{volumeMpc3:F2} Mpc^3";
        _chunkCellValue.Text =
            $"({cluster.Chunk.X}, {cluster.Chunk.Y}, {cluster.Chunk.Z})  \u00b7  ({cluster.Location.X}, {cluster.Location.Y}, {cluster.Location.Z})";
        _worldPosValue.Text = AstronomicalUnits.FormatVectorMpc(AstronomicalUnits.ClusterUnitsToMpc(worldPos), 1);

        UpdateFooterText();
        UpdateCameraDistance();
    }

    private void PopulateGalaxyFields(Galaxy galaxy)
    {
        _clusterBody.Visible = false;
        _galaxyBody.Visible = true;

        GenerationContext ctx = _chunkManager?.Context ?? galaxy.MotherCluster.Context;
        float regionSize = ctx.GetSafeRegionSize();
        double clusterRadiusMpc = AstronomicalUnits.ClusterUnitsToMpc(galaxy.LocalOffsetWorldUnits.Length());
        double r200Pct = galaxy.NormalizedClusterRadius * 100.0;

        _classLabel.Text = $"{galaxy.Morphology.ToUpperInvariant()}  \u00b7  {galaxy.MotherCluster.Name.ToUpperInvariant()}";
        _nameLabel.Text = galaxy.Name;
        _signatureLabel.Text =
            $"M_\u2605 = {AstronomicalUnits.FormatSolarMassMath(galaxy.StellarMassSolar, 2)}  \u00b7  t = {galaxy.AgeGyr:F2} Gyr  \u00b7  Z = {galaxy.MetallicitySolar:F2} Z_\u2609";
        _idLabel.Text = $"id = 0x{galaxy.Seed:X16}";

        _galaxyColorValue.Text = $"\u25cf  B\u2212V {galaxy.ColorIndexBV:F2}  ({galaxy.EffectiveTemperatureK:F0} K)";
        _galaxyColorValue.AddThemeColorOverride("font_color", galaxy.AverageColor);
        _galaxyFeHValue.Text = $"{galaxy.MetallicityFeH:+0.00;-0.00} dex";
        _galaxySfrValue.Text = galaxy.StarFormationRate < 0.1
            ? $"{galaxy.StarFormationRate:F3} M_\u2609/yr"
            : $"{galaxy.StarFormationRate:F2} M_\u2609/yr";
        _galaxyEffRadiusValue.Text = $"{galaxy.EffectiveRadiusKpc:F2} kpc";
        _galaxySpeedValue.Text = $"{galaxy.PeculiarSpeedKmS:F0} km/s";
        _galaxyClusterRadiusValue.Text =
            $"{AstronomicalUnits.FormatParsecScale(clusterRadiusMpc, 2)} ({r200Pct:F0}% R_{{200}})";
        _galaxyMotherValue.Text = galaxy.MotherCluster.Name;

        // Keep parameter used warning-free if needed
        _ = regionSize;

        UpdateFooterText();
        UpdateCameraDistance();
    }

    private void UpdateFooterText()
    {
        if (_selectedGalaxy != null)
        {
            _footerLabel.Text = "ENTER to enter galaxy  \u00b7  BACKSPACE for cluster  \u00b7  ESC to close";
        }
        else
        {
            _footerLabel.Text = "Click a galaxy  \u00b7  ESC to close  \u00b7  drag header";
        }
    }

    private void UpdateCameraDistance()
    {
        Camera3D? camera = _chunkManager?.TargetCamera;
        if (camera == null || !IsInstanceValid(camera))
        {
            camera = _chunkManager?.GetViewport()?.GetCamera3D();
        }

        if (camera != null && IsInstanceValid(camera))
        {
            GenerationContext ctx = _chunkManager?.Context ?? _selectedCluster?.Context ?? _selectedGalaxy?.MotherCluster.Context ?? GenerationContext.Default;
            float chunkSize = ctx.GetSafeChunkSize();
            Vector3 worldPos;

            if (_selectedGalaxy != null)
            {
                worldPos = _selectedGalaxy.GetWorldPosition(chunkSize);
            }
            else if (_selectedCluster != null)
            {
                worldPos = _selectedCluster.GetWorldPosition(chunkSize);
            }
            else
            {
                _distanceHeroLabel.Text = "d = -";
                _distanceSubLabel.Text = "";
                return;
            }

            if (_chunkManager != null && IsInstanceValid(_chunkManager))
            {
                worldPos = _chunkManager.ToGlobal(worldPos);
            }

            float distUnits = camera.GlobalPosition.DistanceTo(worldPos);
            double distMpc = AstronomicalUnits.ClusterUnitsToMpc(distUnits);
            double distMly = AstronomicalUnits.MpcToMly(distMpc);
            _distanceHeroLabel.Text = $"d = {AstronomicalUnits.FormatParsecScale(distMpc, 2)}";
            _distanceSubLabel.Text = AstronomicalUnits.FormatLightYearScale(distMly, 1);
        }
        else
        {
            _distanceHeroLabel.Text = "d = -";
            _distanceSubLabel.Text = "";
        }
    }

    private void BuildLayout()
    {
        ExponentialTheme.ApplyPanelStyle(this);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
        AddChild(rootVBox);

        // Header (draggable)
        var header = new HBoxContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.Move
        };
        header.AddThemeConstantOverride("separation", ExponentialTheme.HeaderSeparation);
        header.GuiInput += OnHeaderGuiInput;
        rootVBox.AddChild(header);

        var titleBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore
        };
        titleBox.AddThemeConstantOverride("separation", ExponentialTheme.TitleSeparation);
        header.AddChild(titleBox);

        _classLabel = ExponentialTheme.CreateLabel(
            "GALAXY CLUSTER",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted
        );
        _classLabel.MouseFilter = MouseFilterEnum.Ignore;
        titleBox.AddChild(_classLabel);

        _nameLabel = ExponentialTheme.CreateLabel(
            "",
            ExponentialTheme.FontSizeTitle,
            ExponentialTheme.TextPrimary
        );
        _nameLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _nameLabel.MouseFilter = MouseFilterEnum.Ignore;
        titleBox.AddChild(_nameLabel);

        var headerButtons = new HBoxContainer
        {
            SizeFlagsVertical = SizeFlags.ShrinkBegin
        };
        headerButtons.AddThemeConstantOverride("separation", 2);
        headerButtons.AddChild(ExponentialTheme.CreateMinimizeButton(MinimizeToSidebar));
        headerButtons.AddChild(ExponentialTheme.CreateCloseButton(HidePanel));
        header.AddChild(headerButtons);

        rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

        // Hero distance & formula inset box
        var inset = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        ExponentialTheme.ApplyInsetStyle(inset);
        rootVBox.AddChild(inset);

        var insetVBox = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore
        };
        insetVBox.AddThemeConstantOverride("separation", ExponentialTheme.InsetSeparation);
        inset.AddChild(insetVBox);

        _distanceHeroLabel = ExponentialTheme.CreateLabel(
            "d = -",
            ExponentialTheme.FontSizeHero,
            ExponentialTheme.TextPrimary,
            alignment: HorizontalAlignment.Center
        );
        insetVBox.AddChild(_distanceHeroLabel);

        _distanceSubLabel = ExponentialTheme.CreateLabel(
            "",
            ExponentialTheme.FontSizeBody,
            ExponentialTheme.TextSecondary,
            alignment: HorizontalAlignment.Center
        );
        insetVBox.AddChild(_distanceSubLabel);

        insetVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

        _signatureLabel = ExponentialTheme.CreateMathLabel(
            "",
            ExponentialTheme.FontSizeFormula,
            ExponentialTheme.TextPrimary,
            italic: true,
            alignment: HorizontalAlignment.Center
        );
        insetVBox.AddChild(_signatureLabel);

        _idLabel = ExponentialTheme.CreateLabel(
            "",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted,
            alignment: HorizontalAlignment.Center
        );
        insetVBox.AddChild(_idLabel);

        rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

        // Cluster body
        _clusterBody = new VBoxContainer();
        _clusterBody.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
        rootVBox.AddChild(_clusterBody);

        var astroBox = new VBoxContainer();
        astroBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
        _clusterBody.AddChild(astroBox);

        _compositionValue = ExponentialTheme.AddKeyValueRow(astroBox, "Composition");
        _formationZValue = ExponentialTheme.AddKeyValueRow(astroBox, "Formation  z");
        _feHValue = ExponentialTheme.AddKeyValueRow(astroBox, "Iron Abund.  [Fe/H]");
        _sigmaValue = ExponentialTheme.AddKeyValueRow(astroBox, "Velocity Disp.  \u03c3_v");
        _icmTempValue = ExponentialTheme.AddKeyValueRow(astroBox, "ICM Temp.  T_X");
        _xrayLumValue = ExponentialTheme.AddKeyValueRow(astroBox, "X-Ray Lum.  L_X");
        _richnessValue = ExponentialTheme.AddKeyValueRow(astroBox, "Richness  N_{gal}");

        _clusterBody.AddChild(ExponentialTheme.CreateHairlineSeparator());

        var spatialBox = new VBoxContainer();
        spatialBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
        _clusterBody.AddChild(spatialBox);

        _radiusValue = ExponentialTheme.AddKeyValueRow(spatialBox, "Radius  r / R_{200}");
        _elongationValue = ExponentialTheme.AddKeyValueRow(spatialBox, "Elongation  \u03b5");
        _volumeValue = ExponentialTheme.AddKeyValueRow(spatialBox, "Volume  V");
        _chunkCellValue = ExponentialTheme.AddKeyValueRow(spatialBox, "Chunk / Cell");
        _worldPosValue = ExponentialTheme.AddKeyValueRow(spatialBox, "World Pos  P");

        // Galaxy body
        _galaxyBody = new VBoxContainer
        {
            Visible = false
        };
        _galaxyBody.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
        rootVBox.AddChild(_galaxyBody);

        _galaxyColorValue = ExponentialTheme.AddKeyValueRow(_galaxyBody, "Avg. Color  B\u2212V");
        _galaxyFeHValue = ExponentialTheme.AddKeyValueRow(_galaxyBody, "Iron Abund.  [Fe/H]");
        _galaxySfrValue = ExponentialTheme.AddKeyValueRow(_galaxyBody, "Star Form.  SFR");
        _galaxyEffRadiusValue = ExponentialTheme.AddKeyValueRow(_galaxyBody, "Eff. Radius  R_e");
        _galaxySpeedValue = ExponentialTheme.AddKeyValueRow(_galaxyBody, "Peculiar Vel.  v");
        _galaxyClusterRadiusValue = ExponentialTheme.AddKeyValueRow(_galaxyBody, "Cluster Radius");
        _galaxyMotherValue = ExponentialTheme.AddKeyValueRow(_galaxyBody, "Mother Cluster");

        rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

        _footerLabel = ExponentialTheme.CreateLabel(
            "Click a galaxy  \u00b7  ESC to close  \u00b7  drag header",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextFooter,
            alignment: HorizontalAlignment.Center
        );
        rootVBox.AddChild(_footerLabel);
    }

    private void OnHeaderGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseButton && mouseButton.ButtonIndex == MouseButton.Left)
        {
            if (mouseButton.Pressed)
            {
                KillTween();
                _isDragging = true;
                _dragOffset = mouseButton.GlobalPosition - GlobalPosition;
                AcceptEvent();
            }
            else
            {
                _isDragging = false;
                _restPositionY = Position.Y;
                _hasRestPositionY = true;
            }
        }
        else if (@event is InputEventMouseMotion mouseMotion && _isDragging)
        {
            Vector2 nextPos = mouseMotion.GlobalPosition - _dragOffset;
            Viewport? vp = GetViewport();
            if (vp != null)
            {
                Vector2 vpSize = vp.GetVisibleRect().Size;
                float maxX = Mathf.Max(0.0f, vpSize.X - Size.X);
                float maxY = Mathf.Max(0.0f, vpSize.Y - Size.Y);
                nextPos.X = Mathf.Clamp(nextPos.X, 0.0f, maxX);
                nextPos.Y = Mathf.Clamp(nextPos.Y, 0.0f, maxY);
            }

            GlobalPosition = nextPos;
            _restPositionY = Position.Y;
            _hasRestPositionY = true;
            AcceptEvent();
        }
    }
}
