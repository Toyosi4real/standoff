using System;
using System.Collections.Generic;
using System.Numerics;

namespace Standoff.Rules;

/// <summary>A round button on a touch screen.</summary>
public readonly record struct Pad(string Name, string Label, Vector2 At, float Radius);

/// <summary>
/// Which finger is doing what on a touch screen: one on the thumb stick, one dragging the aim, and any number on buttons.
/// It knows nothing of the screen but sizes and places, so the sums behind the controls can be tested on their own.
/// </summary>
public sealed class Fingers
{
    /// <summary>How far the stick travels from its middle to its rim, and how much of that is ignored round the middle.</summary>
    public const float StickReach = 82, Dead = 0.12f;
    /// <summary>How far outside a button a thumb may land and still press it.</summary>
    public const float Slack = 14;
    /// <summary>The share of the screen's width, from the left, where a touch starts the stick. The rest aims.</summary>
    public const float StickSide = 0.45f;
    /// <summary>How far the stick must be pushed to mean run.</summary>
    public const float SprintAt = 0.92f;

    private int _stick = -1, _aim = -1;
    private Vector2 _home, _now;
    private readonly Dictionary<int, string> _held = new();

    /// <summary>Where the stick points, at most one long. Up on the screen is negative Y.</summary>
    public Vector2 Move { get; private set; }
    /// <summary>The stick pushed to its edge means run.</summary>
    public bool Sprint => Move.Length() > SprintAt;
    public bool Steering => _stick >= 0;
    public bool Aiming => _aim >= 0;
    /// <summary>Where the middle of the stick is while a thumb is on it.</summary>
    public Vector2 StickHome => _home;

    /// <summary>Whether any finger is on the button of this name.</summary>
    public bool Holds(string pad) => _held.ContainsValue(pad);

    /// <summary>
    /// A finger came down. Returns the name of the button it pressed, or null if it took the stick, took the aim, or did nothing.
    /// </summary>
    /// <param name="width">The width of the screen, in the units the touch is given in.</param>
    public string? Down(int finger, Vector2 at, IReadOnlyList<Pad> pads, float width)
    {
        // A finger whose lifting was never reported starts afresh, and does not go on holding what it held.
        Up(finger);
        foreach (var pad in pads)
        {
            // A little generosity round each button: thumbs are not precise.
            if (Vector2.Distance(at, pad.At) > pad.Radius + Slack) continue;
            _held[finger] = pad.Name;
            return pad.Name;
        }
        if (at.X < width * StickSide)
        {
            // The stick appears wherever the thumb lands.
            if (_stick < 0) { _stick = finger; _home = _now = at; Steer(); }
        }
        else if (_aim < 0) _aim = finger;
        return null;
    }

    /// <summary>A finger moved. Returns true if it is the one aiming, whose movement the caller turns into aim.</summary>
    public bool Drag(int finger, Vector2 to)
    {
        if (finger == _stick) { _now = to; Steer(); return false; }
        return finger == _aim;
    }

    public void Up(int finger)
    {
        _held.Remove(finger);
        if (finger == _stick) { _stick = -1; Move = Vector2.Zero; }
        if (finger == _aim) _aim = -1;
    }

    /// <summary>Lets go of everything.</summary>
    public void Release()
    {
        _stick = _aim = -1; Move = Vector2.Zero; _held.Clear();
    }

    private void Steer()
    {
        var pull = _now - _home;
        // If the thumb drags past the rim, the stick follows it rather than losing it.
        if (pull.Length() > StickReach) _home = _now - Vector2.Normalize(pull) * StickReach;
        Move = Stick.Shape((_now - _home) / StickReach, Dead);
    }
}

/// <summary>The sums for any stick, on the glass or on a gamepad.</summary>
public static class Stick
{
    /// <summary>
    /// Ignores the middle of a stick's travel and runs the rest from nothing to full, the same in every direction. A stick
    /// that reports more than full, as worn ones do in the corners, gives full.
    /// </summary>
    public static Vector2 Shape(Vector2 push, float dead)
    {
        var length = push.Length();
        return length <= dead ? Vector2.Zero : push / length * MathF.Min(1, (length - dead) / (1 - dead));
    }

    /// <summary>A stick turned into aim: gentle near the middle for the last few centimetres, quick at the rim for crossing the yard.</summary>
    public static Vector2 Aim(Vector2 push, float dead)
    {
        var shaped = Shape(push, dead);
        return shaped * shaped.Length();
    }
}
