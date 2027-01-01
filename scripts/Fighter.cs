using System;
using System.Collections.Generic;
using Godot;
using Standoff.Rules;

namespace Standoff;

public enum Stance { Stand, Crouch, Prone }

/// <summary>One duellist: the body, its animations, how it moves and what can be hit.</summary>
public partial class Fighter : CharacterBody3D
{
    public const uint WorldLayer = 1, CoverLayer = 2, BodyLayer = 4, HurtLayer = 8, BoundsLayer = 16;
    private const float WalkSpeed = 3.4f, SprintSpeed = 6.6f, CrouchSpeed = 2.1f, CrawlSpeed = 1.2f, RollSpeed = 8.2f, RollTime = 0.72f;

    public string FighterName = "";
    /// <summary>The fighter's colour on the scoreboard, and the colour of their laser.</summary>
    public Color Trim = new(0.2f, 0.9f, 0.3f);
    public Color Shirt = new(0.3f, 0.34f, 0.22f), Trousers = new(0.2f, 0.2f, 0.18f);
    public Loadout Kit = Loadout.Build(Weapon.All[0], 0, 0, 0, 0, 0);
    /// <summary>Armour plates still in one piece. Each stops a single bullet.</summary>
    public int Plates { get; private set; }
    public bool Female;
    public Stance Stance { get; private set; } = Stance.Stand;
    public bool Rolling => _roll > 0;
    public bool Aiming { get; private set; }
    public bool Down { get; private set; }
    /// <summary>The share of the stamina bar that is left.</summary>
    public float Stamina => _stamina.Left;
    private Stamina _stamina = new();
    /// <summary>Which way the gun points, as yaw and pitch in radians.</summary>
    public Vector2 Aim;
    /// <summary>The small drift of a gun held in the hand, added to the aim.</summary>
    public Vector2 Sway;
    public Vector3 Facing = Vector3.Right;

    private Node3D _pivot = null!;
    private AnimationPlayer _anim = null!;
    private Skeleton3D _skeleton = null!;
    private ShaderMaterial _suit = null!;
    private CollisionShape3D _body = null!, _hurt = null!;
    /// <summary>The area a bullet must strike. A shooter's own is left out of their shots.</summary>
    public Rid HurtRid { get; private set; }
    private Gun _gun = null!;
    public Marker3D Muzzle => _gun.Muzzle;
    public Marker3D Lens => _gun.Lens;
    private string _playing = "";
    private float _roll, _flash, _lock, _stagger, _speed = 1;
    private Vector3 _rollDir;

    private static readonly HashSet<string> Bare = new() { "Head", "neck_01" };

    public override void _Ready()
    {
        CollisionLayer = BodyLayer;
        CollisionMask = WorldLayer | CoverLayer | BoundsLayer;
        _body = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.0f }, Position = new Vector3(0, 0.5f, 0) };
        AddChild(_body);
        var hurtbox = new Area3D { CollisionLayer = HurtLayer, CollisionMask = 0, Monitoring = false };
        _hurt = new CollisionShape3D { Shape = new BoxShape3D() };
        hurtbox.AddChild(_hurt);
        hurtbox.SetMeta("fighter", this);
        AddChild(hurtbox);
        HurtRid = hurtbox.GetRid();

        _pivot = new Node3D();
        AddChild(_pivot);
        var model = GD.Load<PackedScene>($"res://assets/characters/Superhero_{(Female ? "Female" : "Male")}_FullBody.gltf").Instantiate<Node3D>();
        _pivot.AddChild(model);
        _skeleton = model.GetNode<Skeleton3D>("Armature/Skeleton3D");
        Dress(model);
        foreach (var hair in Female ? new[] { "Hair_Long" } : new[] { "Hair_Buzzed", "Hair_Beard" }) Wear(hair);

        // Every animation in the library was made for this same skeleton, so the player can simply borrow them.
        var library = GD.Load<PackedScene>("res://assets/animations/UAL1_Standard.glb").Instantiate();
        var source = library.GetNode<AnimationPlayer>("AnimationPlayer");
        _anim = new AnimationPlayer();
        model.AddChild(_anim);
        var moves = source.GetAnimationLibrary("");
        // Godot drops the "" ending from the names on import, so the repeating ones are named here.
        foreach (var name in new[] { "Idle", "Jog_Fwd", "Sprint", "Crouch_Fwd", "Crouch_Idle", "Swim_Fwd", "Swim_Idle", "Pistol_Idle", "Pistol_Aim_Neutral" }) moves.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
        _anim.AddAnimationLibrary("", moves);
        library.Free();

        BuildGun();
        Show("Idle", 0);
        Reshape();
    }

    /// <summary>Paints the suit: head, neck and hands stay skin, the rest becomes cloth.</summary>
    private void Dress(Node3D model)
    {
        // Which part of the outfit each bone wears: 0 skin, 1 legs, 2 feet, 3 chest, 4 the rest of the shirt.
        var wears = new int[_skeleton.GetBoneCount()];
        for (var i = 0; i < wears.Length; i++)
        {
            var bone = _skeleton.GetBoneName(i).ToString();
            wears[i] = Bare.Contains(bone) || bone.StartsWith("hand") || bone.Contains("index") || bone.Contains("middle") || bone.Contains("ring") || bone.Contains("pinky") || bone.Contains("thumb") ? 0
                : bone.StartsWith("foot") || bone.StartsWith("ball") ? 2
                : bone is "pelvis" || bone.StartsWith("thigh") || bone.StartsWith("calf") ? 1
                : bone.StartsWith("spine") ? 3 : 4;
        }
        foreach (var child in _skeleton.GetChildren())
        {
            if (child is not MeshInstance3D part || part.Mesh is not ArrayMesh mesh) continue;
            var material = mesh.SurfaceGetMaterial(0) as BaseMaterial3D;
            if (!part.Name.ToString().Contains("uper", StringComparison.OrdinalIgnoreCase)) continue; // eyes and eyebrows keep their own material
            var arrays = mesh.SurfaceGetArrays(0);
            var bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            var weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            var count = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
            var per = bones.Length / count;
            var colours = new Color[count];
            for (var v = 0; v < count; v++)
            {
                var share = new float[5];
                var all = 0f;
                for (var k = 0; k < per; k++) { var w = weights[v * per + k]; all += w; share[wears[bones[v * per + k]]] += w; }
                if (all <= 0) all = 1;
                colours[v] = new Color(share[0] / all, share[1] / all, share[2] / all, share[3] / all);
            }
            arrays[(int)Mesh.ArrayType.Color] = colours;
            // Extra channels the suit does not use would need their own format flags, so they are left behind.
            for (var extra = (int)Mesh.ArrayType.Custom0; extra <= (int)Mesh.ArrayType.Custom3; extra++) arrays[extra] = default;
            var dressed = new ArrayMesh();
            dressed.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: per == 8 ? Mesh.ArrayFormat.FlagUse8BoneWeights : 0);
            _suit = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/suit.gdshader") };
            _suit.SetShaderParameter("skin", material?.AlbedoTexture ?? new Texture2D());
            _suit.SetShaderParameter("normal_map", material?.NormalTexture ?? new Texture2D());
            _suit.SetShaderParameter("rough_map", material?.RoughnessTexture ?? new Texture2D());
            _suit.SetShaderParameter("shirt", Shirt);
            _suit.SetShaderParameter("trousers", Trousers);
            dressed.SurfaceSetMaterial(0, _suit);
            part.Mesh = dressed;
        }
    }

    private void Wear(string name)
    {
        var scene = GD.Load<PackedScene>($"res://assets/hair/{name}.gltf").Instantiate();
        foreach (var child in scene.GetNode("Armature/Skeleton3D").GetChildren())
        {
            if (child is not MeshInstance3D hair) continue;
            hair.Owner = null;
            hair.GetParent().RemoveChild(hair);
            _skeleton.AddChild(hair);
            hair.Skeleton = new NodePath("..");
        }
        scene.Free();
    }

    private void BuildGun()
    {
        var hand = new BoneAttachment3D { BoneName = "hand_r" };
        _skeleton.AddChild(hand);
        _gun = Gun.Make(Kit.Weapon, Trim);
        // Turned so the barrel runs along the hand, and set down into the palm.
        _gun.RotationDegrees = new Vector3(-90, 0, 180);
        // Seat the grip in the fist: up and a little forward, measured along the gun itself.
        _gun.Position = new Vector3(0, 0.1f, -0.03f) + _gun.Basis * new Vector3(0, 0.05f, 0.012f);
        hand.AddChild(_gun);
    }

    public void Reset(Vector3 at, Vector3 facing)
    {
        GlobalPosition = at; Velocity = Vector3.Zero; Facing = facing; Down = false; Aiming = false; _stamina = new Stamina(Kit.StaminaPool, Kit.Recovery); _roll = 0; _lock = 0; _stagger = 0;
        Stance = Stance.Stand; Aim = new Vector2(Mathf.Atan2(facing.X, facing.Z), 0);
        Reshape(); Show("Idle", 0);
        ResetPhysicsInterpolation();
    }

    /// <summary>Fresh plates, for the start of a match.</summary>
    public void Armour()
    {
        Plates = Kit.Plates;
        _suit.SetShaderParameter("plates", Plates > 0 ? 1f : 0f);
    }

    /// <summary>A bullet struck. Returns true if a plate stopped it, which costs the plate and a moment of balance.</summary>
    public bool Absorb()
    {
        if (Plates <= 0) return false;
        Plates--; _flash = 0.5f; _stagger = 0.55f; _roll = 0;
        _suit.SetShaderParameter("plates", Plates > 0 ? 1f : 0f);
        Reshape(); Show("Hit_Chest", 0.05f, 1.3f, true);
        return true;
    }

    public void SetAiming(bool on) { Aiming = on; if (on) { Stance = Stance.Stand; Reshape(); } }

    public void SetStance(Stance stance)
    {
        if (Down || Rolling || Aiming || stance == Stance) return;
        Stance = stance; Reshape();
    }

    /// <summary>The share of a full stamina bar one roll costs.</summary>
    public float RollCost => _stamina.RollShare;

    public bool Roll(Vector3 direction)
    {
        if (Down || Rolling || Aiming || _stagger > 0 || direction.LengthSquared() < 0.01f || !_stamina.Roll()) return false;
        Stance = Stance.Stand; _roll = RollTime; _rollDir = direction.Normalized(); Facing = _rollDir;
        Reshape(); Show("Roll", 0.08f, 1.25f);
        return true;
    }

    /// <summary>The box a bullet has to pass through. It follows the pose, so crouching and lying down really do make a smaller target.</summary>
    private void Reshape()
    {
        var box = (BoxShape3D)_hurt.Shape;
        // The sizes are kept with the rules, where the replay measures its near misses against the same boxes.
        var (size, centre) = Hitbox.Of(Rolling ? Posture.Roll : Stance switch { Stance.Crouch => Posture.Crouch, Stance.Prone => Posture.Prone, _ => Posture.Stand });
        box.Size = new Vector3(size.X, size.Y, size.Z);
        _hurt.Position = new Vector3(0, centre, 0);
        _hurt.Rotation = new Vector3(0, Mathf.Atan2(Facing.X, Facing.Z), 0);
        var capsule = (CapsuleShape3D)_body.Shape;
        capsule.Height = Stance == Stance.Stand && !Rolling ? 1.7f : 0.9f;
        _body.Position = new Vector3(0, capsule.Height / 2, 0);
    }

    /// <summary>Moves the fighter. <paramref name="wish"/> is the direction on the ground, at most one long.</summary>
    public void Drive(Vector3 wish, bool sprint, double delta)
    {
        var dt = (float)delta;
        _flash = Mathf.MoveToward(_flash, 0, dt * 3 / Mathf.Max((float)Engine.TimeScale, 0.05f));   // the flash is brief in real time, even in slow motion
        _suit.SetShaderParameter("flash", _flash);
        if (Down) { Velocity = Vector3.Zero; return; }
        if (_lock > 0) { _lock -= dt; wish = Vector3.Zero; }
        if (_stagger > 0) { _stagger -= dt; Velocity = Vector3.Zero; MoveAndSlide(); return; }
        Vector3 velocity;
        if (Rolling)
        {
            _roll -= dt; velocity = _rollDir * RollSpeed * Kit.RollReach * Mathf.Clamp(_roll / RollTime + 0.35f, 0.4f, 1);
            if (!Rolling) Reshape();
        }
        else if (Aiming)
        {
            velocity = wish * 1.6f;
            Facing = new Vector3(Mathf.Sin(Aim.X), 0, Mathf.Cos(Aim.X));
            Show(_lock > 0 ? _playing : "Pistol_Aim_Neutral", 0.15f);
        }
        else
        {
            var moving = wish.LengthSquared() > 0.02f;
            sprint = _stamina.Pass(dt, sprint && moving && Stance == Stance.Stand);
            var speed = Kit.Speed * Stance switch { Stance.Crouch => CrouchSpeed, Stance.Prone => CrawlSpeed, _ => sprint ? SprintSpeed : WalkSpeed };
            velocity = wish * speed;
            if (moving)
            {
                var want = wish.Normalized();
                // Turn by angle: it has an answer even when asked to face straight back.
                var yaw = Mathf.LerpAngle(Mathf.Atan2(Facing.X, Facing.Z), Mathf.Atan2(want.X, want.Z), Mathf.Min(1, dt * 12));
                Facing = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
            }
            Show(Stance switch
            {
                Stance.Crouch => moving ? "Crouch_Fwd" : "Crouch_Idle",
                Stance.Prone => moving ? "Swim_Fwd" : "Swim_Idle",
                _ => !moving ? "Idle" : sprint ? "Sprint" : "Jog_Fwd",
            }, 0.18f, Stance == Stance.Prone ? 0.8f : 1);
        }
        Velocity = new Vector3(velocity.X, IsOnFloor() ? 0 : Velocity.Y - 20 * dt, velocity.Z);
        MoveAndSlide();
        // Lying down has no animation of its own in the free pack, so the swimming pose is laid on the ground.
        var prone = Stance == Stance.Prone && !Rolling;
        _pivot.Position = _pivot.Position.Lerp(new Vector3(0, prone ? 0.3f : 0, 0), Mathf.Min(1, dt * 10));
        _pivot.Rotation = new Vector3(0, Mathf.LerpAngle(_pivot.Rotation.Y, Mathf.Atan2(Facing.X, Facing.Z), Mathf.Min(1, dt * 14)), 0);
        _hurt.Rotation = _pivot.Rotation;
    }

    public void Fired() { Show("Pistol_Shoot", 0.03f, 1.6f, true); _lock = 0.28f; }

    public void Hit(Vector3 from)
    {
        Down = true; _flash = 0.9f; Aiming = false; _roll = 0;
        Facing = (from - GlobalPosition) with { Y = 0 };
        if (Facing.LengthSquared() < 0.01f) Facing = Vector3.Right;
        Facing = Facing.Normalized();
        _pivot.Position = Vector3.Zero;
        _pivot.Rotation = new Vector3(0, Mathf.Atan2(Facing.X, Facing.Z), 0);
        Show("Death01", 0.08f, 1, true);
        var gone = Hitbox.Of(Posture.Down).Size;
        ((BoxShape3D)_hurt.Shape).Size = new Vector3(gone.X, gone.Y, gone.Z);
    }

    public void Cheer() => Show("Idle", 0.3f);

    private void Show(string name, float blend, float speed = 1, bool restart = false)
    {
        if (_playing == name && !restart) return;
        _playing = name; _speed = speed;
        _anim.Play(name, blend, speed);
        if (restart) _anim.Seek(0, true);
    }

    /// <summary>How the body is held, as the rules name it.</summary>
    public Posture Posture => Down ? Posture.Down : Rolling ? Posture.Roll : Stance switch { Stance.Crouch => Posture.Crouch, Stance.Prone => Posture.Prone, _ => Posture.Stand };

    /// <summary>This tick, for the recording: where the body is, how it stands and which moment of which animation shows.</summary>
    public BodyFrame Capture() => new()
    {
        Position = GlobalPosition.ToRules(), Yaw = _pivot.Rotation.Y, BoxYaw = _hurt.Rotation.Y, Lift = _pivot.Position.Y,
        Posture = Posture, Aiming = Aiming, Plates = Plates, Flash = _flash, Motion = _playing,
        MotionTime = (float)(_anim.IsPlaying() ? _anim.CurrentAnimationPosition : _anim.GetAnimation(_playing).Length),
    };

    /// <summary>
    /// Hands the body over to a replay, or takes it back. While a replay has it the animation moves only as the recording
    /// says, and nothing about the fighter's real state changes, so play picks up exactly where it stopped.
    /// </summary>
    public void Rewind(bool on)
    {
        PhysicsInterpolationMode = on ? PhysicsInterpolationModeEnum.Off : PhysicsInterpolationModeEnum.Inherit;
        _anim.CallbackModeProcess = on ? AnimationMixer.AnimationCallbackModeProcess.Manual : AnimationMixer.AnimationCallbackModeProcess.Idle;
        if (on) return;
        // Back at its own pace, from the moment the last recorded tick left it.
        var playing = _anim.IsPlaying(); var at = playing ? _anim.CurrentAnimationPosition : 0;
        _anim.Play(_playing, 0, _speed);
        _anim.Seek(playing ? at : _anim.GetAnimation(_playing).Length, true);
        ResetPhysicsInterpolation();
    }

    /// <summary>Puts the body as a recorded tick had it. <paramref name="cut"/> jumps there; otherwise the animation runs on to it.</summary>
    public void Pose(in BodyFrame frame, bool cut)
    {
        GlobalPosition = frame.Position.ToGodot();
        _pivot.Position = new Vector3(0, frame.Lift, 0);
        _pivot.Rotation = new Vector3(0, frame.Yaw, 0);
        _suit.SetShaderParameter("flash", frame.Flash);
        _suit.SetShaderParameter("plates", frame.Plates > 0 ? 1f : 0f);
        var motion = _anim.GetAnimation(frame.Motion);
        var length = (float)motion.Length;
        var time = Mathf.Min(frame.MotionTime, length);
        if (cut || _anim.AssignedAnimation != frame.Motion)
        {
            _anim.Play(frame.Motion, cut ? 0 : 0.12, 1);
            if (cut) { _anim.Seek(time, true); return; }
        }
        var now = _anim.IsPlaying() ? (float)_anim.CurrentAnimationPosition : length;
        var ahead = time - now;
        if (motion.LoopMode != Animation.LoopModeEnum.None && ahead < -length / 2) ahead += length;
        if (ahead > 0 && _anim.IsPlaying()) _anim.Advance(ahead);
        else if (ahead < -0.02f) { _anim.Play(frame.Motion, 0, 1); _anim.Seek(time, true); }
    }

    /// <summary>Where the eyes are, for cameras and for the computer's line of sight.</summary>
    public Vector3 Eyes => GlobalPosition + new Vector3(0, Stance switch { Stance.Crouch => 1.0f, Stance.Prone => 0.35f, _ => 1.62f }, 0);
    /// <summary>The middle of what can be hit.</summary>
    public Vector3 Centre => GlobalPosition + new Vector3(0, Rolling ? 0.45f : Stance switch { Stance.Crouch => 0.6f, Stance.Prone => 0.2f, _ => 1.05f }, 0);
    /// <summary>Where the arm holding the gun begins. It is always inside the body, and so never inside cover.</summary>
    public Vector3 Shoulder => GlobalPosition + new Vector3(0, 1.42f, 0);
    /// <summary>Where a shot starts and which way it goes. Taken from the aim, not from the hand, so it is exact.</summary>
    public Vector3 AimOrigin => Shoulder + AimDirection * 0.55f;
    public Vector3 AimDirection
    {
        get
        {
            var yaw = Aim.X + Sway.X; var pitch = Aim.Y + Sway.Y;
            return new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch)).Normalized();
        }
    }
}
