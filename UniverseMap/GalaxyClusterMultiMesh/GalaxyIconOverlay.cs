using System;
using System.Collections.Generic;
using Godot;
using StellarEvolution.UI.Utils;

namespace StellarEvolution.UniverseMap.GalaxyClusterMultiMesh;

/// <summary>
/// Screen-space draw record for a single galaxy icon proxy rendered on top of the 3D scene.
/// </summary>
public readonly record struct GalaxyIconDrawItem(
    Galaxy Galaxy,
    Vector2 ViewportPosition,
    float CameraDistance,
    float IconSizePx,
    Color TintColor,
    int MorphologySlot,
    bool IsHovered,
    bool IsSelected
);

/// <summary>
/// Lightweight 2D overlay rendering crisp, age-colored morphology icon proxies on top of
/// the 3D spheres for member galaxies in clusters within &lt; 100 Mpc of the camera.
/// </summary>
public partial class GalaxyIconOverlay : Control
{
    private const int SlotSize = 64;
    private const int SlotCount = 5;
    private const float ReticleHoverRadiusRatio = 0.58f;
    private const float ReticleSelectedRadiusRatio = 0.62f;
    private const float ReticleHoverWidth = 1.25f;
    private const float ReticleSelectedWidth = 1.5f;
    private const float TagPaddingH = 7.0f;
    private const float TagPaddingV = 4.0f;
    private const float TagOffsetX = 10.0f;

    private static ImageTexture? _atlasTexture;

    private GalaxyDotFieldManager? _manager;
    private SubViewport? _subViewport;
    private SubViewportContainer? _subViewportContainer;
    private readonly List<GalaxyIconDrawItem> _drawItems = [];
    private bool _hadItemsLastFrame;

    public void Configure(
        GalaxyDotFieldManager manager,
        SubViewport? subViewport,
        SubViewportContainer? container)
    {
        _manager = manager;
        _subViewport = subViewport;
        _subViewportContainer = container;

        Name = "GalaxyIconOverlay";
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        SetAnchorsPreset(LayoutPreset.FullRect);

        EnsureAtlas();
    }

    public override void _Process(double delta)
    {
        if (_manager == null || !IsInstanceValid(_manager))
            return;

        bool hasItems = _manager.PopulatedClusterCount > 0;
        if (hasItems || _hadItemsLastFrame)
        {
            QueueRedraw();
            _hadItemsLastFrame = hasItems;
        }
    }

    public override void _Draw()
    {
        if (_manager == null || !IsInstanceValid(_manager))
            return;

        Camera3D? camera = _manager.GetActiveCamera();
        if (camera == null || !IsInstanceValid(camera))
            return;

        _manager.PopulateIconDrawList(camera, _drawItems);
        if (_drawItems.Count == 0)
            return;

        EnsureAtlas();
        if (_atlasTexture == null)
            return;

        // Sort farther-first so nearer galaxies draw on top, while hovered/selected always win
        _drawItems.Sort(CompareDrawOrder);

        Rect2 containerRect = ResolveContainerRect();
        Rect2 cullRect = containerRect.Grow(32.0f);

        Vector2 vpSize = _subViewport != null && IsInstanceValid(_subViewport)
            ? new Vector2(_subViewport.Size.X, _subViewport.Size.Y)
            : containerRect.Size;
        Vector2 scale = new(
            vpSize.X > 0.001f ? containerRect.Size.X / vpSize.X : 1.0f,
            vpSize.Y > 0.001f ? containerRect.Size.Y / vpSize.Y : 1.0f
        );

        int hoveredIdx = -1;
        Vector2 hoveredScreenPos = Vector2.Zero;
        float hoveredSize = 0.0f;

        for (int i = 0; i < _drawItems.Count; i++)
        {
            GalaxyIconDrawItem item = _drawItems[i];
            Vector2 screenPos = containerRect.Position + item.ViewportPosition * scale;
            if (!cullRect.HasPoint(screenPos))
                continue;

            float size = item.IconSizePx;
            Vector2 halfSize = new(size * 0.5f, size * 0.5f);
            Rect2 destRect = new(screenPos - halfSize, new Vector2(size, size));
            Rect2 srcRect = new(item.MorphologySlot * SlotSize, 0, SlotSize, SlotSize);

            DrawTextureRectRegion(_atlasTexture, destRect, srcRect, item.TintColor);

            if (item.IsSelected)
            {
                DrawArc(
                    screenPos,
                    size * ReticleSelectedRadiusRatio,
                    0.0f,
                    Mathf.Tau,
                    28,
                    ExponentialTheme.ReticleSelected,
                    ReticleSelectedWidth,
                    antialiased: true
                );
            }

            if (item.IsHovered)
            {
                DrawArc(
                    screenPos,
                    size * ReticleHoverRadiusRatio,
                    0.0f,
                    Mathf.Tau,
                    24,
                    ExponentialTheme.ReticleHover,
                    ReticleHoverWidth,
                    antialiased: true
                );

                hoveredIdx = i;
                hoveredScreenPos = screenPos;
                hoveredSize = size;
            }
        }

        if (hoveredIdx >= 0)
        {
            DrawHoverTag(_drawItems[hoveredIdx].Galaxy, hoveredScreenPos, hoveredSize, containerRect);
        }
    }

    private Rect2 ResolveContainerRect()
    {
        if (_subViewportContainer != null && IsInstanceValid(_subViewportContainer))
        {
            return _subViewportContainer.GetGlobalRect();
        }

        return GetViewportRect();
    }

    private void DrawHoverTag(Galaxy galaxy, Vector2 screenPos, float iconSize, Rect2 containerRect)
    {
        Font font = ExponentialTheme.RegularFont;
        int fontSize = ExponentialTheme.FontSizeCaption;
        string text = galaxy.Name;
        Vector2 textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1.0f, fontSize);

        float boxW = textSize.X + TagPaddingH * 2.0f;
        float boxH = textSize.Y + TagPaddingV * 2.0f;

        float x = screenPos.X + iconSize * ReticleHoverRadiusRatio + TagOffsetX;
        float y = screenPos.Y - boxH * 0.5f;

        if (x + boxW > containerRect.End.X - 6.0f)
        {
            x = screenPos.X - iconSize * ReticleHoverRadiusRatio - TagOffsetX - boxW;
        }
        x = Mathf.Clamp(x, containerRect.Position.X + 4.0f, Mathf.Max(containerRect.Position.X + 4.0f, containerRect.End.X - boxW - 4.0f));
        y = Mathf.Clamp(y, containerRect.Position.Y + 4.0f, Mathf.Max(containerRect.Position.Y + 4.0f, containerRect.End.Y - boxH - 4.0f));

        Rect2 tagRect = new(x, y, boxW, boxH);
        DrawRect(tagRect, ExponentialTheme.HoverTagBackground, filled: true);
        DrawRect(tagRect, ExponentialTheme.PanelBorder, filled: false, width: ExponentialTheme.BorderWidth);

        float baselineY = y + TagPaddingV + font.GetAscent(fontSize);
        DrawString(
            font,
            new Vector2(x + TagPaddingH, baselineY),
            text,
            HorizontalAlignment.Left,
            -1.0f,
            fontSize,
            ExponentialTheme.TextPrimary
        );
    }

    private static int CompareDrawOrder(GalaxyIconDrawItem a, GalaxyIconDrawItem b)
    {
        int aPriority = a.IsSelected ? 2 : (a.IsHovered ? 1 : 0);
        int bPriority = b.IsSelected ? 2 : (b.IsHovered ? 1 : 0);
        if (aPriority != bPriority)
            return aPriority.CompareTo(bPriority);

        return b.CameraDistance.CompareTo(a.CameraDistance);
    }

    private static void EnsureAtlas()
    {
        if (_atlasTexture != null)
            return;

        Image img = Image.CreateEmpty(SlotSize * SlotCount, SlotSize, useMipmaps: false, Image.Format.Rgba8);
        img.Fill(new Color(1.0f, 1.0f, 1.0f, 0.0f));

        for (int slot = 0; slot < SlotCount; slot++)
        {
            int xOffset = slot * SlotSize;
            for (int py = 0; py < SlotSize; py++)
            {
                for (int px = 0; px < SlotSize; px++)
                {
                    float u = ((px + 0.5f) / SlotSize) * 2.0f - 1.0f;
                    float v = ((py + 0.5f) / SlotSize) * 2.0f - 1.0f;

                    float alpha = slot switch
                    {
                        0 => SampleBcgIcon(u, v),
                        1 => SampleEllipticalIcon(u, v),
                        2 => SampleLenticularIcon(u, v),
                        3 => SampleSpiralIcon(u, v),
                        _ => SampleIrregularIcon(u, v)
                    };

                    if (alpha > 0.004f)
                    {
                        img.SetPixel(xOffset + px, py, new Color(1.0f, 1.0f, 1.0f, Mathf.Clamp(alpha, 0.0f, 1.0f)));
                    }
                }
            }
        }

        _atlasTexture = ImageTexture.CreateFromImage(img);
    }

    // Slot 0: BCG (cD) — bright core + concentric halo ring + subtle 4-point diffraction crosshairs
    private static float SampleBcgIcon(float u, float v)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        if (r > 0.96f)
            return 0.0f;

        float core = SmoothStep(0.30f, 0.05f, r);
        float halo = Mathf.Exp(-r * r * 6.5f) * 0.42f;
        float ring = SmoothStep(0.065f, 0.015f, Mathf.Abs(r - 0.62f)) * 0.85f;

        float axisFade = SmoothStep(0.92f, 0.34f, r) * SmoothStep(0.18f, 0.32f, r);
        float crossH = SmoothStep(0.048f, 0.012f, Mathf.Abs(v)) * axisFade;
        float crossV = SmoothStep(0.048f, 0.012f, Mathf.Abs(u)) * axisFade;
        float cross = Mathf.Max(crossH, crossV) * 0.72f;

        return Mathf.Clamp(core + halo + ring + cross, 0.0f, 1.0f);
    }

    // Slot 1: Elliptical (E) — bright elliptical core + soft halo + subtle crisp outer ring
    private static float SampleEllipticalIcon(float u, float v)
    {
        float rx = u * 0.92f;
        float ry = v * 1.18f;
        float re = Mathf.Sqrt(rx * rx + ry * ry);
        float r = Mathf.Sqrt(u * u + v * v);
        if (r > 0.95f)
            return 0.0f;

        float core = SmoothStep(0.36f, 0.08f, re);
        float halo = Mathf.Exp(-re * re * 5.2f) * 0.48f;
        float ring = SmoothStep(0.055f, 0.012f, Mathf.Abs(re - 0.66f)) * 0.65f;

        return Mathf.Clamp(core + halo + ring, 0.0f, 1.0f);
    }

    // Slot 2: Lenticular (S0) — bright bulge + crisp angled equatorial disk bar (-22°)
    private static float SampleLenticularIcon(float u, float v)
    {
        const float cosA = 0.92718385f; // cos(-22 deg)
        const float sinA = -0.37460659f; // sin(-22 deg)
        float ru = u * cosA - v * sinA;
        float rv = u * sinA + v * cosA;

        float r = Mathf.Sqrt(u * u + v * v);
        if (r > 0.95f)
            return 0.0f;

        float core = SmoothStep(0.28f, 0.06f, r);
        float halo = Mathf.Exp(-r * r * 7.5f) * 0.35f;

        float diskX = ru / 0.80f;
        float diskY = rv / 0.14f;
        float diskR = Mathf.Sqrt(diskX * diskX + diskY * diskY);
        float disk = SmoothStep(1.05f, 0.55f, diskR) * 0.92f;

        float lineEdge = SmoothStep(0.045f, 0.010f, Mathf.Abs(rv)) * SmoothStep(0.88f, 0.60f, Mathf.Abs(ru)) * 0.65f;

        return Mathf.Clamp(core + halo + disk + lineEdge, 0.0f, 1.0f);
    }

    // Slot 3: Spiral (S) — bright core + two symmetric logarithmic spiral arms
    private static float SampleSpiralIcon(float u, float v)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        if (r > 0.95f)
            return 0.0f;

        float core = SmoothStep(0.24f, 0.04f, r);
        float halo = Mathf.Exp(-r * r * 8.5f) * 0.30f;

        float theta = Mathf.Atan2(v, u);
        float armAlpha = 0.0f;

        if (r > 0.10f && r < 0.86f)
        {
            float targetAngle = 3.1f * Mathf.Log(r / 0.13f);
            float d1 = Mathf.Abs(WrapAngle(theta - targetAngle));
            float d2 = Mathf.Abs(WrapAngle(theta - (targetAngle + Mathf.Pi)));
            float arcDist = Mathf.Min(d1, d2) * r;

            float width = Mathf.Lerp(0.085f, 0.055f, r / 0.86f);
            float radialMask = SmoothStep(0.10f, 0.22f, r) * SmoothStep(0.88f, 0.62f, r);
            armAlpha = SmoothStep(width, width * 0.25f, arcDist) * radialMask * 0.92f;
        }

        return Mathf.Clamp(core + halo + armAlpha, 0.0f, 1.0f);
    }

    // Slot 4: Irregular (Irr) — three offset luminous knots + delicate diamond outline
    private static float SampleIrregularIcon(float u, float v)
    {
        float d1 = Mathf.Sqrt((u + 0.18f) * (u + 0.18f) + (v - 0.10f) * (v - 0.10f));
        float d2 = Mathf.Sqrt((u - 0.20f) * (u - 0.20f) + (v + 0.06f) * (v + 0.06f));
        float d3 = Mathf.Sqrt((u + 0.02f) * (u + 0.02f) + (v + 0.24f) * (v + 0.24f));

        float knot1 = SmoothStep(0.24f, 0.04f, d1) * 0.95f;
        float knot2 = SmoothStep(0.20f, 0.03f, d2) * 0.85f;
        float knot3 = SmoothStep(0.17f, 0.03f, d3) * 0.78f;

        float diamond = Mathf.Abs(u) + Mathf.Abs(v);
        float outline = SmoothStep(0.055f, 0.014f, Mathf.Abs(diamond - 0.74f)) * 0.68f;

        return Mathf.Clamp(Mathf.Max(Mathf.Max(knot1, knot2), knot3) + outline, 0.0f, 1.0f);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        if (Mathf.Abs(edge1 - edge0) < 1e-6f)
            return x >= edge1 ? 1.0f : 0.0f;

        float t = Mathf.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }

    private static float WrapAngle(float angle)
    {
        while (angle > Mathf.Pi) angle -= Mathf.Tau;
        while (angle < -Mathf.Pi) angle += Mathf.Tau;
        return angle;
    }
}
