using System;
using System.Collections.Generic;
using System.Numerics;

namespace Standoff.Rules;

/// <summary>How a fighter is holding their body, as far as a bullet is concerned.</summary>
public enum Posture : byte { Stand, Crouch, Prone, Roll, Down }

/// <summary>What became of a bullet.</summary>
public enum Outcome : byte { Flying, Hit, Plate, Cover, Yard, Gone }

/// <summary>A box standing on the ground, turned about the vertical by <paramref name="Yaw"/> radians.</summary>
public readonly record struct Box(Vector3 Centre, Vector3 Half, float Yaw = 0)
{
    public Vector3 ToLocal(Vector3 point)
    {
        var d = point - Centre; var (s, c) = MathF.SinCos(Yaw);
        return new Vector3(d.X * c - d.Z * s, d.Y, d.X * s + d.Z * c);
    }

    public Vector3 ToWorld(Vector3 local)
    {
        var (s, c) = MathF.SinCos(Yaw);
        return Centre + new Vector3(local.X * c + local.Z * s, local.Y, -local.X * s + local.Z * c);
    }
}

/// <summary>The box a bullet has to pass through, for each posture. The game and the replay both read it from here.</summary>
public static class Hitbox
{
    /// <summary>The size of the box and how far its middle is above the feet.</summary>
    public static (Vector3 Size, float Centre) Of(Posture posture) => posture switch
    {
        Posture.Roll => (new Vector3(0.7f, 0.85f, 0.7f), 0.45f),
        Posture.Crouch => (new Vector3(0.6f, 1.12f, 0.6f), 0.56f),
        Posture.Prone => (new Vector3(0.62f, 0.42f, 1.75f), 0.21f),
        // Someone already down cannot be hit again.
        Posture.Down => (new Vector3(0.01f, 0.01f, 0.01f), 0.9f),
        _ => (new Vector3(0.56f, 1.8f, 0.46f), 0.9f),
    };

    public static Box At(Vector3 feet, float yaw, Posture posture)
    {
        var (size, centre) = Of(posture);
        return new Box(feet + new Vector3(0, centre, 0), size / 2, yaw);
    }
}

public static class Ballistics
{
    /// <summary>
    /// The shortest distance between the straight path from <paramref name="a"/> to <paramref name="b"/> and a box.
    /// Zero means the path passes through it. <paramref name="along"/> is how far down the path the nearest point is,
    /// from 0 to 1, and <paramref name="onBox"/> is the point of the box nearest to it.
    /// </summary>
    public static float Gap(Vector3 a, Vector3 b, Box box, out float along, out Vector3 onBox)
    {
        var p = box.ToLocal(a); var d = box.ToLocal(b) - p; var h = box.Half;
        // Outside the box the squared distance is a sum of squares, one for each side the point is beyond.
        // Which sides count changes only where the path crosses a face, so between crossings it is one parabola.
        Span<float> cuts = stackalloc float[8];
        var count = 0;
        cuts[count++] = 0; cuts[count++] = 1;
        for (var axis = 0; axis < 3; axis++)
        {
            if (MathF.Abs(d[axis]) < 1e-9f) continue;
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var t = (sign * h[axis] - p[axis]) / d[axis];
                if (t > 0 && t < 1) cuts[count++] = t;
            }
        }
        cuts[..count].Sort();
        var best = float.MaxValue; along = 0;
        for (var i = 0; i + 1 < count; i++)
        {
            var from = cuts[i]; var to = cuts[i + 1];
            var middle = (from + to) / 2;
            float squares = 0, slope = 0, rest = 0;
            for (var axis = 0; axis < 3; axis++)
            {
                var at = p[axis] + d[axis] * middle;
                if (MathF.Abs(at) <= h[axis]) continue;
                var beyond = p[axis] - MathF.Sign(at) * h[axis];
                squares += d[axis] * d[axis]; slope += 2 * d[axis] * beyond; rest += beyond * beyond;
            }
            // Where nothing changes along this stretch, its middle stands for all of it.
            var t = squares > 1e-12f ? Math.Clamp(-slope / (2 * squares), from, to) : middle;
            var distance = squares * t * t + slope * t + rest;
            if (distance < best) { best = distance; along = t; }
        }
        var nearest = p + d * along;
        onBox = box.ToWorld(Vector3.Clamp(nearest, -h, h));
        return MathF.Sqrt(MathF.Max(0, best));
    }

    /// <summary>How far a point is from a box. Zero inside it.</summary>
    public static float Gap(Vector3 point, Box box) => Gap(point, point, box, out _, out _);
}

/// <summary>One fighter at one tick: where they were, how they stood, and which moment of which animation was showing.</summary>
public struct BodyFrame
{
    public Vector3 Position;
    /// <summary>Which way the body is drawn facing, and which way its hit box is turned. They differ for a moment after a change of stance.</summary>
    public float Yaw, BoxYaw;
    /// <summary>How far the drawn body is lifted off the ground. Lying down uses it.</summary>
    public float Lift;
    public Posture Posture;
    public bool Aiming;
    public int Plates;
    public float Flash;
    public string Motion;
    public float MotionTime;

    public readonly Box Box => Hitbox.At(Position, BoxYaw, Posture);
}

/// <summary>A laser sight at one tick: the lens it leaves and the spot it lands on.</summary>
public struct BeamFrame
{
    public bool On, Squeezing;
    public Vector3 Lens, End;
}

/// <summary>Everything the replay needs to know about one tick of the duel.</summary>
public struct Frame
{
    public float Time;
    public BodyFrame Left, Right;
    public BeamFrame LeftBeam, RightBeam;
    /// <summary>How many more bullets each piece of cover can take, four bits apiece.</summary>
    public ulong Cover;

    public readonly BodyFrame Body(Side side) => side == Side.Left ? Left : Right;
    public readonly BeamFrame Beam(Side side) => side == Side.Left ? LeftBeam : RightBeam;
    public readonly int CoverLeft(int index) => (int)(Cover >> (index * 4) & 15);
    public void SetCover(int index, int left) => Cover = Cover & ~(15UL << (index * 4)) | (ulong)Math.Clamp(left, 0, 15) << (index * 4);
}

/// <summary>One bullet: where and when it left the barrel, and where and when it stopped.</summary>
/// <param name="Time">The moment it was at the muzzle. It has flown <c>Speed * (t - Time)</c> by any later moment t.</param>
/// <param name="Normal">Which way the surface it struck was facing.</param>
/// <param name="Struck">The piece of cover it struck, or -1.</param>
public sealed record Shot(int Id, Side From, float Time, Vector3 Muzzle, Vector3 Direction, float Speed)
{
    public Outcome Outcome { get; init; } = Outcome.Flying;
    public float EndTime { get; init; } = float.MaxValue;
    public Vector3 End { get; init; }
    public Vector3 Normal { get; init; }
    public int Struck { get; init; } = -1;

    public bool Landed => Outcome != Outcome.Flying;
    /// <summary>Where the bullet was at a moment. Before the shot it waits at the muzzle, and after landing it stays where it stopped.</summary>
    public Vector3 At(float time) => Muzzle + Direction * (Speed * (Math.Clamp(time, Time, EndTime) - Time));
}

/// <summary>
/// Keeps the last few seconds of a duel as it is played, tick by tick, so the deciding shot can be shown again
/// exactly as it happened. Old ticks are overwritten by new ones.
/// </summary>
public sealed class Recorder
{
    private const int ShotsKept = 8;
    private readonly Frame[] _frames;
    private readonly List<Shot> _shots = new();
    private int _start, _nextId = 1, _settled;

    public Recorder(int frames = 240)
    {
        if (frames < 2) throw new ArgumentOutOfRangeException(nameof(frames));
        _frames = new Frame[frames];
    }

    public int Capacity => _frames.Length;
    public int Count { get; private set; }
    public Frame this[int index] => _frames[(_start + index) % _frames.Length];

    public void Clear() { Count = 0; _start = 0; _shots.Clear(); _settled = 0; }

    public void Add(in Frame frame)
    {
        if (Count < _frames.Length) _frames[(_start + Count++) % _frames.Length] = frame;
        else { _frames[_start] = frame; _start = (_start + 1) % _frames.Length; }
    }

    /// <summary>A bullet left the barrel. Returns the number it is known by from now on.</summary>
    public int Fire(Side from, float time, Vector3 muzzle, Vector3 direction, float speed)
    {
        if (_shots.Count == ShotsKept) _shots.RemoveAt(0);
        _shots.Add(new Shot(_nextId, from, time, muzzle, direction, speed));
        return _nextId++;
    }

    /// <summary>A bullet stopped. Its landing time is worked out from how far it flew, so it falls between ticks as the bullet did.</summary>
    public void Land(int id, Vector3 at, Vector3 normal, Outcome outcome, int struck = -1)
    {
        var index = _shots.FindIndex(s => s.Id == id);
        if (index < 0 || outcome == Outcome.Flying) return;
        var shot = _shots[index];
        _shots[index] = shot with { Outcome = outcome, End = at, Normal = normal, Struck = struck, EndTime = shot.Time + Vector3.Distance(shot.Muzzle, at) / shot.Speed };
        _settled = id;
    }

    public Shot? Find(int id) => _shots.Find(s => s.Id == id);

    /// <summary>
    /// The bullet that has just settled something: the last one reported to have landed, if it landed within
    /// <paramref name="within"/> seconds of now. Two bullets can stop in the same tick, and the game asks the moment
    /// one of them ends the turn, so it is the order of the reports that tells which one that was, not the landing times.
    /// </summary>
    public Shot? Latest(float now, float within)
    {
        var latest = Find(_settled);
        return latest != null && now - latest.EndTime <= within ? latest : null;
    }

    /// <summary>
    /// Cuts out the piece of the recording around one shot: from <paramref name="lead"/> seconds before the trigger broke
    /// up to the newest tick. Null if the shot is unknown, still in the air, or was not recorded.
    /// </summary>
    public Clip? Cut(int id, float lead)
    {
        var shot = Find(id);
        if (shot == null || !shot.Landed || Count < 2) return null;
        var first = 0;
        while (first < Count - 2 && this[first + 1].Time <= shot.Time - lead) first++;
        var frames = new Frame[Count - first];
        for (var i = 0; i < frames.Length; i++) frames[i] = this[first + i];
        if (frames[^1].Time <= shot.Time) return null;
        var shots = _shots.FindAll(s => s.Time < frames[^1].Time && s.EndTime > frames[0].Time);
        return new Clip(frames, shots, shot);
    }
}

/// <summary>How close the deciding shot came, in words and in numbers.</summary>
/// <param name="Gap">The least distance between the bullet and the body it was meant for, in metres. Zero for a hit.</param>
/// <param name="Time">The moment of that least distance, or of the strike.</param>
/// <param name="OnPath">Where the bullet was then.</param>
/// <param name="OnBody">The nearest point of the body then.</param>
/// <param name="Height">How far above the target's feet <paramref name="OnBody"/> is.</param>
/// <param name="Posture">How the target was holding themself.</param>
public readonly record struct Verdict(Outcome Outcome, float Gap, float Time, Vector3 OnPath, Vector3 OnBody, float Height, Posture Posture)
{
    public bool Struck => Outcome is Outcome.Hit or Outcome.Plate;
    public int Centimetres => (int)MathF.Round(Gap * 100);

    /// <summary>The distance as a person would say it.</summary>
    public string Distance => Centimetres < 1 ? "UNDER 1 CM" : Centimetres < 100 ? $"{Centimetres} CM" : FormattableString.Invariant($"{Gap:0.0} M");

    /// <summary>The part of an upright body at this height.</summary>
    public string Zone => Posture != Posture.Stand ? "body" : Height >= 1.5f ? "head" : Height >= 1.05f ? "chest" : Height >= 0.8f ? "waist" : "legs";

    public string Headline => Outcome switch
    {
        Outcome.Hit => "HIT",
        Outcome.Plate => "STOPPED BY ARMOUR",
        Outcome.Cover => "STOPPED BY COVER",
        _ => $"MISSED BY {Distance}",
    };

    public string Detail
    {
        get
        {
            var up = FormattableString.Invariant($"{MathF.Max(0, Height):0.00} m up");
            var top = Hitbox.Of(Posture).Size.Y;
            return Outcome switch
            {
                Outcome.Hit => $"Struck the {Zone}, {up}",
                Outcome.Plate => $"The armour took it, {up}",
                Outcome.Cover => $"It was {Distance.ToLowerInvariant()} from the {Zone} when it stopped",
                // Over the top if the bullet was above the whole body, and nearest to the top of it.
                _ => OnPath.Y - (OnBody.Y - Height) > top + 0.005f && Height >= top - 0.01f ? (Posture == Posture.Stand ? "It passed over the head" : "It passed overhead") : $"It passed wide of the {Zone}",
            };
        }
    }
}

/// <summary>A piece of the recording around one shot, ready to be played back.</summary>
public sealed class Clip
{
    public IReadOnlyList<Frame> Frames { get; }
    /// <summary>Every bullet that was in the air during the clip, the deciding one among them.</summary>
    public IReadOnlyList<Shot> Shots { get; }
    public Shot Deciding { get; }
    public Side Target => Duel.Other(Deciding.From);
    public Verdict Verdict { get; }
    public float Start => Frames[0].Time;
    public float End => Frames[^1].Time;
    public Frame Last => Frames[^1];

    public Clip(IReadOnlyList<Frame> frames, IReadOnlyList<Shot> shots, Shot deciding)
    {
        if (frames.Count < 2) throw new ArgumentException("A clip needs at least two ticks.", nameof(frames));
        Frames = frames; Shots = shots; Deciding = deciding;
        Verdict = Judge();
    }

    /// <summary>
    /// Measures the shot against the body tick by tick. The game tests each tick's stretch of the bullet's path against the
    /// hit box where the tick before left it, since a body's move reaches the physics a tick after it is made. The same
    /// pairs are measured here, so a shot the game called a miss is never measured as touching, and the least distance is kept.
    /// </summary>
    private Verdict Judge()
    {
        var shot = Deciding; var target = Target;
        if (shot.Outcome is Outcome.Hit or Outcome.Plate)
        {
            // The strike changes the body, so its posture is read from the tick before.
            var before = Frames[0].Body(target);
            foreach (var frame in Frames) { if (frame.Time >= shot.EndTime) break; before = frame.Body(target); }
            return new Verdict(shot.Outcome, 0, shot.EndTime, shot.End, shot.End, shot.End.Y - before.Position.Y, before.Posture);
        }
        var best = new Verdict(shot.Outcome, float.MaxValue, shot.EndTime, shot.End, shot.End, 0, Posture.Stand);
        for (var i = 1; i < Frames.Count; i++)
        {
            var from = MathF.Max(Frames[i - 1].Time, shot.Time); var to = MathF.Min(Frames[i].Time, shot.EndTime);
            if (to <= from) continue;
            var body = Frames[i - 1].Body(target);
            var a = shot.At(from); var b = shot.At(to);
            var gap = Ballistics.Gap(a, b, body.Box, out var along, out var onBody);
            if (gap < best.Gap) best = new Verdict(shot.Outcome, gap, from + (to - from) * along, a + (b - a) * along, onBody, onBody.Y - body.Position.Y, body.Posture);
        }
        // A shot that never flew within the clip has nothing to measure.
        return best.Gap == float.MaxValue ? best with { Gap = 0 } : best;
    }

    /// <summary>The duel at any moment of the clip. Between ticks, positions are part way from one to the next.</summary>
    public Frame Sample(float time)
    {
        if (time <= Start) return Frames[0];
        if (time >= End) return Frames[^1];
        int low = 0, high = Frames.Count - 1;
        while (high - low > 1) { var middle = (low + high) / 2; if (Frames[middle].Time <= time) low = middle; else high = middle; }
        var a = Frames[low]; var b = Frames[high];
        var t = (time - a.Time) / (b.Time - a.Time);
        var frame = a;
        frame.Time = time;
        frame.Left = Between(a.Left, b.Left, t); frame.Right = Between(a.Right, b.Right, t);
        frame.LeftBeam = Between(a.LeftBeam, b.LeftBeam, t); frame.RightBeam = Between(a.RightBeam, b.RightBeam, t);
        return frame;
    }

    private static BodyFrame Between(BodyFrame a, BodyFrame b, float t)
    {
        var body = a;
        body.Position = Vector3.Lerp(a.Position, b.Position, t);
        body.Yaw = Turn(a.Yaw, b.Yaw, t); body.BoxYaw = Turn(a.BoxYaw, b.BoxYaw, t);
        body.Lift = a.Lift + (b.Lift - a.Lift) * t;
        body.Flash = a.Flash + (b.Flash - a.Flash) * t;
        // An animation that started again, or gave way to another, is not something to be half way through.
        if (a.Motion == b.Motion && b.MotionTime >= a.MotionTime) body.MotionTime = a.MotionTime + (b.MotionTime - a.MotionTime) * t;
        return body;
    }

    private static BeamFrame Between(BeamFrame a, BeamFrame b, float t)
    {
        if (!a.On || !b.On) return a;
        return a with { Lens = Vector3.Lerp(a.Lens, b.Lens, t), End = Vector3.Lerp(a.End, b.End, t) };
    }

    /// <summary>Turns from one angle to another the short way round.</summary>
    private static float Turn(float from, float to, float t)
    {
        var difference = (to - from) % MathF.Tau;
        if (difference > MathF.PI) difference -= MathF.Tau; else if (difference < -MathF.PI) difference += MathF.Tau;
        return from + difference * t;
    }
}

/// <summary>The parts of a replay, in order.</summary>
public enum Beat { Aim, Flight, Verdict, Aftermath, Done }

/// <summary>
/// The pace of a replay: the aim at half speed, the bullet's flight stretched to a couple of seconds whatever the gun,
/// a held moment where the shot was decided, then the aftermath. It turns seconds of watching into moments of the clip.
/// </summary>
public sealed class Timeline
{
    public const float AimSpeed = 0.5f, FlightSeconds = 1.9f, HoldSeconds = 1.25f, AftermathSpeed = 0.3f, AftermathLimit = 0.3f;

    public float Start { get; }
    public float Launch { get; }
    public float Decided { get; }
    public float End { get; }
    /// <summary>The moment of the clip now showing.</summary>
    public float Time { get; private set; }
    public Beat Beat { get; private set; }
    /// <summary>How long the held moment has lasted, in seconds of watching.</summary>
    public float Held { get; private set; }
    public bool Done => Beat == Beat.Done;

    public Timeline(float start, float launch, float decided, float end)
    {
        Launch = launch;
        Start = MathF.Min(start, launch);
        Decided = MathF.Max(decided, launch);
        // The clip may run on long after the shot was settled. The replay does not.
        End = Math.Clamp(end, Decided, Decided + AftermathLimit);
        Time = Start;
        Beat = Start < Launch ? Beat.Aim : Beat.Flight;
    }

    public Timeline(Clip clip) : this(clip.Start, clip.Deciding.Time, clip.Verdict.Time, clip.End) { }

    /// <summary>How fast the clip is running, as a share of the speed it was played at.</summary>
    public float Speed => Beat switch
    {
        Beat.Aim => AimSpeed,
        Beat.Flight => Math.Clamp((Decided - Launch) / FlightSeconds, 0.01f, AimSpeed),
        Beat.Aftermath => AftermathSpeed,
        _ => 0,
    };

    /// <summary>How long the whole replay takes to watch, in seconds.</summary>
    public float Length
    {
        get
        {
            var flight = Math.Clamp((Decided - Launch) / FlightSeconds, 0.01f, AimSpeed);
            return (Launch - Start) / AimSpeed + (Decided - Launch) / flight + HoldSeconds + (End - Decided) / AftermathSpeed;
        }
    }

    /// <summary>Moves the replay on by some seconds of watching.</summary>
    public void Advance(float seconds)
    {
        while (seconds > 0 && Beat != Beat.Done)
        {
            if (Beat == Beat.Verdict)
            {
                var hold = MathF.Min(seconds, HoldSeconds - Held);
                Held += hold; seconds -= hold;
                if (Held >= HoldSeconds - 1e-6f) Beat = Beat.Aftermath;
                continue;
            }
            var until = Beat switch { Beat.Aim => Launch, Beat.Flight => Decided, _ => End };
            var step = MathF.Min(seconds * Speed, until - Time);
            // Take the seconds used before the speed changes with the beat.
            if (step > 0) { seconds -= step / Speed; Time += step; }
            if (Time >= until - 1e-6f) { Time = until; Beat++; }
        }
    }

    /// <summary>Cuts straight to the end.</summary>
    public void Skip() { Time = End; Beat = Beat.Done; }
}

/// <summary>
/// Places the replay's camera: off to one side of the bullet's path, travelling with the bullet from the muzzle to the
/// place the shot was decided. It chooses the side with the clearest view and never sits inside anything solid.
/// </summary>
public sealed class Director
{
    public const float Fov = 38, Margin = 0.35f, Elbow = 0.6f, Nearest = 1.2f;
    private const float Sight = 0.06f;   // how near the line of sight may pass to something without being blocked by it
    /// <summary>How much of the scene must fit either side of the bullet and above and below it, in metres.</summary>
    private const float HalfWidth = 2.5f, HalfHeight = 1.5f;
    private const float Trail = 0.32f;   // how far round behind the bullet the camera sits, in radians

    private readonly Clip _clip;
    private readonly IReadOnlyList<Box> _solids, _covers;
    private readonly Vector3 _forward, _side;
    private readonly float _from, _until;
    private float _rise;

    /// <param name="solids">Everything in the yard that never moves.</param>
    /// <param name="covers">The cover, in the order its state is kept in each tick.</param>
    /// <param name="aspect">The screen's width over its height.</param>
    public Director(Clip clip, IReadOnlyList<Box> solids, IReadOnlyList<Box> covers, float aspect)
    {
        _clip = clip; _solids = solids; _covers = covers;
        var shot = clip.Deciding;
        var flat = new Vector3(shot.Direction.X, 0, shot.Direction.Z);
        _forward = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitX;
        var side = new Vector3(-_forward.Z, 0, _forward.X);
        // The yard is open on the near side, so that side is tried first.
        if (side.Z < 0) side = -side;
        _from = shot.Time; _until = clip.Verdict.Time;

        var apart = clip.Verdict.OnPath - clip.Verdict.OnBody;
        var away = apart.Length() > 0.005f ? Vector3.Normalize(apart) : Vector3.Zero;
        var best = float.MaxValue;
        foreach (var rise in new[] { 0.16f, 0.5f, 0.95f })
            foreach (var sign in new[] { 1f, -1f })
            {
                _side = side * sign; _rise = rise;
                // A view is as good as the amount it never has to be pulled in.
                float score = 0;
                for (var i = 0; i <= 8; i++)
                {
                    var time = _from + (_until - _from) * i / 8;
                    var focus = Focus(time);
                    var wanted = Wanted(focus, aspect);
                    score += Vector3.Distance(wanted, focus) - Vector3.Distance(Clear(focus, wanted, clip.Sample(time)), focus);
                }
                score += rise * 0.4f + (sign < 0 ? 0.15f : 0);
                // A near miss is filmed from the bullet's side of the body, so the gap between them is in view.
                score += MathF.Max(0, -Vector3.Dot(_side, away)) * 3;
                if (score < best - 1e-4f) { best = score; Side = _side; Rise = rise; }
            }
        _side = Side; _rise = Rise;
    }

    /// <summary>Which way from the bullet the camera stands, and how steeply it looks down, in radians.</summary>
    public Vector3 Side { get; }
    public float Rise { get; }

    /// <summary>How far back the camera must stand for the scene to fit a screen of this shape.</summary>
    public static float Distance(float aspect)
    {
        var tangent = MathF.Tan(Fov * MathF.PI / 360);
        return Math.Clamp(MathF.Max(HalfHeight / tangent, HalfWidth / (tangent * MathF.Max(aspect, 0.1f))), 4, 13);
    }

    /// <summary>What the camera looks at: the muzzle until the shot, then the bullet, then the place it was decided.</summary>
    public Vector3 Focus(float time) => _clip.Deciding.At(Math.Clamp(time, _from, _until));

    /// <summary>Where the camera is and what it looks at, at one moment of the clip.</summary>
    public (Vector3 Eye, Vector3 Look) At(float time, float aspect)
    {
        var focus = Focus(time);
        return (Clear(focus, Wanted(focus, aspect), _clip.Sample(time)), focus);
    }

    private Vector3 Wanted(Vector3 focus, float aspect)
    {
        var level = MathF.Cos(_rise);
        var eye = focus + (_side * MathF.Cos(Trail) - _forward * MathF.Sin(Trail)) * (level * Distance(aspect)) + Vector3.UnitY * (MathF.Sin(_rise) * Distance(aspect));
        return eye with { Y = MathF.Max(eye.Y, Margin + 0.05f) };
    }

    /// <summary>Brings the camera in along its line of sight until nothing solid is between it and what it looks at, or around it.</summary>
    private Vector3 Clear(Vector3 focus, Vector3 eye, in Frame frame)
    {
        const int steps = 48;
        var line = eye - focus;
        var length = line.Length();
        if (length < 1e-4f) return eye;
        // Something touching the bullet itself, such as the cover that stopped it, is not in the way of seeing it.
        var first = (int)MathF.Ceiling(MathF.Min(Nearest, length) / length * steps);
        // Out along the line for as long as the view stays open, then back in until there is room to stand.
        var clear = first;
        for (var i = first; i <= steps; i++)
        {
            if (Crowded(focus + line * ((float)i / steps), frame, Sight, Sight)) break;
            clear = i;
        }
        while (clear > first && Crowded(focus + line * ((float)clear / steps), frame, Margin, Elbow)) clear--;
        // Then as far out again as there is room for, so the camera glides past things and does not step.
        float reach = clear, beyond = MathF.Min(clear + 1, steps);
        for (var i = 0; i < 7 && beyond > reach; i++)
        {
            var middle = (reach + beyond) / 2;
            var there = focus + line * (middle / steps);
            if (Crowded(there, frame, Sight, Sight) || Crowded(there, frame, Margin, Elbow)) beyond = middle; else reach = middle;
        }
        var point = focus + line * (reach / steps);
        // Hemmed in even that close: go up until there is room, and look down.
        for (var lift = 0; lift < 40 && Crowded(point, frame, Margin, Elbow); lift++) point.Y += 0.25f;
        return point;
    }

    private bool Crowded(Vector3 point, in Frame frame, float margin, float elbow)
    {
        foreach (var solid in _solids) if (Ballistics.Gap(point, solid) < margin) return true;
        for (var i = 0; i < _covers.Count; i++) if (frame.CoverLeft(i) > 0 && Ballistics.Gap(point, _covers[i]) < margin) return true;
        // Nor may it stand in a fighter, or have one fill the picture.
        return Ballistics.Gap(point, frame.Left.Box) < elbow || Ballistics.Gap(point, frame.Right.Box) < elbow;
    }
}
