using System;
using System.Collections.Generic;
using Godot;
using Standoff.Rules;

namespace Standoff;

/// <summary>
/// The controls for a phone or tablet: a thumb stick on the left, drag-to-aim on the right, and buttons under the right thumb.
/// Every finger is followed on its own, and each touch is acted on the moment it arrives, so nothing waits for the next frame.
/// </summary>
public partial class Touch : Control
{
    /// <summary>Where the stick points, at most one long. Up on the screen is negative Y.</summary>
    public Vector2 Move => new(_fingers.Move.X, _fingers.Move.Y);
    /// <summary>The stick pushed to its edge means run.</summary>
    public bool Sprint => _fingers.Sprint;
    public bool Shooting;
    public bool Crouched, Prone;
    public float RollReady = 1;
    public event Action? Fire, Roll, Crouch, Crawl, Pause;
    /// <summary>
    /// Set while a replay is showing. The buttons are put away and a new touch anywhere is a <see cref="Tap"/>, but fingers
    /// already down are still followed, so a thumb resting on the stick through the replay still steers when it ends.
    /// </summary>
    public bool Watching;
    public event Action? Tap;
    /// <summary>Raised with how far a finger dragged across the aiming side, in screen units.</summary>
    public event Action<Vector2>? Aim;

    private const float StickReach = Fingers.StickReach;
    /// <summary>Which finger is on what. The sums are kept with the rules, where they are tested.</summary>
    private readonly Fingers _fingers = new();
    private Font _font = null!;
    private Rect2 _safe;

    private readonly record struct Pad(string Name, string Label, Vector2 At, float Radius);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = new FontVariation { BaseFont = GD.Load<FontFile>("res://assets/fonts/Archivo.woff2"), VariationOpentype = new Godot.Collections.Dictionary { { TextServerManager.GetPrimaryInterface().NameToTag("wght"), 800 } }, SpacingGlyph = 1 };
    }

    /// <summary>The part of the screen that is not behind a notch, a rounded corner or the home bar.</summary>
    private Rect2 Safe()
    {
        var size = Size;
        var screen = DisplayServer.ScreenGetSize();
        var safe = DisplayServer.GetDisplaySafeArea();
        if (screen.X <= 0 || screen.Y <= 0 || safe.Size.X <= 0 || !DisplayServer.IsTouchscreenAvailable()) return new Rect2(Vector2.Zero, size);
        var scale = new Vector2(size.X / screen.X, size.Y / screen.Y);
        return new Rect2(safe.Position.X * scale.X, safe.Position.Y * scale.Y, safe.Size.X * scale.X, safe.Size.Y * scale.Y);
    }

    /// <summary>The buttons for the moment, placed from the bottom right corner so they sit under the thumb on any screen.</summary>
    private List<Pad> Pads()
    {
        _safe = Safe();
        var right = _safe.End.X - 26; var bottom = _safe.End.Y - 26;
        var pads = new List<Pad> { new("pause", "II", new Vector2(right - 30, _safe.Position.Y + 56), 30) };
        if (Shooting)
        {
            pads.Add(new("fire", "FIRE", new Vector2(right - 96, bottom - 104), 88));
            // A second trigger under the left hand, so the right thumb never has to leave the aim.
            pads.Add(new("fire", "FIRE", new Vector2(_safe.Position.X + 96, bottom - 330), 58));
        }
        else
        {
            pads.Add(new("roll", "ROLL", new Vector2(right - 92, bottom - 96), 84));
            pads.Add(new("crouch", Crouched ? "STAND" : "CROUCH", new Vector2(right - 256, bottom - 70), 62));
            pads.Add(new("crawl", Prone ? "STAND" : "CRAWL", new Vector2(right - 84, bottom - 262), 62));
        }
        return pads;
    }

    public override void _Input(InputEvent @event)
    {
        if (!Visible) return;
        if (@event is InputEventScreenTouch raw)
        {
            var touch = (InputEventScreenTouch)MakeInputLocal(raw);
            if (!touch.Pressed) Up(touch.Index); else if (Watching) Tap?.Invoke(); else Down(touch.Index, touch.Position);
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventScreenDrag rawDrag)
        {
            var drag = (InputEventScreenDrag)MakeInputLocal(rawDrag);
            if (_fingers.Drag(drag.Index, new System.Numerics.Vector2(drag.Position.X, drag.Position.Y))) Aim?.Invoke(drag.Relative);
            QueueRedraw();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Down(int finger, Vector2 at)
    {
        var pads = Pads().ConvertAll(pad => new Rules.Pad(pad.Name, pad.Label, new System.Numerics.Vector2(pad.At.X, pad.At.Y), pad.Radius));
        switch (_fingers.Down(finger, new System.Numerics.Vector2(at.X, at.Y), pads, Size.X))
        {
            case "fire": Fire?.Invoke(); break;
            case "roll": Roll?.Invoke(); break;
            case "crouch": Crouch?.Invoke(); break;
            case "crawl": Crawl?.Invoke(); break;
            case "pause": Pause?.Invoke(); break;
        }
        QueueRedraw();
    }

    private void Up(int finger)
    {
        _fingers.Up(finger);
        QueueRedraw();
    }

    /// <summary>Lets go of everything, for when the game pauses or the turn changes hands.</summary>
    public void Release()
    {
        _fingers.Release();
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        // While the controls are put away no touch is followed, so a finger that was down when they went would never be
        // seen to lift: the stick would stay pushed over and the next thumb to land would be turned away.
        if (what == NotificationVisibilityChanged && !Visible) Release();
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        if (Watching) return;
        var ink = new Color(1, 1, 1, 0.85f);
        foreach (var pad in Pads())
        {
            var down = _fingers.Holds(pad.Name);
            var main = pad.Name is "fire" or "roll";
            var tint = pad.Name == "fire" ? Arena.Theirs : Arena.Accent;
            var ready = pad.Name != "roll" || RollReady >= 1;
            DrawCircle(pad.At, pad.Radius, new Color(0, 0, 0, down ? 0.6f : 0.38f));
            if (main) DrawCircle(pad.At, pad.Radius - 8, new Color(tint, down ? 0.75f : ready ? 0.3f : 0.1f));
            DrawArc(pad.At, pad.Radius, 0, Mathf.Tau, 48, main ? new Color(tint, ready ? 0.95f : 0.35f) : new Color(1, 1, 1, 0.5f), 2.5f, true);
            if (pad.Name == "roll" && !ready) DrawArc(pad.At, pad.Radius - 4, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * RollReady, 48, new Color(tint, 0.9f), 4, true);
            var size = pad.Radius > 70 ? 22 : pad.Radius > 40 ? 15 : 16;
            var width = _font.GetStringSize(pad.Label, HorizontalAlignment.Left, -1, size).X;
            DrawString(_font, pad.At + new Vector2(-width / 2, size * 0.36f), pad.Label, HorizontalAlignment.Left, -1, size, ready ? ink : new Color(1, 1, 1, 0.4f));
        }
        // The stick: shown where the thumb is, or as a faint hint where it usually rests.
        var active = _fingers.Steering;
        var home = active ? new Vector2(_fingers.StickHome.X, _fingers.StickHome.Y) : new Vector2(_safe.Position.X + 170, _safe.End.Y - 170);
        DrawCircle(home, StickReach + 22, new Color(0, 0, 0, active ? 0.34f : 0.18f));
        DrawArc(home, StickReach + 22, 0, Mathf.Tau, 48, new Color(1, 1, 1, active ? 0.5f : 0.22f), 2, true);
        var knob = active ? home + Move * StickReach : home;
        DrawCircle(knob, 40, new Color(1, 1, 1, active ? (Sprint ? 0.9f : 0.6f) : 0.2f));
        if (active && Sprint) DrawArc(home, StickReach + 22, 0, Mathf.Tau, 48, new Color(Arena.Accent, 0.9f), 3, true);
    }
}
