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
	private const float MinDistance = 0.0008f;
	private const float MaxDistance = 56.0f;
	private const float VolumeNearFadeMin = 0.10f;
	private const float MoveSpeed = 6.5f;
	private const float FastMoveMultiplier = 3.0f;
	private const float SlowMoveMultiplier = 0.3f;
	private const float FocusTurnSpeed = 7.0f;
	private const float FocusMoveSpeed = 5.5f;
	private const float MaxPitchDegrees = 89.0f;
	private const float MouseSensitivity = 0.005f;
	private const float WheelZoomFactor = 0.14f;
	private const float TrackpadZoomFactor = 0.08f;
	private const float PinchZoomFactor = 1.6f;
	private const float ZoomDamping = 12.0f;
	private const float ClickDragThreshold = 5.0f;
	private const int MaxImageSlicesPerFrame = 32;

	private GalaxySceneSnapshot _snapshot = null!;
	private ImageTexture3D? _volumeTexture;
	private Godot.Environment _environment = null!;
	private Camera3D _camera = null!;
	private FogVolume _fogVolume = null!;
	private GalaxyStarChunkManager? _starManager;
	private ShaderMaterial? _fogMaterial;
	private MathLabel? _gridFormulaLabel;
	private MathLabel? _fogGridValueLabel;
	private MathLabel? _streamStatusLabel;
	private MathLabel? _smbhHudValueLabel;

	private UiSidebar? _sidebar;
	private PanelContainer? _galaxyPanel;
	private StarSearchPanel? _starSearchPanel;
	private const string GalaxyHudSidebarId = "galaxy_hud";
	private const string ObjectPanelSidebarId = "object_info";
	private const string SearchPanelSidebarId = "star_search";
	private string _currentObjectSidebarTitle = "Object";
	private bool _hasActiveObjectSelection;
	private float _searchRefreshAccum;

	private PanelContainer? _objectPanel;
	private Label? _objTypeLabel;
	private Label? _objNameLabel;
	private MathLabel? _objHeroLabel;
	private MathLabel? _objSubLabel;
	private ScrollContainer? _objScroll;
	private StarDiagramsControl? _starDiagrams;
	private HSeparator? _objDiagramsSep;
	private VBoxContainer? _objRowsBox;

	private GalaxyVolumeGenerator.ProgressiveVolumeSession? _refinementSession;
	private GalaxyVolumeGenerator.GeneratedGalaxyVolumeData? _pendingUploadData;
	private Godot.Collections.Array<Image>? _pendingUploadImages;
	private int _pendingUploadSliceIndex;
	private int _activeResolution;
	private bool _reportedSessionError;
	private float _volumeBoundingRadius = 11.0f;
	private float _starVolumeFadeWeight;

	private Vector3 _cameraPos;
	private Vector3 _pivot = Vector3.Zero;
	private Vector3 _targetRadialDir = Vector3.Back;
	private bool _isZoomingToTarget;
	private bool _isFocusingTarget;
	private float _targetYaw;
	private float _targetPitch;
	private bool _isMovingToTarget;
	private Vector3 _targetCameraPos;
	private float _yaw = DefaultYaw;
	private float _pitch = DefaultPitch;
	private float _distance = DefaultDistance;
	private float _targetDistance = DefaultDistance;
	private bool _isMiddleMouseDown;
	private bool _isLeftMouseDown;
	private bool _isLeftDragging;
	private Vector2 _mouseDownPos = Vector2.Zero;
	private bool _isTransitioningScene;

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

		Basis startBasis = Basis.FromEuler(new Vector3(DefaultPitch, DefaultYaw, 0.0f), EulerOrder.Yxz);
		_cameraPos = startBasis * new Vector3(0.0f, 0.0f, DefaultDistance);
		_targetRadialDir = _cameraPos.Normalized();
		_distance = DefaultDistance;
		_targetDistance = DefaultDistance;
		_yaw = DefaultYaw;
		_pitch = DefaultPitch;

		UpdateCameraTransform();
	}

	public override void _ExitTree()
	{
		if (_starManager != null && IsInstanceValid(_starManager))
		{
			_starManager.StarSelected -= OnStarSelected;
			_starManager.NebulaSelected -= OnNebulaSelected;
			_starManager.SmbhSelected -= OnSmbhSelected;
			_starManager.ObjectSelectionCleared -= HideObjectPanel;
		}

		_refinementSession?.Dispose();
		_refinementSession = null;
		_pendingUploadImages?.Clear();
		_pendingUploadImages = null;
		_pendingUploadData = null;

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
			VolumetricFogTemporalReprojectionAmount = 0.85f,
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

		Shader? fogShader = GD.Load<Shader>("res://src/shaders/galaxy_volume.gdshader");
		var mat = new ShaderMaterial();
		if (fogShader != null)
		{
			mat.Shader = fogShader;
			mat.SetShaderParameter("star_density_scale", 0.08f);
			mat.SetShaderParameter("dust_density_scale", 2.6f);
			mat.SetShaderParameter("emission_scale", 1.3f);
			mat.SetShaderParameter("edge_fade", 0.05f);
			mat.SetShaderParameter("halo_knee", 0.14f);
			mat.SetShaderParameter("halo_floor", 0.04f);
			mat.SetShaderParameter("volume_resolution", 128.0f);
			mat.SetShaderParameter("voxel_sharpness", 0.0f);
			mat.SetShaderParameter("camera_world_pos", new Vector3(0.0f, 0.0f, DefaultDistance));
			mat.SetShaderParameter("near_fade_inner", 0.01f);
			mat.SetShaderParameter("near_fade_outer", 0.02f);
			mat.SetShaderParameter("near_fade_min", 1.0f);
		}
		else
		{
			GD.PushError("GalaxyViewController: Failed to load res://src/shaders/galaxy_volume.gdshader");
		}
		_fogMaterial = mat;

		_fogVolume = new FogVolume
		{
			Name = "GalaxyFogVolume",
			Shape = RenderingServer.FogVolumeShape.Box,
			Size = Vector3.One * VolumeBoxDisplaySize,
			Visible = false,
			Material = mat
		};
		AddChild(_fogVolume);

		_starManager = new GalaxyStarChunkManager
		{
			Name = "GalaxyStarChunkManager"
		};
		_starManager.StarSelected += OnStarSelected;
		_starManager.NebulaSelected += OnNebulaSelected;
		_starManager.SmbhSelected += OnSmbhSelected;
		_starManager.ObjectSelectionCleared += HideObjectPanel;
		_fogVolume.AddChild(_starManager);

		// Kick off progressive background GPU refinement (128³ → 256³ → 512³) without blocking _Ready
		_refinementSession = GalaxyVolumeGenerator.StartProgressiveRefinement(_snapshot);
	}

	private Vector3 _physicalSizeKpc;
	private double _lastGenerationMs;
	private bool _usedGpu;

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
		_galaxyPanel = panel;

		_sidebar = new UiSidebar { Name = "GalaxyUiSidebar" };
		uiLayer.AddChild(_sidebar);

		var rootVBox = new VBoxContainer();
		rootVBox.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
		panel.AddChild(rootVBox);

		// Header
		var header = new HBoxContainer();
		header.AddThemeConstantOverride("separation", ExponentialTheme.HeaderSeparation);
		rootVBox.AddChild(header);

		var titleBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		titleBox.AddThemeConstantOverride("separation", ExponentialTheme.TitleSeparation);
		header.AddChild(titleBox);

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

		header.AddChild(ExponentialTheme.CreateMinimizeButton(MinimizeGalaxyHud));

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
		_gridFormulaLabel = ExponentialTheme.CreateMathLabel(
			$"R_e = {_snapshot.EffectiveRadiusKpc:F2} kpc  \u00b7  Baking {GalaxyVolumeGenerator.Resolution}^3...",
			ExponentialTheme.FontSizeFormula,
			ExponentialTheme.TextPrimary,
			italic: true,
			alignment: HorizontalAlignment.Center
		);
		insetBox.AddChild(_gridFormulaLabel);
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

		_fogGridValueLabel = ExponentialTheme.AddKeyValueRow(structBox, "FogVolume Grid");
		_fogGridValueLabel.Text = $"{GalaxyVolumeGenerator.Resolution}^3 Baking...";

		_smbhHudValueLabel = ExponentialTheme.AddKeyValueRow(structBox, "Central BH  M_{BH}");
		_smbhHudValueLabel.Text = "Computing...";

		_streamStatusLabel = ExponentialTheme.AddKeyValueRow(structBox, "Local Stars");
		_streamStatusLabel.Text = "Zoom in to stream";

		rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

		var searchButton = new Button
		{
			Text = "\u2315  SEARCH ACTIVE STARS  (/)",
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		searchButton.AddThemeFontOverride("font", ExponentialTheme.RegularFont);
		searchButton.AddThemeFontSizeOverride("font_size", ExponentialTheme.FontSizeBody);
		searchButton.AddThemeColorOverride("font_color", ExponentialTheme.TextPrimary);
		searchButton.AddThemeColorOverride("font_hover_color", ExponentialTheme.TextPrimary);
		searchButton.AddThemeStyleboxOverride("normal", ExponentialTheme.CreateFlatButtonStyleBox(
			ExponentialTheme.InsetBackground
		));
		searchButton.AddThemeStyleboxOverride("hover", ExponentialTheme.CreateFlatButtonStyleBox(
			ExponentialTheme.ButtonHoverBackground
		));
		searchButton.AddThemeStyleboxOverride("pressed", ExponentialTheme.CreateFlatButtonStyleBox(
			ExponentialTheme.ButtonPressedBackground
		));
		searchButton.Pressed += () => OpenStarSearchPanel(focusInput: true);
		rootVBox.AddChild(searchButton);

		var smbhButton = new Button
		{
			Text = "\u25ce  CENTRAL BLACK HOLE",
			FocusMode = Control.FocusModeEnum.None,
			MouseDefaultCursorShape = Control.CursorShape.PointingHand
		};
		smbhButton.AddThemeFontOverride("font", ExponentialTheme.RegularFont);
		smbhButton.AddThemeFontSizeOverride("font_size", ExponentialTheme.FontSizeBody);
		smbhButton.AddThemeColorOverride("font_color", ExponentialTheme.TextPrimary);
		smbhButton.AddThemeColorOverride("font_hover_color", ExponentialTheme.TextPrimary);
		smbhButton.AddThemeStyleboxOverride("normal", ExponentialTheme.CreateFlatButtonStyleBox(
			ExponentialTheme.InsetBackground
		));
		smbhButton.AddThemeStyleboxOverride("hover", ExponentialTheme.CreateFlatButtonStyleBox(
			ExponentialTheme.ButtonHoverBackground
		));
		smbhButton.AddThemeStyleboxOverride("pressed", ExponentialTheme.CreateFlatButtonStyleBox(
			ExponentialTheme.ButtonPressedBackground
		));
		smbhButton.Pressed += FocusCentralSmbh;
		rootVBox.AddChild(smbhButton);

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
			"Drag rotate  \u00b7  WASD/QE fly  \u00b7  Scroll zoom  \u00b7  / search  \u00b7  H UI  \u00b7  R reset",
			ExponentialTheme.FontSizeCaption,
			ExponentialTheme.TextFooter,
			alignment: HorizontalAlignment.Center
		));

		BuildObjectInspectionPanel(uiLayer);

		_starSearchPanel = new StarSearchPanel
		{
			Name = "StarSearchPanel",
			Visible = false
		};
		_starSearchPanel.StarChosen += OnSearchStarChosen;
		_starSearchPanel.FilterChanged += OnSearchFilterChanged;
		_starSearchPanel.MinimizeRequested += MinimizeSearchPanel;
		_starSearchPanel.CloseRequested += CloseSearchPanel;
		uiLayer.AddChild(_starSearchPanel);
	}

	private void BuildObjectInspectionPanel(CanvasLayer uiLayer)
	{
		_objectPanel = new PanelContainer
		{
			AnchorLeft = 0.0f,
			AnchorRight = 0.0f,
			AnchorTop = 0.0f,
			AnchorBottom = 0.0f,
			OffsetLeft = ExponentialTheme.DefaultPanelMargin,
			OffsetRight = ExponentialTheme.DefaultPanelMargin + ExponentialTheme.DefaultPanelWidth,
			OffsetTop = ExponentialTheme.DefaultPanelMargin,
			OffsetBottom = ExponentialTheme.DefaultPanelMargin,
			CustomMinimumSize = new Vector2(ExponentialTheme.DefaultPanelWidth, 0.0f),
			MouseFilter = Control.MouseFilterEnum.Stop,
			Visible = false
		};
		ExponentialTheme.ApplyPanelStyle(_objectPanel);
		uiLayer.AddChild(_objectPanel);

		var root = new VBoxContainer();
		root.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
		_objectPanel.AddChild(root);

		var header = new HBoxContainer();
		header.AddThemeConstantOverride("separation", ExponentialTheme.HeaderSeparation);
		root.AddChild(header);

		var titleBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		titleBox.AddThemeConstantOverride("separation", ExponentialTheme.TitleSeparation);
		header.AddChild(titleBox);

		_objTypeLabel = ExponentialTheme.CreateLabel("", ExponentialTheme.FontSizeCaption, ExponentialTheme.TextMuted);
		titleBox.AddChild(_objTypeLabel);

		_objNameLabel = ExponentialTheme.CreateLabel("", ExponentialTheme.FontSizeTitle, ExponentialTheme.TextPrimary);
		_objNameLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		titleBox.AddChild(_objNameLabel);

		var headerButtons = new HBoxContainer
		{
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin
		};
		headerButtons.AddThemeConstantOverride("separation", 2);
		headerButtons.AddChild(ExponentialTheme.CreateMinimizeButton(MinimizeObjectPanel));
		headerButtons.AddChild(ExponentialTheme.CreateCloseButton(HideObjectPanel));
		header.AddChild(headerButtons);
		root.AddChild(ExponentialTheme.CreateHairlineSeparator());

		var inset = new PanelContainer();
		ExponentialTheme.ApplyInsetStyle(inset);
		root.AddChild(inset);

		var insetBox = new VBoxContainer();
		insetBox.AddThemeConstantOverride("separation", ExponentialTheme.InsetSeparation);
		inset.AddChild(insetBox);

		_objHeroLabel = ExponentialTheme.CreateMathLabel(
			"",
			ExponentialTheme.FontSizeHero,
			ExponentialTheme.TextPrimary,
			alignment: HorizontalAlignment.Center
		);
		insetBox.AddChild(_objHeroLabel);

		_objSubLabel = ExponentialTheme.CreateMathLabel(
			"",
			ExponentialTheme.FontSizeBody,
			ExponentialTheme.TextSecondary,
			alignment: HorizontalAlignment.Center
		);
		insetBox.AddChild(_objSubLabel);

		root.AddChild(ExponentialTheme.CreateHairlineSeparator());

		_objScroll = new ScrollContainer
		{
			HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
			VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
			CustomMinimumSize = new Vector2(0.0f, 380.0f)
		};
		root.AddChild(_objScroll);

		var scrollContent = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		scrollContent.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
		_objScroll.AddChild(scrollContent);

		_starDiagrams = new StarDiagramsControl();
		scrollContent.AddChild(_starDiagrams);

		_objDiagramsSep = ExponentialTheme.CreateHairlineSeparator();
		_objDiagramsSep.Visible = false;
		scrollContent.AddChild(_objDiagramsSep);

		_objRowsBox = new VBoxContainer();
		_objRowsBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
		scrollContent.AddChild(_objRowsBox);
	}

	private void SetObjectPanelWidth(float width)
	{
		if (_objectPanel == null)
			return;
		_objectPanel.OffsetRight = ExponentialTheme.DefaultPanelMargin + width;
		_objectPanel.CustomMinimumSize = new Vector2(width, 0.0f);
	}

	private void UpdateObjectScrollHeight(bool hasDiagrams)
	{
		if (_objScroll == null)
			return;
		float vpH = GetViewport()?.GetVisibleRect().Size.Y ?? 720.0f;
		float targetH = hasDiagrams
			? Math.Clamp(vpH - 190.0f, 280.0f, 760.0f)
			: Math.Clamp(vpH - 210.0f, 150.0f, 220.0f);
		_objScroll.CustomMinimumSize = new Vector2(0.0f, targetH);
	}

	private void ClearObjRows()
	{
		if (_objRowsBox == null)
			return;
		foreach (Node child in _objRowsBox.GetChildren())
		{
			_objRowsBox.RemoveChild(child);
			child.QueueFree();
		}
	}

	private void OnStarSelected(StarStats star, GalacticNebula? hostNebula)
	{
		if (_objectPanel == null || _objRowsBox == null)
			return;

		_objTypeLabel!.Text = StellarEvolutionModel.GetStateDisplayName(star.State).ToUpperInvariant();
		_objNameLabel!.Text = CelestialNameGenerator.Generate(star.Seed);
		_objHeroLabel!.Text = star.State == StellarEvolutionState.BlackHole
			? $"M = {star.CurrentMassSolar:F2} M_\u2609"
			: $"{star.SpectralClass}  \u00b7  M = {star.CurrentMassSolar:F2} M_\u2609";
		_objSubLabel!.Text = star.State == StellarEvolutionState.BlackHole
			? $"R_s = {star.RadiusSolar * 695700.0:F1} km  \u00b7  a_* = {star.SpinAStar:F3}"
			: $"T_{{eff}} = {star.EffectiveTempK:N0} K  \u00b7  L = {AstronomicalUnits.FormatScientificMath(star.LuminositySolar, 2)} L_\u2609";

		ClearObjRows();
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Initial Mass  M_0").Text = $"{star.InitialMassSolar:F3} M_\u2609";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Radius  R").Text = star.RadiusSolar < 0.01
			? $"{star.RadiusSolar * 695700.0:F0} km"
			: $"{star.RadiusSolar:F2} R_\u2609";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Surface Grav.  log g").Text = $"{star.LogG:F2}";
		double vEsc = StellarEvolutionModel.ComputeEscapeVelocityKmS(star.CurrentMassSolar, star.RadiusSolar, star.State);
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Escape Vel.  v_{esc}").Text = star.State == StellarEvolutionState.BlackHole
			? "c (299,792 km/s)"
			: (vEsc >= 100_000.0 ? $"{AstronomicalUnits.FormatScientificMath(vEsc, 2)} km/s" : $"{vEsc:N0} km/s");
		if (star.State != StellarEvolutionState.BlackHole)
		{
			double rho = StellarEvolutionModel.ComputeMeanDensityGCm3(star.CurrentMassSolar, star.RadiusSolar);
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Mean Density  \u03c1").Text = $"{AstronomicalUnits.FormatScientificMath(rho, 2)} g/cm^3";
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Abs. Mag  M_V").Text = $"{star.AbsoluteMagV:F2}";
			(double InnerAu, double OuterAu)? hz = StellarEvolutionModel.ComputeHabitableZoneAu(star);
			if (hz.HasValue)
			{
				ExponentialTheme.AddKeyValueRow(_objRowsBox, "Habitable Zone").Text = $"{hz.Value.InnerAu:F2} \u2013 {hz.Value.OuterAu:F2} AU";
			}
		}
		if (star.State == StellarEvolutionState.BlackHole)
		{
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Kerr Spin  a_*").Text = $"{star.SpinAStar:F3}";
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(star.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
		}
		else if (star.State == StellarEvolutionState.NeutronStar)
		{
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Spin Period  P").Text = $"{StellarEvolutionModel.FormatRotationPeriod(star.RotationPeriodDays)}  (a_* = {star.SpinAStar:F3})";
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Equat. Vel.  v_{rot}").Text = $"{star.EquatorialVelocityKmS:F0} km/s";
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(star.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
		}
		else
		{
			string vStr = star.EquatorialVelocityKmS < 10.0
				? $"{star.EquatorialVelocityKmS:F2} km/s"
				: $"{star.EquatorialVelocityKmS:F1} km/s";
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Rotation  P / v_{rot}").Text = $"{StellarEvolutionModel.FormatRotationPeriod(star.RotationPeriodDays)}  /  {vStr}";
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(star.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
		}
		string lifeStr = star.MsLifetimeGyr > 500.0 ? ">500 Gyr" : $"{star.MsLifetimeGyr:F3} Gyr";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Age / t_{MS}").Text = $"{star.AgeGyr:F3} / {lifeStr}";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Metallicity  [Fe/H]").Text = $"{star.MetallicityFeH:+0.00;-0.00} dex";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Alpha Ratio  [\u03b1/Fe]").Text = $"{star.AlphaOverFe:+0.00;-0.00} dex";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Birth Dust  T_d").Text = $"{star.BirthDustTempK:F1} K";
		if (hostNebula.HasValue)
		{
			ExponentialTheme.AddKeyValueRow(_objRowsBox, "Host Nebula").Text = hostNebula.Value.Name;
		}
		SetObjectPanelWidth(star.State == StellarEvolutionState.BlackHole
			? ExponentialTheme.DefaultPanelWidth
			: ExponentialTheme.StarPanelWidth);
		_starDiagrams?.SetStar(star);
		if (_objDiagramsSep != null) _objDiagramsSep.Visible = true;
		UpdateObjectScrollHeight(hasDiagrams: true);
		_hasActiveObjectSelection = true;
		_currentObjectSidebarTitle = _objNameLabel!.Text;
		if (_sidebar != null && _sidebar.IsMinimized(ObjectPanelSidebarId))
		{
			_sidebar.UpdateMinimizedTitle(ObjectPanelSidebarId, _currentObjectSidebarTitle);
		}
		else
		{
			_objectPanel.Visible = true;
		}
	}

	private void OnNebulaSelected(GalacticNebula nebula)
	{
		if (_objectPanel == null || _objRowsBox == null)
			return;

		_objTypeLabel!.Text = GalacticIsmModel.GetNebulaTypeDisplayName(nebula.Type).ToUpperInvariant();
		_objNameLabel!.Text = nebula.Name;
		_objHeroLabel!.Text = $"M = {AstronomicalUnits.FormatSolarMassMath(nebula.MassSolar, 2)}";
		_objSubLabel!.Text = $"T_d = {nebula.DustTempK:F1} K  \u00b7  U = {nebula.RadiationFieldU:F1} G_0";

		ClearObjRows();
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Radius  R").Text = $"{nebula.RadiusKpc * 1000.0:F0} pc";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Age").Text = nebula.AgeGyr < 0.01
			? $"{nebula.AgeGyr * 1000.0:F2} Myr"
			: $"{nebula.AgeGyr:F2} Gyr";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Metallicity  [Fe/H]").Text = $"{nebula.MetallicityFeH:+0.00;-0.00} dex";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Alpha Ratio  [\u03b1/Fe]").Text = $"{nebula.AlphaOverFe:+0.00;-0.00} dex";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "IMF Turnover  m_c").Text = $"{nebula.ImfTurnoverMassSolar:F2} M_\u2609";
		SetObjectPanelWidth(ExponentialTheme.DefaultPanelWidth);
		_starDiagrams?.Clear();
		if (_objDiagramsSep != null) _objDiagramsSep.Visible = false;
		UpdateObjectScrollHeight(hasDiagrams: false);
		_hasActiveObjectSelection = true;
		_currentObjectSidebarTitle = nebula.Name;
		if (_sidebar != null && _sidebar.IsMinimized(ObjectPanelSidebarId))
		{
			_sidebar.UpdateMinimizedTitle(ObjectPanelSidebarId, _currentObjectSidebarTitle);
		}
		else
		{
			_objectPanel.Visible = true;
		}
	}

	private void FocusCentralSmbh()
	{
		if (_starManager == null || !_starManager.HasCentralSmbh)
			return;

		float standoff = MathF.Max(_starManager.SmbhVisualRadiusDisplay * 4.2f, MinDistance * 4.0f);
		FocusOnTarget(_starManager.SmbhWorldPos, standoff);
		_starManager.SelectCentralSmbh();
	}

	private void OnSmbhSelected(SmbhStats smbh)
	{
		if (_objectPanel == null || _objRowsBox == null)
			return;

		_objTypeLabel!.Text = smbh.Classification.ToUpperInvariant();
		_objNameLabel!.Text = smbh.Name;
		_objHeroLabel!.Text = $"M_{{BH}} = {AstronomicalUnits.FormatSolarMassMath(smbh.MassSolar, 2)}";
		_objSubLabel!.Text = $"a_* = {smbh.SpinAStar:F3}  \u00b7  R_s = {SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.SchwarzschildRadiusKm)}";

		ClearObjRows();
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Accretion Regime").Text = SupermassiveBlackHoleModel.GetRegimeDisplayName(smbh.Regime);
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Event Horizon  r_+").Text = SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.EventHorizonRadiusKm);
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Ang. Momentum  J").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.AngularMomentumCgs, 2)} g\u00b7cm^2/s";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "ISCO Radius  R_{ISCO}").Text = $"{smbh.IscoRadiusRg:F2} r_g ({SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.IscoRadiusKm)})";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Shadow Rad.  R_{sh}").Text = SupermassiveBlackHoleModel.FormatRelativisticRadius(smbh.ShadowRadiusKm);
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Rad. Efficiency  \u03b7").Text = $"{smbh.RadiativeEfficiency * 100.0:F1}%";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Eddington Lum.  L_{Edd}").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.EddingtonLuminosityErgS, 2)} erg/s";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Bol. Lum.  L_{bol}").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.BolometricLuminosityErgS, 2)} erg/s";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Eddington Ratio  \u03bb_{Edd}").Text = AstronomicalUnits.FormatScientificMath(smbh.EddingtonRatio, 2);
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Accretion Rate  M\u0307").Text = $"{AstronomicalUnits.FormatScientificMath(smbh.AccretionRateSolarPerYr, 2)} M_\u2609/yr";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Peak Disk Temp.  T_{pk}").Text = smbh.PeakDiskTempK >= 100_000.0
			? $"{AstronomicalUnits.FormatScientificMath(smbh.PeakDiskTempK, 2)} K"
			: $"{smbh.PeakDiskTempK:N0} K";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Influence Rad.  R_{infl}").Text = $"{smbh.SphereOfInfluencePc:F2} pc (\u03c3={smbh.BulgeVelocityDispersionKmS:F0} km/s)";
		ExponentialTheme.AddKeyValueRow(_objRowsBox, "Relativistic Jet").Text = smbh.HasRelativisticJet ? "Active (Blandford\u2013Znajek)" : "None / Dormant";

		SetObjectPanelWidth(ExponentialTheme.DefaultPanelWidth);
		_starDiagrams?.SetSmbh(smbh);
		if (_objDiagramsSep != null) _objDiagramsSep.Visible = true;
		UpdateObjectScrollHeight(hasDiagrams: true);
		_hasActiveObjectSelection = true;
		_currentObjectSidebarTitle = smbh.Name;
		if (_sidebar != null && _sidebar.IsMinimized(ObjectPanelSidebarId))
		{
			_sidebar.UpdateMinimizedTitle(ObjectPanelSidebarId, _currentObjectSidebarTitle);
		}
		else
		{
			_objectPanel.Visible = true;
		}
	}

	private void MinimizeGalaxyHud()
	{
		if (_sidebar != null && _galaxyPanel != null)
		{
			_sidebar.MinimizePanel(GalaxyHudSidebarId, _snapshot.Name, _galaxyPanel);
		}
	}

	private void MinimizeObjectPanel()
	{
		if (_sidebar != null && _objectPanel != null)
		{
			_sidebar.MinimizePanel(ObjectPanelSidebarId, _currentObjectSidebarTitle, _objectPanel);
		}
	}

	private bool IsTextInputFocused() =>
		GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit;

	private void OpenStarSearchPanel(bool focusInput)
	{
		if (_starSearchPanel == null)
			return;
		if (_sidebar != null && _sidebar.IsMinimized(SearchPanelSidebarId))
		{
			_sidebar.RestorePanel(SearchPanelSidebarId);
		}
		else
		{
			_starSearchPanel.Visible = true;
		}
		if (_starManager != null && IsInstanceValid(_starManager))
		{
			_starSearchPanel.SyncWithStarManager(_starManager, _camera, force: true);
		}
		if (focusInput)
		{
			_starSearchPanel.FocusInput();
		}
	}

	private void MinimizeSearchPanel()
	{
		if (_sidebar != null && _starSearchPanel != null)
		{
			_sidebar.MinimizePanel(SearchPanelSidebarId, "Star Search", _starSearchPanel);
		}
	}

	private void CloseSearchPanel()
	{
		_sidebar?.RemoveMinimized(SearchPanelSidebarId);
		if (_starSearchPanel != null)
		{
			_starSearchPanel.Visible = false;
		}
		_starManager?.SetStarFilter(null, _camera, isolateIn3D: false);
	}

	private void OnSearchStarChosen(StarStats star, Vector3 worldPos)
	{
		if (_starManager == null || !IsInstanceValid(_starManager))
			return;

		Vector3 exactPos = _starManager.SelectStar(star);
		float curDist = _cameraPos.DistanceTo(exactPos);
		float standoff = Math.Min(curDist, MathF.Max(_starManager.CurrentRenderRadiusDisplay * 0.35f, MinDistance * 4.0f));
		FocusOnTarget(exactPos.LengthSquared() > 1e-12f ? exactPos : worldPos, standoff);
	}

	private void OnSearchFilterChanged(StarSearchQuery query, bool isolateIn3D)
	{
		if (_starManager == null || !IsInstanceValid(_starManager))
			return;

		if (isolateIn3D && query.HasActiveFilter)
		{
			StarSearchQuery captured = query;
			_starManager.SetStarFilter((s, d) => StarSearchFilter.Matches(s, d, captured), _camera, isolateIn3D: true);
		}
		else
		{
			_starManager.SetStarFilter(null, _camera, isolateIn3D: false);
		}
	}

	private void HideObjectPanel()
	{
		_hasActiveObjectSelection = false;
		_starDiagrams?.Clear();
		if (_objDiagramsSep != null) _objDiagramsSep.Visible = false;
		_sidebar?.RemoveMinimized(ObjectPanelSidebarId);
		if (_objectPanel != null)
		{
			_objectPanel.Visible = false;
		}
	}

	public override void _Process(double delta)
	{
		PollRefinementSession();
		ProcessPendingTextureUpload();

		float dt = (float)delta;
		bool camChanged = false;

		if (_isFocusingTarget)
		{
			float t = 1.0f - Mathf.Exp(-FocusTurnSpeed * dt);
			float yawDelta = Mathf.Wrap(_targetYaw - _yaw, -Mathf.Pi, Mathf.Pi);
			float pitchDelta = _targetPitch - _pitch;

			if (Mathf.Abs(yawDelta) < 0.0005f && Mathf.Abs(pitchDelta) < 0.0005f)
			{
				_yaw = Mathf.Wrap(_targetYaw, -Mathf.Pi, Mathf.Pi);
				_pitch = _targetPitch;
				_isFocusingTarget = false;
			}
			else
			{
				_yaw = Mathf.Wrap(_yaw + yawDelta * t, -Mathf.Pi, Mathf.Pi);
				_pitch += pitchDelta * t;
			}
			camChanged = true;
		}

		if (_isMovingToTarget)
		{
			Vector3 posDelta = _targetCameraPos - _cameraPos;
			if (posDelta.LengthSquared() < 1e-8f)
			{
				_cameraPos = _targetCameraPos;
				_isMovingToTarget = false;
			}
			else
			{
				_cameraPos += posDelta * (1.0f - Mathf.Exp(-FocusMoveSpeed * dt));
			}
			_distance = _cameraPos.DistanceTo(_pivot);
			camChanged = true;
		}

		if (_isZoomingToTarget)
		{
			float diff = _targetDistance - _distance;
			if (Mathf.Abs(diff) <= MathF.Max(_targetDistance * 1e-4f, 1e-6f))
			{
				_distance = _targetDistance;
				_isZoomingToTarget = false;
			}
			else
			{
				float t = 1.0f - Mathf.Exp(-ZoomDamping * dt);
				_distance = Mathf.Lerp(_distance, _targetDistance, t);
			}
			_cameraPos = _pivot + _targetRadialDir * _distance;
			camChanged = true;
		}

		// Camera-relative WASD / Q/E exploration inside the galaxy (suppressed while typing in search bar)
		Vector3 move = Vector3.Zero;
		if (!IsTextInputFocused())
		{
			Vector3 fwd = -_camera.GlobalTransform.Basis.Z.Normalized();
			Vector3 right = _camera.GlobalTransform.Basis.X.Normalized();
			if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) move += fwd;
			if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) move -= fwd;
			if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) move += right;
			if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) move -= right;
			if (Input.IsKeyPressed(Key.E) || Input.IsKeyPressed(Key.Space)) move += Vector3.Up;
			if (Input.IsKeyPressed(Key.Q) || Input.IsKeyPressed(Key.C)) move -= Vector3.Up;
		}

		if (move.LengthSquared() > 0.001f)
		{
			_isMovingToTarget = false;
			_isZoomingToTarget = false;
			float focusDist = _cameraPos.DistanceTo(_pivot);
			float speedScale = Math.Clamp(focusDist * 0.35f, 0.00025f, 4.0f);
			if (Input.IsKeyPressed(Key.Shift)) speedScale *= FastMoveMultiplier;
			else if (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Alt)) speedScale *= SlowMoveMultiplier;

			_cameraPos += move.Normalized() * (MoveSpeed * speedScale * dt);
			float maxCamPos = _volumeBoundingRadius * 2.5f + MaxDistance;
			if (_cameraPos.Length() > maxCamPos)
			{
				_cameraPos = _cameraPos.Normalized() * maxCamPos;
			}
			_distance = _cameraPos.DistanceTo(_pivot);
			camChanged = true;
		}

		if (camChanged)
		{
			UpdateCameraTransform();
		}

		if (_starManager != null && IsInstanceValid(_starManager))
		{
			_starManager.UpdateForCamera(_camera, dt);

			// Only fade the FogVolume region where individual stars are actually generated
			float targetWeight = (_starManager.IsActive && _starManager.ActiveStarCount > 0)
				? _starManager.VisibilityAlpha
				: 0.0f;
			float fadeDamp = 1.0f - MathF.Exp(-8.0f * Math.Clamp(dt, 0.0001f, 0.1f));
			_starVolumeFadeWeight = Mathf.Lerp(_starVolumeFadeWeight, targetWeight, fadeDamp);
			if (_starVolumeFadeWeight < 0.002f && targetWeight <= 0.0f)
			{
				_starVolumeFadeWeight = 0.0f;
			}

			if (_fogMaterial != null)
			{
				float starR = MathF.Max(_starManager.CurrentRenderRadiusDisplay, 0.0005f);
				_fogMaterial.SetShaderParameter("near_fade_inner", starR * 0.55f);
				_fogMaterial.SetShaderParameter("near_fade_outer", starR);
				_fogMaterial.SetShaderParameter("near_fade_min", Mathf.Lerp(1.0f, VolumeNearFadeMin, _starVolumeFadeWeight));
			}
			if (_environment != null)
			{
				_environment.VolumetricFogDetailSpread = Mathf.Lerp(1.1f, 2.0f, _starVolumeFadeWeight);
			}

			if (_streamStatusLabel != null && IsInstanceValid(_streamStatusLabel))
			{
				_streamStatusLabel.Text = _starManager.IsActive
					? $"{_starManager.ActiveStarCount:N0} \u2605  \u00b7  {_starManager.ActiveStellarMassSolar:N0} M_\u2609  \u00b7  R={_starManager.CurrentRenderRadiusPc:F1} pc"
					: "Fly inside galaxy";
			}

			if (_starSearchPanel != null && _starSearchPanel.Visible)
			{
				_searchRefreshAccum += dt;
				bool forceRefresh = _searchRefreshAccum >= 0.35f;
				if (forceRefresh) _searchRefreshAccum = 0.0f;
				_starSearchPanel.SyncWithStarManager(_starManager, _camera, force: forceRefresh);
			}
		}
	}

	private void PollRefinementSession()
	{
		if (_refinementSession == null)
			return;

		// Drain any completed stages and keep the highest resolution ready so far
		GalaxyVolumeGenerator.GeneratedGalaxyVolumeData? latestStage = null;
		while (_refinementSession.TryDequeueStage(out GalaxyVolumeGenerator.GeneratedGalaxyVolumeData stage))
		{
			if (!latestStage.HasValue || stage.Resolution >= latestStage.Value.Resolution)
			{
				latestStage = stage;
			}
		}

		if (latestStage.HasValue)
		{
			GalaxyVolumeGenerator.GeneratedGalaxyVolumeData stage = latestStage.Value;
			if (stage.Resolution > _activeResolution)
			{
				if (stage.Resolution <= GalaxyVolumeGenerator.Resolution)
				{
					ImageTexture3D tex = GalaxyVolumeGenerator.BuildTexture3D(stage);
					ApplyVolumeTexture(stage, tex);
				}
				else
				{
					// Amortize 256³ / 512³ Image.CreateFromData across frames to avoid main-thread hitches
					_pendingUploadImages?.Clear();
					_pendingUploadData = stage;
					_pendingUploadImages = new Godot.Collections.Array<Image>();
					_pendingUploadSliceIndex = 0;
				}
			}
		}

		if (_refinementSession.IsFinished && !_reportedSessionError && _refinementSession.Error != null)
		{
			_reportedSessionError = true;
			GD.PushError($"[GalaxyView] Background refinement failed: {_refinementSession.Error.Message}");
			if (_fogGridValueLabel != null && IsInstanceValid(_fogGridValueLabel) && _activeResolution == 0)
			{
				_fogGridValueLabel.Text = "Generation failed";
			}
		}
	}

	private void ProcessPendingTextureUpload()
	{
		if (!_pendingUploadData.HasValue || _pendingUploadImages == null)
			return;

		GalaxyVolumeGenerator.GeneratedGalaxyVolumeData data = _pendingUploadData.Value;
		int res = data.Slices.Length;
		int end = Math.Min(res, _pendingUploadSliceIndex + MaxImageSlicesPerFrame);

		for (int z = _pendingUploadSliceIndex; z < end; z++)
		{
			byte[]? sliceBytes = data.Slices[z];
			if (sliceBytes != null)
			{
				_pendingUploadImages.Add(Image.CreateFromData(res, res, useMipmaps: false, Image.Format.Rgba8, sliceBytes));
				// Reclaim raw slice memory progressively before creating the GPU ImageTexture3D
				data.Slices[z] = null!;
			}
		}

		_pendingUploadSliceIndex = end;
		if (_pendingUploadSliceIndex < res)
			return;

		var texture3D = new ImageTexture3D();
		texture3D.Create(Image.Format.Rgba8, res, res, res, useMipmaps: false, _pendingUploadImages);

		_pendingUploadImages.Clear();
		_pendingUploadImages = null;
		_pendingUploadData = null;

		ApplyVolumeTexture(data, texture3D);
	}

	private void ApplyVolumeTexture(GalaxyVolumeGenerator.GeneratedGalaxyVolumeData data, ImageTexture3D newTexture)
	{
		ImageTexture3D? oldTexture = _volumeTexture;
		_volumeTexture = newTexture;
		_activeResolution = data.Resolution;
		_physicalSizeKpc = data.PhysicalSizeKpc;
		_lastGenerationMs = data.ElapsedMs;
		_usedGpu = data.UsedGpu;

		float maxKpc = MathF.Max(
			data.PhysicalSizeKpc.X,
			MathF.Max(data.PhysicalSizeKpc.Y, data.PhysicalSizeKpc.Z)
		);
		float kpcToDisplay = VolumeBoxDisplaySize / MathF.Max(maxKpc, 1e-4f);
		Vector3 displaySize = data.PhysicalSizeKpc * kpcToDisplay;
		_volumeBoundingRadius = 0.5f * displaySize.Length();

		float voxelSharpness = data.Resolution >= 512 ? 0.85f : (data.Resolution >= 256 ? 0.58f : 0.0f);
		float temporalReproj = data.Resolution >= 512 ? 0.58f : (data.Resolution >= 256 ? 0.72f : 0.85f);
		float edgeFade = data.Resolution >= 512 ? 0.014f : (data.Resolution >= 256 ? 0.025f : 0.05f);

		if (_fogMaterial != null)
		{
			_fogMaterial.SetShaderParameter("density_volume", _volumeTexture);
			_fogMaterial.SetShaderParameter("volume_resolution", (float)data.Resolution);
			_fogMaterial.SetShaderParameter("voxel_sharpness", voxelSharpness);
			_fogMaterial.SetShaderParameter("edge_fade", edgeFade);
		}
		if (_environment != null)
		{
			_environment.VolumetricFogTemporalReprojectionAmount = temporalReproj;
		}
		if (_fogVolume != null && IsInstanceValid(_fogVolume))
		{
			_fogVolume.Size = displaySize;
			_fogVolume.Basis = data.Orientation;
			_fogVolume.Visible = true;
		}
		if (_starManager != null && IsInstanceValid(_starManager))
		{
			_starManager.Initialize(_snapshot, _physicalSizeKpc, data.BoundsCenterKpc, kpcToDisplay);
			if (_smbhHudValueLabel != null && IsInstanceValid(_smbhHudValueLabel) && _starManager.HasCentralSmbh)
			{
				_smbhHudValueLabel.Text = AstronomicalUnits.FormatSolarMassMath(_starManager.CentralSmbh.MassSolar, 2);
			}
		}

		oldTexture?.Dispose();

		if (_gridFormulaLabel != null && IsInstanceValid(_gridFormulaLabel))
		{
			_gridFormulaLabel.Text =
				$"R_e = {_snapshot.EffectiveRadiusKpc:F2} kpc  \u00b7  Grid = {_physicalSizeKpc.X:F1} \u00d7 {_physicalSizeKpc.Y:F1} \u00d7 {_physicalSizeKpc.Z:F1} kpc";
		}
		if (_fogGridValueLabel != null && IsInstanceValid(_fogGridValueLabel))
		{
			string backendLabel = _usedGpu ? "GPU" : "CPU";
			if (data.HasMoreStages)
			{
				int nextRes = data.Resolution * 2;
				_fogGridValueLabel.Text =
					$"{data.Resolution}^3 {backendLabel} ({_lastGenerationMs:F0} ms)  \u00b7  Refining {nextRes}^3...";
			}
			else
			{
				_fogGridValueLabel.Text =
					$"{data.Resolution}^3 {backendLabel} ({_lastGenerationMs:F0} ms)";
			}
		}

		UpdateCameraTransform();

		string backend = _usedGpu ? "GPU" : "CPU";
		GD.Print(
			$"[GalaxyView] Applied {data.Resolution}^3 FogVolume ({backend}) for " +
			$"{_snapshot.Name} ({_snapshot.Morphology}) fitted to " +
			$"{_physicalSizeKpc.X:F1}x{_physicalSizeKpc.Y:F1}x{_physicalSizeKpc.Z:F1} kpc in {_lastGenerationMs:F1} ms."
		);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
		{
			if (IsTextInputFocused())
				return;

			if (keyEvent.Keycode == Key.Slash ||
				(keyEvent.Keycode == Key.F && (keyEvent.CtrlPressed || keyEvent.MetaPressed)))
			{
				OpenStarSearchPanel(focusInput: true);
				GetViewport()?.SetInputAsHandled();
				return;
			}
			if (keyEvent.Keycode == Key.H)
			{
				if (_sidebar != null)
				{
					if (_sidebar.HasMinimizedPanels)
					{
						_sidebar.RestoreAll();
					}
					else
					{
						if (_galaxyPanel != null && _galaxyPanel.Visible) MinimizeGalaxyHud();
						if (_objectPanel != null && _objectPanel.Visible) MinimizeObjectPanel();
						if (_starSearchPanel != null && _starSearchPanel.Visible) MinimizeSearchPanel();
					}
				}
				GetViewport()?.SetInputAsHandled();
				return;
			}
			if (keyEvent.Keycode == Key.Escape)
			{
				GetViewport()?.SetInputAsHandled();
				if (_hasActiveObjectSelection)
				{
					HideObjectPanel();
				}
				else
				{
					ReturnToClusterMap();
				}
				return;
			}
			if (keyEvent.Keycode == Key.Backspace)
			{
				GetViewport()?.SetInputAsHandled();
				ReturnToClusterMap();
				return;
			}
			if (keyEvent.Keycode == Key.R)
			{
				_pivot = Vector3.Zero;
				Basis startBasis = Basis.FromEuler(new Vector3(DefaultPitch, DefaultYaw, 0.0f), EulerOrder.Yxz);
				_targetCameraPos = startBasis * new Vector3(0.0f, 0.0f, DefaultDistance);
				_isMovingToTarget = true;
				_targetYaw = DefaultYaw;
				_targetPitch = DefaultPitch;
				_isFocusingTarget = true;
				_isZoomingToTarget = false;
				GetViewport().SetInputAsHandled();
				return;
			}
		}
		else if (@event is InputEventMouseButton mb)
		{
			if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
			{
				if (_starManager != null && _starManager.TrySelectAtScreenPos(_camera, mb.Position, out Vector3 wp, out bool selectedIsStar, out bool selectedIsSmbh))
				{
					float curDist = _cameraPos.DistanceTo(wp);
					float standoff = selectedIsSmbh
						? MathF.Max(_starManager.SmbhVisualRadiusDisplay * 4.2f, MinDistance * 4.0f)
						: (selectedIsStar
							? Math.Min(curDist, MathF.Max(_starManager.CurrentRenderRadiusDisplay * 0.40f, MinDistance * 4.0f))
							: Math.Clamp(curDist, MinDistance, 6.0f));
					FocusOnTarget(wp, standoff);
					GetViewport()?.SetInputAsHandled();
				}
			}
			else if (mb.ButtonIndex == MouseButton.Left)
			{
				bool wasDown = _isLeftMouseDown;
				bool wasDragging = _isLeftDragging;
				_isLeftMouseDown = mb.Pressed;
				_isLeftDragging = false;
				if (mb.Pressed)
				{
					_mouseDownPos = mb.Position;
				}
				else if (wasDown && !wasDragging && mb.Position.DistanceTo(_mouseDownPos) <= ClickDragThreshold && _starManager != null)
				{
					if (_starManager.TrySelectAtScreenPos(_camera, mb.Position, out Vector3 wp, out bool selectedIsStar, out bool selectedIsSmbh))
					{
						float curDist = _cameraPos.DistanceTo(wp);
						float standoff = selectedIsSmbh
							? MathF.Max(_starManager.SmbhVisualRadiusDisplay * 4.2f, MinDistance * 4.0f)
							: (selectedIsStar
								? Math.Min(curDist, MathF.Max(_starManager.CurrentRenderRadiusDisplay * 0.40f, MinDistance * 4.0f))
								: curDist);
						FocusOnTarget(wp, standoff);
					}
				}
			}
			else if (mb.ButtonIndex == MouseButton.Middle)
			{
				_isMiddleMouseDown = mb.Pressed;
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
		else if (@event is InputEventMouseMotion mm)
		{
			if (_isLeftMouseDown && !Input.IsMouseButtonPressed(MouseButton.Left))
			{
				_isLeftMouseDown = false;
				_isLeftDragging = false;
			}
			if (_isMiddleMouseDown && !Input.IsMouseButtonPressed(MouseButton.Middle))
			{
				_isMiddleMouseDown = false;
			}

			if (_isLeftMouseDown && !_isLeftDragging &&
				mm.Position.DistanceTo(_mouseDownPos) > ClickDragThreshold)
			{
				_isLeftDragging = true;
			}

			if (_isMiddleMouseDown || _isLeftDragging)
			{
				_isFocusingTarget = false;
				_isMovingToTarget = false;
				_isZoomingToTarget = false;
				float maxPitch = Mathf.DegToRad(MaxPitchDegrees);
				_yaw = Mathf.Wrap(_yaw + mm.Relative.X * MouseSensitivity, -Mathf.Pi, Mathf.Pi);
				_pitch = Mathf.Clamp(_pitch + mm.Relative.Y * MouseSensitivity, -maxPitch, maxPitch);
				UpdateCameraTransform();
			}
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

	private void AimAtTarget()
	{
		Vector3 toTarget = _pivot - _cameraPos;
		Vector3 dir;
		if (toTarget.LengthSquared() >= 1e-10f)
		{
			dir = toTarget.Normalized();
		}
		else
		{
			dir = _targetRadialDir.LengthSquared() >= 1e-8f
				? -_targetRadialDir.Normalized()
				: -_camera.GlobalTransform.Basis.Z.Normalized();
		}

		float maxPitch = Mathf.DegToRad(MaxPitchDegrees);
		_targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
		_targetPitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(dir.Y, -1.0f, 1.0f)), -maxPitch, maxPitch);
		_isFocusingTarget = true;
	}

	private void FocusOnTarget(Vector3 targetWorldPos, float standoff)
	{
		_pivot = targetWorldPos;
		Vector3 toTarget = targetWorldPos - _cameraPos;
		Vector3 dir = toTarget.LengthSquared() >= 1e-8f
			? toTarget.Normalized()
			: -_camera.GlobalTransform.Basis.Z.Normalized();

		AimAtTarget();
		_targetRadialDir = -dir;
		_targetCameraPos = targetWorldPos - dir * Math.Clamp(standoff, MinDistance, MaxDistance);
		_isMovingToTarget = true;
		_isZoomingToTarget = false;
		_isLeftMouseDown = false;
		_isLeftDragging = false;
	}

	private void ApplyZoomDelta(float deltaLog)
	{
		if (!_isZoomingToTarget)
		{
			Vector3 offset = _cameraPos - _pivot;
			float len = offset.Length();
			if (len >= 1e-6f)
			{
				_targetRadialDir = offset / len;
				_distance = len;
			}
			else
			{
				_targetRadialDir = _camera.GlobalTransform.Basis.Z.Normalized();
				_distance = MinDistance;
			}
			_targetDistance = _distance;
		}

		_isMovingToTarget = false;
		_targetDistance = Mathf.Clamp(_targetDistance * Mathf.Exp(deltaLog), MinDistance, MaxDistance);
		_isZoomingToTarget = true;
		AimAtTarget();
	}

	private void UpdateCameraTransform()
	{
		Basis camBasis = Basis.FromEuler(new Vector3(_pitch, _yaw, 0.0f), EulerOrder.Yxz);
		_camera.GlobalTransform = new Transform3D(camBasis, _cameraPos);

		float focusDist = _cameraPos.DistanceTo(_pivot);
		float nearRef = (_starManager != null && _starManager.IsActive)
			? MathF.Min(focusDist, _starManager.CurrentRenderRadiusDisplay)
			: focusDist;
		_camera.Near = Math.Clamp(nearRef * 0.01f, 0.00005f, 0.05f);

		if (_environment != null)
		{
			_environment.VolumetricFogLength = Math.Clamp(MathF.Max(_distance, focusDist) + _pivot.Length() + _volumeBoundingRadius * 1.25f, 12.0f, 110.0f);
		}
		_fogMaterial?.SetShaderParameter("camera_world_pos", _camera.GlobalPosition);
	}

	public void ReturnToClusterMap()
	{
		if (_isTransitioningScene)
			return;

		_isTransitioningScene = true;
		GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, UniverseMapState.ClusterScenePath);
	}
}
