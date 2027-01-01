using System.Collections.Generic;
using Godot;
using Standoff.Rules;
using Side = Standoff.Rules.Side;

namespace Standoff;

/// <summary>Runs the duel: takes orders from the player and the computer, moves bullets, draws lasers, moves the camera.</summary>
public partial class Game : Node3D
{
    public const float BulletSpeed = 60, ChargeSeconds = 0.3f; // typical values, for the computer's rough sums
    private const float MouseSpeed = 0.0021f;
    private const uint ShotMask = Fighter.WorldLayer | Fighter.CoverLayer | Fighter.HurtLayer;

    private sealed class Bullet
    {
        public Vector3 At, Direction;
        public float Flown, Speed;
        public Side From;
        /// <summary>The number the recording knows this bullet by.</summary>
        public int Id;
        public MeshInstance3D Tracer = null!;
    }

    private sealed class Laser
    {
        public MeshInstance3D Beam = null!, Dot = null!;
        public OmniLight3D Light = null!;
        public StandardMaterial3D Material = null!;
        public Vector3 From, Direction, End, Lens;
        public bool On;
    }

    private Node3D _world = null!;
    private Arena _arena = null!;
    private Hud _hud = null!;
    private Touch _touch = null!;
    private bool _touching;
    private const string SavePath = "user://profile.json", FreshPath = "user://profile.new.json", DamagedPath = "user://profile.damaged.json";
    private bool _unreadable;
    private const float TouchSpeed = 0.0034f;
    /// <summary>How fast a gamepad's stick turns the aim at its rim, in radians a second, and the part of its middle that is ignored.</summary>
    private const float PadSpeed = 1.5f, PadDead = 0.2f;
    private bool _trigger;
    private Sfx _sfx = null!;
    private Camera3D _camera = null!;
    private readonly Fighter?[] _fighters = new Fighter?[2];
    private readonly Bot?[] _bots = new Bot?[2];
    private readonly Laser[] _lasers = { new(), new() };
    private readonly float[] _charge = new float[2];
    private readonly List<Bullet> _bullets = new();
    private Duel _duel = new();
    private Vector3 _eye = new(0, 4, 14), _look = new(0, 1.2f, 0);
    private float _fov = 60, _time, _slow, _shake, _aimed;
    private bool _click, _rollKey, _crouch, _prone, _simulated, _watching;
    private string _shots = "", _pose = "";
    private float _shotClock;
    private int _shotCount, _frames = 13;
    private ulong _seed;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _world = new Node3D { ProcessMode = ProcessModeEnum.Pausable };
        AddChild(_world);
        _arena = new Arena();
        _world.AddChild(_arena);
        _camera = new Camera3D { Fov = _fov, Near = 0.08f, Far = 120 };
        AddChild(_camera);
        _camera.MakeCurrent();
        _sfx = new Sfx();
        AddChild(_sfx);
        var layer = new CanvasLayer();
        AddChild(layer);
        Profile = Read();
        _touch = new Touch { Visible = false };
        layer.AddChild(_touch);
        _hud = new Hud { Profile = Profile };
        // The menu opens on the opponent and the fighter chosen last time. A match with nothing drawn is no one's choice.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--sim") < 0) { _hud.Level = Mathf.Clamp(Profile.Opponent, 0, Bot.Levels.Length - 1); _hud.Pick = Profile.Fighter; }
        layer.AddChild(_hud);
        _touch.Fire += () => _click = true;
        _touch.Roll += () => _rollKey = true;
        _touch.Crouch += () => { _crouch = !_crouch; _prone = false; };
        _touch.Crawl += () => { _prone = !_prone; _crouch = false; };
        _touch.Pause += () => Pause(true);
        _touch.Aim += drag => Turn(drag * TouchSpeed);
        _touch.Tap += () => _show?.Timeline.Skip();
        _hud.Kept += () => { Save(); Hush(); };
        _hud.Pressed += () => _sfx.Play("click", -6);
        _hud.Changed += () => { Save(); if (_hud.Screen is Screen.Menu or Screen.Armoury) Cast(_hud.Pick); };
        _touching = DisplayServer.IsTouchscreenAvailable();
        Input.JoyConnectionChanged += Unplugged;
        // Godot lets a gamepad move about the menus but has no button of its own for pressing what it is on.
        InputMap.ActionAddEvent("ui_accept", new InputEventJoypadButton { ButtonIndex = JoyButton.A, Device = -1 });
        _hud.Start += Begin;
        _hud.Resume += () => Pause(false);
        _hud.Leave += ToMenu;
        _hud.Quit += () => GetTree().Quit();
        for (var i = 0; i < 2; i++) BuildLaser(_lasers[i]);
        Cast(_hud.Pick);

        // Two ways to run without a person: a whole match played fast with nothing drawn, and a watched match that saves pictures.
        foreach (var argument in OS.GetCmdlineUserArgs())
        {
            if (argument == "--sim") _simulated = true;
            if (argument.StartsWith("--level="))
            {
                // Read as anything else it would quietly be the easiest opponent, whatever was meant.
                if (!int.TryParse(argument[8..], out var asked) || asked < 0 || asked >= Bot.Levels.Length)
                {
                    GD.PrintErr($"{argument} is not a level. Give --level=0, --level=1 or --level=2.");
                    GetTree().Quit(2);
                    return;
                }
                _hud.Level = asked;
            }
            if (argument.StartsWith("--seed=") && (!ulong.TryParse(argument[7..], out _seed) || _seed == 0))
            {
                // A seed that cannot be read would quietly play some other match than the one asked for.
                GD.PrintErr($"{argument} is not a seed. Give a whole number above zero, such as --seed=7.");
                GetTree().Quit(2);
                return;
            }
            if (argument.StartsWith("--shots=")) { _shots = argument[8..]; _watching = true; }
            if (argument == "--menu") _watching = false;
            // Lets the phone controls be tried on a computer, with the mouse standing in for a finger.
            if (argument == "--touch") { _touching = true; Input.EmulateTouchFromMouse = true; }
            if (argument.StartsWith("--credits=")) Profile.Credits = Mathf.Max(0, argument[10..].ToInt());
            if (argument.StartsWith("--frames=")) _frames = argument[9..].ToInt();
            if (argument == "--play") CallDeferred(nameof(Begin));
            if (argument.StartsWith("--score=")) { Score.Compose().SaveToWav(argument[8..]); GetTree().Quit(); return; }
            if (argument == "--trailer") { _trailer = true; _watching = true; _hud.Level = 2; }
            if (argument.StartsWith("--from=")) _clock = argument[7..].ToFloat();
            if (argument.StartsWith("--until=")) _until = argument[8..].ToFloat();
            if (argument == "--armoury") { _hud.Screen = Screen.Armoury; }
            if (argument.StartsWith("--pose=")) { _pose = argument[7..]; _watching = false; _hud.Visible = false; foreach (var cover in _arena.Covers) cover.Visible = false; }
        }
        if (_simulated) { Engine.TimeScale = 8; Engine.PhysicsTicksPerSecond = 480; Engine.MaxPhysicsStepsPerFrame = 64; }
        _hud.Touching = _touching;
        _hud.Refresh();
        _camera.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        if (_trailer) { Roll(); return; }
        Hush();
        if (_simulated || _watching) Begin();
    }

    /// <summary>Puts the two fighters on the floor. The player's choice takes the left side; the other fighter is the opponent.</summary>
    private void Cast(int pick)
    {
        foreach (var old in _fighters) old?.QueueFree();
        var mason = (Name: "Mason", Female: false);
        var kira = (Name: "Kira", Female: true);
        var cast = pick == 0 ? new[] { mason, kira } : new[] { kira, mason };
        // The player wears olive and carries a green laser. The opponent wears khaki and carries a red one.
        var rival = Loadout.Rival(_hud.Level);
        for (var i = 0; i < 2; i++)
        {
            var fighter = new Fighter
            {
                FighterName = cast[i].Name, Female = cast[i].Female, Trim = i == 0 ? Arena.Mine : Arena.Theirs,
                Shirt = i == 0 ? new Color(0.2f, 0.23f, 0.15f) : new Color(0.46f, 0.39f, 0.27f),
                Trousers = i == 0 ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.2f, 0.2f, 0.19f),
                // With nothing drawn both sides are the computer, so both carry what the computer carries at that level.
                Kit = i == 0 ? (_trailer ? Loadout.Build(Weapon.Find("match"), 3, 3, 5, 5, 5) : _simulated ? rival : Profile.Loadout()) : rival,
            };
            _world.AddChild(fighter);
            _fighters[i] = fighter;
            fighter.Reset(Home((Side)i), i == 0 ? Vector3.Right : Vector3.Left);
            fighter.Armour();
            _lasers[i].Material.Emission = fighter.Trim;
            _lasers[i].Light.LightColor = fighter.Trim;
        }
        _hud.Player = _fighters[0]; _hud.Foe = _fighters[1];
    }

    /// <summary>The player's saved progress.</summary>
    public Profile Profile = new();

    private Profile Read()
    {
        // On systems that cannot replace a file in one step, stopping part way leaves only the new copy, which is complete.
        var path = FileAccess.FileExists(SavePath) ? SavePath : FreshPath;
        if (!FileAccess.FileExists(path)) return new Profile();
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        var profile = Profile.Load(file?.GetAsText(), out var readable);
        _unreadable = !readable;
        return profile;
    }

    /// <summary>Sets the volume of everything to the player's choice. The trailer is always recorded at full volume.</summary>
    private void Hush()
    {
        AudioServer.SetBusMute(0, Profile.Sound == Profile.SoundOff);
        AudioServer.SetBusVolumeDb(0, Profile.Sound == Profile.SoundQuiet ? -14 : 0);
    }

    private void Save()
    {
        if (_simulated || _watching) return;
        // A save that could not be read is kept under another name rather than written over: it may still be mended by hand.
        if (_unreadable && FileAccess.FileExists(SavePath)) DirAccess.RenameAbsolute(SavePath, DamagedPath);
        _unreadable = false;
        // Written in full beside the old save and then put in its place, so being closed half way through, or a full disk, costs nothing.
        bool written;
        using (var file = FileAccess.Open(FreshPath, FileAccess.ModeFlags.Write)) written = file != null && file.StoreString(Profile.Save());
        if (!written || DirAccess.RenameAbsolute(FreshPath, SavePath) != Error.Ok) GD.PushWarning("Progress could not be saved.");
    }

    /// <summary>Hide the pointer and take its movement as aim, on a computer. A phone has no pointer to hide.</summary>
    private void Grab(bool on) => Input.MouseMode = on && !_touching && !_simulated && !_watching ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;

    /// <summary>Turns the player's aim by an amount in radians: x to the right, y downwards.</summary>
    private void Turn(Vector2 by)
    {
        if (_hud.Screen != Screen.Play || _show != null || _bots[0] != null || _duel.Phase != Phase.Turn || _duel.Shooter != Side.Left) return;
        var player = Of(Side.Left);
        by *= Profile.AimSpeed;
        player.Aim = new Vector2(
            Mathf.Clamp(player.Aim.X - by.X, Mathf.Pi / 2 - 1.05f, Mathf.Pi / 2 + 1.05f),
            Mathf.Clamp(player.Aim.Y - by.Y, -0.5f, 0.4f));
    }

    public override void _Notification(int what)
    {
        if (_hud == null || _simulated || _watching) return;
        // Switching away from the game pauses it.
        if (what == NotificationApplicationFocusOut && _hud.Screen == Screen.Play) Pause(true);
        // The back button on Android goes a step back like Esc, and from the menu, where there is no further back to go, it leaves.
        if (what == NotificationWMGoBackRequest) { if (_hud.Screen == Screen.Menu) GetTree().Quit(); else Back(); }
    }

    /// <summary>One step back from wherever this is: out of play to the pause screen and in again, and from the other screens to the menu.</summary>
    private void Back()
    {
        switch (_hud.Screen)
        {
            case Screen.Play: Pause(true); break;
            case Screen.Paused: Pause(false); break;
            case Screen.Armoury: _hud.Screen = Screen.Menu; _hud.Refresh(); break;
            case Screen.Over: ToMenu(); break;
        }
    }

    private static Vector3 Home(Side side) => new(side == Side.Left ? -7.5f : 7.5f, 0, 0);
    private Fighter Of(Side side) => _fighters[(int)side]!;

    private void Begin()
    {
        Engine.TimeScale = _simulated ? 8 : 1; _slow = 0;
        GetTree().Paused = false;
        Wipe();
        // Four seconds of ticks: enough for the aim, the longest flight and the moment after.
        _recorder = new Recorder(Engine.PhysicsTicksPerSecond * 4);
        Cast(_hud.Pick);
        var level = Bot.Levels[_hud.Level];
        // A match with nothing drawn says which seed it was played from, so that the same match can be played again.
        if (_simulated && _seed == 0) _seed = (ulong)GD.Randi() + 1;
        if (_simulated) GD.Print($"SEED {_seed}");
        if (_seed != 0) GD.Seed(_seed);
        _bots[0] = _simulated || _watching ? new Bot(level, Side.Left, _seed == 0 ? 0 : _seed * 2 + 1) : null;
        _bots[1] = new Bot(level, Side.Right, _seed == 0 ? 0 : _seed * 2 + 2);
        _duel = new Duel();
        _duel.Changed += Changed;
        _hud.Duel = _duel; _hud.Screen = Screen.Play; _hud.Refresh();
        _duel.StartMatch(GD.Randf() < 0.5f ? Side.Left : Side.Right);
        Grab(true);
    }

    private void ToMenu()
    {
        _duel.Stop();
        Wipe();
        GetTree().Paused = false; Engine.TimeScale = 1;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _arena.Restore();
        Cast(_hud.Pick);
        _hud.Screen = Screen.Menu; _hud.Refresh();
    }

    private void Pause(bool on)
    {
        if (_hud.Screen is not (Screen.Play or Screen.Paused)) return;
        GetTree().Paused = on;
        _hud.Screen = on ? Screen.Paused : Screen.Play; _hud.Refresh();
        Grab(!on);
        _touch.Release();
        // The pads are put away at once: no tick runs while paused to do it, and a thumb on FIRE or ROLL would be carried out on return.
        if (on) _touch.Visible = false;
    }

    private void Changed(Phase phase)
    {
        var mine = _duel.Shooter == Side.Left;
        if (_simulated) GD.Print($"[{_time:0.0}s] round {_duel.Round} turn {_duel.Turn}: {phase}, shooter {_duel.Shooter}, score {_duel.Score(Side.Left)}-{_duel.Score(Side.Right)}");
        switch (phase)
        {
            case Phase.Intro:
                _arena.Restore();
                // Each round is recorded from its own beginning.
                _recorder.Clear(); _tape = 0; _decider = 0;
                for (var i = 0; i < 2; i++) { _fighters[i]!.Reset(Home((Side)i), i == 0 ? Vector3.Right : Vector3.Left); _charge[i] = 0; }
                _crouch = _prone = false;
                _hud.Say($"ROUND {_duel.Round}", mine ? "You shoot first" : $"{Of(Side.Right).FighterName} shoots first", Colors.White);
                _sfx.Play("tick");
                break;
            case Phase.Turn:
                Of(_duel.Shooter).SetAiming(true);
                Of(Duel.Other(_duel.Shooter)).SetAiming(false);
                AimAt(Of(_duel.Shooter), Of(Duel.Other(_duel.Shooter)));
                _crouch = _prone = false; _click = false; _aimed = 0;
                _hud.Say(mine ? "YOUR SHOT" : "DODGE", mine ? "Three bullets. Make one count." : "Watch the laser. Move before it fires.", mine ? Arena.Accent : Arena.Theirs);
                _sfx.Play("go");
                break;
            case Phase.Swap:
                Of(Side.Left).SetAiming(false); Of(Side.Right).SetAiming(false);
                _hud.Say(mine ? "MISSED" : "SURVIVED", mine ? "Now it is their turn" : "Now it is your turn", Colors.White);
                Decide();
                break;
            case Phase.RoundOver:
                Of(Side.Left).SetAiming(false); Of(Side.Right).SetAiming(false);
                var won = _duel.RoundWinner == Side.Left;
                _hud.Say(won ? "HIT" : "YOU'RE DOWN", $"{_duel.Score(Side.Left)} to {_duel.Score(Side.Right)}", won ? Arena.Accent : Arena.Theirs);
                Decide();
                // The fall is slowed as it happens, unless a replay is about to show it slowed instead.
                if (!_simulated && _decider == 0) { Engine.TimeScale = 0.25f; _slow = _trailer ? 1.6f : 1.1f; }
                break;
            case Phase.MatchOver:
                if (_simulated)
                {
                    GD.Print($"RESULT {_duel.MatchWinner} wins {_duel.Score(Side.Left)}-{_duel.Score(Side.Right)} after {_duel.Round} rounds, {_time:0}s of play");
                    GetTree().Quit();
                    return;
                }
                if (_trailer) { CallDeferred(nameof(Begin)); return; }
                _hud.Pay = Profile.Reward(_duel.MatchWinner == Side.Left, _duel.Score(Side.Left), _hud.Level);
                Save();
                _hud.Screen = Screen.Over; _hud.Refresh();
                Input.MouseMode = Input.MouseModeEnum.Visible;
                _sfx.Play(_duel.MatchWinner == Side.Left ? "win" : "lose");
                break;
        }
    }

    private static void AimAt(Fighter shooter, Fighter target)
    {
        var to = target.Centre - (shooter.GlobalPosition + new Vector3(0, 1.42f, 0));
        shooter.Aim = new Vector2(Mathf.Atan2(to.X, to.Z), Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()));
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_show != null && _hud.Screen == Screen.Play)
        {
            // Anything pressed during a replay skips it, and is not also taken as an order. Esc still pauses.
            var escape = @event is InputEventKey { PhysicalKeycode: Key.Escape } or InputEventJoypadButton { ButtonIndex: JoyButton.Start };
            if (!escape)
            {
                if (@event is InputEventKey { Pressed: true, Echo: false } or InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true } or InputEventJoypadButton { Pressed: true })
                {
                    _show.Timeline.Skip();
                    GetViewport().SetInputAsHandled();
                }
                return;
            }
        }
        if (@event is InputEventJoypadButton { Pressed: true } pad) Press(pad.ButtonIndex);
        if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            switch (key.PhysicalKeycode)
            {
                case Key.Escape: Back(); break;
                // The keys for the body are orders only while the duel is running. Pressed on the pause screen or a menu
                // they would otherwise wait there, and be carried out the moment play went on.
                case Key.Space when _hud.Screen == Screen.Play: _rollKey = true; break;
                case Key.C when _hud.Screen == Screen.Play: _crouch = !_crouch; _prone = false; break;
                case Key.X or Key.Z when _hud.Screen == Screen.Play: _prone = !_prone; _crouch = false; break;
                // With the keyboard on a button, Enter presses that button instead.
                case Key.Enter when _hud.Screen is Screen.Menu or Screen.Over && GetViewport().GuiGetFocusOwner() == null: Begin(); break;
            }
        }
        if (_hud.Screen != Screen.Play || _bots[0] != null) return;
        var shooting = _duel.Phase == Phase.Turn && _duel.Shooter == Side.Left;
        if (_touching) return;
        if (@event is InputEventMouseMotion motion && shooting && Input.MouseMode == Input.MouseModeEnum.Captured) Turn(motion.Relative * MouseSpeed);
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (Input.MouseMode != Input.MouseModeEnum.Captured) Grab(true);
            else if (shooting) _click = true;
        }
    }

    /// <summary>A gamepad that goes away, or whose battery runs out, lets go of everything and pauses the game.</summary>
    private void Unplugged(long device, bool connected)
    {
        if (connected) return;
        System.Array.Clear(_axes);
        if (_hud.Screen == Screen.Play && !_simulated && !_watching) Pause(true);
    }

    public override void _ExitTree() => Input.JoyConnectionChanged -= Unplugged;

    /// <summary>A button on a gamepad. In the menus the stick and the cross move about and A presses, as the arrow keys and Enter do.</summary>
    private void Press(JoyButton button)
    {
        if (button == JoyButton.Start || (button == JoyButton.B && _hud.Screen != Screen.Play)) { Back(); return; }
        if (button == JoyButton.A && _hud.Screen is Screen.Menu or Screen.Over && GetViewport().GuiGetFocusOwner() == null) { Begin(); return; }
        if (_hud.Screen != Screen.Play) return;
        switch (button)
        {
            case JoyButton.A: _rollKey = true; break;
            case JoyButton.B: _crouch = !_crouch; _prone = false; break;
            case JoyButton.X: _prone = !_prone; _crouch = false; break;
        }
    }

    /// <summary>Where each stick and trigger was last reported to be. Followed on every screen, so one let go on a menu is not still pushed in play.</summary>
    private readonly float[] _axes = new float[(int)JoyAxis.Max];

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventJoypadMotion motion && motion.Axis is >= 0 and < JoyAxis.Max) _axes[(int)motion.Axis] = motion.AxisValue;
        // The hints follow whichever was used last. A stick's small stirrings at rest are not use.
        if (@event is InputEventJoypadButton || (@event is InputEventJoypadMotion moved && Mathf.Abs(moved.AxisValue) > 0.5f)) _hud.Padded = true;
        else if (@event is InputEventKey or InputEventMouseButton or InputEventMouseMotion) _hud.Padded = false;
    }

    private System.Numerics.Vector2 Axes(JoyAxis x, JoyAxis y) => new(_axes[(int)x], _axes[(int)y]);

    /// <summary>Takes a tick's aim and trigger from a gamepad, if there is one.</summary>
    private void Padded(float dt)
    {
        var turn = Stick.Aim(Axes(JoyAxis.RightX, JoyAxis.RightY), PadDead);
        if (turn != System.Numerics.Vector2.Zero) Turn(new Vector2(turn.X, turn.Y) * PadSpeed * dt);
        // One pull of the trigger is one shot, however long it is held.
        var pulled = _axes[(int)JoyAxis.TriggerRight] > 0.5f;
        if (pulled && !_trigger && _duel.Phase == Phase.Turn && _duel.Shooter == Side.Left) _click = true;
        _trigger = pulled;
    }

    private Orders FromKeys()
    {
        var player = Of(Side.Left);
        // The camera looks down the hall, so forward is +X and right is +Z.
        var wish = new Vector3(
            (Input.IsPhysicalKeyPressed(Key.W) || Input.IsPhysicalKeyPressed(Key.Up) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.S) || Input.IsPhysicalKeyPressed(Key.Down) ? 1 : 0), 0,
            (Input.IsPhysicalKeyPressed(Key.D) || Input.IsPhysicalKeyPressed(Key.Right) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) || Input.IsPhysicalKeyPressed(Key.Left) ? 1 : 0)).LimitLength(1);
        var sprint = Input.IsPhysicalKeyPressed(Key.Shift);
        // On a phone the stick gives the same thing: up the screen is forward, and its rim is a sprint.
        if (_touching) { wish = new Vector3(-_touch.Move.Y, 0, _touch.Move.X); sprint = _touch.Sprint; }
        var stick = Stick.Shape(Axes(JoyAxis.LeftX, JoyAxis.LeftY), PadDead);
        if (stick != System.Numerics.Vector2.Zero) { wish = new Vector3(-stick.Y, 0, stick.X); sprint |= _axes[(int)JoyAxis.TriggerLeft] > 0.5f; }
        if (sprint && wish != Vector3.Zero) _crouch = _prone = false;
        var orders = new Orders
        {
            Wish = wish, Sprint = sprint, Fire = _click, Roll = _rollKey,
            RollDirection = wish != Vector3.Zero ? wish : new Vector3(0, 0, player.Facing.Z >= 0 ? 1 : -1),
            Stance = _prone ? Stance.Prone : _crouch ? Stance.Crouch : Stance.Stand,
        };
        if (orders.Roll) _crouch = _prone = false;
        _click = _rollKey = false;
        return orders;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (GetTree().Paused) return;
        var dt = (float)delta;
        _time += dt;
        if (_trailer && _stage != "") { Staged(dt); return; }
        // While a replay is showing, the duel waits exactly where it was.
        if (_show == null && _hud.Screen is Screen.Play or Screen.Over)
        {
            _tape += dt;
            _duel.Tick(dt);
            Trace();
            if (_bots[0] == null) Padded(dt);
            for (var i = 0; i < 2; i++)
            {
                var side = (Side)i;
                var me = Of(side); var foe = Of(Duel.Other(side));
                var orders = _bots[i] != null ? _bots[i]!.Think(me, foe, _duel, Look(side), dt) : FromKeys();
                Obey(side, me, orders, dt);
            }
            Fly(dt);
            Tape(dt);
            if (_simulated && _time > 900) { GD.PrintErr("The match did not finish."); GetTree().Quit(1); }
        }
        else if (_show == null)
        {
            if (_pose != "") Pose();
            foreach (var fighter in _fighters) fighter?.Drive(_pose is "crawl" or "run" ? Vector3.Right : Vector3.Zero, _pose == "run", delta);
            if (_pose is "crawl" or "run") _fighters[0]!.GlobalPosition = Home(Side.Left);
            Trace();
        }
        for (var i = 0; i < 2; i++)
        {
            // A gun held out at arm's length is never quite still.
            var fighter = _fighters[i]!; var drift = fighter.Kit.Sway;
            fighter.Sway = new Vector2(Mathf.Sin(_time * 1.9f + i * 2.1f) + 0.5f * Mathf.Sin(_time * 4.3f + i), Mathf.Sin(_time * 2.6f + i * 1.3f) + 0.5f * Mathf.Sin(_time * 5.1f)) * drift * 0.66f;
        }
        var me0 = Of(Side.Left);
        _touch.Visible = (_touching && _hud.Screen == Screen.Play && _bots[0] == null) || _phone;
        _touch.Shooting = _duel.Phase == Phase.Turn && _duel.Shooter == Side.Left;
        _touch.Crouched = _crouch; _touch.Prone = _prone;
        _touch.RollReady = Mathf.Clamp(me0.Stamina / me0.RollCost, 0, 1);
        var danger = Look(Side.Left);
        _hud.Locked = _duel.Phase == Phase.Turn && _duel.Shooter == Side.Right && danger.LaserMiss < 0.9f;
        _hud.Charging = danger.FoeCharging;
    }

    private void Obey(Side side, Fighter me, Orders orders, float dt)
    {
        var i = (int)side;
        if (me.Aiming)
        {
            if (orders.Fire && _charge[i] <= 0 && _duel.Fire())
            {
                _charge[i] = me.Kit.Squeeze;
                _sfx.Play("charge", side == Side.Left ? -6 : -2);
            }
            if (_charge[i] > 0)
            {
                _charge[i] -= dt;
                if (_charge[i] <= 0) Shoot(side, me, dt);
            }
        }
        else
        {
            me.SetStance(orders.Stance);
            // Like walking, rolling waits for the turn. One begun in the countdown would also carry a shooter rolling into their own shot.
            if (orders.Roll && _duel.Phase == Phase.Turn && me.Roll(orders.RollDirection)) _sfx.Play("roll", -8);
        }
        me.Drive(_duel.Phase == Phase.Turn ? orders.Wish : Vector3.Zero, orders.Sprint, dt);
    }

    private void Shoot(Side side, Fighter me, float dt)
    {
        var laser = _lasers[(int)side];
        var steel = new StandardMaterial3D { AlbedoColor = Colors.Black, EmissionEnabled = true, Emission = new Color(1f, 0.92f, 0.7f), EmissionEnergyMultiplier = 9 };
        var tracer = new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.018f, Height = 1.4f, Material = steel } };
        _world.AddChild(tracer);
        // The bullet is at the muzzle as this tick begins, and is moved for the first time before the tick ends.
        var id = _recorder.Fire(side, _tape - dt, laser.From.ToRules(), laser.Direction.ToRules(), me.Kit.Velocity);
        _bullets.Add(new Bullet { At = laser.From, Direction = laser.Direction, From = side, Tracer = tracer, Speed = me.Kit.Velocity, Id = id });
        me.Fired();
        _sfx.Play("shot", side == Side.Left ? -3 : 0, (float)GD.RandRange(0.94, 1.06));
        _shake = side == Side.Left ? 0.05f : 0.02f;
        var flash = new OmniLight3D { LightColor = new Color(1f, 0.85f, 0.55f), LightEnergy = 7, OmniRange = 5, Position = laser.From };
        _world.AddChild(flash);
        var fade = flash.CreateTween();
        fade.TweenProperty(flash, "light_energy", 0f, 0.09f);
        fade.TweenCallback(Callable.From(flash.QueueFree));
    }

    /// <summary>Moves every bullet one step and settles what it struck.</summary>
    private void Fly(float dt)
    {
        var space = GetWorld3D().DirectSpaceState;
        for (var i = _bullets.Count - 1; i >= 0; i--)
        {
            var bullet = _bullets[i];
            var next = bullet.At + bullet.Direction * bullet.Speed * dt;
            var query = PhysicsRayQueryParameters3D.Create(bullet.At, next, ShotMask);
            query.CollideWithAreas = true;
            // In the trailer's staged scenes the fighter being filmed cannot be hit, so the scene can run to its end.
            var spared = new Godot.Collections.Array<Rid> { Of(bullet.From).HurtRid };
            if (_stage != "") spared.Add(Of(Side.Left).HurtRid);
            query.Exclude = spared;
            var struck = space.IntersectRay(query);
            bullet.Flown += bullet.Speed * dt;
            var over = false;
            if (struck.Count > 0)
            {
                var at = struck["position"].AsVector3();
                var what = struck["collider"].AsGodotObject();
                over = true;
                if (what is Area3D area && area.HasMeta("fighter"))
                {
                    var victim = (Fighter)area.GetMeta("fighter").AsGodotObject();
                    if (victim.Absorb())
                    {
                        // The plate took it. The round goes on, one plate fewer.
                        Sparks(at, -bullet.Direction, new Color(1f, 0.8f, 0.45f), 26);
                        _sfx.Play("hit", -2, 1.5f);
                        _shake = 0.08f;
                        if (victim == Of(Side.Left)) _hud.Say("PLATE BROKEN", victim.Plates > 0 ? $"{victim.Plates} left" : "Nothing left to stop the next one", Arena.Accent);
                        _recorder.Land(bullet.Id, at.ToRules(), (-bullet.Direction).ToRules(), Outcome.Plate);
                        _duel.Landed(false);
                    }
                    else
                    {
                        victim.Hit(Of(bullet.From).GlobalPosition);
                        Sparks(at, -bullet.Direction, new Color(0.5f, 0.05f, 0.04f), 30);
                        _sfx.Play("hit", 2);
                        _shake = 0.14f;
                        _recorder.Land(bullet.Id, at.ToRules(), (-bullet.Direction).ToRules(), Outcome.Hit);
                        _duel.Landed(true);
                    }
                }
                else
                {
                    if (what is Cover cover) { if (cover.Take(bullet.Direction)) _sfx.Play("break", 0); else _sfx.Play("hit", -8, 1.6f); }
                    else _sfx.Play("tick", -4, 0.6f);
                    Sparks(at, struck["normal"].AsVector3(), new Color(1f, 0.8f, 0.45f), 18);
                    _recorder.Land(bullet.Id, at.ToRules(), struck["normal"].AsVector3().ToRules(), what is Cover ? Outcome.Cover : Outcome.Yard, what is Cover hid ? _arena.Covers.IndexOf(hid) : -1);
                    _duel.Landed(false);
                }
            }
            else if (bullet.Flown > 70) { over = true; _recorder.Land(bullet.Id, next.ToRules(), default, Outcome.Gone); _duel.Landed(false); }

            if (over) { bullet.Tracer.QueueFree(); _bullets.RemoveAt(i); continue; }
            bullet.At = next;
            Lay(bullet.Tracer, next - bullet.Direction * 0.7f, bullet.Direction, 1);
        }
    }

    private void Sparks(Vector3 at, Vector3 normal, Color colour, int amount, float pace = 1)
    {
        var material = new StandardMaterial3D { AlbedoColor = Colors.Black, EmissionEnabled = true, Emission = colour, EmissionEnergyMultiplier = 6 };
        var sparks = new CpuParticles3D
        {
            Amount = amount, Lifetime = 0.5f, OneShot = true, Explosiveness = 0.95f, Direction = normal, Spread = 55,
            InitialVelocityMin = 2, InitialVelocityMax = 8, Gravity = new Vector3(0, -12, 0), ScaleAmountMin = 0.4f, ScaleAmountMax = 1,
            Mesh = new BoxMesh { Size = new Vector3(0.03f, 0.03f, 0.03f), Material = material }, Position = at, Emitting = true, SpeedScale = pace,
        };
        _world.AddChild(sparks);
        GetTree().CreateTimer(1.2 / pace).Timeout += sparks.QueueFree;
    }

    /// <summary>Works out where each laser goes. The beam is the truth: a bullet follows exactly this line.</summary>
    private void Trace()
    {
        var space = GetWorld3D().DirectSpaceState;
        for (var i = 0; i < 2; i++)
        {
            var me = _fighters[i]; var laser = _lasers[i];
            laser.On = me != null && me.Aiming && !me.Down && _duel.Phase == Phase.Turn && _stage != "guns";
            laser.Beam.Visible = laser.Dot.Visible = laser.Light.Visible = laser.On;
            if (!laser.On || me == null) continue;
            var exclude = new Godot.Collections.Array<Rid> { me.HurtRid };
            // First where the aim lands, then the line from the muzzle to that point.
            // Looked for from the shoulder: with the arm pushed into the back of a crate, a line begun at the gun would
            // start inside the crate and go through it.
            var forward = me.AimDirection;
            var far = me.Shoulder + forward * 80;
            var aim = PhysicsRayQueryParameters3D.Create(me.Shoulder, far, ShotMask);
            aim.CollideWithAreas = true; aim.Exclude = exclude;
            var found = space.IntersectRay(aim);
            var target = found.Count > 0 ? found["position"].AsVector3() : far;
            laser.From = me.Muzzle.GlobalPosition;
            laser.Direction = (target - laser.From).Normalized();
            // Something nearer than the muzzle would turn that line back on the shooter. The shot then starts just short of it.
            if ((target - laser.From).Dot(forward) < 0.1f) { laser.From = target - forward * 0.05f; laser.Direction = forward; }
            var lens = laser.Lens = me.Lens.GlobalPosition;
            var line = PhysicsRayQueryParameters3D.Create(laser.From, laser.From + laser.Direction * 80, ShotMask);
            line.CollideWithAreas = true; line.Exclude = exclude;
            var end = space.IntersectRay(line);
            laser.End = end.Count > 0 ? end["position"].AsVector3() : laser.From + laser.Direction * 80;

            Shine(laser, lens, laser.End, laser.Direction, _charge[i] > 0);
        }
    }

    /// <summary>Draws one laser: from the sight under the barrel to the very spot the bullet will strike, brighter while the trigger is squeezed.</summary>
    private static void Shine(Laser laser, Vector3 lens, Vector3 end, Vector3 direction, bool charging)
    {
        var beam = end - lens;
        Lay(laser.Beam, lens + beam / 2, beam.Normalized(), beam.Length(), charging ? 1.8f : 1);
        laser.Material.EmissionEnergyMultiplier = charging ? 9 : 3.5f;
        laser.Dot.GlobalPosition = end - direction * 0.02f;
        laser.Light.GlobalPosition = end - direction * 0.15f;
        laser.Light.LightEnergy = charging ? 1.6f : 0.8f;
    }

    /// <summary>Lays a mesh whose long axis is Y along a direction.</summary>
    private static void Lay(Node3D node, Vector3 middle, Vector3 direction, float length, float thickness = 1)
    {
        var side = direction.Cross(Mathf.Abs(direction.Y) > 0.95f ? Vector3.Right : Vector3.Up).Normalized();
        var third = side.Cross(direction).Normalized();
        node.GlobalTransform = new Transform3D(new Basis(side * thickness, direction * length, third * thickness), middle);
    }

    private void BuildLaser(Laser laser)
    {
        laser.Material = new StandardMaterial3D { AlbedoColor = Colors.Black, EmissionEnabled = true, EmissionEnergyMultiplier = 4.5f };
        laser.Beam = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.004f, BottomRadius = 0.004f, Height = 1, RadialSegments = 6, Rings = 1, Material = laser.Material }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        laser.Dot = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.022f, Height = 0.044f, Material = laser.Material }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        laser.Light = new OmniLight3D { OmniRange = 0.7f, LightEnergy = 0.8f, Visible = false };
        _world.AddChild(laser.Beam); _world.AddChild(laser.Dot); _world.AddChild(laser.Light);
    }

    /// <summary>What one side can see of the other right now.</summary>
    private Sight Look(Side side)
    {
        var me = Of(side); var foe = Of(Duel.Other(side));
        var sight = new Sight { Covers = _arena.Covers, LaserMiss = 99, FoeCharging = _charge[(int)Duel.Other(side)] > 0 };
        var query = PhysicsRayQueryParameters3D.Create(me.Shoulder, foe.Centre, ShotMask);
        query.CollideWithAreas = true;
        query.Exclude = new Godot.Collections.Array<Rid> { me.HurtRid };
        var found = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (found.Count > 0)
        {
            var what = found["collider"].AsGodotObject();
            sight.Sees = what is Area3D area && area.HasMeta("fighter");
            sight.Blocker = what as Cover;
        }
        var laser = _lasers[(int)Duel.Other(side)];
        if (laser.On)
        {
            var along = Mathf.Max(0, (me.Centre - laser.From).Dot(laser.Direction));
            // A laser stopped by cover short of this fighter is no threat.
            if (along <= laser.From.DistanceTo(laser.End) + 0.6f)
            {
                var nearest = laser.From + laser.Direction * along;
                sight.LaserMiss = nearest.DistanceTo(me.Centre);
                sight.LaserAway = ((me.Centre - nearest) with { Y = 0 }).Normalized();
            }
        }
        return sight;
    }

    public override void _Process(double delta)
    {
        var real = (float)delta / (float)Mathf.Max(Engine.TimeScale, 0.01);
        if (_slow > 0 && !_simulated)
        {
            _slow -= real;
            if (_slow <= 0) Engine.TimeScale = 1;
        }
        if (_show != null) { if (!GetTree().Paused) Screening(real); }
        else if (_trailer) Direct(real); else Film(real);
        if (_shots != "") Snap(real);
    }

    /// <summary>Chooses the camera for the moment and eases towards it.</summary>
    private void Film(float dt)
    {
        var player = _fighters[0]; var foe = _fighters[1];
        if (player == null || foe == null) return;
        // Between physics steps the fighters are drawn part way along; the camera follows the same in-between position.
        var here = player.GetGlobalTransformInterpolated().Origin; var there = foe.GetGlobalTransformInterpolated().Origin;
        Vector3 eye, look; float fov = 60;
        var turn = _duel.Phase == Phase.Turn || _duel.Phase == Phase.Swap;
        if (_pose != "")
        {
            var front = _shotCount % 2 == 0;
            eye = here + (front ? new Vector3(1.5f, 1.45f, 1.1f) : new Vector3(0.3f, 1.4f, 1.9f)); look = here + new Vector3(0.2f, 1.15f, 0); fov = 50; dt = 1;
        }
        else if (_hud.Screen is Screen.Menu or Screen.Armoury)
        {
            var swing = Mathf.Sin(_time * 0.12f);
            eye = new Vector3(swing * 7, 2.6f, 13.5f); look = new Vector3(swing * 1.5f, 1.3f, 0); fov = 48;
        }
        else if (_duel.Phase is Phase.RoundOver or Phase.MatchOver && _duel.RoundWinner != null)
        {
            var fallen = Of(Duel.Other(_duel.RoundWinner!.Value)).GlobalPosition;
            eye = fallen + new Vector3(fallen.X < 0 ? 3.4f : -3.4f, 1.5f, 5.2f); look = fallen + new Vector3(0, 0.6f, 0); fov = 46;
        }
        else if (!turn)
        {
            eye = new Vector3(-13.5f + Mathf.Sin(_time * 0.5f), 3.4f, 5.5f); look = new Vector3(2, 1.1f, 0); fov = 56;
        }
        else if (player.Aiming)
        {
            // Over the right shoulder, looking down the laser.
            var direction = player.AimDirection;
            var right = direction.Cross(Vector3.Up).Normalized();
            var origin = here + new Vector3(0, 1.55f, 0);
            eye = origin - direction * 2.3f + right * 0.62f + Vector3.Up * 0.18f;
            look = origin + direction * 14; fov = 50;
        }
        else
        {
            // Behind and above, so the player sees themself, their cover and the laser coming in.
            eye = here + new Vector3(-4.8f, 2.7f, 0);
            look = new Vector3(here.X + 7, 0.9f, Mathf.Lerp(here.Z, there.Z, 0.35f)); fov = 62;
        }
        // The hall has a back wall. Rather than pass through it the camera rises.
        var limit = -Arena.HalfLength - 0.2f;
        if (eye.X < limit && _hud.Screen == Screen.Play && turn) { eye.Y += (limit - eye.X) * 0.55f; eye.X = limit; }
        // Nor may it sit inside a crate or behind a barrier: if something stands between the player's head and the camera, the camera comes in front of it.
        if (_hud.Screen == Screen.Play && turn && _pose == "")
        {
            var head = here + new Vector3(0, 1.5f, 0);
            var blocked = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(head, eye, Fighter.WorldLayer | Fighter.CoverLayer));
            if (blocked.Count > 0)
            {
                var wall = blocked["position"].AsVector3();
                eye = wall + (head - wall).Normalized() * 0.3f;
                eye.Y = Mathf.Max(eye.Y, head.Y + 0.25f);
            }
        }

        // Once the camera has settled behind the gun it follows the aim exactly, with no easing to feel like lag.
        if (player.Aiming && turn) _aimed += dt; else _aimed = 0;
        var ease = _aimed > 0.45f ? 1 : 1 - Mathf.Exp(-(player.Aiming && turn ? 12f : 6f) * dt);
        _eye = _eye.Lerp(eye, ease); _look = _look.Lerp(look, ease); _fov = Mathf.Lerp(_fov, fov, ease);
        _shake = Mathf.MoveToward(_shake, 0, dt * 0.5f);
        var jolt = new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), 0) * _shake;
        _camera.GlobalPosition = _eye + jolt;
        _camera.LookAt(_look, Vector3.Up);
        _camera.Fov = _fov;
    }

    /// <summary>Holds the player in one pose so it can be looked at closely.</summary>
    private void Pose()
    {
        var player = _fighters[0]!;
        switch (_pose)
        {
            case "aim": player.SetAiming(true); break;
            case "crouch": player.SetStance(Stance.Crouch); break;
            case "prone" or "crawl": player.SetStance(Stance.Prone); break;
            case "roll": if (!player.Rolling) { player.Roll(Vector3.Back); } player.GlobalPosition = Home(Side.Left); break;
            case "down": if (!player.Down) player.Hit(Vector3.Zero); break;
        }
    }

    private async void Snap(float dt)
    {
        _shotClock -= dt;
        if (_shotClock > 0) return;
        _shotClock = _pose != "" ? 0.9f : 1.5f;
        var number = _shotCount++;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_shots}/shot-{number:00}.png");
        if (number >= (_pose != "" ? 3 : _frames)) GetTree().Quit();
    }
}
