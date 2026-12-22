using System;
using System.Collections.Generic;
using System.Text;
using Godot;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Lightweight LaTeX-style label rendering <c>_x</c>/<c>_{...}</c> subscripts and
/// <c>^x</c>/<c>^{...}</c> superscripts (with <c>\_</c> and <c>\^</c> escapes) at
/// scaled script size and exact typographic baseline offsets.
/// </summary>
public partial class MathLabel : Control
{
    private enum ScriptKind
    {
        Normal,
        Subscript,
        Superscript
    }

    private readonly struct TextRun(string text, ScriptKind kind, float width)
    {
        public readonly string Text = text;
        public readonly ScriptKind Kind = kind;
        public readonly float Width = width;
    }

    private const float ScriptSizeScale = 0.72f;
    private const int MinScriptFontSize = 7;
    private const float SuperscriptShiftFactor = 0.34f;
    private const float SubscriptShiftFactor = 0.24f;

    private string _text = "";
    private Font? _font;
    private int _fontSize = ExponentialTheme.FontSizeBody;
    private Color _fontColor = ExponentialTheme.TextPrimary;
    private HorizontalAlignment _horizontalAlignment = HorizontalAlignment.Left;
    private bool _clipWidth;

    private readonly List<TextRun> _runs = [];
    private float _cachedWidth;
    private float _cachedHeight;
    private float _cachedAscent;
    private float _cachedTopPad;
    private int _cachedScriptSize = MinScriptFontSize;
    private float _cachedSupShift;
    private float _cachedSubShift;

    public string Text
    {
        get => _text;
        set
        {
            string normalized = value ?? "";
            if (_text == normalized)
                return;
            _text = normalized;
            RebuildLayout();
        }
    }

    public Font? LabelFont
    {
        get => _font;
        set
        {
            if (_font == value)
                return;
            _font = value;
            RebuildLayout();
        }
    }

    public int FontSize
    {
        get => _fontSize;
        set
        {
            int safe = Math.Max(1, value);
            if (_fontSize == safe)
                return;
            _fontSize = safe;
            RebuildLayout();
        }
    }

    public Color FontColor
    {
        get => _fontColor;
        set
        {
            if (_fontColor == value)
                return;
            _fontColor = value;
            QueueRedraw();
        }
    }

    public HorizontalAlignment HorizontalAlignment
    {
        get => _horizontalAlignment;
        set
        {
            if (_horizontalAlignment == value)
                return;
            _horizontalAlignment = value;
            QueueRedraw();
        }
    }

    public bool ClipWidth
    {
        get => _clipWidth;
        set
        {
            if (_clipWidth == value)
                return;
            _clipWidth = value;
            ClipContents = value;
            UpdateMinimumSize();
            QueueRedraw();
        }
    }

    public MathLabel()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        RebuildLayout();
    }

    public override Vector2 _GetMinimumSize() =>
        new(_clipWidth ? 0.0f : MathF.Ceiling(_cachedWidth), _cachedHeight);

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_runs.Count == 0)
            return;

        Font font = _font ?? ExponentialTheme.RegularFont;
        Color drawColor = HasThemeColorOverride("font_color")
            ? GetThemeColor("font_color")
            : _fontColor;

        float x = _horizontalAlignment switch
        {
            HorizontalAlignment.Center => MathF.Floor((Size.X - _cachedWidth) * 0.5f),
            HorizontalAlignment.Right => MathF.Floor(Size.X - _cachedWidth),
            _ => 0.0f
        };
        if (_clipWidth && _cachedWidth > Size.X)
        {
            x = 0.0f;
        }

        float baselineY = MathF.Floor((Size.Y - _cachedHeight) * 0.5f + _cachedTopPad + _cachedAscent);

        for (int i = 0; i < _runs.Count; i++)
        {
            TextRun run = _runs[i];
            int sz = run.Kind == ScriptKind.Normal ? _fontSize : _cachedScriptSize;
            float y = run.Kind switch
            {
                ScriptKind.Subscript => baselineY + _cachedSubShift,
                ScriptKind.Superscript => baselineY - _cachedSupShift,
                _ => baselineY
            };

            DrawString(font, new Vector2(x, y), run.Text, HorizontalAlignment.Left, -1, sz, drawColor);
            x += run.Width;
        }
    }

    private void RebuildLayout()
    {
        RecalculateMetrics();
        UpdateMinimumSize();
        QueueRedraw();
    }

    private void RecalculateMetrics()
    {
        Font font = _font ?? ExponentialTheme.RegularFont;
        _cachedScriptSize = Math.Max(MinScriptFontSize, (int)MathF.Round(_fontSize * ScriptSizeScale));
        _cachedSupShift = MathF.Round(_fontSize * SuperscriptShiftFactor);
        _cachedSubShift = MathF.Round(_fontSize * SubscriptShiftFactor);

        _cachedAscent = font.GetAscent(_fontSize);
        float descent = font.GetDescent(_fontSize);
        float scriptAscent = font.GetAscent(_cachedScriptSize);
        float scriptDescent = font.GetDescent(_cachedScriptSize);

        _cachedTopPad = MathF.Ceiling(MathF.Max(0.0f, _cachedSupShift + scriptAscent - _cachedAscent));
        float bottomPad = MathF.Ceiling(MathF.Max(0.0f, _cachedSubShift + scriptDescent - descent));
        _cachedHeight = MathF.Ceiling(_cachedAscent + descent + _cachedTopPad + bottomPad);

        _runs.Clear();
        _cachedWidth = 0.0f;

        if (string.IsNullOrEmpty(_text))
            return;

        List<(string Text, ScriptKind Kind)> parsed = ParseRuns(_text);
        for (int i = 0; i < parsed.Count; i++)
        {
            (string text, ScriptKind kind) = parsed[i];
            int sz = kind == ScriptKind.Normal ? _fontSize : _cachedScriptSize;
            float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, sz).X;
            _runs.Add(new TextRun(text, kind, width));
            _cachedWidth += width;
        }
    }

    private static List<(string Text, ScriptKind Kind)> ParseRuns(string input)
    {
        var result = new List<(string Text, ScriptKind Kind)>();
        var normalBuf = new StringBuilder();
        int i = 0;
        int n = input.Length;

        while (i < n)
        {
            char c = input[i];

            // Literal escapes: \_ and \^
            if (c == '\\' && i + 1 < n && (input[i + 1] == '_' || input[i + 1] == '^'))
            {
                normalBuf.Append(input[i + 1]);
                i += 2;
                continue;
            }

            if (c == '_' || c == '^')
            {
                if (i + 1 >= n)
                {
                    normalBuf.Append(c);
                    i++;
                    continue;
                }

                if (normalBuf.Length > 0)
                {
                    result.Add((normalBuf.ToString(), ScriptKind.Normal));
                    normalBuf.Clear();
                }

                ScriptKind kind = c == '_' ? ScriptKind.Subscript : ScriptKind.Superscript;
                i++;

                if (input[i] == '{')
                {
                    i++;
                    int start = i;
                    while (i < n && input[i] != '}')
                    {
                        i++;
                    }
                    string content = input[start..i];
                    if (content.Length > 0)
                    {
                        result.Add((content, kind));
                    }
                    if (i < n && input[i] == '}')
                    {
                        i++;
                    }
                }
                else
                {
                    result.Add((input[i].ToString(), kind));
                    i++;
                }
                continue;
            }

            normalBuf.Append(c);
            i++;
        }

        if (normalBuf.Length > 0)
        {
            result.Add((normalBuf.ToString(), ScriptKind.Normal));
        }

        return result;
    }
}
