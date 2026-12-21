using System;
using Godot;
using StellarEvolution.UI.Utils;
using StellarEvolution.UniverseMap;
using StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Standalone galaxy-level scene controller rendering a 128x128x128 volumetric
/// <see cref="FogVolume"/> generated from peer-reviewed astrophysical structure profiles.
/// Restores the saved cluster map scene and all parameters when returning via ESC/Backspace/button.
/// </summary>
public partial class GalaxyViewController : Node3D
{
    private const float VolumeBoxDisplaySize = 22.0f;
    private const float DefaultYaw = 0.55f;
    private const float DefaultPitch = -0.48f;
    private const float DefaultDistance = 26.0f;
    private const float MinDistance = 4.0f;
    private const float MaxDistance = 56.0f;
    private const float MouseSensitivity = 0.006f;
    private const float WheelZoomFactor = 0.14f;
    private const float TrackpadZoomFactor = 0.08f;
    private const float PinchZoomFactor = 1.6f;
    private const float ZoomDamping = 12.0f;

    private GalaxySceneSnapshot _snapshot = null!;
    private ImageTexture3D? _volumeTexture;
    private Godot.Environment _environment = null!;
    private Camera3D _camera = null!;
    private FogVolume _fogVolume = null!;
    private float _volumeBoundingRadius = 11.0f;

    private float _yaw = DefaultYaw;
    private float _pitch = DefaultPitch;
    private float _distance = DefaultDistance;
    private float _targetDistance = DefaultDistance;
    private bool _isDragging;

    public override void _Ready()
    {
        if (UniverseMapState.ActiveGalaxySnapshot != null)
        {
            _snapshot = UniverseMapState.ActiveGalaxySnapshot;
        }
        else
        {
            Galaxy fallback = Galaxy.CreateSampleSpiralGalaxy();
            _snapshot = GalaxySceneSnapshot.FromGalaxy(fallback, UniverseMapState.ActiveContext);
        }

        BuildEnvironmentAndFog();
        BuildCamera();
        BuildHud();

        UpdateCameraTransform();
    }

    public override void _ExitTree()
    {
        _volumeTexture?.Dispose();
        _volumeTexture = null;
    }

    private void BuildEnvironmentAndFog()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.0f,
            TonemapWhite = 6.0f,
            VolumetricFogEnabled = true,
            VolumetricFogDensity = 0.0f,
            VolumetricFogLength = 42.0f,
            VolumetricFogDetailSpread = 1.1f,
            VolumetricFogTemporalReprojectionEnabled = true,
            GlowEnabled = true,
            GlowIntensity = 0.22f,
            GlowStrength = 0.50f,
            GlowBloom = 0.0f,
            GlowHdrThreshold = 1.15f,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive
        };
        _environment = env;

        var worldEnv = new WorldEnvironment
        {
            Name = "WorldEnvironment",
            Environment = env
        };
        AddChild(worldEnv);

        GalaxyVolumeGenerator.GeneratedGalaxyVolume generated = GalaxyVolumeGenerator.Generate(_snapshot);
        _volumeTexture = generated.Texture;
        _physicalSizeKpc = generated.PhysicalSizeKpc;
        _lastGenerationMs = generated.ElapsedMs;

        float maxKpc = MathF.Max(
            generated.PhysicalSizeKpc.X,
            MathF.Max(generated.PhysicalSizeKpc.Y, generated.PhysicalSizeKpc.Z)
        );
        float kpcToDisplay = VolumeBoxDisplaySize / MathF.Max(maxKpc, 1e-4f);
        Vector3 displaySize = generated.PhysicalSizeKpc * kpcToDisplay;
        _volumeBoundingRadius = 0.5f * displaySize.Length();

        GD.Print(
            $"[GalaxyView] Generated {GalaxyVolumeGenerator.Resolution}^3 FogVolume for " +
            $"{_snapshot.Name} ({_snapshot.Morphology}) fitted to " +
            $"{_physicalSizeKpc.X:F1}x{_physicalSizeKpc.Y:F1}x{_physicalSizeKpc.Z:F1} kpc in {_lastGenerationMs:F1} ms."
        );

        Shader? fogShader = GD.Load<Shader>("res://src/shaders/galaxy_volume.gdshader");
        var mat = new ShaderMaterial();
        if (fogShader != null)
        {
            mat.Shader = fogShader;
            mat.SetShaderParameter("density_volume", _volumeTexture);
            mat.SetShaderParameter("star_density_scale", 0.08f);
            mat.SetShaderParameter("dust_density_scale", 2.6f);
            mat.SetShaderParameter("emission_scale", 2.6f);
            mat.SetShaderParameter("edge_fade", 0.05f);
            mat.SetShaderParameter("halo_knee", 0.14f);
            mat.SetShaderParameter("halo_floor", 0.04f);
        }
        else
        {
            GD.PushError("GalaxyViewController: Failed to load res://src/shaders/galaxy_volume.gdshader");
        }

        _fogVolume = new FogVolume
        {
            Name = "GalaxyFogVolume",
            Shape = RenderingServer.FogVolumeShape.Box,
            Size = displaySize,
            Basis = generated.Orientation,
            Material = mat
        };
        AddChild(_fogVolume);
    }

    private Vector3 _physicalSizeKpc;
    private double _lastGenerationMs;

    private void BuildCamera()
    {
        _camera = new Camera3D
        {
            Name = "GalaxyOrbitCamera",
            Current = true,
            Fov = 55.0f,
            Near = 0.05f,
            Far = 250.0f
        };
        AddChild(_camera);
    }

    private void BuildHud()
    {
        var uiLayer = new CanvasLayer
        {
            Name = "GalaxyHudLayer",
            Layer = 10
        };
        AddChild(uiLayer);

        var panel = new PanelContainer
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 0.0f,
            AnchorBottom = 0.0f,
            OffsetLeft = -(ExponentialTheme.DefaultPanelWidth + ExponentialTheme.DefaultPanelMargin),
            OffsetRight = -ExponentialTheme.DefaultPanelMargin,
            OffsetTop = ExponentialTheme.DefaultPanelMargin,
            OffsetBottom = ExponentialTheme.DefaultPanelMargin,
            CustomMinimumSize = new Vector2(ExponentialTheme.DefaultPanelWidth, 0.0f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        ExponentialTheme.ApplyPanelStyle(panel);
        uiLayer.AddChild(panel);

        var rootVBox = new VBoxContainer();
        rootVBox.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
        panel.AddChild(rootVBox);

        // Header
        var titleBox = new VBoxContainer();
        titleBox.AddThemeConstantOverride("separation", ExponentialTheme.TitleSeparation);
        rootVBox.AddChild(titleBox);

        titleBox.AddChild(ExponentialTheme.CreateLabel(
            $"{_snapshot.Morphology.ToUpperInvariant()}  \u00b7  {_snapshot.MotherClusterName.ToUpperInvariant()}",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted
        ));
        Label nameLabel = ExponentialTheme.CreateLabel(
            _snapshot.Name,
            ExponentialTheme.FontSizeTitle,
            ExponentialTheme.TextPrimary
        );
        nameLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        titleBox.AddChild(nameLabel);

        rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

        // Hero inset
        var inset = new PanelContainer();
        ExponentialTheme.ApplyInsetStyle(inset);
        rootVBox.AddChild(inset);

        var insetBox = new VBoxContainer();
        insetBox.AddThemeConstantOverride("separation", ExponentialTheme.InsetSeparation);
        inset.AddChild(insetBox);

        insetBox.AddChild(ExponentialTheme.CreateMathLabel(
            $"M_\u2605 = {AstronomicalUnits.FormatSolarMassMath(_snapshot.StellarMassSolar, 2)}",
            ExponentialTheme.FontSizeHero,
            ExponentialTheme.TextPrimary,
            alignment: HorizontalAlignment.Center
        ));
        insetBox.AddChild(ExponentialTheme.CreateMathLabel(
            $"t = {_snapshot.AgeGyr:F2} Gyr  \u00b7  Z = {_snapshot.MetallicitySolar:F2} Z_\u2609  \u00b7  [Fe/H] = {_snapshot.MetallicityFeH:+0.00;-0.00}",
            ExponentialTheme.FontSizeBody,
            ExponentialTheme.TextSecondary,
            alignment: HorizontalAlignment.Center
        ));
        insetBox.AddChild(ExponentialTheme.CreateHairlineSeparator());
        insetBox.AddChild(ExponentialTheme.CreateMathLabel(
            $"R_e = {_snapshot.EffectiveRadiusKpc:F2} kpc  \u00b7  Grid = {_physicalSizeKpc.X:F1} \u00d7 {_physicalSizeKpc.Y:F1} \u00d7 {_physicalSizeKpc.Z:F1} kpc",
            ExponentialTheme.FontSizeFormula,
            ExponentialTheme.TextPrimary,
            italic: true,
            alignment: HorizontalAlignment.Center
        ));
        insetBox.AddChild(ExponentialTheme.CreateLabel(
            $"id = 0x{_snapshot.Seed:X16}",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted,
            alignment: HorizontalAlignment.Center
        ));

        rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

        // Structural decomposition rows (peer-reviewed paper parameters)
        GalaxyStructureParameters s = _snapshot.Structure;
        var structBox = new VBoxContainer();
        structBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
        rootVBox.AddChild(structBox);

        ExponentialTheme.AddKeyValueRow(structBox, "Bulge-to-Total  B/T").Text = $"{s.BulgeToTotal:F2}";
        ExponentialTheme.AddKeyValueRow(structBox, "S\u00e9rsic  n / b_n / p_n").Text =
            $"{s.SersicIndex:F2}  /  {s.SersicBn:F2}  /  {s.SersicPn:F2}";
        string effRadLabel = s.DiskScaleLengthKpc > 0.01 ? "Bulge Eff. Rad.  R_{e,b}" : "Body Eff. Rad.  R_e";
        ExponentialTheme.AddKeyValueRow(structBox, effRadLabel).Text = $"{s.BulgeEffectiveRadiusKpc:F2} kpc";

        if (s.DiskScaleLengthKpc > 0.01)
        {
            ExponentialTheme.AddKeyValueRow(structBox, "Disk Scale  h_R / z_0").Text =
                $"{s.DiskScaleLengthKpc:F2} / {s.DiskScaleHeightKpc:F2} kpc";
        }
        else
        {
            ExponentialTheme.AddKeyValueRow(structBox, "Triaxial Ratios  q / s").Text =
                $"{s.AxisRatioQ:F2} / {s.AxisRatioS:F2}";
        }

        if (s.Clumpiness >= 0.5)
        {
            ExponentialTheme.AddKeyValueRow(structBox, "Clumpiness  C").Text = $"{s.Clumpiness:F2}";
        }

        if (s.SpiralArmCount > 0)
        {
            ExponentialTheme.AddKeyValueRow(structBox, "Spiral Arms  m / \u03c8").Text =
                $"{s.SpiralArmCount}  /  {s.SpiralPitchAngleDeg:F1}\u00b0";
        }

        if (s.HasBar)
        {
            ExponentialTheme.AddKeyValueRow(structBox, "Ferrers Bar  a / f").Text =
                $"{s.BarHalfLengthKpc:F2} kpc  /  {s.BarFraction * 100.0:F0}%";
        }

        if (s.DustOpticalDepth > 0.001)
        {
            ExponentialTheme.AddKeyValueRow(structBox, "Dust  h_d / z_d / \u03c4").Text =
                $"{s.DustScaleLengthKpc:F2} / {s.DustScaleHeightKpc:F2} kpc / {s.DustOpticalDepth:F2}";
        }

        ExponentialTheme.AddKeyValueRow(structBox, "Star Form.  SFR").Text = _snapshot.StarFormationRate < 0.1
            ? $"{_snapshot.StarFormationRate:F3} M_\u2609/yr"
            : $"{_snapshot.StarFormationRate:F2} M_\u2609/yr";

        ExponentialTheme.AddKeyValueRow(structBox, "FogVolume Grid").Text =
            $"{GalaxyVolumeGenerator.Resolution}^3  ({_lastGenerationMs:F0} ms)";

        rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

        // Back button styled via ExponentialTheme
        var backButton = new Button
        {
            Text = "\u2190  CLUSTER MAP",
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        backButton.AddThemeFontOverride("font", ExponentialTheme.RegularFont);
        backButton.AddThemeFontSizeOverride("font_size", ExponentialTheme.FontSizeBody);
        backButton.AddThemeColorOverride("font_color", ExponentialTheme.TextPrimary);
        backButton.AddThemeColorOverride("font_hover_color", ExponentialTheme.TextPrimary);
        backButton.AddThemeStyleboxOverride("normal", ExponentialTheme.CreateFlatButtonStyleBox(
            ExponentialTheme.InsetBackground
        ));
        backButton.AddThemeStyleboxOverride("hover", ExponentialTheme.CreateFlatButtonStyleBox(
            ExponentialTheme.ButtonHoverBackground
        ));
        backButton.AddThemeStyleboxOverride("pressed", ExponentialTheme.CreateFlatButtonStyleBox(
            ExponentialTheme.ButtonPressedBackground
        ));
        backButton.Pressed += ReturnToClusterMap;
        rootVBox.AddChild(backButton);

        rootVBox.AddChild(ExponentialTheme.CreateLabel(
            "Drag to orbit  \u00b7  Scroll to zoom  \u00b7  R reset  \u00b7  ESC / BACKSPACE return",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextFooter,
            alignment: HorizontalAlignment.Center
        ));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (Mathf.Abs(_targetDistance - _distance) > 0.001f)
        {
            float t = 1.0f - Mathf.Exp(-ZoomDamping * dt);
            _distance = Mathf.Lerp(_distance, _targetDistance, t);
            UpdateCameraTransform();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.Escape || keyEvent.Keycode == Key.Backspace)
            {
                ReturnToClusterMap();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (keyEvent.Keycode == Key.R)
            {
                _yaw = DefaultYaw;
                _pitch = DefaultPitch;
                _targetDistance = DefaultDistance;
                UpdateCameraTransform();
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        else if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Left || mb.ButtonIndex == MouseButton.Middle)
            {
                _isDragging = mb.Pressed;
            }
            else if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                float factor = mb.Factor > 0.0f ? mb.Factor : 1.0f;
                ApplyZoomDelta(-WheelZoomFactor * factor);
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                float factor = mb.Factor > 0.0f ? mb.Factor : 1.0f;
                ApplyZoomDelta(WheelZoomFactor * factor);
            }
        }
        else if (@event is InputEventMouseMotion mm && _isDragging)
        {
            if (!Input.IsMouseButtonPressed(MouseButton.Left) && !Input.IsMouseButtonPressed(MouseButton.Middle))
            {
                _isDragging = false;
                return;
            }

            float maxPitch = Mathf.DegToRad(88.0f);
            _yaw = Mathf.Wrap(_yaw - mm.Relative.X * MouseSensitivity, -Mathf.Pi, Mathf.Pi);
            _pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSensitivity, -maxPitch, maxPitch);
            UpdateCameraTransform();
        }
        else if (@event is InputEventPanGesture pan)
        {
            if (Mathf.Abs(pan.Delta.Y) > 0.0001f)
            {
                ApplyZoomDelta(pan.Delta.Y * TrackpadZoomFactor);
            }
        }
        else if (@event is InputEventMagnifyGesture magnify)
        {
            float zoomDelta = magnify.Factor - 1.0f;
            if (Mathf.Abs(zoomDelta) > 0.0001f)
            {
                ApplyZoomDelta(-zoomDelta * PinchZoomFactor);
            }
        }
    }

    private void ApplyZoomDelta(float deltaLog)
    {
        _targetDistance = Mathf.Clamp(_targetDistance * Mathf.Exp(deltaLog), MinDistance, MaxDistance);
    }

    private void UpdateCameraTransform()
    {
        Basis orbitBasis = Basis.FromEuler(new Vector3(_pitch, _yaw, 0.0f), EulerOrder.Yxz);
        Vector3 offset = orbitBasis * new Vector3(0.0f, 0.0f, _distance);
        _camera.GlobalPosition = offset;
        _camera.LookAt(Vector3.Zero, Vector3.Up);
        if (_environment != null)
        {
            _environment.VolumetricFogLength = Math.Clamp(_distance + _volumeBoundingRadius * 1.25f, 12.0f, 95.0f);
        }
    }

    public void ReturnToClusterMap()
    {
        Error err = GetTree().ChangeSceneToFile(UniverseMapState.ClusterScenePath);
        if (err != Error.Ok)
        {
            GD.PushError($"GalaxyViewController: Failed to return to cluster scene ({err}).");
        }
    }
}
