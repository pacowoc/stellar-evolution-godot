using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.GalaxyView;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Docked top-center Exponential Idle-styled search &amp; condition filter bar for live
/// streamed active stars inside <see cref="GalaxyViewController"/>. Supports scientific
/// condition expressions, quick spectral/state/sort controls, click-to-fly results, and
/// live 3D dimming of non-matching stars.
/// </summary>
public partial class StarSearchPanel : FloatingWindowPanel
{
    private const int MaxDisplayedResults = 60;

    private static readonly string[] SpectralBuckets =
    [
        "All", "O", "B", "A", "F", "G", "K", "M", "WD", "NS", "BH", "BD"
    ];

    private static readonly (string Label, StellarEvolutionState? State)[] StateItems =
    [
        ("Any State", null),
        ("Protostar", StellarEvolutionState.Protostar),
        ("Brown Dwarf", StellarEvolutionState.BrownDwarf),
        ("Main Sequence", StellarEvolutionState.MainSequence),
        ("Subgiant", StellarEvolutionState.Subgiant),
        ("Red Giant", StellarEvolutionState.RedGiant),
        ("Core He-Burn", StellarEvolutionState.CoreHeliumBurning),
        ("AGB", StellarEvolutionState.AsymptoticGiant),
        ("Supergiant", StellarEvolutionState.Supergiant),
        ("White Dwarf", StellarEvolutionState.WhiteDwarf),
        ("Neutron Star", StellarEvolutionState.NeutronStar),
        ("Black Hole", StellarEvolutionState.BlackHole)
    ];

    private static readonly (string Label, StarSortMode Mode)[] SortItems =
    [
        ("Distance", StarSortMode.Distance),
        ("Brightness (M_V)", StarSortMode.Brightness),
        ("Mass", StarSortMode.Mass),
        ("Temp (T_eff)", StarSortMode.Temperature),
        ("Luminosity", StarSortMode.Luminosity),
        ("Age", StarSortMode.Age)
    ];

    public event Action<StarStats, Vector3>? StarChosen;
    public event Action<StarSearchQuery, bool>? FilterChanged;
    public event Action? MinimizeRequested;
    public event Action? CloseRequested;

    private LineEdit _queryInput = null!;
    private Button _filtersToggleBtn = null!;
    private Button _isolateBtn = null!;
    private Button _hzChipBtn = null!;
    private Button _listToggleBtn = null!;
    private VBoxContainer _filterDrawer = null!;
    private OptionButton _stateOption = null!;
    private OptionButton _sortOption = null!;
    private Label _statusLabel = null!;
    private ScrollContainer _resultsScroll = null!;
    private VBoxContainer _resultsBox = null!;
    private readonly List<(string? Bucket, Button Button)> _spectralButtons = [];

    private readonly List<ActiveStarEntry> _allScratch = [];
    private readonly List<ActiveStarEntry> _matchesScratch = [];

    private string? _selectedSpectralBucket;
    private StellarEvolutionState? _selectedState;
    private StarSortMode _sortMode = StarSortMode.Distance;
    private bool _hzOnly;
    private bool _isolateIn3D;
    private bool _resultsExpanded = true;
    private StarSearchQuery _currentQuery;
    private int _lastVersion = -1;
    private bool _queryDirty = true;

    public bool HasInputFocus => _queryInput != null && _queryInput.HasFocus();
    public bool IsolateIn3D => _isolateIn3D;
    public StarSearchQuery CurrentQuery => _currentQuery;

    public StarSearchPanel()
    {
        _currentQuery = StarSearchFilter.Parse("", null, null, false, StarSortMode.Distance);
        MinWindowSize = new Vector2(264.0f, 170.0f);
        BuildUi();
    }

    public override void _Ready()
    {
        base._Ready();
        ConfigureInitialPlacement(DockPreset.TopCenter, ExponentialTheme.SearchPanelWidth, height: 290.0f);
    }

    private void BuildUi()
    {
        var root = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        root.AddThemeConstantOverride("separation", 6);
        AddChild(root);

        // 0. Draggable OS-style window header
        var headerRow = new HBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        headerRow.AddThemeConstantOverride("separation", 4);
        RegisterDragHandle(headerRow);
        root.AddChild(headerRow);

        Label headerLabel = ExponentialTheme.CreateLabel(
            "STAR SEARCH",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted
        );
        headerLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        headerLabel.VerticalAlignment = VerticalAlignment.Center;
        headerLabel.MouseFilter = MouseFilterEnum.Ignore;
        headerRow.AddChild(headerLabel);

        headerRow.AddChild(ExponentialTheme.CreateMinimizeButton(() => MinimizeRequested?.Invoke()));
        headerRow.AddChild(ExponentialTheme.CreateCloseButton(() => CloseRequested?.Invoke()));

        root.AddChild(ExponentialTheme.CreateHairlineSeparator());

        // 1. Top search bar row
        var topRow = new HBoxContainer();
        topRow.AddThemeConstantOverride("separation", 5);
        root.AddChild(topRow);

        _queryInput = ExponentialTheme.CreateLineEdit("Filter stars: m>2, t>6000, mv<0, d<5, wd, bh, hz...");
        _queryInput.TextChanged += OnQueryTextChanged;
        _queryInput.TextSubmitted += OnQuerySubmitted;
        _queryInput.GuiInput += OnQueryGuiInput;
        topRow.AddChild(_queryInput);

        _filtersToggleBtn = ExponentialTheme.CreateFilterChipButton("Filters", ToggleFilterDrawer);
        _filtersToggleBtn.TooltipText = "Show/hide spectral, state, and sort controls";
        topRow.AddChild(_filtersToggleBtn);

        _isolateBtn = ExponentialTheme.CreateFilterChipButton("3D", ToggleIsolate3D);
        _isolateBtn.TooltipText = "Dim non-matching stars in 3D view";
        topRow.AddChild(_isolateBtn);

        Button clearBtn = ExponentialTheme.CreateFilterChipButton("Clear", ClearFilters);
        clearBtn.TooltipText = "Clear search query and filters";
        topRow.AddChild(clearBtn);

        // 2. Collapsible structured filter drawer
        _filterDrawer = new VBoxContainer { Visible = false };
        _filterDrawer.AddThemeConstantOverride("separation", 6);
        root.AddChild(_filterDrawer);

        _filterDrawer.AddChild(ExponentialTheme.CreateHairlineSeparator());

        var chipFlow = new HFlowContainer();
        chipFlow.AddThemeConstantOverride("h_separation", 4);
        chipFlow.AddThemeConstantOverride("v_separation", 4);
        _filterDrawer.AddChild(chipFlow);

        for (int i = 0; i < SpectralBuckets.Length; i++)
        {
            string label = SpectralBuckets[i];
            string? bucket = label == "All" ? null : label;
            Button chip = ExponentialTheme.CreateFilterChipButton(label, () => SetSpectralBucket(bucket));
            _spectralButtons.Add((bucket, chip));
            chipFlow.AddChild(chip);
        }
        RefreshSpectralChipStyles();

        var controlRow = new HBoxContainer();
        controlRow.AddThemeConstantOverride("separation", 6);
        _filterDrawer.AddChild(controlRow);

        _stateOption = ExponentialTheme.CreateOptionButton();
        _stateOption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        for (int i = 0; i < StateItems.Length; i++)
        {
            _stateOption.AddItem(StateItems[i].Label, i);
        }
        _stateOption.ItemSelected += OnStateSelected;
        controlRow.AddChild(_stateOption);

        _sortOption = ExponentialTheme.CreateOptionButton();
        _sortOption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        for (int i = 0; i < SortItems.Length; i++)
        {
            _sortOption.AddItem($"Sort: {SortItems[i].Label}", i);
        }
        _sortOption.ItemSelected += OnSortSelected;
        controlRow.AddChild(_sortOption);

        _hzChipBtn = ExponentialTheme.CreateFilterChipButton("HZ", ToggleHzOnly);
        _hzChipBtn.TooltipText = "Only stars with a conservative habitable zone";
        controlRow.AddChild(_hzChipBtn);

        _filterDrawer.AddChild(ExponentialTheme.CreateLabel(
            "Syntax: m, t, l, r, mv, age, feh, d, spin, spec:, state:, name:, hz, a..b",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextFooter
        ));

        // 3. Status row
        var statusRow = new HBoxContainer();
        statusRow.AddThemeConstantOverride("separation", 6);
        root.AddChild(statusRow);

        _statusLabel = ExponentialTheme.CreateLabel(
            "Fly inside galaxy to stream stars",
            ExponentialTheme.FontSizeCaption,
            ExponentialTheme.TextMuted
        );
        _statusLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        statusRow.AddChild(_statusLabel);

        _listToggleBtn = ExponentialTheme.CreateFilterChipButton("List \u25be", ToggleResultsList);
        _listToggleBtn.TooltipText = "Collapse or expand matching star list";
        statusRow.AddChild(_listToggleBtn);

        // 4. Matching star results scroll container
        _resultsScroll = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            CustomMinimumSize = new Vector2(0.0f, 40.0f)
        };
        ExponentialTheme.ApplyScrollbarTheme(_resultsScroll);
        root.AddChild(_resultsScroll);

        _resultsBox = new VBoxContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _resultsBox.AddThemeConstantOverride("separation", 2);
        _resultsScroll.AddChild(_resultsBox);
    }

    public void FocusInput()
    {
        if (_queryInput == null)
            return;
        _queryInput.GrabFocus();
        _queryInput.SelectAll();
    }

    public void ClearFilters()
    {
        _selectedSpectralBucket = null;
        _selectedState = null;
        _hzOnly = false;
        if (_stateOption != null) _stateOption.Select(0);
        RefreshSpectralChipStyles();
        if (_hzChipBtn != null) ExponentialTheme.ApplyFilterChipStyle(_hzChipBtn, false);
        if (_queryInput != null) _queryInput.Text = string.Empty;
        RebuildQueryAndNotify();
    }

    public void SyncWithStarManager(GalaxyStarChunkManager starManager, Camera3D camera, bool force = false)
    {
        if (!Visible && !_isolateIn3D)
            return;

        bool versionChanged = starManager.ActiveStarsVersion != _lastVersion;
        if (!force && !versionChanged && !_queryDirty)
            return;

        _lastVersion = starManager.ActiveStarsVersion;
        _queryDirty = false;

        if (!starManager.IsActive || starManager.ActiveStarCount == 0)
        {
            _matchesScratch.Clear();
            if (Visible)
            {
                _statusLabel.Text = "Fly inside galaxy to stream stars";
                ClearResultRows();
            }
            return;
        }

        if (!Visible)
            return;

        starManager.CollectActiveStars(camera, _allScratch);
        _matchesScratch.Clear();

        for (int i = 0; i < _allScratch.Count; i++)
        {
            ActiveStarEntry entry = _allScratch[i];
            if (StarSearchFilter.Matches(entry.Star, entry.DistancePc, _currentQuery))
            {
                _matchesScratch.Add(entry);
            }
        }

        StarSortMode sortMode = _currentQuery.SortMode;
        _matchesScratch.Sort((a, b) => StarSearchFilter.CompareEntries(a, b, sortMode));

        string baseStatus = $"{_matchesScratch.Count:N0} / {_allScratch.Count:N0} active stars";
        if (_matchesScratch.Count > MaxDisplayedResults)
        {
            baseStatus += $"  (top {MaxDisplayedResults})";
        }
        if (_currentQuery.InvalidTokenCount > 0)
        {
            baseStatus += $"  \u00b7  {_currentQuery.InvalidTokenCount} incomplete token";
            if (_currentQuery.InvalidTokenCount > 1) baseStatus += "s";
        }
        _statusLabel.Text = baseStatus;

        if (_resultsExpanded)
        {
            RebuildResultRows();
        }
    }

    private void RebuildResultRows()
    {
        ClearResultRows();

        int shown = Math.Min(_matchesScratch.Count, MaxDisplayedResults);
        if (shown == 0)
        {
            _resultsBox.AddChild(ExponentialTheme.CreateLabel(
                "No active stars match the current conditions.",
                ExponentialTheme.FontSizeCaption,
                ExponentialTheme.TextFooter,
                alignment: HorizontalAlignment.Center
            ));
            return;
        }

        const float rowH = 22.0f;

        for (int i = 0; i < shown; i++)
        {
            ActiveStarEntry entry = _matchesScratch[i];
            StarStats st = entry.Star;
            Vector3 wp = entry.WorldPos;
            string name = CelestialNameGenerator.Generate(st.Seed);

            var rowBtn = new Button
            {
                CustomMinimumSize = new Vector2(0.0f, rowH),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                FocusMode = FocusModeEnum.None,
                MouseDefaultCursorShape = CursorShape.PointingHand
            };
            rowBtn.AddThemeStyleboxOverride("normal", ExponentialTheme.CreateFlatButtonStyleBox(ExponentialTheme.InsetBackground));
            rowBtn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            rowBtn.AddThemeStyleboxOverride("hover", ExponentialTheme.CreateFlatButtonStyleBox(ExponentialTheme.ButtonHoverBackground));
            rowBtn.AddThemeStyleboxOverride("pressed", ExponentialTheme.CreateFlatButtonStyleBox(ExponentialTheme.ButtonPressedBackground));
            rowBtn.Pressed += () => StarChosen?.Invoke(st, wp);

            var hbox = new HBoxContainer
            {
                MouseFilter = MouseFilterEnum.Ignore,
                AnchorLeft = 0.0f,
                AnchorRight = 1.0f,
                AnchorTop = 0.0f,
                AnchorBottom = 1.0f,
                OffsetLeft = 8.0f,
                OffsetRight = -8.0f,
                Alignment = BoxContainer.AlignmentMode.Center
            };
            hbox.AddThemeConstantOverride("separation", 8);
            rowBtn.AddChild(hbox);

            var swatch = new ColorRect
            {
                Color = st.Color,
                CustomMinimumSize = new Vector2(8.0f, 8.0f),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore
            };
            hbox.AddChild(swatch);

            Label nameLbl = ExponentialTheme.CreateLabel(name, ExponentialTheme.FontSizeBody, ExponentialTheme.TextPrimary);
            nameLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            nameLbl.ClipText = true;
            nameLbl.MouseFilter = MouseFilterEnum.Ignore;
            hbox.AddChild(nameLbl);

            Label specLbl = ExponentialTheme.CreateLabel(st.SpectralClass, ExponentialTheme.FontSizeCaption, ExponentialTheme.TextSecondary);
            specLbl.CustomMinimumSize = new Vector2(46.0f, 0.0f);
            specLbl.HorizontalAlignment = HorizontalAlignment.Right;
            specLbl.MouseFilter = MouseFilterEnum.Ignore;
            hbox.AddChild(specLbl);

            string metricText = st.State == StellarEvolutionState.BlackHole
                ? $"{st.CurrentMassSolar:F1} M\u2609  \u00b7  {entry.DistancePc:F2} pc"
                : (_sortMode == StarSortMode.Brightness
                    ? $"M_V {st.AbsoluteMagV:F1}  \u00b7  {entry.DistancePc:F2} pc"
                    : $"{st.CurrentMassSolar:F2} M\u2609  \u00b7  {st.EffectiveTempK:N0} K  \u00b7  {entry.DistancePc:F2} pc");
            Label metLbl = ExponentialTheme.CreateLabel(metricText, ExponentialTheme.FontSizeCaption, ExponentialTheme.TextMuted);
            metLbl.HorizontalAlignment = HorizontalAlignment.Right;
            metLbl.MouseFilter = MouseFilterEnum.Ignore;
            hbox.AddChild(metLbl);

            _resultsBox.AddChild(rowBtn);
        }
    }

    private void ClearResultRows()
    {
        if (_resultsBox == null)
            return;
        foreach (Node child in _resultsBox.GetChildren())
        {
            _resultsBox.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void OnQueryTextChanged(string _)
    {
        RebuildQueryAndNotify();
    }

    private void OnQuerySubmitted(string _)
    {
        if (_matchesScratch.Count > 0)
        {
            ActiveStarEntry first = _matchesScratch[0];
            StarChosen?.Invoke(first.Star, first.WorldPos);
        }
        _queryInput.ReleaseFocus();
    }

    private void OnQueryGuiInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            _queryInput.ReleaseFocus();
            GetViewport()?.SetInputAsHandled();
        }
    }

    private void ToggleFilterDrawer()
    {
        _filterDrawer.Visible = !_filterDrawer.Visible;
        ExponentialTheme.ApplyFilterChipStyle(_filtersToggleBtn, _filterDrawer.Visible);
    }

    private void ToggleIsolate3D()
    {
        _isolateIn3D = !_isolateIn3D;
        ExponentialTheme.ApplyFilterChipStyle(_isolateBtn, _isolateIn3D);
        FilterChanged?.Invoke(_currentQuery, _isolateIn3D);
        _queryDirty = true;
    }

    private void ToggleHzOnly()
    {
        _hzOnly = !_hzOnly;
        ExponentialTheme.ApplyFilterChipStyle(_hzChipBtn, _hzOnly);
        RebuildQueryAndNotify();
    }

    private void ToggleResultsList()
    {
        _resultsExpanded = !_resultsExpanded;
        _resultsScroll.Visible = _resultsExpanded;
        _listToggleBtn.Text = _resultsExpanded ? "List \u25be" : "List \u25b8";
        if (_resultsExpanded)
        {
            _queryDirty = true;
        }
    }

    private void SetSpectralBucket(string? bucket)
    {
        _selectedSpectralBucket = _selectedSpectralBucket == bucket ? null : bucket;
        RefreshSpectralChipStyles();
        RebuildQueryAndNotify();
    }

    private void RefreshSpectralChipStyles()
    {
        for (int i = 0; i < _spectralButtons.Count; i++)
        {
            (string? bucket, Button btn) = _spectralButtons[i];
            bool active = bucket == _selectedSpectralBucket;
            ExponentialTheme.ApplyFilterChipStyle(btn, active);
        }
    }

    private void OnStateSelected(long index)
    {
        int idx = Math.Clamp((int)index, 0, StateItems.Length - 1);
        _selectedState = StateItems[idx].State;
        RebuildQueryAndNotify();
    }

    private void OnSortSelected(long index)
    {
        int idx = Math.Clamp((int)index, 0, SortItems.Length - 1);
        _sortMode = SortItems[idx].Mode;
        RebuildQueryAndNotify();
    }

    private void RebuildQueryAndNotify()
    {
        _currentQuery = StarSearchFilter.Parse(
            _queryInput?.Text ?? string.Empty,
            _selectedSpectralBucket,
            _selectedState,
            _hzOnly,
            _sortMode
        );
        _queryDirty = true;
        FilterChanged?.Invoke(_currentQuery, _isolateIn3D);
    }
}
