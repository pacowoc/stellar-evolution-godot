using System;
using System.Collections.Generic;
using Godot;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Semantic keyboard actions used across Cluster Map, Galaxy View, and OS-style UI windows.
/// </summary>
public enum KeyAction
{
    // Held movement controls
    MoveForward,
    MoveBackward,
    MoveRight,
    MoveLeft,
    MoveUp,
    MoveDown,

    // Held modifier controls
    BypassWindowSnap,

    // Discrete actions (pressed, non-echo)
    ToggleUi,
    CloseOrBack,
    StepBack,
    ResetCamera,
    EnterSelection,
    OpenSearch
}

/// <summary>
/// Single key binding with optional required modifiers.
/// </summary>
public readonly record struct KeyChord(
    Key Key,
    bool RequireCtrlOrMeta = false,
    bool RequireShift = false,
    bool RequireAlt = false)
{
    public bool MatchesEvent(InputEventKey keyEvent, bool allowEcho = false)
    {
        if (!keyEvent.Pressed || (!allowEcho && keyEvent.Echo))
            return false;
        if (keyEvent.Keycode != Key)
            return false;
        if (RequireCtrlOrMeta && !(keyEvent.CtrlPressed || keyEvent.MetaPressed))
            return false;
        if (RequireShift && !keyEvent.ShiftPressed)
            return false;
        if (RequireAlt && !keyEvent.AltPressed)
            return false;
        return true;
    }

    public bool IsPressed()
    {
        if (!IsKeyOrPhysicalPressed(Key))
            return false;
        if (RequireCtrlOrMeta && !(IsKeyOrPhysicalPressed(Key.Ctrl) || IsKeyOrPhysicalPressed(Key.Meta)))
            return false;
        if (RequireShift && !IsKeyOrPhysicalPressed(Key.Shift))
            return false;
        if (RequireAlt && !IsKeyOrPhysicalPressed(Key.Alt))
            return false;
        return true;
    }

    private static bool IsKeyOrPhysicalPressed(Key key) =>
        Input.IsKeyPressed(key) || Input.IsPhysicalKeyPressed(key);

    public string FormatLabel()
    {
        string keyName = Key switch
        {
            Key.Slash => "/",
            Key.Escape => "ESC",
            Key.Enter => "ENTER",
            Key.KpEnter => "NUM ENTER",
            Key.Backspace => "BACKSPACE",
            Key.Space => "SPACE",
            _ => OS.GetKeycodeString(Key)
        };

        if (!RequireCtrlOrMeta && !RequireShift && !RequireAlt)
            return keyName;

        var parts = new List<string>(4);
        if (RequireCtrlOrMeta) parts.Add("Ctrl/Cmd");
        if (RequireShift) parts.Add("Shift");
        if (RequireAlt) parts.Add("Alt");
        parts.Add(keyName);
        return string.Join("+", parts);
    }
}

/// <summary>
/// Centralized registry and query helper for all keyboard bindings, movement/speed modifiers,
/// runtime rebinding, and UI hint labels.
/// </summary>
public static class Keybinds
{
    private static readonly Dictionary<KeyAction, KeyChord[]> _bindings = CreateDefaults();

    private static Dictionary<KeyAction, KeyChord[]> CreateDefaults() => new()
    {
        [KeyAction.MoveForward] = [new(Key.W), new(Key.Up)],
        [KeyAction.MoveBackward] = [new(Key.S), new(Key.Down)],
        [KeyAction.MoveRight] = [new(Key.D), new(Key.Right)],
        [KeyAction.MoveLeft] = [new(Key.A), new(Key.Left)],
        [KeyAction.MoveUp] = [new(Key.E), new(Key.Space)],
        [KeyAction.MoveDown] = [new(Key.Q), new(Key.Shift)],

        [KeyAction.BypassWindowSnap] = [new(Key.Alt)],

        [KeyAction.ToggleUi] = [new(Key.H)],
        [KeyAction.CloseOrBack] = [new(Key.Escape)],
        [KeyAction.StepBack] = [new(Key.Backspace)],
        [KeyAction.ResetCamera] = [new(Key.R)],
        [KeyAction.EnterSelection] = [new(Key.Enter), new(Key.KpEnter)],
        [KeyAction.OpenSearch] = [new(Key.Slash), new(Key.F, RequireCtrlOrMeta: true)]
    };

    public static bool IsPressed(KeyAction action)
    {
        if (!_bindings.TryGetValue(action, out KeyChord[]? chords))
            return false;

        for (int i = 0; i < chords.Length; i++)
        {
            if (chords[i].IsPressed())
                return true;
        }
        return false;
    }

    public static bool Matches(InputEvent @event, KeyAction action, bool allowEcho = false) =>
        @event is InputEventKey keyEvent && Matches(keyEvent, action, allowEcho);

    public static bool Matches(InputEventKey keyEvent, KeyAction action, bool allowEcho = false)
    {
        if (!_bindings.TryGetValue(action, out KeyChord[]? chords))
            return false;

        for (int i = 0; i < chords.Length; i++)
        {
            if (chords[i].MatchesEvent(keyEvent, allowEcho))
                return true;
        }
        return false;
    }

    public static Vector3 GetMovementVector(Vector3 forward, Vector3 right, Vector3 up)
    {
        Vector3 move = Vector3.Zero;
        if (IsPressed(KeyAction.MoveForward)) move += forward;
        if (IsPressed(KeyAction.MoveBackward)) move -= forward;
        if (IsPressed(KeyAction.MoveRight)) move += right;
        if (IsPressed(KeyAction.MoveLeft)) move -= right;
        if (IsPressed(KeyAction.MoveUp)) move += up;
        if (IsPressed(KeyAction.MoveDown)) move -= up;
        return move;
    }

    public static IReadOnlyList<KeyChord> GetBindings(KeyAction action) =>
        _bindings.TryGetValue(action, out KeyChord[]? chords) ? chords : [];

    public static void SetBindings(KeyAction action, params KeyChord[] chords)
    {
        if (chords == null || chords.Length == 0)
            return;

        _bindings[action] = [.. chords];
    }

    public static void ResetToDefaults()
    {
        _bindings.Clear();
        foreach ((KeyAction action, KeyChord[] chords) in CreateDefaults())
        {
            _bindings[action] = chords;
        }
    }

    public static string GetPrimaryLabel(KeyAction action)
    {
        if (_bindings.TryGetValue(action, out KeyChord[]? chords) && chords.Length > 0)
        {
            return chords[0].FormatLabel();
        }
        return "";
    }
}
