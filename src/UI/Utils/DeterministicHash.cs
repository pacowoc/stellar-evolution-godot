using System;
using Godot;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Deterministic 64-bit hashing utilities for procedural generation.
/// Unlike <see cref="HashCode"/>, results are identical across processes and platforms.
/// </summary>
public static class DeterministicHash
{
    /// <summary>
    /// Applies a 64-bit SplitMix64 avalanche mix to a single value.
    /// </summary>
    public static ulong Mix(ulong value)
    {
        value += 0x9E3779B97F4A7C15UL;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        return value ^ (value >> 31);
    }

    public static ulong Combine(ulong a, ulong b) =>
        Mix(a ^ Mix(b));

    public static ulong Combine(ulong a, ulong b, ulong c) =>
        Combine(Combine(a, b), c);

    public static ulong Combine(ulong a, ulong b, ulong c, ulong d) =>
        Combine(Combine(a, b, c), d);

    public static ulong Combine(int a, int b) =>
        Combine((ulong)(uint)a, (ulong)(uint)b);

    public static ulong Combine(int a, int b, int c) =>
        Combine((ulong)(uint)a, (ulong)(uint)b, (ulong)(uint)c);

    public static ulong Combine(int a, int b, int c, int d) =>
        Combine((ulong)(uint)a, (ulong)(uint)b, (ulong)(uint)c, (ulong)(uint)d);

    public static ulong Combine(Vector2I v) =>
        Combine(v.X, v.Y);

    public static ulong Combine(Vector2I a, Vector2I b) =>
        Combine(Combine(a), Combine(b));

    public static ulong Combine(Vector3I v) =>
        Combine(v.X, v.Y, v.Z);

    public static ulong Combine(Vector3I a, Vector3I b) =>
        Combine(Combine(a), Combine(b));

    public static ulong Combine(ReadOnlySpan<char> text)
    {
        ulong hash = 0xCBF29CE484222325UL;
        for (int i = 0; i < text.Length; i++)
        {
            hash ^= text[i];
            hash *= 0x100000001B3UL;
        }
        return Mix(hash);
    }
}
