using System;
using Godot;
using Standoff.Rules;
using Side = Standoff.Rules.Side;

namespace Standoff;

public enum Screen { Menu, Armoury, Play, Paused, Over }

/// <summary>Everything drawn over the game: score, clock, bullets, stamina, banners, the menus and the armoury.</summary>
public partial class Hud : Control
{
    public Screen Screen = Screen.Menu;
    public Duel? Duel;
    public Fighter? Player, Foe;
    public Profile Profile = new();
    public int Level = 1, Pick, Pay;
    public bool Locked, Charging, Touching;
    /// <summary>The player's last order came from a gamepad, so the hints name its buttons.</summary>
    public bool Padded;
    public string Banner = "", Sub = "";
    public float BannerAge = 99;
    public Color BannerColour = Colors.White;
    public event Action? Start, Resume, Leave, Quit, Changed;
    /// <summary>Raised when any button is pressed, for its sound.</summary>
    public event Action? Pressed;
    /// <summary>Raised when a setting was changed and should be kept.</summary>
    public event Action? Kept;
    /// <summary>What to draw over a replay, or null when none is showing.</summary>
    public ReplayCard? Replay;

    /// <param name="Shown">How far the verdict has faded in, from 0 to 1.</param>
    /// <param name="Mark">Where on the screen the gap between bullet and body is, if it is in view.</param>
    /// <param name="Part">How much of the replay has played, from 0 to 1.</param>
    public sealed record ReplayCard(string Headline, string Detail, bool Struck, float Shown, Vector2? Mark, string MarkText, float Part);

    private Font _bold = null!, _medium = null!;
    private VBoxContainer _menu = null!, _pause = null!, _over = null!;
    private Control _armoury = null!;
    private VBoxContainer _guns = null!, _skills = null!;
    private readonly Button[] _levels = new Button[3], _picks = new Button[2], _replays = new Button[2], _sounds = new Button[2];
    private Button _aim = null!;
    private string _walk = "", _aside = "", _crouch = "", _crawl = "";
    private float _time;
    /// <summary>The button the keyboard lands on first on each screen.</summary>
    private Button _start = null!, _resume = null!, _again = null!, _back = null!;
    /// <summary>The buttons on each row of the armoury. They are made again after every purchase.</summary>
    private readonly System.Collections.Generic.List<Button[]> _rows = new();
    private Screen _shown;

    private static readonly Color Ink = new(0.96f, 0.95f, 0.92f), Dim = new(0.96f, 0.95f, 0.92f, 0.62f), Panel = new(0.07f, 0.075f, 0.07f, 0.78f), Line = new(1, 1, 1, 0.14f);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;
        var file = GD.Load<FontFile>("res://assets/fonts/Archivo.woff2");
        _walk = string.Join(" ", Array.ConvertAll(new[] { Key.W, Key.A, Key.S, Key.D }, Printed));
        _aside = $"{Printed(Key.A)} {Printed(Key.D)}"; _crouch = Printed(Key.C); _crawl = Printed(Key.X);
        _bold = Weight(file, 800); _medium = Weight(file, 500);

        _menu = Column(0.5f, 230);
        _menu.AddChild(Heading("OPPONENT"));
        var levels = Row();
        for (var i = 0; i < 3; i++) { var n = i; _levels[i] = Plain(Bot.Levels[i].Name, () => { Level = n; Profile.Opponent = n; Refresh(); Changed?.Invoke(); }); levels.AddChild(_levels[i]); }
        _menu.AddChild(levels);
        _menu.AddChild(Heading("YOUR FIGHTER"));
        var picks = Row();
        foreach (var (name, i) in new[] { ("Mason", 0), ("Kira", 1) }) { _picks[i] = Plain(name, () => { Pick = i; Profile.Fighter = i; Refresh(); Changed?.Invoke(); }); picks.AddChild(_picks[i]); }
        _menu.AddChild(picks);
        _menu.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
        _menu.AddChild(_start = Main("Start the duel", () => Start?.Invoke()));
        _menu.AddChild(Plain("Armoury and training", () => { Screen = Screen.Armoury; Refresh(); }));
        // The settings share a row with Quit, so the menu stays as tall as it was.
        var last = Row();
        last.AddChild(_replays[0] = Plain("", NextReplays));
        last.AddChild(_sounds[0] = Plain("", NextSound));
        if (!OS.HasFeature("mobile")) last.AddChild(Plain("Quit", () => Quit?.Invoke()));
        _menu.AddChild(last);

        _pause = Column(0.5f, 200);
        _pause.AddChild(_resume = Main("Resume", () => Resume?.Invoke()));
        _pause.AddChild(_replays[1] = Plain("", NextReplays));
        _pause.AddChild(_sounds[1] = Plain("", NextSound));
        _pause.AddChild(_aim = Plain("", NextAim));
        _pause.AddChild(Plain("Leave the match", () => Leave?.Invoke()));

        _over = Column(0.62f, 200);
        _over.AddChild(_again = Main("Play again", () => Start?.Invoke()));
        _over.AddChild(Plain("Armoury and training", () => { Leave?.Invoke(); Screen = Screen.Armoury; Refresh(); }));
        _over.AddChild(Plain("Back to the menu", () => Leave?.Invoke()));

        // The armoury: guns on the left, training on the right.
        _armoury = new Control { MouseFilter = MouseFilterEnum.Ignore };
        _armoury.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_armoury);
        var columns = new HBoxContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = 0, AnchorBottom = 1, OffsetLeft = -700, OffsetRight = 700, OffsetTop = 150, OffsetBottom = -110 };
        columns.AddThemeConstantOverride("separation", 28);
        _armoury.AddChild(columns);
        _guns = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; _guns.AddThemeConstantOverride("separation", 10);
        _skills = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; _skills.AddThemeConstantOverride("separation", 10);
        columns.AddChild(_guns); columns.AddChild(_skills);
        var back = _back = Plain("Back", () => { Screen = Screen.Menu; Refresh(); });
        back.AnchorLeft = back.AnchorRight = 0.5f; back.AnchorTop = back.AnchorBottom = 1; back.OffsetLeft = -150; back.OffsetRight = 150; back.OffsetTop = -84; back.OffsetBottom = -28;
        _armoury.AddChild(back);
        Refresh();
    }

    /// <summary>
    /// What is printed on a key. The game goes by where a key is, so on a French keyboard the keys it calls W A S D carry the
    /// letters Z Q S D, and the hints must say those.
    /// </summary>
    private static string Printed(Key key)
    {
        var plain = key.ToString();
        // With nothing drawn there is no keyboard to ask about.
        if (DisplayServer.GetName() == "headless") return plain;
        var name = OS.GetKeycodeString(DisplayServer.KeyboardGetLabelFromPhysical(key));
        return name == "" ? plain : name.ToUpperInvariant();
    }

    private static Font Weight(FontFile file, int weight)
    {
        var tag = TextServerManager.GetPrimaryInterface().NameToTag("wght");
        return new FontVariation { BaseFont = file, VariationOpentype = new Godot.Collections.Dictionary { { tag, weight } } };
    }

    private VBoxContainer Column(float top, float half)
    {
        var column = new VBoxContainer { AnchorLeft = 0.5f, AnchorRight = 0.5f, AnchorTop = top, AnchorBottom = top, OffsetLeft = -half, OffsetRight = half };
        column.AddThemeConstantOverride("separation", 10);
        AddChild(column);
        return column;
    }

    private static HBoxContainer Row()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        return row;
    }

    private Label Write(string text, int size, Color colour, bool bold = false)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.Off };
        label.AddThemeFontOverride("font", bold ? _bold : _medium); label.AddThemeFontSizeOverride("font_size", size); label.AddThemeColorOverride("font_color", colour);
        return label;
    }

    private Label Heading(string text)
    {
        var label = Write(text, 13, Dim, true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }

    // Buttons are tall enough for a thumb.
    private Button Make(string text, Action? pressed, Color fill, Color ink, Color edge, int size = 18)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(0, 56), SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = pressed == null ? FocusModeEnum.None : FocusModeEnum.All, Disabled = pressed == null };
        button.AddThemeFontOverride("font", _bold); button.AddThemeFontSizeOverride("font_size", size);
        Paint(button, fill, ink, edge);
        if (pressed != null) { button.Pressed += () => Pressed?.Invoke(); button.Pressed += pressed; }
        return button;
    }

    private static void Paint(Button button, Color fill, Color ink, Color edge)
    {
        StyleBoxFlat Box(Color colour) => new() { BgColor = colour, BorderColor = edge, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, ContentMarginLeft = 18, ContentMarginRight = 18 };
        button.AddThemeStyleboxOverride("normal", Box(fill));
        button.AddThemeStyleboxOverride("hover", Box(fill.Lightened(0.1f)));
        button.AddThemeStyleboxOverride("pressed", Box(fill.Darkened(0.12f)));
        // The button the keyboard is on wears a pale ring just outside its edge, which shows on the dark buttons and the amber ones alike.
        button.AddThemeStyleboxOverride("focus", new StyleBoxFlat { DrawCenter = false, BorderColor = Ink, BorderWidthBottom = 2, BorderWidthTop = 2, BorderWidthLeft = 2, BorderWidthRight = 2, CornerRadiusBottomLeft = 7, CornerRadiusBottomRight = 7, CornerRadiusTopLeft = 7, CornerRadiusTopRight = 7, ExpandMarginBottom = 4, ExpandMarginTop = 4, ExpandMarginLeft = 4, ExpandMarginRight = 4 });
        button.AddThemeStyleboxOverride("disabled", Box(new Color(1, 1, 1, 0.03f)));
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" }) button.AddThemeColorOverride(state, ink);
        button.AddThemeColorOverride("font_disabled_color", new Color(1, 1, 1, 0.35f));
    }

    private Button Main(string text, Action? pressed) => Make(text, pressed, Arena.Accent, new Color(0.08f, 0.06f, 0.02f), Arena.Accent);
    private Button Plain(string text, Action? pressed, int size = 16) => Make(text, pressed, new Color(0, 0, 0, 0.45f), Ink, new Color(1, 1, 1, 0.22f), size);

    private PanelContainer Card()
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Panel, BorderColor = Line, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, ContentMarginLeft = 18, ContentMarginRight = 14, ContentMarginTop = 12, ContentMarginBottom = 12 });
        return card;
    }

    /// <summary>One row of the armoury: a name, a line about it, its level as pips, and what can be done with it.</summary>
    private void Entry(VBoxContainer into, string name, string about, int level, int top, bool marked, params Button[] actions)
    {
        var card = Card();
        var row = Row(); row.AddThemeConstantOverride("separation", 14);
        var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; words.AddThemeConstantOverride("separation", 2);
        var title = Row(); title.AddThemeConstantOverride("separation", 12);
        title.AddChild(Write(name, 20, marked ? Arena.Accent : Ink, true));
        title.AddChild(Write(new string('●', level) + new string('○', top - level), 13, marked ? Arena.Accent : Dim));
        words.AddChild(title);
        words.AddChild(Write(about, 14, Dim));
        row.AddChild(words);
        foreach (var action in actions) { action.SizeFlagsHorizontal = SizeFlags.ShrinkEnd; action.CustomMinimumSize = new Vector2(132, 52); row.AddChild(action); }
        card.AddChild(row);
        into.AddChild(card);
        _rows.Add(actions);
    }

    private void Stock()
    {
        // The keyboard's place, to be found again among the new buttons.
        var held = GetViewport().GuiGetFocusOwner() as Button;
        var at = held == null ? -1 : _rows.FindIndex(row => Array.IndexOf(row, held) >= 0);
        var along = at < 0 ? 0 : Array.IndexOf(_rows[at], held);
        _rows.Clear();
        foreach (var child in _guns.GetChildren()) child.QueueFree();
        foreach (var child in _skills.GetChildren()) child.QueueFree();
        _guns.AddChild(Write("WEAPONS", 13, Dim, true));
        foreach (var gun in Weapon.All)
        {
            var mine = Profile.Owns(gun.Id);
            var level = Profile.GunLevel(gun.Id);
            var about = $"{gun.About}\nBullet {gun.VelocityAt(level):0} m/s   Trigger {gun.SqueezeAt(level):0.00} s   Drift {gun.SwayAt(level):0.0}";
            if (!mine)
            {
                Entry(_guns, gun.Name, about, 0, Weapon.TopLevel, false, Profile.Credits >= gun.Price ? Main($"Buy  {gun.Price}", () => Do(Profile.Buy(gun) && Profile.Equip(gun))) : Plain($"{gun.Price}", null));
                continue;
            }
            var equipped = Profile.Equipped == gun.Id;
            var cost = Profile.TuneCost(gun);
            var tune = cost == null ? Plain("Fully tuned", null, 14) : Profile.Credits >= cost ? Main($"Tune  {cost}", () => Do(Profile.Tune(gun))) : Plain($"Tune  {cost}", null, 14);
            Entry(_guns, gun.Name, about, level, Weapon.TopLevel, equipped, equipped ? Plain("Carried", null, 14) : Plain("Carry", () => Do(Profile.Equip(gun)), 14), tune);
        }
        _skills.AddChild(Write("TRAINING AND ARMOUR", 13, Dim, true));
        var kit = Profile.Loadout();
        foreach (var (skill, name, about) in new[]
        {
            (Skill.Armour, "Body armour", kit.Plates == 0 ? "No plates. The first hit ends the round." : $"{kit.Plates} plate{(kit.Plates == 1 ? "" : "s")} a match. Each stops one bullet."),
            (Skill.Strength, "Strength", $"Move {(kit.Speed - 1) * 100:0}% faster, roll {(kit.RollReach - 1) * 100:0}% further."),
            (Skill.Stamina, "Stamina", $"{(kit.StaminaPool - 1) * 100:0}% more to spend, back {(kit.Recovery - 1) * 100:0}% faster."),
            (Skill.Focus, "Focus", $"The gun drifts {(1 - kit.Steadiness) * 100:0}% less in your hand."),
        })
        {
            var cost = Profile.Cost(skill);
            var action = cost == null ? Plain("Complete", null, 14) : Profile.Credits >= cost ? Main($"Train  {cost}", () => Do(Profile.Train(skill))) : Plain($"Train  {cost}", null, 14);
            Entry(_skills, name, about, Profile.Level(skill), Profile.Top(skill), false, action);
        }
        _skills.AddChild(Write("Credits come from duels: more for a win, more against a harder opponent. Nothing here costs real money.", 13, Dim));
        if (at < 0) return;
        // The same button if it can still be pressed, or else another on its row, or else the way out.
        var place = _rows[at];
        var next = along < place.Length && !place[along].Disabled ? place[along] : Array.Find(place, button => !button.Disabled) ?? _back;
        next.GrabFocus();
    }

    private void NextReplays()
    {
        Profile.NextReplays();
        Kept?.Invoke();
        Refresh();
    }

    private void NextSound()
    {
        Profile.NextSound();
        Kept?.Invoke();
        Refresh();
    }

    private void NextAim()
    {
        Profile.NextAim();
        Kept?.Invoke();
        Refresh();
    }

    private void Do(bool changed)
    {
        if (changed) Changed?.Invoke();
        Refresh();
    }

    public void Refresh()
    {
        var keyed = GetViewport().GuiGetFocusOwner() != null;
        for (var i = 0; i < 3; i++) Paint(_levels[i], i == Level ? new Color(Arena.Accent, 0.22f) : new Color(0, 0, 0, 0.45f), i == Level ? Arena.Accent : Ink, i == Level ? Arena.Accent : new Color(1, 1, 1, 0.22f));
        for (var i = 0; i < 2; i++) Paint(_picks[i], i == Pick ? new Color(Arena.Accent, 0.22f) : new Color(0, 0, 0, 0.45f), i == Pick ? Arena.Accent : Ink, i == Pick ? Arena.Accent : new Color(1, 1, 1, 0.22f));
        foreach (var button in _replays) button.Text = Profile.ReplaysLabel;
        _aim.Text = Profile.AimLabel;
        foreach (var button in _sounds) button.Text = Profile.SoundLabel;
        _menu.Visible = Screen == Screen.Menu; _pause.Visible = Screen == Screen.Paused; _over.Visible = Screen == Screen.Over; _armoury.Visible = Screen == Screen.Armoury;
        if (Screen == Screen.Armoury) Stock();
        // Someone working the menus from the keyboard is put on the next screen's first button, not left nowhere.
        if (Screen != _shown && keyed) First()?.GrabFocus();
        _shown = Screen;
    }

    private Button? First() => Screen switch { Screen.Menu => _start, Screen.Paused => _resume, Screen.Over => _again, Screen.Armoury => _back, _ => null };

    /// <summary>The first press of Tab or an arrow on a menu puts the keyboard on a button. From there Godot moves it about.</summary>
    public override void _UnhandledInput(InputEvent @event)
    {
        if (GetViewport().GuiGetFocusOwner() != null || First() is not { } first) return;
        foreach (var way in new[] { "ui_focus_next", "ui_focus_prev", "ui_down", "ui_up", "ui_left", "ui_right" })
        {
            if (!@event.IsActionPressed(way)) continue;
            first.GrabFocus();
            GetViewport().SetInputAsHandled();
            return;
        }
    }

    /// <summary>A click or a tap leaves no button waiting for the keyboard, so Enter still starts the duel after one.</summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: false }) Callable.From(() => GetViewport()?.GuiReleaseFocus()).CallDeferred();
    }

    public void Say(string banner, string sub, Color colour) { Banner = banner; Sub = sub; BannerColour = colour; BannerAge = 0; }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        // A banner waits while the game is paused, so whose turn it is can still be read when play goes on.
        if (Screen != Screen.Paused) BannerAge += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        var mid = size.X / 2;
        switch (Screen)
        {
            case Screen.Menu:
                DrawRect(new Rect2(Vector2.Zero, size), new Color(0.03f, 0.03f, 0.03f, 0.5f));
                Text(_bold, "STANDOFF", new Vector2(mid, size.Y * 0.27f), 128, Ink, spacing: 8);
                Text(_medium, "Three bullets. One laser. Nowhere to hide for long.", new Vector2(mid, size.Y * 0.27f + 44), 21, Dim);
                Text(_medium, Bot.Levels[Level].About, new Vector2(mid, size.Y * 0.5f - 22), 14, Arena.Accent);
                Purse(size);
                if (!Touching) Keys(size);
                Text(_medium, "Miss three times and the gun changes hands. First to three rounds.", new Vector2(size.X - 46, size.Y - 46), 14, Dim, HorizontalAlignment.Right);
                return;
            case Screen.Armoury:
                DrawRect(new Rect2(Vector2.Zero, size), new Color(0.03f, 0.03f, 0.03f, 0.72f));
                Text(_bold, "ARMOURY", new Vector2(mid, 96), 56, Ink, spacing: 6);
                Purse(size);
                return;
            case Screen.Paused:
                DrawRect(new Rect2(Vector2.Zero, size), new Color(0.03f, 0.03f, 0.03f, 0.7f));
                Text(_bold, "PAUSED", new Vector2(mid, size.Y * 0.4f), 64, Ink, spacing: 6);
                return;
            case Screen.Over:
                DrawRect(new Rect2(Vector2.Zero, size), new Color(0.03f, 0.03f, 0.03f, 0.62f));
                var won = Duel?.MatchWinner == Side.Left;
                Text(_bold, won ? "YOU WIN" : "YOU LOSE", new Vector2(mid, size.Y * 0.36f), 110, won ? Arena.Mine : Arena.Theirs, spacing: 8);
                if (Duel != null) Text(_medium, $"{Duel.Score(Side.Left)} to {Duel.Score(Side.Right)}  against {Bot.Levels[Level].Name}", new Vector2(mid, size.Y * 0.36f + 44), 22, Dim);
                Text(_bold, $"+{Pay} CREDITS", new Vector2(mid, size.Y * 0.36f + 92), 26, Arena.Accent, spacing: 3);
                return;
        }
        if (Duel == null || Player == null || Foe == null) return;
        if (Replay != null) { Rerun(Replay, size); return; }

        // A warning at the edges when the other laser is on you, stronger while the trigger is being squeezed.
        if (Locked)
        {
            var strength = Charging ? 0.55f + 0.3f * Mathf.Sin(_time * 30) : 0.2f;
            for (var i = 0; i < 6; i++) DrawRect(new Rect2(i * 6, i * 6, size.X - i * 12, size.Y - i * 12), new Color(Arena.Theirs, strength * (1 - i / 6f) * 0.5f), false, 6);
        }

        // Score: a pip for each round won, either side of the clock. Under each name, the armour plates still whole.
        var top = 40f;
        Plate(new Rect2(mid - 270, top - 24, 540, 62));
        Pips(new Vector2(mid - 78, top + 6), -1, Duel.Score(Side.Left), Duel.RoundsToWin, Arena.Mine);
        Pips(new Vector2(mid + 78, top + 6), 1, Duel.Score(Side.Right), Duel.RoundsToWin, Arena.Theirs);
        Text(_bold, "YOU", new Vector2(mid - 215, top + 4), 16, Arena.Mine, spacing: 2);
        Text(_bold, Foe.FighterName.ToUpperInvariant(), new Vector2(mid + 215, top + 4), 16, Arena.Theirs, spacing: 2);
        Plates(new Vector2(mid - 215, top + 22), Player.Plates, Player.Kit.Plates);
        Plates(new Vector2(mid + 215, top + 22), Foe.Plates, Foe.Kit.Plates);
        var shooting = Duel.Phase == Phase.Turn;
        Text(_bold, shooting ? Mathf.CeilToInt(Duel.Clock).ToString() : "·", new Vector2(mid, top + 18), 36, shooting && Duel.Clock < 3.5f ? Arena.Theirs : Ink);
        if (shooting)
        {
            var part = Mathf.Clamp(Duel.Clock / Duel.TurnSeconds, 0, 1);
            DrawRect(new Rect2(mid - 270, top + 38, 540, 3), new Color(1, 1, 1, 0.1f));
            DrawRect(new Rect2(mid - 270 * part, top + 38, 540 * part, 3), Duel.Clock < 3.5f ? Arena.Theirs : Arena.Accent);
        }
        Text(_medium, $"ROUND {Duel.Round}", new Vector2(mid, top + 62), 13, Dim, spacing: 3);

        // Whose turn it is, and what is left in the magazine.
        var mine = Duel.Shooter == Side.Left;
        if (shooting || Duel.Phase == Phase.Swap)
        {
            var tint = mine ? Arena.Mine : Arena.Theirs;
            var y = Touching ? 150f : size.Y - 96;
            Plate(new Rect2(mid - 150, y - 28, 300, 80));
            Text(_bold, mine ? "YOUR SHOT" : "DODGE", new Vector2(mid, y), 20, tint, spacing: 4);
            for (var i = 0; i < Duel.Magazine; i++)
            {
                var x = mid - 40 + i * 40;
                var live = i < Duel.Bullets;
                var brass = live ? new Color(0.85f, 0.66f, 0.3f) : new Color(1, 1, 1, 0.14f);
                DrawRect(new Rect2(x - 6, y + 20, 12, 22), brass);
                DrawCircle(new Vector2(x, y + 20), 6, live ? new Color(0.75f, 0.45f, 0.28f) : new Color(1, 1, 1, 0.14f));
            }
            if (mine) Text(_medium, Player.Kit.Weapon.Name, new Vector2(mid, y + 72), 13, Dim, spacing: 1);
        }

        // Stamina and stance. On a phone it sits at the top left, clear of the thumb stick.
        var left = 44f; var bottom = Touching ? 70f : size.Y - 62;
        Plate(new Rect2(left - 16, bottom - 36, 272, 72));
        Text(_bold, "STAMINA", new Vector2(left, bottom - 10), 12, Dim, HorizontalAlignment.Left, 2);
        DrawRect(new Rect2(left, bottom, 240, 8), new Color(1, 1, 1, 0.12f));
        var low = Player.Stamina < Player.RollCost;
        DrawRect(new Rect2(left, bottom, 240 * Player.Stamina, 8), low ? Arena.Theirs : Ink);
        DrawRect(new Rect2(left + 240 * Player.RollCost, bottom - 2, 1, 12), new Color(1, 1, 1, 0.5f));
        var stance = Player.Rolling ? "ROLLING" : Player.Aiming ? "AIMING" : Player.Stance switch { Stance.Crouch => "CROUCHED", Stance.Prone => "CRAWLING", _ => "STANDING" };
        Text(_bold, stance, new Vector2(left + 240, bottom - 10), 12, Ink, HorizontalAlignment.Right, 2);

        if (!Touching)
        {
            var hint = Padded ? mine ? "RIGHT STICK  aim     RT  fire     LEFT STICK  step aside" : "LEFT STICK  move     LT  sprint     A  roll     B  crouch     X  crawl"
                : mine ? $"MOUSE  aim     CLICK  fire     {_aside}  step aside" : $"{_walk}  move     SHIFT  sprint     SPACE  roll     {_crouch}  crouch     {_crawl}  crawl";
            Text(_medium, hint, new Vector2(size.X - 44, size.Y - 46), 14, Dim, HorizontalAlignment.Right);
        }

        // The banner: slides in, holds, fades.
        if (BannerAge < 2.2f && Banner != "")
        {
            var enter = Mathf.Clamp(BannerAge / 0.18f, 0, 1);
            var leave = Mathf.Clamp((2.2f - BannerAge) / 0.4f, 0, 1);
            var alpha = Mathf.Min(enter, leave);
            var y = size.Y * 0.34f + (1 - enter) * 18;
            Text(_bold, Banner, new Vector2(mid + 2, y + 3), 88, new Color(0, 0, 0, alpha * 0.55f), spacing: 8);
            Text(_bold, Banner, new Vector2(mid, y), 88, new Color(BannerColour, alpha), spacing: 8);
            if (Sub != "") Text(_medium, Sub, new Vector2(mid, y + 40), 21, new Color(Ink, alpha * 0.9f));
        }
    }

    /// <summary>The replay's own screen: dark bands above and below, the verdict, and the distance written beside the gap itself.</summary>
    private void Rerun(ReplayCard card, Vector2 size)
    {
        var mid = size.X / 2;
        // Everything is sized to the narrower of the screen's two measures, so it fits a tall window as well as a wide one.
        var scale = Mathf.Clamp(Mathf.Min(size.X / 1100, size.Y / 700), 0.45f, 1.2f);
        var band = size.Y * 0.085f;
        DrawRect(new Rect2(0, 0, size.X, band), new Color(0, 0, 0, 0.92f));
        DrawRect(new Rect2(0, size.Y - band, size.X, band), new Color(0, 0, 0, 0.92f));
        DrawRect(new Rect2(0, size.Y - band, size.X * Mathf.Clamp(card.Part, 0, 1), 2), new Color(Arena.Accent, 0.9f));
        var edge = 40 * scale + 6;
        DrawCircle(new Vector2(edge + 6 * scale, band / 2), 6 * scale, new Color(Arena.Theirs, 0.6f + 0.4f * Mathf.Sin(_time * 5)));
        Text(_bold, "REPLAY", new Vector2(edge + 22 * scale, band / 2 + 7 * scale), (int)(20 * scale), Ink, HorizontalAlignment.Left, 4);
        Text(_medium, Touching ? "Tap to skip" : Padded ? "Any button to skip" : "Any key or click to skip", new Vector2(size.X - edge, size.Y - band / 2 + 5 * scale), (int)(15 * scale), Dim, HorizontalAlignment.Right);
        if (card.Shown <= 0) return;

        var tint = card.Struck ? Arena.Theirs : Arena.Accent;
        if (card.Mark is { } mark && card.MarkText != "")
        {
            // A leader from the gap up to its measurement, kept on the screen.
            var at = new Vector2(Mathf.Clamp(mark.X + 70 * scale, 90 * scale, size.X - 90 * scale), Mathf.Clamp(mark.Y - 80 * scale, band + 40 * scale, size.Y - band - 20 * scale));
            DrawLine(mark, at + new Vector2(0, 8 * scale), new Color(Ink, 0.8f * card.Shown), 1.5f, true);
            DrawCircle(mark, 3.5f * scale, new Color(Ink, card.Shown));
            Text(_bold, card.MarkText, at + new Vector2(1, 1), (int)(26 * scale), new Color(0, 0, 0, 0.6f * card.Shown));
            Text(_bold, card.MarkText, at, (int)(26 * scale), new Color(Ink, card.Shown));
        }
        var y = size.Y - band - 78 * scale + (1 - card.Shown) * 14;
        var big = (int)(64 * scale);
        // A long headline on a narrow screen is brought down to fit.
        var wide = Spaced(_bold, 5).GetStringSize(card.Headline, HorizontalAlignment.Left, -1, big).X;
        if (wide > size.X - 2 * edge) big = (int)(big * (size.X - 2 * edge) / wide);
        Text(_bold, card.Headline, new Vector2(mid + 2, y + 3), big, new Color(0, 0, 0, 0.55f * card.Shown), spacing: 5);
        Text(_bold, card.Headline, new Vector2(mid, y), big, new Color(tint, card.Shown), spacing: 5);
        Text(_medium, card.Detail, new Vector2(mid, y + 36 * scale), (int)(21 * scale), new Color(Ink, 0.9f * card.Shown));
    }

    private void Purse(Vector2 size)
    {
        Plate(new Rect2(size.X - 250, 30, 210, 54));
        Text(_bold, "CREDITS", new Vector2(size.X - 232, 64), 12, Dim, HorizontalAlignment.Left, 2);
        Text(_bold, Profile.Credits.ToString("N0"), new Vector2(size.X - 58, 66), 24, Arena.Accent, HorizontalAlignment.Right);
        Text(_medium, $"{Profile.Wins} won of {Profile.Duels}", new Vector2(size.X - 58, 106), 13, Dim, HorizontalAlignment.Right);
    }

    private void Keys(Vector2 size)
    {
        var rows = Padded ? new[] { ("L STICK", "move"), ("LT", "sprint"), ("A", "roll"), ("B", "crouch"), ("X", "crawl"), ("R STICK", "aim"), ("RT", "fire"), ("START", "pause") } : new[] { (_walk, "move"), ("SHIFT", "sprint"), ("SPACE", "roll"), (_crouch, "crouch"), (_crawl, "crawl"), ("MOUSE", "aim and fire"), ("ESC", "pause") };
        var x = 46f; var y = size.Y - 46 - rows.Length * 24;
        Text(_bold, "CONTROLS", new Vector2(x, y - 14), 12, Dim, HorizontalAlignment.Left, 2);
        foreach (var (key, what) in rows)
        {
            y += 24;
            Text(_bold, key, new Vector2(x, y), 14, Ink, HorizontalAlignment.Left, 1);
            Text(_medium, what, new Vector2(x + 100, y), 14, Dim, HorizontalAlignment.Left);
        }
    }

    private void Plate(Rect2 rect)
    {
        _plate ??= new StyleBoxFlat { BgColor = Panel, BorderColor = Line, BorderWidthBottom = 1, BorderWidthTop = 1, BorderWidthLeft = 1, BorderWidthRight = 1, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6 };
        DrawStyleBox(_plate, rect);
    }

    private void Pips(Vector2 at, int direction, int won, int needed, Color colour)
    {
        for (var i = 0; i < needed; i++)
        {
            var centre = at + new Vector2(direction * i * 22, 0);
            if (i < won) DrawCircle(centre, 7, colour); else DrawArc(centre, 6.5f, 0, Mathf.Tau, 24, new Color(1, 1, 1, 0.35f), 1.5f, true);
        }
    }

    /// <summary>Small shields: filled for a plate still whole, hollow for one already broken.</summary>
    private void Plates(Vector2 at, int whole, int carried)
    {
        for (var i = 0; i < carried; i++)
        {
            var x = at.X + (i - (carried - 1) / 2f) * 16;
            var shape = new[] { new Vector2(x - 5, at.Y - 5), new Vector2(x + 5, at.Y - 5), new Vector2(x + 5, at.Y + 1), new Vector2(x, at.Y + 7), new Vector2(x - 5, at.Y + 1) };
            if (i < whole) DrawColoredPolygon(shape, new Color(0.8f, 0.82f, 0.85f)); else DrawPolyline(new[] { shape[0], shape[1], shape[2], shape[3], shape[4], shape[0] }, new Color(1, 1, 1, 0.3f), 1.2f, true);
        }
    }

    // Kept between frames. A font made afresh has to shape its text afresh as well, which was most of the cost of drawing the screen.
    private StyleBoxFlat? _plate;
    private readonly System.Collections.Generic.Dictionary<(Font, int), FontVariation> _spaced = new();

    private FontVariation Spaced(Font font, int spacing)
    {
        if (!_spaced.TryGetValue((font, spacing), out var made)) _spaced[(font, spacing)] = made = new FontVariation { BaseFont = font, SpacingGlyph = spacing };
        return made;
    }

    private void Text(Font font, string text, Vector2 at, int size, Color colour, HorizontalAlignment align = HorizontalAlignment.Center, int spacing = 0)
    {
        var drawn = spacing == 0 ? font : Spaced(font, spacing);
        var width = drawn.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var x = align switch { HorizontalAlignment.Center => at.X - width / 2, HorizontalAlignment.Right => at.X - width, _ => at.X };
        DrawString(drawn, new Vector2(x, at.Y), text, HorizontalAlignment.Left, -1, size, colour);
    }
}
