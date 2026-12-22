using System;
using Godot;
using StellarEvolution.GalaxyView;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Centralized Exponential Idle-inspired visual theme tokens, LaTeX serif fonts,
/// StyleBox builders, and widget factory helpers for UI panels.
/// </summary>
public static class ExponentialTheme
{
    // ------------------------------------------------------------
    // Color palette
    // ------------------------------------------------------------

    public static readonly Color PanelBackground = new(0.055f, 0.059f, 0.075f, 0.94f);
    public static readonly Color PanelBorder = new(0.32f, 0.35f, 0.42f, 0.90f);
    public static readonly Color PanelBorderActive = new(0.46f, 0.52f, 0.64f, 0.96f);
    public static readonly Color PanelBorderResizeHighlight = new(0.54f, 0.72f, 0.98f, 0.85f);
    public static readonly Color PanelShadowActive = new(0.0f, 0.0f, 0.0f, 0.45f);
    public static readonly Color PanelShadowInactive = new(0.0f, 0.0f, 0.0f, 0.24f);
    public static readonly Color ResizeGripColor = new(0.40f, 0.44f, 0.54f, 0.60f);
    public static readonly Color ResizeGripHoverColor = new(0.68f, 0.78f, 0.96f, 0.92f);
    public static readonly Color ScrollbarTrack = new(0.03f, 0.035f, 0.045f, 0.45f);
    public static readonly Color ScrollbarGrabber = new(0.30f, 0.34f, 0.42f, 0.72f);
    public static readonly Color ScrollbarGrabberHover = new(0.44f, 0.50f, 0.62f, 0.88f);
    public static readonly Color ScrollbarGrabberPressed = new(0.54f, 0.72f, 0.98f, 0.95f);
    public static readonly Color InsetBackground = new(0.031f, 0.035f, 0.047f, 1.0f);
    public static readonly Color InsetBorder = new(0.20f, 0.22f, 0.28f, 1.0f);
    public static readonly Color Separator = new(0.20f, 0.22f, 0.28f, 0.85f);

    public static readonly Color TextPrimary = new(0.929f, 0.941f, 0.969f, 1.0f);
    public static readonly Color TextSecondary = new(0.68f, 0.72f, 0.80f, 1.0f);
    public static readonly Color TextMuted = new(0.522f, 0.561f, 0.651f, 1.0f);
    public static readonly Color TextFooter = new(0.388f, 0.412f, 0.478f, 1.0f);

    public static readonly Color ButtonHoverBackground = new(0.25f, 0.28f, 0.35f, 0.45f);
    public static readonly Color ButtonPressedBackground = new(0.35f, 0.38f, 0.46f, 0.60f);
    public static readonly Color FilterChipActiveBackground = new(0.24f, 0.34f, 0.50f, 0.72f);
    public static readonly Color FilterChipActiveBorder = new(0.54f, 0.72f, 0.98f, 0.95f);

    public static readonly Color ReticleHover = new(1.0f, 1.0f, 1.0f, 0.90f);
    public static readonly Color ReticleSelected = new(1.0f, 0.90f, 0.20f, 0.96f);
    public static readonly Color HoverTagBackground = new(0.055f, 0.059f, 0.075f, 0.88f);

    // Diagram & composition tokens
    public static readonly Color DiagramGrid = new(0.24f, 0.27f, 0.34f, 0.42f);
    public static readonly Color DiagramAxis = new(0.46f, 0.50f, 0.60f, 0.85f);
    public static readonly Color DiagramZams = new(0.62f, 0.78f, 1.00f, 0.65f);
    public static readonly Color DiagramTrack = new(1.00f, 0.88f, 0.48f, 0.92f);
    public static readonly Color DiagramFutureTrack = new(0.62f, 0.88f, 1.00f, 0.68f);
    public static readonly Color DiagramSnMarker = new(1.00f, 0.44f, 0.34f, 0.92f);
    public static readonly Color DiagramRegionFill = new(0.55f, 0.64f, 0.82f, 0.09f);
    public static readonly Color DiagramSunRef = new(1.00f, 0.92f, 0.58f, 0.65f);
    public static readonly Color DiagramHorizon = new(0.01f, 0.01f, 0.015f, 1.0f);
    public static readonly Color DiagramErgosphere = new(0.42f, 0.56f, 0.92f, 0.48f);
    public static readonly Color DiagramPhotonRing = new(1.00f, 0.92f, 0.72f, 0.92f);
    public static readonly Color DiagramIsco = new(0.98f, 0.56f, 0.22f, 0.86f);
    public static readonly Color DiagramShadow = new(0.70f, 0.74f, 0.84f, 0.55f);

    public static readonly Color CompHydrogen = new(0.36f, 0.64f, 0.98f, 1.0f);
    public static readonly Color CompHelium = new(0.98f, 0.76f, 0.30f, 1.0f);
    public static readonly Color CompCarbonOxygen = new(0.90f, 0.44f, 0.32f, 1.0f);
    public static readonly Color CompNeonMagnesium = new(0.64f, 0.48f, 0.94f, 1.0f);
    public static readonly Color CompMetals = new(0.36f, 0.82f, 0.70f, 1.0f);
    public static readonly Color CompNeutrons = new(0.54f, 0.82f, 1.00f, 1.0f);
    public static readonly Color CompCrust = new(0.72f, 0.76f, 0.84f, 1.0f);

    // Evolutionary stage colors for H-R diagram curves and lifetime timeline
    public static readonly Color StagePreMs = new(0.96f, 0.56f, 0.26f, 1.0f);
    public static readonly Color StageMainSequence = new(0.42f, 0.76f, 1.00f, 1.0f);
    public static readonly Color StageSubgiant = new(0.96f, 0.86f, 0.38f, 1.0f);
    public static readonly Color StageRedGiant = new(0.96f, 0.42f, 0.32f, 1.0f);
    public static readonly Color StageCoreHeBurning = new(0.34f, 0.88f, 0.66f, 1.0f);
    public static readonly Color StageAgb = new(0.84f, 0.44f, 0.92f, 1.0f);
    public static readonly Color StagePostAgb = new(0.32f, 0.90f, 0.96f, 1.0f);
    public static readonly Color StageWhiteDwarf = new(0.80f, 0.86f, 0.96f, 1.0f);
    public static readonly Color StageSupergiant = new(1.00f, 0.36f, 0.44f, 1.0f);
    public static readonly Color StageBrownDwarf = new(0.68f, 0.42f, 0.34f, 1.0f);

    public static Color GetCompositionColor(CompositionComponent component) => component switch
    {
        CompositionComponent.Hydrogen => CompHydrogen,
        CompositionComponent.Helium => CompHelium,
        CompositionComponent.CarbonOxygen => CompCarbonOxygen,
        CompositionComponent.NeonMagnesium => CompNeonMagnesium,
        CompositionComponent.Metals => CompMetals,
        CompositionComponent.Neutrons => CompNeutrons,
        CompositionComponent.IronCrust => CompCrust,
        _ => TextSecondary
    };

    public static Color GetStageColor(HrEvolutionStage stage) => stage switch
    {
        HrEvolutionStage.PreMs => StagePreMs,
        HrEvolutionStage.MainSequence => StageMainSequence,
        HrEvolutionStage.Subgiant => StageSubgiant,
        HrEvolutionStage.RedGiant => StageRedGiant,
        HrEvolutionStage.CoreHeBurning => StageCoreHeBurning,
        HrEvolutionStage.Agb => StageAgb,
        HrEvolutionStage.PostAgb => StagePostAgb,
        HrEvolutionStage.WhiteDwarf => StageWhiteDwarf,
        HrEvolutionStage.Supergiant => StageSupergiant,
        HrEvolutionStage.BrownDwarfCooling => StageBrownDwarf,
        _ => TextSecondary
    };

    // ------------------------------------------------------------
    // Typography sizes
    // ------------------------------------------------------------

    public const int FontSizeHero = 19;
    public const int FontSizeTitle = 17;
    public const int FontSizeCloseButton = 14;
    public const int FontSizeFormula = 11;
    public const int FontSizeBody = 11;
    public const int FontSizeCaption = 9;

    // ------------------------------------------------------------
    // Layout, borders & spacing metrics
    // ------------------------------------------------------------

    public const int BorderWidth = 1;
    public const int PanelCornerRadius = 3;
    public const int InsetCornerRadius = 2;
    public const int ButtonCornerRadius = 2;

    public const int PanelShadowSizeActive = 14;
    public const int PanelShadowSizeInactive = 7;
    public const float ResizeBorderThickness = 8.0f;
    public const float ResizeCornerSize = 14.0f;
    public const float WindowSnapThreshold = 10.0f;
    public const float WindowSnapGap = 8.0f;
    public const float MinPanelWidth = 230.0f;
    public const float MinPanelHeight = 170.0f;

    public const int PanelPaddingH = 14;
    public const int PanelPaddingV = 10;
    public const int InsetPaddingH = 10;
    public const int InsetPaddingTop = 7;
    public const int InsetPaddingBottom = 7;

    public const int SectionSeparation = 6;
    public const int HeaderSeparation = 6;
    public const int TitleSeparation = 2;
    public const int InsetSeparation = 3;
    public const int RowSeparation = 3;
    public const int KeyValueSeparation = 8;

    public const int CloseButtonSize = 22;

    public const int SidebarPaddingH = 6;
    public const int SidebarPaddingV = 6;
    public const int SidebarSeparation = 5;
    public const float SidebarMarginRight = 0.0f;
    public const float SidebarDefaultWidth = 148.0f;
    public const float SidebarMinWidth = 116.0f;
    public const float SidebarMaxWidth = 300.0f;
    public const float SidebarCollapsedWidth = 22.0f;
    public const float SidebarMinTabWidth = 112.0f;

    public const float DefaultPanelWidth = 312.0f;
    public const float StarPanelWidth = 420.0f;
    public const float SearchPanelWidth = 356.0f;
    public const float DefaultPanelMargin = 14.0f;
    public const float SettleOffsetY = 8.0f;

    // ------------------------------------------------------------
    // Animation timings
    // ------------------------------------------------------------

    public const double FadeInDuration = 0.15;
    public const double PulseDuration = 0.10;
    public const double FadeOutDuration = 0.10;
    public const float PulseStartAlpha = 0.72f;

    // ------------------------------------------------------------
    // Font configuration (Computer Modern / LaTeX serif)
    // ------------------------------------------------------------

    public static readonly string[] FontFamilies =
    [
        "CMU Serif",
        "Latin Modern Roman",
        "Computer Modern",
        "STIX Two Text",
        "STIX Two Math",
        "STIXGeneral",
        "Cambria",
        "Cambria Math",
        "Georgia",
        "Times New Roman"
    ];

    private static readonly string[] RegularFontPaths =
    [
        "res://assets/fonts/cmunrm.ttf",
        "res://assets/fonts/lmroman10-regular.otf"
    ];

    private static readonly string[] ItalicFontPaths =
    [
        "res://assets/fonts/cmunti.ttf",
        "res://assets/fonts/lmroman10-italic.otf"
    ];

    private static Font? _regularFont;
    private static Font? _italicFont;

    public static Font RegularFont =>
        _regularFont ??= TryLoadBundledFont(RegularFontPaths) ?? CreateSystemFont(italic: false);

    public static Font ItalicFont =>
        _italicFont ??= TryLoadBundledFont(ItalicFontPaths) ?? CreateSystemFont(italic: true);

    private static Font? TryLoadBundledFont(string[] paths)
    {
        foreach (string path in paths)
        {
            if (ResourceLoader.Exists(path))
            {
                Font? font = GD.Load<Font>(path);
                if (font != null)
                    return font;
            }
        }
        return null;
    }

    private static SystemFont CreateSystemFont(bool italic) => new()
    {
        FontNames = FontFamilies,
        FontWeight = 400,
        FontItalic = italic,
        AllowSystemFallback = true,
        Antialiasing = TextServer.FontAntialiasing.Gray,
        SubpixelPositioning = TextServer.SubpixelPositioning.Auto
    };

    // ------------------------------------------------------------
    // StyleBox builders
    // ------------------------------------------------------------

    public static StyleBoxFlat CreatePanelStyleBox(bool active = true) => new()
    {
        BgColor = PanelBackground,
        BorderColor = active ? PanelBorderActive : PanelBorder,
        BorderWidthLeft = BorderWidth,
        BorderWidthTop = BorderWidth,
        BorderWidthRight = BorderWidth,
        BorderWidthBottom = BorderWidth,
        CornerRadiusTopLeft = PanelCornerRadius,
        CornerRadiusTopRight = PanelCornerRadius,
        CornerRadiusBottomLeft = PanelCornerRadius,
        CornerRadiusBottomRight = PanelCornerRadius,
        ShadowSize = active ? PanelShadowSizeActive : PanelShadowSizeInactive,
        ShadowColor = active ? PanelShadowActive : PanelShadowInactive,
        ShadowOffset = new Vector2(0.0f, active ? 4.0f : 2.0f),
        ContentMarginLeft = PanelPaddingH,
        ContentMarginRight = PanelPaddingH,
        ContentMarginTop = PanelPaddingV,
        ContentMarginBottom = PanelPaddingV
    };

    public static StyleBoxFlat CreateInsetStyleBox() => new()
    {
        BgColor = InsetBackground,
        BorderColor = InsetBorder,
        BorderWidthLeft = BorderWidth,
        BorderWidthTop = BorderWidth,
        BorderWidthRight = BorderWidth,
        BorderWidthBottom = BorderWidth,
        CornerRadiusTopLeft = InsetCornerRadius,
        CornerRadiusTopRight = InsetCornerRadius,
        CornerRadiusBottomLeft = InsetCornerRadius,
        CornerRadiusBottomRight = InsetCornerRadius,
        ContentMarginLeft = InsetPaddingH,
        ContentMarginRight = InsetPaddingH,
        ContentMarginTop = InsetPaddingTop,
        ContentMarginBottom = InsetPaddingBottom
    };

    public static StyleBoxFlat CreateFlatButtonStyleBox(Color bgColor) => new()
    {
        BgColor = bgColor,
        CornerRadiusTopLeft = ButtonCornerRadius,
        CornerRadiusTopRight = ButtonCornerRadius,
        CornerRadiusBottomLeft = ButtonCornerRadius,
        CornerRadiusBottomRight = ButtonCornerRadius
    };

    public static StyleBoxFlat CreateSidebarStyleBox() => new()
    {
        BgColor = PanelBackground,
        BorderColor = PanelBorder,
        BorderWidthLeft = BorderWidth,
        BorderWidthTop = 0,
        BorderWidthRight = 0,
        BorderWidthBottom = 0,
        CornerRadiusTopLeft = 0,
        CornerRadiusTopRight = 0,
        CornerRadiusBottomLeft = 0,
        CornerRadiusBottomRight = 0,
        ShadowSize = 10,
        ShadowColor = PanelShadowInactive,
        ShadowOffset = new Vector2(-2.0f, 0.0f),
        ContentMarginLeft = SidebarPaddingH,
        ContentMarginRight = SidebarPaddingH,
        ContentMarginTop = SidebarPaddingV,
        ContentMarginBottom = SidebarPaddingV
    };

    private static StyleBoxFlat CreateScrollbarStyleBox(Color bgColor) => new()
    {
        BgColor = bgColor,
        CornerRadiusTopLeft = 3,
        CornerRadiusTopRight = 3,
        CornerRadiusBottomLeft = 3,
        CornerRadiusBottomRight = 3
    };

    public static void ApplyScrollbarTheme(ScrollContainer scroll)
    {
        StyleBoxFlat track = CreateScrollbarStyleBox(ScrollbarTrack);
        StyleBoxFlat grabber = CreateScrollbarStyleBox(ScrollbarGrabber);
        StyleBoxFlat grabberHover = CreateScrollbarStyleBox(ScrollbarGrabberHover);
        StyleBoxFlat grabberPressed = CreateScrollbarStyleBox(ScrollbarGrabberPressed);

        ScrollBar vBar = scroll.GetVScrollBar();
        if (vBar != null)
        {
            vBar.CustomMinimumSize = new Vector2(6.0f, 6.0f);
            vBar.AddThemeStyleboxOverride("scroll", track);
            vBar.AddThemeStyleboxOverride("grabber", grabber);
            vBar.AddThemeStyleboxOverride("grabber_highlight", grabberHover);
            vBar.AddThemeStyleboxOverride("grabber_pressed", grabberPressed);
        }

        ScrollBar hBar = scroll.GetHScrollBar();
        if (hBar != null)
        {
            hBar.CustomMinimumSize = new Vector2(6.0f, 6.0f);
            hBar.AddThemeStyleboxOverride("scroll", track);
            hBar.AddThemeStyleboxOverride("grabber", grabber);
            hBar.AddThemeStyleboxOverride("grabber_highlight", grabberHover);
            hBar.AddThemeStyleboxOverride("grabber_pressed", grabberPressed);
        }
    }

    public static StyleBoxFlat CreateSidebarTabStyleBox(Color bgColor, Color borderColor) => new()
    {
        BgColor = bgColor,
        BorderColor = borderColor,
        BorderWidthLeft = BorderWidth,
        BorderWidthTop = BorderWidth,
        BorderWidthRight = BorderWidth,
        BorderWidthBottom = BorderWidth,
        CornerRadiusTopLeft = ButtonCornerRadius,
        CornerRadiusTopRight = ButtonCornerRadius,
        CornerRadiusBottomLeft = ButtonCornerRadius,
        CornerRadiusBottomRight = ButtonCornerRadius,
        ContentMarginLeft = 8,
        ContentMarginRight = 8,
        ContentMarginTop = 4,
        ContentMarginBottom = 4
    };

    public static void ApplyPanelStyle(PanelContainer panel, bool active = true) =>
        panel.AddThemeStyleboxOverride("panel", CreatePanelStyleBox(active));

    public static void ApplyInsetStyle(PanelContainer inset) =>
        inset.AddThemeStyleboxOverride("panel", CreateInsetStyleBox());

    // ------------------------------------------------------------
    // Control factories
    // ------------------------------------------------------------

    public static Label CreateLabel(
        string text,
        int fontSize,
        Color color,
        bool italic = false,
        HorizontalAlignment alignment = HorizontalAlignment.Left)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = alignment
        };

        label.AddThemeFontOverride("font", italic ? ItalicFont : RegularFont);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    public static MathLabel CreateMathLabel(
        string text,
        int fontSize,
        Color color,
        bool italic = false,
        HorizontalAlignment alignment = HorizontalAlignment.Left) => new()
    {
        Text = text,
        LabelFont = italic ? ItalicFont : RegularFont,
        FontSize = fontSize,
        FontColor = color,
        HorizontalAlignment = alignment
    };

    public static MathLabel AddKeyValueRow(VBoxContainer parent, string keyText)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", KeyValueSeparation);
        parent.AddChild(row);

        var keyLabel = CreateMathLabel(keyText, FontSizeBody, TextMuted);
        keyLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(keyLabel);

        var valueLabel = CreateMathLabel("", FontSizeBody, TextPrimary, alignment: HorizontalAlignment.Right);
        row.AddChild(valueLabel);

        return valueLabel;
    }

    public static HSeparator CreateHairlineSeparator()
    {
        var sep = new HSeparator();
        sep.AddThemeStyleboxOverride("separator", new StyleBoxLine
        {
            Color = Separator,
            Thickness = BorderWidth,
            GrowBegin = 0,
            GrowEnd = 0
        });
        sep.AddThemeConstantOverride("separation", BorderWidth);
        return sep;
    }

    public static Button CreateHeaderIconButton(string glyph, Action onPressed, string tooltip = "")
    {
        var btn = new Button
        {
            Text = glyph,
            TooltipText = tooltip,
            CustomMinimumSize = new Vector2(CloseButtonSize, CloseButtonSize),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };

        var emptyStyle = new StyleBoxEmpty();
        btn.AddThemeFontOverride("font", RegularFont);
        btn.AddThemeStyleboxOverride("normal", emptyStyle);
        btn.AddThemeStyleboxOverride("focus", emptyStyle);
        btn.AddThemeStyleboxOverride("hover", CreateFlatButtonStyleBox(ButtonHoverBackground));
        btn.AddThemeStyleboxOverride("pressed", CreateFlatButtonStyleBox(ButtonPressedBackground));
        btn.AddThemeColorOverride("font_color", TextMuted);
        btn.AddThemeColorOverride("font_hover_color", TextPrimary);
        btn.AddThemeColorOverride("font_pressed_color", TextPrimary);
        btn.AddThemeFontSizeOverride("font_size", FontSizeCloseButton);
        btn.Pressed += onPressed;

        return btn;
    }

    public static Button CreateCloseButton(Action onPressed) =>
        CreateHeaderIconButton("\u00d7", onPressed, "Close");

    public static Button CreateMinimizeButton(Action onPressed) =>
        CreateHeaderIconButton("\u2212", onPressed, "Minimize to sidebar");

    public static Button CreateGoButton(Action onPressed, string tooltip = "Go to target", bool compact = false)
    {
        var btn = new Button
        {
            Text = "GO",
            TooltipText = tooltip,
            CustomMinimumSize = compact ? new Vector2(26.0f, 0.0f) : new Vector2(30.0f, CloseButtonSize),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };

        var normal = CreateSidebarTabStyleBox(InsetBackground, PanelBorder);
        normal.ContentMarginLeft = compact ? 6 : 7;
        normal.ContentMarginRight = compact ? 6 : 7;
        normal.ContentMarginTop = 2;
        normal.ContentMarginBottom = 2;

        var hover = CreateSidebarTabStyleBox(FilterChipActiveBackground, FilterChipActiveBorder);
        hover.ContentMarginLeft = compact ? 6 : 7;
        hover.ContentMarginRight = compact ? 6 : 7;
        hover.ContentMarginTop = 2;
        hover.ContentMarginBottom = 2;

        var pressed = CreateSidebarTabStyleBox(ButtonPressedBackground, FilterChipActiveBorder);
        pressed.ContentMarginLeft = compact ? 6 : 7;
        pressed.ContentMarginRight = compact ? 6 : 7;
        pressed.ContentMarginTop = 2;
        pressed.ContentMarginBottom = 2;

        btn.AddThemeFontOverride("font", RegularFont);
        btn.AddThemeFontSizeOverride("font_size", FontSizeCaption);
        btn.AddThemeColorOverride("font_color", TextSecondary);
        btn.AddThemeColorOverride("font_hover_color", TextPrimary);
        btn.AddThemeColorOverride("font_pressed_color", TextPrimary);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.Pressed += onPressed;

        return btn;
    }

    public static Button CreateSidebarTabButton(string text, Action onPressed, string tooltip = "Restore panel")
    {
        var btn = new Button
        {
            Text = text,
            TooltipText = tooltip,
            Alignment = HorizontalAlignment.Left,
            CustomMinimumSize = new Vector2(SidebarMinTabWidth, 0.0f),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };

        var emptyStyle = new StyleBoxEmpty();
        btn.AddThemeFontOverride("font", RegularFont);
        btn.AddThemeFontSizeOverride("font_size", FontSizeBody);
        btn.AddThemeColorOverride("font_color", TextPrimary);
        btn.AddThemeColorOverride("font_hover_color", TextPrimary);
        btn.AddThemeColorOverride("font_pressed_color", TextPrimary);
        btn.AddThemeStyleboxOverride("normal", CreateSidebarTabStyleBox(InsetBackground, InsetBorder));
        btn.AddThemeStyleboxOverride("focus", emptyStyle);
        btn.AddThemeStyleboxOverride("hover", CreateSidebarTabStyleBox(ButtonHoverBackground, PanelBorder));
        btn.AddThemeStyleboxOverride("pressed", CreateSidebarTabStyleBox(ButtonPressedBackground, PanelBorder));
        btn.Pressed += onPressed;

        return btn;
    }

    public static LineEdit CreateLineEdit(string placeholder)
    {
        var edit = new LineEdit
        {
            PlaceholderText = placeholder,
            ClearButtonEnabled = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0.0f, CloseButtonSize)
        };

        var normal = CreateSidebarTabStyleBox(InsetBackground, InsetBorder);
        normal.ContentMarginLeft = 8;
        normal.ContentMarginRight = 8;
        normal.ContentMarginTop = 4;
        normal.ContentMarginBottom = 4;

        var focus = CreateSidebarTabStyleBox(InsetBackground, PanelBorder);
        focus.ContentMarginLeft = 8;
        focus.ContentMarginRight = 8;
        focus.ContentMarginTop = 4;
        focus.ContentMarginBottom = 4;

        edit.AddThemeFontOverride("font", RegularFont);
        edit.AddThemeFontSizeOverride("font_size", FontSizeBody);
        edit.AddThemeColorOverride("font_color", TextPrimary);
        edit.AddThemeColorOverride("font_placeholder_color", TextMuted);
        edit.AddThemeColorOverride("caret_color", TextPrimary);
        edit.AddThemeColorOverride("selection_color", FilterChipActiveBackground);
        edit.AddThemeStyleboxOverride("normal", normal);
        edit.AddThemeStyleboxOverride("focus", focus);

        return edit;
    }

    public static OptionButton CreateOptionButton()
    {
        var opt = new OptionButton
        {
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };

        var normal = CreateSidebarTabStyleBox(InsetBackground, InsetBorder);
        normal.ContentMarginLeft = 7;
        normal.ContentMarginRight = 7;
        normal.ContentMarginTop = 3;
        normal.ContentMarginBottom = 3;

        var hover = CreateSidebarTabStyleBox(ButtonHoverBackground, PanelBorder);
        hover.ContentMarginLeft = 7;
        hover.ContentMarginRight = 7;
        hover.ContentMarginTop = 3;
        hover.ContentMarginBottom = 3;

        opt.AddThemeFontOverride("font", RegularFont);
        opt.AddThemeFontSizeOverride("font_size", FontSizeCaption);
        opt.AddThemeColorOverride("font_color", TextPrimary);
        opt.AddThemeColorOverride("font_hover_color", TextPrimary);
        opt.AddThemeColorOverride("font_pressed_color", TextPrimary);
        opt.AddThemeStyleboxOverride("normal", normal);
        opt.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        opt.AddThemeStyleboxOverride("hover", hover);
        opt.AddThemeStyleboxOverride("pressed", hover);

        return opt;
    }

    public static Button CreateFilterChipButton(string text, Action onPressed)
    {
        var btn = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            CustomMinimumSize = new Vector2(0.0f, 22.0f)
        };
        btn.AddThemeFontOverride("font", RegularFont);
        btn.AddThemeFontSizeOverride("font_size", FontSizeCaption);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        ApplyFilterChipStyle(btn, active: false);
        btn.Pressed += onPressed;
        return btn;
    }

    public static void ApplyFilterChipStyle(Button btn, bool active)
    {
        Color bg = active ? FilterChipActiveBackground : InsetBackground;
        Color border = active ? FilterChipActiveBorder : InsetBorder;
        Color hoverBg = active ? FilterChipActiveBackground : ButtonHoverBackground;
        Color fg = active ? TextPrimary : TextSecondary;

        var normal = CreateSidebarTabStyleBox(bg, border);
        normal.ContentMarginLeft = 7;
        normal.ContentMarginRight = 7;
        normal.ContentMarginTop = 2;
        normal.ContentMarginBottom = 2;

        var hover = CreateSidebarTabStyleBox(hoverBg, active ? FilterChipActiveBorder : PanelBorder);
        hover.ContentMarginLeft = 7;
        hover.ContentMarginRight = 7;
        hover.ContentMarginTop = 2;
        hover.ContentMarginBottom = 2;

        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", hover);
        btn.AddThemeStyleboxOverride("pressed", hover);
        btn.AddThemeColorOverride("font_color", fg);
        btn.AddThemeColorOverride("font_hover_color", TextPrimary);
        btn.AddThemeColorOverride("font_pressed_color", TextPrimary);
    }
}
