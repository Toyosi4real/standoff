using System.Collections.Generic;
using Godot;
using Standoff.Rules;
using Side = Standoff.Rules.Side;

namespace Standoff;

/// <summary>The rules measure space with .NET's own vectors, so they need no engine. These carry points across.</summary>
public static class Space
{
    public static System.Numerics.Vector3 ToRules(this Vector3 v) => new(v.X, v.Y, v.Z);
    public static Vector3 ToGodot(this System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);
}

/// <summary>
/// The deciding-shot replay. Every tick of a round is written to a short recording; when a shot settles the round or the
/// turn, the last moments are shown again from that recording, slowed down, from a camera that travels beside the bullet.
/// Nothing is played again: the fighters, lasers, cover and bullets are simply put where the recording says they were.
/// </summary>
public partial class Game
{
    /// <summary>How long before the trigger broke a replay begins, and how long after the shot was settled the duel runs on before it is shown.</summary>
    private const float ReplayLead = 0.75f, ReplayTail = 0.3f;

    private sealed class Showing
    {
        public Clip Clip = null!;
        public Timeline Timeline = null!;
        public Director Director = null!;
        public Node3D Stage = null!;
        public MeshInstance3D[] Tracers = null!;
        public MeshInstance3D Trail = null!, Gap = null!;
        public float Before, Watched;
        public bool Cut = true;
    }

    private Recorder _recorder = new();
    private Showing? _show;
    private float _tape, _replayIn;
    private int _decider;

    /// <summary>Writes this tick to the recording, and starts the replay once the moment after a deciding shot has been recorded too.</summary>
    private void Tape(float dt)
    {
        if (_trailer) return;
        var frame = new Frame { Time = _tape, Left = Of(Side.Left).Capture(), Right = Of(Side.Right).Capture(), LeftBeam = Beam(0), RightBeam = Beam(1) };
        for (var i = 0; i < _arena.Covers.Count; i++) frame.SetCover(i, _arena.Covers[i].Left);
        _recorder.Add(frame);
        if (_decider == 0) return;
        if (_simulated)
        {
            // With nothing drawn there is no replay to show, but how close the shot came is still worth a line.
            var verdict = _recorder.Cut(_decider, 0)?.Verdict;
            if (verdict != null) GD.Print($"[{_time:0.0}s] deciding shot: {verdict.Value.Headline}. {verdict.Value.Detail}");
            _decider = 0;
            return;
        }
        _replayIn -= dt;
        if (_replayIn <= 0) Open();
    }

    private BeamFrame Beam(int side)
    {
        var laser = _lasers[side];
        return new BeamFrame { On = laser.On, Squeezing = _charge[side] > 0, Lens = laser.Lens.ToRules(), End = laser.End.ToRules() };
    }

    /// <summary>A turn or a round has just ended. If a bullet ended it, that bullet is marked for a replay.</summary>
    private void Decide()
    {
        _decider = 0;
        if (_trailer || _hud.Screen != Screen.Play) return;
        var shot = _recorder.Latest(_tape, 0.05f);
        if (shot == null || (!_simulated && !Profile.Shows(shot.Outcome))) return;
        _decider = shot.Id; _replayIn = ReplayTail;
    }

    /// <summary>Stops the duel where it is and begins showing the marked shot again.</summary>
    private void Open()
    {
        var clip = _recorder.Cut(_decider, ReplayLead);
        _decider = 0;
        if (clip == null) return;
        Engine.TimeScale = 1; _slow = 0;
        var view = GetViewport().GetVisibleRect().Size;
        var show = new Showing
        {
            Clip = clip, Timeline = new Timeline(clip),
            Director = new Director(clip, _arena.Solids, _arena.Covers.ConvertAll(cover => cover.Bounds), view.X / Mathf.Max(view.Y, 1)),
            // Placed every drawn frame, not every tick, so the engine must not smooth between ticks as well.
            Stage = new Node3D { PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off },
        };
        show.Before = show.Timeline.Time;
        AddChild(show.Stage);
        var steel = new StandardMaterial3D { AlbedoColor = Colors.Black, EmissionEnabled = true, Emission = new Color(1f, 0.92f, 0.7f), EmissionEnergyMultiplier = 9 };
        show.Tracers = new MeshInstance3D[clip.Shots.Count];
        for (var i = 0; i < show.Tracers.Length; i++)
        {
            // Slowed down, the bullet is a short streak and not the long one the eye sees at full speed.
            show.Tracers[i] = new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.02f, Height = 0.44f, Material = steel }, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            show.Stage.AddChild(show.Tracers[i]);
        }
        var smoke = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1f, 0.95f, 0.85f, 0.3f) };
        show.Trail = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.006f, BottomRadius = 0.006f, Height = 1, RadialSegments = 6, Rings = 1, Material = smoke }, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        var chalk = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.96f, 0.95f, 0.92f), NoDepthTest = true };
        show.Gap = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.007f, BottomRadius = 0.007f, Height = 1, RadialSegments = 6, Rings = 1, Material = chalk }, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        show.Stage.AddChild(show.Trail); show.Stage.AddChild(show.Gap);

        foreach (var fighter in _fighters) fighter!.Rewind(true);
        foreach (var bullet in _bullets) bullet.Tracer.Visible = false;
        // Pieces of cover still in the air belong to the present, not to the moment being shown.
        foreach (var piece in GetTree().GetNodesInGroup(Cover.Debris)) if (piece is Node3D debris) debris.Visible = false;
        foreach (var laser in _lasers) Smooth(laser, false);
        _touch.Watching = true;
        _show = show;
        Screening(0);
    }

    private static void Smooth(Laser laser, bool on)
    {
        foreach (var part in new Node3D[] { laser.Beam, laser.Dot, laser.Light })
        {
            part.PhysicsInterpolationMode = on ? PhysicsInterpolationModeEnum.Inherit : PhysicsInterpolationModeEnum.Off;
            if (on) part.ResetPhysicsInterpolation();
        }
    }

    /// <summary>Moves the replay on by a drawn frame and puts everything where the recording has it at that moment.</summary>
    private void Screening(float real)
    {
        var show = _show!; var clip = show.Clip;
        show.Watched += real;
        show.Timeline.Advance(real);
        if (show.Timeline.Done) { Close(); return; }
        var time = show.Timeline.Time;
        var frame = clip.Sample(time);
        for (var i = 0; i < 2; i++)
        {
            _fighters[i]!.Pose(frame.Body((Side)i), show.Cut);
            var beam = frame.Beam((Side)i); var laser = _lasers[i];
            laser.Beam.Visible = laser.Dot.Visible = laser.Light.Visible = beam.On;
            if (!beam.On) continue;
            var lens = beam.Lens.ToGodot(); var end = beam.End.ToGodot();
            if (lens.DistanceSquaredTo(end) > 1e-4f) Shine(laser, lens, end, (end - lens).Normalized(), beam.Squeezing);
        }
        for (var i = 0; i < _arena.Covers.Count; i++) _arena.Covers[i].Display(frame.CoverLeft(i), !show.Cut);

        for (var i = 0; i < clip.Shots.Count; i++)
        {
            var shot = clip.Shots[i];
            var at = shot.At(time).ToGodot(); var direction = shot.Direction.ToGodot(); var muzzle = shot.Muzzle.ToGodot();
            var flying = time >= shot.Time && time < shot.EndTime;
            show.Tracers[i].Visible = flying;
            if (flying) Lay(show.Tracers[i], at - direction * Mathf.Min(0.22f, at.DistanceTo(muzzle)), direction, 1);
            // The flash, the strike and their sounds come as the replay passes the moments they happened.
            if (show.Before < shot.Time && time >= shot.Time) Report(shot);
            if (show.Before < shot.EndTime && time >= shot.EndTime) Strike(shot);
            if (shot.Id != clip.Deciding.Id) continue;
            // A faint line back to the barrel shows the path the deciding bullet has taken.
            var flown = at.DistanceTo(muzzle);
            show.Trail.Visible = flown > 0.05f;
            if (show.Trail.Visible) Lay(show.Trail, muzzle + direction * flown / 2, direction, flown);
        }

        // Once the shot is decided, a line is drawn across the gap between the bullet and the body.
        var verdict = clip.Verdict;
        var decided = show.Timeline.Beat >= Beat.Verdict;
        var near = verdict.OnPath.ToGodot(); var body = verdict.OnBody.ToGodot();
        var measured = !verdict.Struck && near.DistanceTo(body) > 0.01f;
        show.Gap.Visible = decided && measured;
        if (show.Gap.Visible) Lay(show.Gap, (near + body) / 2, (body - near).Normalized(), near.DistanceTo(body));

        // The director's places are already clear of everything solid, so the camera goes straight to them.
        var view = GetViewport().GetVisibleRect().Size;
        var (eye, look) = show.Director.At(time, view.X / Mathf.Max(view.Y, 1));
        _eye = eye.ToGodot(); _look = look.ToGodot(); _fov = Director.Fov; _shake = 0;
        _camera.GlobalPosition = _eye;
        if (_eye.DistanceSquaredTo(_look) > 0.01f) _camera.LookAt(_look, Mathf.Abs((_look - _eye).Normalized().Y) > 0.98f ? Vector3.Forward : Vector3.Up);
        _camera.Fov = _fov;

        Vector2? mark = null;
        var middle = (near + body) / 2;
        if (decided && measured && !_camera.IsPositionBehind(middle)) mark = _camera.UnprojectPosition(middle);
        var shown = !decided ? 0 : show.Timeline.Beat == Beat.Verdict ? Mathf.Clamp(show.Timeline.Held / 0.25f, 0, 1) : 1;
        _hud.Replay = new Hud.ReplayCard(verdict.Headline, verdict.Detail, verdict.Struck, shown, mark, verdict.Distance.ToLowerInvariant(), show.Watched / show.Timeline.Length);
        show.Before = time; show.Cut = false;
    }

    /// <summary>The muzzle flash and the report of a shot, as the replay reaches it.</summary>
    private void Report(Shot shot)
    {
        var flash = new OmniLight3D { LightColor = new Color(1f, 0.85f, 0.55f), LightEnergy = 7, OmniRange = 5, Position = shot.Muzzle.ToGodot() };
        _show!.Stage.AddChild(flash);
        flash.CreateTween().TweenProperty(flash, "light_energy", 0f, 0.3f);
        _sfx.Play("shot", shot.From == Side.Left ? -5 : -3, 0.55f);
    }

    /// <summary>Whatever a bullet did where it stopped, as the replay reaches it.</summary>
    private void Strike(Shot shot)
    {
        var at = shot.End.ToGodot(); var normal = shot.Normal.ToGodot();
        if (normal.LengthSquared() < 0.01f) normal = -shot.Direction.ToGodot();
        switch (shot.Outcome)
        {
            case Outcome.Hit: Sparks(at, normal, new Color(0.5f, 0.05f, 0.04f), 30, 0.35f); _sfx.Play("hit", 0, 0.6f); break;
            case Outcome.Plate: Sparks(at, normal, new Color(1f, 0.8f, 0.45f), 26, 0.35f); _sfx.Play("hit", -3, 0.9f); break;
            case Outcome.Cover: Sparks(at, normal, new Color(1f, 0.8f, 0.45f), 18, 0.35f); _sfx.Play(_arena.Covers[shot.Struck].Left == 0 ? "break" : "hit", -4, 0.7f); break;
            case Outcome.Yard: Sparks(at, normal, new Color(1f, 0.8f, 0.45f), 18, 0.35f); _sfx.Play("tick", -6, 0.4f); break;
        }
    }

    /// <summary>Ends the replay and puts the duel back exactly as its last recorded tick left it.</summary>
    private void Close()
    {
        var show = _show;
        if (show == null) return;
        _show = null;
        show.Stage.QueueFree();
        var last = show.Clip.Last;
        for (var i = 0; i < 2; i++)
        {
            _fighters[i]!.Pose(last.Body((Side)i), true);
            _fighters[i]!.Rewind(false);
        }
        foreach (var cover in _arena.Covers) cover.Display(cover.Left, false);
        foreach (var bullet in _bullets) bullet.Tracer.Visible = true;
        foreach (var laser in _lasers)
        {
            laser.Beam.Visible = laser.Dot.Visible = laser.Light.Visible = false;
            Smooth(laser, true);
        }
        // Whatever was pressed to skip, or pressed while watching, is not an order for the duel.
        _touch.Watching = false;
        _click = _rollKey = false;
        _aimed = 0;
        _hud.Replay = null;
        // The result comes back on, as it was when the replay cut in.
        _hud.Say(_hud.Banner, _hud.Sub, _hud.BannerColour);
    }

    /// <summary>Drops any replay showing or waiting and any bullet still in the air, for when the match is left or begun again.</summary>
    private void Wipe()
    {
        Close();
        _decider = 0;
        foreach (var bullet in _bullets) bullet.Tracer.QueueFree();
        _bullets.Clear();
    }
}
