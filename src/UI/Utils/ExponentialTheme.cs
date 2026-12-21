using System;
using Godot;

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
    public static readonly Color InsetBackground = new(0.031f, 0.035f, 0.047f, 1.0f);
    public static readonly Color InsetBorder = new(0.20f, 0.22f, 0.28f, 1.0f);
    public static readonly Color Separator = new(0.20f, 0.22f, 0.28f, 0.85f);

    public static readonly Color TextPrimary = new(0.929f, 0.941f, 0.969f, 1.0f);
    public static readonly Color TextSecondary = new(0.68f, 0.72f, 0.80f, 1.0f);
    public static readonly Color TextMuted = new(0.522f, 0.561f, 0.651f, 1.0f);
    public static readonly Color TextFooter = new(0.388f, 0.412f, 0.478f, 1.0f);

    public static readonly Color ButtonHoverBackground = new(0.25f, 0.28f, 0.35f, 0.45f);
    public static readonly Color ButtonPressedBackground = new(0.35f, 0.38f, 0.46f, 0.60f);

    public static readonly Color ReticleHover = new(1.0f, 1.0f, 1.0f, 0.90f);
    public static readonly Color ReticleSelected = new(1.0f, 0.90f, 0.20f, 0.96f);
    public static readonly Color HoverTagBackground = new(0.055f, 0.059f, 0.075f, 0.88f);

    // ------------------------------------------------------------
    // Typography sizes
    // ------------------------------------------------------------

    public const int FontSizeHero = 24;
    public const int FontSizeTitle = 22;
    public const int FontSizeCloseButton = 16;
    public const int FontSizeFormula = 13;
    public const int FontSizeBody = 12;
    public const int FontSizeCaption = 10;

    // ------------------------------------------------------------
    // Layout, borders & spacing metrics
    // ------------------------------------------------------------

    public const int BorderWidth = 1;
    public const int PanelCornerRadius = 3;
    public const int InsetCornerRadius = 2;
    public const int ButtonCornerRadius = 2;

    public const int PanelPaddingH = 18;
    public const int PanelPaddingV = 12;
    public const int InsetPaddingH = 12;
    public const int InsetPaddingTop = 10;
    public const int InsetPaddingBottom = 9;

    public const int SectionSeparation = 8;
    public const int HeaderSeparation = 8;
    public const int TitleSeparation = 2;
    public const int InsetSeparation = 3;
    public const int RowSeparation = 4;
    public const int KeyValueSeparation = 10;

    public const int CloseButtonSize = 26;

    public const int SidebarPaddingH = 8;
    public const int SidebarPaddingV = 8;
    public const int SidebarSeparation = 6;
    public const float SidebarMarginRight = 10.0f;
    public const float SidebarMinTabWidth = 136.0f;

    public const float DefaultPanelWidth = 384.0f;
    public const float DefaultPanelMargin = 20.0f;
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

    public static StyleBoxFlat CreatePanelStyleBox() => new()
    {
        BgColor = PanelBackground,
        BorderColor = PanelBorder,
        BorderWidthLeft = BorderWidth,
        BorderWidthTop = BorderWidth,
        BorderWidthRight = BorderWidth,
        BorderWidthBottom = BorderWidth,
        CornerRadiusTopLeft = PanelCornerRadius,
        CornerRadiusTopRight = PanelCornerRadius,
        CornerRadiusBottomLeft = PanelCornerRadius,
        CornerRadiusBottomRight = PanelCornerRadius,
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
        BorderWidthTop = BorderWidth,
        BorderWidthRight = BorderWidth,
        BorderWidthBottom = BorderWidth,
        CornerRadiusTopLeft = PanelCornerRadius,
        CornerRadiusTopRight = PanelCornerRadius,
        CornerRadiusBottomLeft = PanelCornerRadius,
        CornerRadiusBottomRight = PanelCornerRadius,
        ContentMarginLeft = SidebarPaddingH,
        ContentMarginRight = SidebarPaddingH,
        ContentMarginTop = SidebarPaddingV,
        ContentMarginBottom = SidebarPaddingV
    };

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
        ContentMarginLeft = 10,
        ContentMarginRight = 10,
        ContentMarginTop = 6,
        ContentMarginBottom = 6
    };

    public static void ApplyPanelStyle(PanelContainer panel) =>
        panel.AddThemeStyleboxOverride("panel", CreatePanelStyleBox());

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
}
