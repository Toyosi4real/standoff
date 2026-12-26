using System;
using System.Collections.Generic;
using Godot;
using Standoff.Rules;
using Side = Standoff.Rules.Side;

namespace Standoff;

/// <summary>
/// The four-minute trailer. It is the real game filmed by a scripted director: some parts are live matches between two
/// computer players, some are staged so a particular move is on screen when its title is, and every cut lands on the beat.
/// </summary>
public partial class Game
{
    private bool _trailer, _phone;
    private string _stage = "";
    private float _clock, _until = Score.Length, _stageTime, _cutClock;
    private string _rig = "wide", _scene = "";
    private int _cut, _shotIndex;
    private Promo _promo = null!;
    private Vector3? _stageTarget;
    private Node3D _studio = null!;
    private readonly List<Node3D> _display = new();
    private AudioStreamPlayer _music = null!;
    private Bullet? _followed;

    /// <summary>Starts the trailer: music, graphics, and the first scene.</summary>
    private void Roll()
    {
        _hud.Visible = false;
        var layer = new CanvasLayer { Layer = 5 };
        AddChild(layer);
        _promo = new Promo();
        layer.AddChild(_promo);
        BuildStudio();
        _music = new AudioStreamPlayer { Stream = Score.Compose(), VolumeDb = -3 };
        AddChild(_music);
        _music.Play(_clock);
        _sfx.Gain = -7;
        Cast(0);
    }

    /// <summary>A dark corner well above the yard where the guns are shown on their own.</summary>
    private void BuildStudio()
    {
        _studio = new Node3D { Position = new Vector3(0, 60, 0) };
        _world.AddChild(_studio);
        var matte = new StandardMaterial3D { AlbedoColor = new Color(0.05f, 0.05f, 0.055f), Roughness = 0.9f };
        _studio.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8, 0.1f, 8), Material = matte }, Position = new Vector3(0, -0.22f, 0) });
        _studio.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8, 6, 0.1f), Material = matte }, Position = new Vector3(0, 0, -1.4f) });
        _studio.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8, 0.1f, 8), Material = matte }, Position = new Vector3(0, 1.6f, 0) });
        _studio.AddChild(new SpotLight3D { Position = new Vector3(-0.5f, 0.7f, 0.7f), LightEnergy = 2.6f, SpotRange = 4, SpotAngle = 40, LightColor = new Color(1f, 0.93f, 0.82f), ShadowEnabled = true });
        _studio.AddChild(new OmniLight3D { Position = new Vector3(0.5f, 0.3f, -0.35f), LightEnergy = 2.2f, OmniRange = 2.5f, LightColor = new Color(0.6f, 0.75f, 1f) });
        _studio.GetChild<SpotLight3D>(3).LookAtFromPosition(new Vector3(-0.5f, 0.7f, 0.7f), Vector3.Zero, Vector3.Up);
        _studio.AddChild(new OmniLight3D { Position = new Vector3(-0.3f, 0.1f, 0.6f), LightEnergy = 1.6f, OmniRange = 2.5f, LightColor = new Color(1f, 0.95f, 0.88f) });
        foreach (var weapon in Weapon.All)
        {
            var gun = Gun.Make(weapon, Arena.Mine);
            gun.Visible = false;
            _studio.AddChild(gun);
            _display.Add(gun);
        }
    }

    /// <summary>Which scene plays at each second, and how often it cuts, in beats.</summary>
    private static (string Scene, float Cut) Plan(float t) => t switch
    {
        < 16 => ("open", 8),
        < 24 => ("action", 1),
        < 64 => ("live", 4),
        < 104 => ("move", 4),
        < 128 => ("cover", 4),
        < 148.2f => ("guns", 99),
        < 168 => ("live", 3),
        < 196 => ("phone", 99),
        < 228 => ("live", 2),
        _ => ("end", 99),
    };

    private static readonly Dictionary<string, string[]> Rigs = new()
    {
        ["open"] = new[] { "crane", "face", "laser", "back" },
        ["action"] = new[] { "low", "face", "track", "shoulder", "low", "top", "track", "face" },
        ["live"] = new[] { "shoulder", "track", "face", "wide", "low", "laser", "shoulder", "top", "track", "crane" },
        ["move"] = new[] { "low", "track", "side", "shoulder" },
        ["cover"] = new[] { "cover", "shoulder", "low", "cover", "track", "side" },
        ["end"] = new[] { "crane" },
    };

    private void Direct(float real)
    {
        _clock += real;
        _promo.T = _clock;
        if (_clock >= _until) { GetTree().Quit(); return; }
        var (scene, cut) = Plan(_clock);
        if (scene != _scene) Enter(scene);
        _cutClock -= real;
        if (_cutClock <= 0 && Rigs.TryGetValue(scene, out var rigs))
        {
            _rig = rigs[_cut++ % rigs.Length];
            _cutClock += cut * Score.Beat;
            _promo.CutAt = _clock;
            _snap = true;
        }
        // A bullet in the air gets its own shot now and then, slowed right down.
        if (scene == "live" && _followed == null && _bullets.Count > 0 && _bullets[^1].Flown > 3.5f && _bullets[^1] != _passed && _slow <= 0 && (_passed = _bullets[^1]) != null && _shotIndex++ % 3 == 0) { _followed = _bullets[^1]; Engine.TimeScale = 0.12f; _promo.CutAt = _clock; _snap = true; }
        if (_followed != null && !_bullets.Contains(_followed)) { _followed = null; if (_slow <= 0) Engine.TimeScale = 1; _promo.CutAt = _clock; _snap = true; }
        Shoot3D(real, scene);
    }

    private bool _snap;
    private Bullet? _passed;

    private void Enter(string scene)
    {
        _scene = scene; _cut = 0; _cutClock = 0; _followed = null;
        Engine.TimeScale = 1; _slow = 0;
        _phone = scene == "phone";
        _hud.Visible = _phone; _hud.Touching = _phone;
        foreach (var gun in _display) gun.Visible = false;
        switch (scene)
        {
            case "live" or "phone":
                // The phone scene carries on with the match already being played, if there is one.
                if (_stage != "" || _duel.Phase is Phase.Idle or Phase.MatchOver) { _stage = ""; Begin(); }
                _hud.Visible = _phone;
                break;
            default:
                Stage(scene);
                break;
        }
    }

    /// <summary>Sets up a staged scene: the fighter on the left performs, the one on the right keeps a laser on them.</summary>
    private void Stage(string scene)
    {
        _stage = scene; _stageTime = 0; _stageTarget = null; _fired = 0;
        foreach (var bullet in _bullets) bullet.Tracer.QueueFree();
        _bullets.Clear();
        _arena.Restore();
        Cast(0);
        Arm();
        Of(Side.Right).SetAiming(scene != "guns" && scene != "end");
        AimAt(Of(Side.Right), Of(Side.Left));
    }

    /// <summary>A fresh magazine for the staged shooter.</summary>
    private void Arm()
    {
        _duel = new Duel();
        _duel.StartMatch(Side.Right);
        _duel.Tick(Duel.IntroSeconds + 0.01f);
        _hud.Duel = _duel;
    }

    private int _fired;

    private void Staged(float dt)
    {
        _stageTime += dt;
        var t = _stageTime;
        var player = Of(Side.Left); var foe = Of(Side.Right);
        if (_duel.Bullets == 0 && _duel.InFlight == 0) Arm();
        var orders = new Orders { Stance = Stance.Stand };
        var shots = Array.Empty<float>();
        Vector3 Z(float way) => new(0, 0, way);
        switch (_stage)
        {
            case "action":
                shots = new[] { 1.1f, 2.0f, 3.5f, 4.5f, 6.3f };
                if (t < 2) { orders.Wish = Z(1); orders.Sprint = true; }
                else if (t < 2.1f) { orders.Roll = true; orders.RollDirection = Z(-1); }
                else if (t < 4.5f) { orders.Wish = Z(-1); orders.Sprint = true; }
                else if (t < 4.6f) { orders.Roll = true; orders.RollDirection = Z(1); }
                else if (t < 5.9f) { orders.Stance = Stance.Crouch; orders.Wish = Z(1); }
                else { orders.Wish = Z(1); orders.Sprint = true; }
                break;
            case "move":
                shots = new[] { 3f, 6f, 10f, 12.5f, 15f, 32.5f, 34.3f, 36.1f, 37.9f };
                if (t < 8) orders.Wish = Z(t < 2 ? 1 : t < 5.5f ? -1 : 1);                                   // run
                else if (t < 16) { orders.Wish = Z(t < 10.2f ? -1 : t < 13 ? 1 : -1); orders.Sprint = true; }  // sprint
                else if (t < 24) { orders.Stance = Stance.Crouch; orders.Wish = t < 19 ? Z(1) : t < 20.5f ? Vector3.Zero : Z(-1); } // crouch
                else if (t < 32) { orders.Stance = Stance.Prone; orders.Wish = Z(t < 28 ? 1 : -1); }           // crawl
                else                                                                                           // roll
                {
                    var beat = (t - 32.6f) / 1.8f; var index = Mathf.FloorToInt(beat);
                    if (beat >= 0 && beat - index < 0.06f && index < 4) { orders.Roll = true; orders.RollDirection = Z(index % 2 == 0 ? -1 : 1); }
                    else orders.Wish = Z(Mathf.FloorToInt(Mathf.Max(beat, 0)) % 2 == 0 ? -1 : 1);
                }
                break;
            case "cover":
                shots = new[] { 3.0f, 4.6f, 10.0f, 16.5f, 18.0f, 20.5f, 22.4f };
                // Hide behind the barrier until it is shot away, then the sandbags, then the crates, then run.
                var barrier = _arena.Covers[2]; var bags = _arena.Covers[4]; var crates = _arena.Covers[1];
                if (t < 5.4f) { orders = Go(player, barrier.Spot, Stance.Crouch); _stageTarget = Middle(barrier); }
                else if (t < 10.8f) { orders = Go(player, bags.Spot, Stance.Prone); _stageTarget = t > 8 ? Middle(bags) : null; }
                else if (t < 18.6f) { orders = Go(player, crates.Spot, Stance.Stand); _stageTarget = t > 14.5f ? Middle(crates) : null; }
                else { _stageTarget = null; orders.Wish = Z(t < 21 ? -1 : 1); orders.Sprint = true; }
                break;
        }
        // The shooter keeps the laser on the target, a little behind it, as a person would.
        var target = _stageTarget ?? player.Centre + player.Velocity * 0.22f;
        var to = target - foe.AimOrigin;
        var ease = 1 - Mathf.Exp(-9 * dt);
        foe.Aim = new Vector2(Mathf.LerpAngle(foe.Aim.X, Mathf.Atan2(to.X, to.Z), ease), Mathf.Lerp(foe.Aim.Y, Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()), ease));
        var fire = _fired < shots.Length && t >= shots[_fired];
        if (fire) _fired++;
        for (var i = 0; i < 2; i++) _fighters[i]!.Sway = Vector2.Zero;
        Trace();
        Obey(Side.Left, player, orders, dt);
        Obey(Side.Right, foe, new Orders { Fire = fire }, dt);
        Fly(dt);

        static Vector3 Middle(Cover cover) => cover.GlobalPosition + new Vector3(0, cover.Size.Y * 0.5f, 0);
        static Orders Go(Fighter who, Vector3 where, Stance there)
        {
            var away = (where - who.GlobalPosition) with { Y = 0 };
            return away.Length() < 0.3f ? new Orders { Stance = there } : new Orders { Wish = away.Normalized(), Sprint = away.Length() > 2, Stance = Stance.Stand };
        }
    }

    /// <summary>Places the camera for the current shot.</summary>
    private void Shoot3D(float dt, string scene)
    {
        var player = _fighters[0]; var foe = _fighters[1];
        if (player == null || foe == null) return;
        var left = player.GetGlobalTransformInterpolated().Origin; var right = foe.GetGlobalTransformInterpolated().Origin;
        // In a live match the camera's subject is whoever is shooting or dodging; in a staged scene the left fighter is the star.
        var live = _stage == "";
        var shooter = live && _duel.Shooter == Side.Left ? player : foe;
        var dodger = shooter == player ? foe : player;
        var from = shooter == player ? left : right; var at = dodger == player ? left : right;
        var towards = ((from - at) with { Y = 0 }).Normalized();
        var across = new Vector3(0, 0, 1);
        var drift = new Vector3(Mathf.Sin(_clock * 0.7f), Mathf.Sin(_clock * 0.9f) * 0.5f, Mathf.Cos(_clock * 0.6f)) * 0.06f;
        Vector3 eye, look; var fov = 50f;
        var rig = _rig;
        if (_followed != null) rig = "bullet";
        else if (live && _duel.Phase == Phase.RoundOver && _duel.RoundWinner != null) rig = "fallen";
        if (scene == "phone") { Film(dt); return; }
        if (scene == "guns")
        {
            // Each gun in turn, turning slowly under the light.
            var index = Mathf.Clamp((int)((_clock - 130.4f) / 4.4f), 0, 3);
            if (_clock < 130.4f) index = 0;
            for (var i = 0; i < _display.Count; i++)
            {
                _display[i].Visible = i == index;
                _display[i].Position = new Vector3(i >= 2 ? -0.1f : -0.06f, 0.03f, 0);
                _display[i].Rotation = new Vector3(0, Mathf.Pi / 2 - 0.55f + (_clock - 130.4f - index * 4.4f) * 0.26f, 0);
            }
            var home = _studio.GlobalPosition;
            _camera.GlobalPosition = home + new Vector3(0.2f, 0.08f, 0.86f);
            _camera.LookAt(home + new Vector3(0.2f, -0.02f, 0), Vector3.Up);
            _camera.Fov = 30;
            return;
        }
        switch (rig)
        {
            case "crane":
                var rise = scene == "open" ? Mathf.Clamp(_clock / 4, 0, 1) : 0.5f + 0.5f * Mathf.Sin(_clock * 0.15f);
                eye = new Vector3(-3 + rise * 5, 9 - rise * 4.5f, 17 - rise * 3); look = new Vector3(0, 0.8f, 0); fov = 44; break;
            case "wide":
                eye = new Vector3(Mathf.Sin(_clock * 0.3f) * 5, 2.6f, 13.2f); look = new Vector3(0, 1.1f, 0); fov = 46; break;
            case "top":
                eye = new Vector3(0.01f, 19, 0.5f); look = Vector3.Zero; fov = 52; break;
            case "shoulder":
                var aim = shooter.AimDirection; var side = aim.Cross(Vector3.Up).Normalized();
                eye = from + new Vector3(0, 1.6f, 0) - aim * 1.9f + side * 0.6f; look = from + new Vector3(0, 1.5f, 0) + aim * 14; fov = 46; break;
            case "face":
                // In front of the gun, a little to one side: the muzzle and the laser come towards the lens.
                var out_ = shooter.AimDirection with { Y = 0 };
                eye = from + out_.Normalized() * 2.1f + across * 0.75f + new Vector3(0, 1.45f, 0); look = from + new Vector3(0, 1.42f, 0); fov = 34; break;
            case "laser":
                // A long lens from behind the one being aimed at, straight back up the beam.
                eye = at - towards * 2.6f + new Vector3(0, 1.9f, 0.5f); look = from + new Vector3(0, 1.4f, 0); fov = 20; break;
            case "back":
                eye = left + new Vector3(-1.5f, 1.7f, 0.7f); look = right + new Vector3(0, 1.2f, 0); fov = 38; break;
            case "track":
                // Between the two, looking at the one who has to move.
                eye = at + towards * 3.4f + across * 1.1f + new Vector3(0, 1.15f, 0); look = at + new Vector3(0, 0.95f, 0); fov = 42; break;
            case "low":
                eye = at + new Vector3(towards.X * 0.8f, 0.32f, 3.4f); look = at + new Vector3(0, 0.75f, 0); fov = 48; break;
            case "side":
                eye = new Vector3(at.X + towards.X * 1.5f, 1.3f, Arena.HalfWidth + 3.5f); look = at + new Vector3(0, 0.9f, 0); fov = 30; break;
            case "cover":
                var hide = _stageTime < 5.4f ? _arena.Covers[2] : _stageTime < 10.8f ? _arena.Covers[4] : _arena.Covers[1];
                eye = hide.GlobalPosition + new Vector3(2.6f, 0.9f, 1.9f); look = hide.GlobalPosition + new Vector3(0, hide.Size.Y * 0.5f, 0); fov = 44; break;
            case "bullet":
                var bullet = _followed!;
                var beside = bullet.Direction.Cross(Vector3.Up).Normalized();
                eye = bullet.At - bullet.Direction * 2.2f + beside * 0.7f + new Vector3(0, 0.35f, 0); look = bullet.At + bullet.Direction * 6; fov = 52; _snap = true; break;
            case "fallen":
                var down = Of(Duel.Other(_duel.RoundWinner!.Value)).GlobalPosition;
                eye = down + new Vector3(down.X < 0 ? 3.0f : -3.0f, 1.2f, 4.2f); look = down + new Vector3(0, 0.5f, 0); fov = 40; break;
            default:
                eye = new Vector3(0, 3, 14); look = Vector3.Zero; break;
        }
        // Stay out of the containers at each end and off the ground.
        eye.X = Mathf.Clamp(eye.X, -Arena.HalfLength - 0.4f, Arena.HalfLength + 0.4f);
        eye.Y = Mathf.Max(eye.Y, 0.22f);
        eye.Z = Mathf.Max(eye.Z, -Arena.HalfWidth + 0.3f);
        if (rig is "track" or "face" or "shoulder" or "back")
        {
            // And never inside a crate: if something solid is between the subject and the lens, the lens comes in front of it.
            var subject = (rig is "track" ? at : from) + new Vector3(0, 1.4f, 0);
            var blocked = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(subject, eye, Fighter.WorldLayer | Fighter.CoverLayer));
            if (blocked.Count > 0) eye = blocked["position"].AsVector3() + (subject - eye).Normalized() * 0.3f;
        }
        eye += drift;
        var ease = _snap ? 1 : 1 - Mathf.Exp(-7 * dt);
        _snap = false;
        _eye = _eye.Lerp(eye, ease); _look = _look.Lerp(look, ease); _fov = Mathf.Lerp(_fov, fov, ease);
        _shake = Mathf.MoveToward(_shake, 0, dt * 0.5f);
        _camera.GlobalPosition = _eye + new Vector3((float)GD.RandRange(-1.0, 1.0), (float)GD.RandRange(-1.0, 1.0), 0) * _shake;
        if (_eye.DistanceSquaredTo(_look) > 0.01f) _camera.LookAt(_look, Mathf.Abs((_look - _eye).Normalized().Y) > 0.98f ? Vector3.Forward : Vector3.Up);
        _camera.Fov = _fov;
    }
}
