using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.UI.Utils;
using StellarEvolution.UniverseMap;
using StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

namespace StellarEvolution.GalaxyView;

/// <summary>
/// Standalone galaxy-level scene controller rendering a 128x128x128-to-512x512x512
/// raymarched 3D volume generated from peer-reviewed astrophysical structure profiles.
/// Restores the saved cluster map scene and all parameters when returning via ESC/Backspace/button.
/// </summary>
public partial class GalaxyViewController : Node3D
{
	public const float WorldScale = 100.0f;
	private const float VolumeBoxDisplaySize = 22.0f * WorldScale;
	private const float DefaultYaw = 0.55f;
	private const float DefaultPitch = -0.48f;
	private const float DefaultDistance = 26.0f * WorldScale;
	private const float MinDistance = 0.00008f * WorldScale;
	private const float MaxDistance = 56.0f * WorldScale;
	private const float MinMoveSpeedScale = 0.00025f * WorldScale;
	private const float MaxMoveSpeedScale = 4.0f * WorldScale;
	private const float VolumeNearFadeMin = 0.0f;
	private const float InteriorEmissionScale = 0.32f;
	private const float InteriorDensityScale = 0.45f;
	private const float ExteriorHaloKnee = 0.14f;
	private const float InteriorHaloKnee = 0.24f;
	private const float ExteriorHaloFloor = 0.04f;
	private const float InteriorHaloFloor = 0.008f;
	private const float ExteriorGlowIntensity = 0.22f;
	private const float InteriorGlowIntensity = 0.13f;
	private const float ExteriorGlowHdrThreshold = 1.15f;
	private const float InteriorGlowHdrThreshold = 1.48f;
	private const float MoveSpeed = 6.5f;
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
	private Node3D _galaxyRoot = null!;
	private MeshInstance3D _volumeMesh = null!;
	private GalaxyStarChunkManager? _starManager;
	private ShaderMaterial? _volumeMaterial;
	private MathLabel? _gridFormulaLabel;
	private MathLabel? _fogGridValueLabel;
	private MathLabel? _streamStatusLabel;
	private MathLabel? _smbhHudValueLabel;

	private CanvasLayer? _uiLayer;
	private UiSidebar? _sidebar;
	private FloatingWindowPanel? _galaxyPanel;
	private StarSearchPanel? _starSearchPanel;
	private const string GalaxyHudSidebarId = "galaxy_hud";
	private const string SearchPanelSidebarId = "star_search";
	private float _searchRefreshAccum;

	private readonly Dictionary<string, ObjectInspectionWindow> _objectWindows = [];
	private readonly Dictionary<string, Action> _objectWindowGoToActions = [];
	private int _objectWindowCascadeIndex;

	private GalaxyVolumeGenerator.ProgressiveVolumeSession? _refinementSession;
	private GalaxyVolumeGenerator.GeneratedGalaxyVolumeData? _pendingUploadData;
	private Godot.Collections.Array<Image>? _pendingUploadImages;
	private int _pendingUploadSliceIndex;
	private int _activeResolution;
	private bool _reportedSessionError;
	private float _volumeBoundingRadius = 0.5f * VolumeBoxDisplaySize;
	private float _starVolumeFadeWeight;
	private float _kpcToDisplay = WorldScale;
	private Vector3 _prevCameraPos;
	private float _smoothedActualSpeedDisplay;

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

		BuildEnvironmentAndVolume();
		BuildCamera();
		BuildHud();

		Basis startBasis = Basis.FromEuler(new Vector3(DefaultPitch, DefaultYaw, 0.0f), EulerOrder.Yxz);
		_cameraPos = startBasis * new Vector3(0.0f, 0.0f, DefaultDistance);
		_prevCameraPos = _cameraPos;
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
		}

		foreach (ObjectInspectionWindow win in _objectWindows.Values)
		{
			if (IsInstanceValid(win))
			{
				win.GoToRequested -= OnObjectWindowGoToRequested;
				win.MinimizeRequested -= OnObjectWindowMinimizeRequested;
				win.CloseRequested -= OnObjectWindowCloseRequested;
			}
		}
		_objectWindows.Clear();
		_objectWindowGoToActions.Clear();

		_refinementSession?.Dispose();
		_refinementSession = null;
		_pendingUploadImages?.Clear();
		_pendingUploadImages = null;
		_pendingUploadData = null;

		_volumeTexture?.Dispose();
		_volumeTexture = null;
	}

	private void BuildEnvironmentAndVolume()
	{
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Color,
			BackgroundColor = Colors.Black,
			TonemapMode = Godot.Environment.ToneMapper.Aces,
			TonemapExposure = 1.0f,
			TonemapWhite = 6.0f,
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

		Shader? volumeShader = GD.Load<Shader>("res://src/shaders/galaxy_volume.gdshader");
		var mat = new ShaderMaterial
		{
			RenderPriority = -10
		};
		if (volumeShader != null)
		{
			mat.Shader = volumeShader;
			mat.SetShaderParameter("star_density_scale", 0.08f);
			mat.SetShaderParameter("dust_density_scale", 2.6f);
			mat.SetShaderParameter("emission_scale", 1.3f);
			mat.SetShaderParameter("edge_fade", 0.05f);
			mat.SetShaderParameter("halo_knee", 0.14f);
			mat.SetShaderParameter("halo_floor", 0.04f);
			mat.SetShaderParameter("volume_resolution", 128.0f);
			mat.SetShaderParameter("voxel_sharpness", 0.0f);
			mat.SetShaderParameter("box_size_ref", Vector3.One * (VolumeBoxDisplaySize / WorldScale));
			mat.SetShaderParameter("world_scale", WorldScale);
			mat.SetShaderParameter("near_fade_inner", 0.01f * WorldScale);
			mat.SetShaderParameter("near_fade_outer", 0.02f * WorldScale);
			mat.SetShaderParameter("near_fade_min", 1.0f);
			mat.SetShaderParameter("interior_emission_scale", 1.0f);
			mat.SetShaderParameter("interior_density_scale", 1.0f);
		}
		else
		{
			GD.PushError("GalaxyViewController: Failed to load res://src/shaders/galaxy_volume.gdshader");
		}
		_volumeMaterial = mat;

		_galaxyRoot = new Node3D
		{
			Name = "GalaxyRoot"
		};
		AddChild(_galaxyRoot);

		_volumeMesh = new MeshInstance3D
		{
			Name = "GalaxyVolumeMesh",
			Mesh = new BoxMesh { Size = Vector3.One },
			MaterialOverride = mat,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			IgnoreOcclusionCulling = true,
			ExtraCullMargin = VolumeBoxDisplaySize,
			Visible = false
		};
		_galaxyRoot.AddChild(_volumeMesh);

		_starManager = new GalaxyStarChunkManager
		{
			Name = "GalaxyStarChunkManager"
		};
		_starManager.StarSelected += OnStarSelected;
		_starManager.NebulaSelected += OnNebulaSelected;
		_starManager.SmbhSelected += OnSmbhSelected;
		_galaxyRoot.AddChild(_starManager);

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
			Near = 0.05f * WorldScale,
			Far = 250.0f * WorldScale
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
		_uiLayer = uiLayer;

		_sidebar = new UiSidebar { Name = "GalaxyUiSidebar", AlwaysVisible = true };
		uiLayer.AddChild(_sidebar);

		var panel = new FloatingWindowPanel
		{
			Name = "GalaxyHudPanel",
			MinWindowSize = new Vector2(ExponentialTheme.MinPanelWidth, 220.0f)
		};
		uiLayer.AddChild(panel);
		_sidebar.RegisterWindow(
			GalaxyHudSidebarId,
			_snapshot.Name,
			panel,
			category: SidebarWindowCategory.Galaxy,
			onGoTo: ResetCameraToGalaxyOverview
		);
		panel.ConfigureInitialPlacement(FloatingWindowPanel.DockPreset.TopRight, ExponentialTheme.DefaultPanelWidth, height: 500.0f);
		panel.FocusWindow();
		_galaxyPanel = panel;

		var rootVBox = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill
		};
		rootVBox.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
		panel.AddChild(rootVBox);

		// Header (draggable)
		var header = new HBoxContainer();
		header.AddThemeConstantOverride("separation", ExponentialTheme.HeaderSeparation);
		panel.RegisterDragHandle(header);
		rootVBox.AddChild(header);

		var titleBox = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		titleBox.AddThemeConstantOverride("separation", ExponentialTheme.TitleSeparation);
		header.AddChild(titleBox);

		Label morphLabel = ExponentialTheme.CreateLabel(
			$"{_snapshot.Morphology.ToUpperInvariant()}  \u00b7  {_snapshot.MotherClusterName.ToUpperInvariant()}",
			ExponentialTheme.FontSizeCaption,
			ExponentialTheme.TextMuted
		);
		morphLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
		titleBox.AddChild(morphLabel);
		Label nameLabel = ExponentialTheme.CreateLabel(
			_snapshot.Name,
			ExponentialTheme.FontSizeTitle,
			ExponentialTheme.TextPrimary
		);
		nameLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		nameLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
		titleBox.AddChild(nameLabel);

		var headerButtons = new HBoxContainer
		{
			SizeFlagsVertical = Control.SizeFlags.ShrinkBegin
		};
		headerButtons.AddThemeConstantOverride("separation", 2);
		headerButtons.AddChild(ExponentialTheme.CreateGoButton(ResetCameraToGalaxyOverview, $"Go to {_snapshot.Name} overview"));
		headerButtons.AddChild(ExponentialTheme.CreateMinimizeButton(MinimizeGalaxyHud));
		header.AddChild(headerButtons);

		rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

		// Scrollable body (hero inset + structural decomposition rows)
		var hudScroll = new ScrollContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
			HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
			VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
			CustomMinimumSize = new Vector2(0.0f, 80.0f)
		};
		ExponentialTheme.ApplyScrollbarTheme(hudScroll);
		rootVBox.AddChild(hudScroll);

		var hudContent = new VBoxContainer
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
		};
		hudContent.AddThemeConstantOverride("separation", ExponentialTheme.SectionSeparation);
		hudScroll.AddChild(hudContent);

		// Hero inset
		var inset = new PanelContainer();
		ExponentialTheme.ApplyInsetStyle(inset);
		hudContent.AddChild(inset);

		var insetBox = new VBoxContainer();
		insetBox.AddThemeConstantOverride("separation", ExponentialTheme.InsetSeparation);
		inset.AddChild(insetBox);

		MathLabel heroMassLabel = ExponentialTheme.CreateMathLabel(
			$"M_\u2605 = {AstronomicalUnits.FormatSolarMassMath(_snapshot.StellarMassSolar, 2)}",
			ExponentialTheme.FontSizeHero,
			ExponentialTheme.TextPrimary,
			alignment: HorizontalAlignment.Center
		);
		heroMassLabel.ClipWidth = true;
		insetBox.AddChild(heroMassLabel);
		MathLabel heroSubLabel = ExponentialTheme.CreateMathLabel(
			$"t = {_snapshot.AgeGyr:F2} Gyr  \u00b7  Z = {_snapshot.MetallicitySolar:F2} Z_\u2609  \u00b7  [Fe/H] = {_snapshot.MetallicityFeH:+0.00;-0.00}",
			ExponentialTheme.FontSizeBody,
			ExponentialTheme.TextSecondary,
			alignment: HorizontalAlignment.Center
		);
		heroSubLabel.ClipWidth = true;
		insetBox.AddChild(heroSubLabel);
		insetBox.AddChild(ExponentialTheme.CreateHairlineSeparator());
		_gridFormulaLabel = ExponentialTheme.CreateMathLabel(
			$"R_e = {_snapshot.EffectiveRadiusKpc:F2} kpc  \u00b7  Baking {GalaxyVolumeGenerator.Resolution}^3...",
			ExponentialTheme.FontSizeFormula,
			ExponentialTheme.TextPrimary,
			italic: true,
			alignment: HorizontalAlignment.Center
		);
		_gridFormulaLabel.ClipWidth = true;
		insetBox.AddChild(_gridFormulaLabel);
		Label idLabel = ExponentialTheme.CreateLabel(
			$"id = 0x{_snapshot.Seed:X16}",
			ExponentialTheme.FontSizeCaption,
			ExponentialTheme.TextMuted,
			alignment: HorizontalAlignment.Center
		);
		idLabel.ClipText = true;
		insetBox.AddChild(idLabel);

		hudContent.AddChild(ExponentialTheme.CreateHairlineSeparator());

		// Structural decomposition rows (peer-reviewed paper parameters)
		GalaxyStructureParameters s = _snapshot.Structure;
		var structBox = new VBoxContainer();
		structBox.AddThemeConstantOverride("separation", ExponentialTheme.RowSeparation);
		hudContent.AddChild(structBox);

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

		_fogGridValueLabel = ExponentialTheme.AddKeyValueRow(structBox, "Volume Grid");
		_fogGridValueLabel.Text = $"{GalaxyVolumeGenerator.Resolution}^3 Baking...";

		_smbhHudValueLabel = ExponentialTheme.AddKeyValueRow(structBox, "Central BH  M_{BH}");
		_smbhHudValueLabel.Text = "Computing...";

		_streamStatusLabel = ExponentialTheme.AddKeyValueRow(structBox, "Local Stars");
		_streamStatusLabel.Text = "Zoom in to stream";

		rootVBox.AddChild(ExponentialTheme.CreateHairlineSeparator());

		var searchButton = new Button
		{
			Text = $"\u2315  SEARCH ACTIVE STARS  ({Keybinds.GetPrimaryLabel(KeyAction.OpenSearch)})",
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

		Label hudFooter = ExponentialTheme.CreateLabel(
			$"Drag rotate  \u00b7  WASD/QE fly  \u00b7  Scroll zoom  \u00b7  {Keybinds.GetPrimaryLabel(KeyAction.OpenSearch)} search  \u00b7  {Keybinds.GetPrimaryLabel(KeyAction.ToggleUi)} UI  \u00b7  {Keybinds.GetPrimaryLabel(KeyAction.ResetCamera)} reset",
			ExponentialTheme.FontSizeCaption,
			ExponentialTheme.TextFooter,
			alignment: HorizontalAlignment.Center
		);
		hudFooter.MouseFilter = Control.MouseFilterEnum.Ignore;
		hudFooter.ClipText = true;
		hudFooter.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
		rootVBox.AddChild(hudFooter);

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

	private void OpenOrFocusObjectWindow(string windowId, Action<ObjectInspectionWindow> populate, Action onGoTo)
	{
		_objectWindowGoToActions[windowId] = onGoTo;
		if (_objectWindows.TryGetValue(windowId, out ObjectInspectionWindow? existing) && IsInstanceValid(existing))
		{
			if (_sidebar != null && _sidebar.IsMinimized(windowId))
			{
				_sidebar.RestorePanel(windowId);
			}
			else
			{
				existing.Visible = true;
				existing.FocusWindow();
			}
			return;
		}

		if (_uiLayer == null || !IsInstanceValid(_uiLayer))
			return;

		var win = new ObjectInspectionWindow(windowId);
		_uiLayer.AddChild(win);

		int step = _objectWindowCascadeIndex++ % 6;
		Vector2 cascade = new(step * 22.0f, step * 22.0f);
		win.ConfigureInitialPlacement(
			FloatingWindowPanel.DockPreset.TopLeft,
			ExponentialTheme.DefaultPanelWidth,
			height: 420.0f,
			cascadeOffset: cascade
		);
		win.GoToRequested += OnObjectWindowGoToRequested;
		win.MinimizeRequested += OnObjectWindowMinimizeRequested;
		win.CloseRequested += OnObjectWindowCloseRequested;

		populate(win);
		_objectWindows[windowId] = win;
		_sidebar?.RegisterWindow(windowId, win.WindowTitle, win, category: win.WindowCategory, onGoTo: onGoTo);
		win.FocusWindow();
	}

	private void OnStarSelected(StarStats star, GalacticNebula? hostNebula) =>
		OpenOrFocusObjectWindow($"star:{star.Seed:X16}", w => w.PopulateStar(star, hostNebula), () => GoToStar(star));

	private void OnNebulaSelected(GalacticNebula nebula) =>
		OpenOrFocusObjectWindow($"nebula:{nebula.Seed:X16}", w => w.PopulateNebula(nebula), () => GoToNebula(nebula));

	private void FocusCentralSmbh()
	{
		if (_starManager == null || !_starManager.HasCentralSmbh)
			return;

		GoToSmbh();
		_starManager.SelectCentralSmbh();
	}

	private void OnSmbhSelected(SmbhStats smbh) =>
		OpenOrFocusObjectWindow($"smbh:{smbh.Seed:X16}", w => w.PopulateSmbh(smbh), GoToSmbh);

	private void GoToStar(StarStats star)
	{
		if (_starManager == null || !IsInstanceValid(_starManager))
			return;

		Vector3 wp = _starManager.FocusStar(star);
		float standoff = MathF.Max(_starManager.CurrentRenderRadiusDisplay * 0.30f, MinDistance * 4.0f);
		FocusOnTarget(wp, standoff);
	}

	private void GoToNebula(GalacticNebula nebula)
	{
		if (_starManager == null || !IsInstanceValid(_starManager))
			return;

		Vector3 wp = _starManager.FocusNebula(nebula);
		float nebRad = _starManager.GetNebulaVisualRadiusDisplay(nebula);
		float standoff = Math.Clamp(MathF.Max(nebRad * 2.5f, 0.25f * WorldScale), MinDistance * 4.0f, 6.0f * WorldScale);
		FocusOnTarget(wp, standoff);
	}

	private void GoToSmbh()
	{
		if (_starManager == null || !IsInstanceValid(_starManager) || !_starManager.HasCentralSmbh)
			return;

		float standoff = MathF.Max(_starManager.SmbhVisualRadiusDisplay * 4.2f, MinDistance * 4.0f);
		FocusOnTarget(_starManager.SmbhWorldPos, standoff);
	}

	private void ResetCameraToGalaxyOverview()
	{
		_pivot = Vector3.Zero;
		Basis startBasis = Basis.FromEuler(new Vector3(DefaultPitch, DefaultYaw, 0.0f), EulerOrder.Yxz);
		_targetCameraPos = startBasis * new Vector3(0.0f, 0.0f, DefaultDistance);
		_isMovingToTarget = true;
		_targetYaw = DefaultYaw;
		_targetPitch = DefaultPitch;
		_isFocusingTarget = true;
		_isZoomingToTarget = false;
	}

	private void OnObjectWindowGoToRequested(ObjectInspectionWindow win)
	{
		if (IsInstanceValid(win) && _objectWindowGoToActions.TryGetValue(win.WindowId, out Action? action))
		{
			action();
		}
	}

	private void OnObjectWindowMinimizeRequested(ObjectInspectionWindow win)
	{
		if (_sidebar != null && IsInstanceValid(win))
		{
			_objectWindowGoToActions.TryGetValue(win.WindowId, out Action? onGoTo);
			_sidebar.MinimizePanel(win.WindowId, win.WindowTitle, win, category: win.WindowCategory, onGoTo: onGoTo);
		}
	}

	private void OnObjectWindowCloseRequested(ObjectInspectionWindow win)
	{
		_sidebar?.UnregisterWindow(win.WindowId);
		_objectWindows.Remove(win.WindowId);
		_objectWindowGoToActions.Remove(win.WindowId);
		if (IsInstanceValid(win))
		{
			win.GoToRequested -= OnObjectWindowGoToRequested;
			win.MinimizeRequested -= OnObjectWindowMinimizeRequested;
			win.CloseRequested -= OnObjectWindowCloseRequested;
			win.QueueFree();
		}
	}

	private ObjectInspectionWindow? GetFrontmostVisibleObjectWindow()
	{
		ObjectInspectionWindow? topWin = null;
		int topIndex = -1;
		foreach (ObjectInspectionWindow win in _objectWindows.Values)
		{
			if (!IsInstanceValid(win) || !win.Visible)
				continue;
			int idx = win.GetIndex();
			if (idx > topIndex)
			{
				topIndex = idx;
				topWin = win;
			}
		}
		return topWin;
	}

	private void MinimizeGalaxyHud()
	{
		if (_sidebar != null && _galaxyPanel != null)
		{
			_sidebar.MinimizePanel(
				GalaxyHudSidebarId,
				_snapshot.Name,
				_galaxyPanel,
				category: SidebarWindowCategory.Galaxy,
				onGoTo: ResetCameraToGalaxyOverview
			);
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
			_sidebar?.RegisterWindow(SearchPanelSidebarId, "Star Search", _starSearchPanel, category: SidebarWindowCategory.Tools);
			_starSearchPanel.FocusWindow();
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
			_sidebar.MinimizePanel(SearchPanelSidebarId, "Star Search", _starSearchPanel, category: SidebarWindowCategory.Tools);
		}
	}

	private void CloseSearchPanel()
	{
		_sidebar?.UnregisterWindow(SearchPanelSidebarId);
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
			if (posDelta.LengthSquared() < 1e-8f * WorldScale * WorldScale)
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
			if (Mathf.Abs(diff) <= MathF.Max(_targetDistance * 1e-4f, 1e-6f * WorldScale))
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

		// Camera-relative exploration inside the galaxy (suppressed while typing in search bar)
		Vector3 move = Vector3.Zero;
		if (!IsTextInputFocused())
		{
			Vector3 fwd = -_camera.GlobalTransform.Basis.Z.Normalized();
			Vector3 right = _camera.GlobalTransform.Basis.X.Normalized();
			move = Keybinds.GetMovementVector(fwd, right, Vector3.Up);
		}

		if (move.LengthSquared() > 0.001f)
		{
			_isMovingToTarget = false;
			_isZoomingToTarget = false;
			float focusDist = _cameraPos.DistanceTo(_pivot);
			float speedScale = Math.Clamp(focusDist * 0.35f, MinMoveSpeedScale, MaxMoveSpeedScale);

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

		float instantDisplaySpeed = dt > 1e-5f ? (_cameraPos - _prevCameraPos).Length() / dt : 0.0f;
		float speedSmoothAlpha = 1.0f - MathF.Exp(-12.0f * dt);
		_smoothedActualSpeedDisplay = Mathf.Lerp(_smoothedActualSpeedDisplay, instantDisplaySpeed, speedSmoothAlpha);
		_prevCameraPos = _cameraPos;

		if (_sidebar != null && IsInstanceValid(_sidebar))
		{
			float focusDistNow = _cameraPos.DistanceTo(_pivot);
			float cruiseScale = Math.Clamp(focusDistNow * 0.35f, MinMoveSpeedScale, MaxMoveSpeedScale);
			float displaySpeed = MathF.Max(_smoothedActualSpeedDisplay, MoveSpeed * cruiseScale);
			double mpcPerSec = AstronomicalUnits.KpcToMpc(displaySpeed / MathF.Max(_kpcToDisplay, 1e-6f));
			float normLevel = (float)Math.Clamp((Math.Log10(Math.Max(mpcPerSec, 1e-8)) + 7.0) / 6.0, 0.05, 1.0);
			_sidebar.UpdateCameraSpeed(AstronomicalUnits.FormatSpeedParsecScale(mpcPerSec, 2), normLevel);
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

			if (_volumeMaterial != null)
			{
				float starR = MathF.Max(_starManager.CurrentRenderRadiusDisplay, 0.0005f * WorldScale);
				float voxelSizeDisplay = VolumeBoxDisplaySize / MathF.Max(_activeResolution, 128);
				float nearInner = MathF.Max(starR * 1.4f, voxelSizeDisplay * 2.5f);
				float nearOuter = MathF.Max(starR * 3.5f, voxelSizeDisplay * 7.5f);
				_volumeMaterial.SetShaderParameter("near_fade_inner", nearInner);
				_volumeMaterial.SetShaderParameter("near_fade_outer", nearOuter);
				_volumeMaterial.SetShaderParameter("near_fade_min", Mathf.Lerp(1.0f, VolumeNearFadeMin, _starVolumeFadeWeight));
				_volumeMaterial.SetShaderParameter("interior_emission_scale", Mathf.Lerp(1.0f, InteriorEmissionScale, _starVolumeFadeWeight));
				_volumeMaterial.SetShaderParameter("interior_density_scale", Mathf.Lerp(1.0f, InteriorDensityScale, _starVolumeFadeWeight));
				_volumeMaterial.SetShaderParameter("halo_knee", Mathf.Lerp(ExteriorHaloKnee, InteriorHaloKnee, _starVolumeFadeWeight));
				_volumeMaterial.SetShaderParameter("halo_floor", Mathf.Lerp(ExteriorHaloFloor, InteriorHaloFloor, _starVolumeFadeWeight));
			}
			if (_environment != null)
			{
				_environment.GlowIntensity = Mathf.Lerp(ExteriorGlowIntensity, InteriorGlowIntensity, _starVolumeFadeWeight);
				_environment.GlowHdrThreshold = Mathf.Lerp(ExteriorGlowHdrThreshold, InteriorGlowHdrThreshold, _starVolumeFadeWeight);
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
		_kpcToDisplay = MathF.Max(kpcToDisplay, 1e-6f);
		Vector3 displaySize = data.PhysicalSizeKpc * kpcToDisplay;
		_volumeBoundingRadius = 0.5f * displaySize.Length();

		float voxelSharpness = data.Resolution >= 512 ? 0.85f : (data.Resolution >= 256 ? 0.58f : 0.0f);
		float edgeFade = data.Resolution >= 512 ? 0.014f : (data.Resolution >= 256 ? 0.025f : 0.05f);

		if (_volumeMaterial != null)
		{
			_volumeMaterial.SetShaderParameter("density_volume", _volumeTexture);
			_volumeMaterial.SetShaderParameter("volume_resolution", (float)data.Resolution);
			_volumeMaterial.SetShaderParameter("voxel_sharpness", voxelSharpness);
			_volumeMaterial.SetShaderParameter("edge_fade", edgeFade);
			_volumeMaterial.SetShaderParameter("box_size_ref", displaySize / WorldScale);
			_volumeMaterial.SetShaderParameter("world_scale", WorldScale);
		}
		if (_galaxyRoot != null && IsInstanceValid(_galaxyRoot))
		{
			_galaxyRoot.Basis = data.Orientation;
		}
		if (_volumeMesh != null && IsInstanceValid(_volumeMesh))
		{
			_volumeMesh.Scale = displaySize;
			_volumeMesh.Visible = true;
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
			$"[GalaxyView] Applied {data.Resolution}^3 Volume ({backend}) for " +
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

			if (Keybinds.Matches(keyEvent, KeyAction.OpenSearch))
			{
				OpenStarSearchPanel(focusInput: true);
				GetViewport()?.SetInputAsHandled();
				return;
			}
			if (Keybinds.Matches(keyEvent, KeyAction.ToggleUi))
			{
				if (_sidebar != null)
				{
					if (_sidebar.HasMinimizedPanels)
					{
						_sidebar.RestoreAll();
					}
					else if (_sidebar.HasVisiblePanels)
					{
						_sidebar.MinimizeAll();
					}
				}
				GetViewport()?.SetInputAsHandled();
				return;
			}
			if (Keybinds.Matches(keyEvent, KeyAction.CloseOrBack))
			{
				GetViewport()?.SetInputAsHandled();
				ObjectInspectionWindow? topWin = GetFrontmostVisibleObjectWindow();
				if (topWin != null)
				{
					OnObjectWindowCloseRequested(topWin);
				}
				else
				{
					ReturnToClusterMap();
				}
				return;
			}
			if (Keybinds.Matches(keyEvent, KeyAction.StepBack))
			{
				GetViewport()?.SetInputAsHandled();
				ReturnToClusterMap();
				return;
			}
			if (Keybinds.Matches(keyEvent, KeyAction.ResetCamera))
			{
				ResetCameraToGalaxyOverview();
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
							: Math.Clamp(curDist, MinDistance, 6.0f * WorldScale));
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
			if (len >= 1e-6f * WorldScale)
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
		_camera.Near = Math.Clamp(nearRef * 0.01f, 0.000005f * WorldScale, 0.05f * WorldScale);
	}

	public void ReturnToClusterMap()
	{
		if (_isTransitioningScene)
			return;

		_isTransitioningScene = true;
		GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, UniverseMapState.ClusterScenePath);
	}
}
