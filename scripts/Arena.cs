using System.Collections.Generic;
using Godot;
using Standoff.Rules;
using Side = Standoff.Rules.Side;

namespace Standoff;

public enum CoverKind { Barrier, Crates, Sandbags }

/// <summary>Something to hide behind. It takes a set number of bullets, then it is gone for the rest of the round.</summary>
public partial class Cover : StaticBody3D
{
    public Vector3 Size;
    public int Strength = 2;
    public Side Side;
    public CoverKind Kind;
    public Stance Shelter = Stance.Stand;
    public const string Debris = "debris";
    public bool Broken { get; private set; }
    private int _left;
    private ulong _burst;
    private Vector3 _blow;
    /// <summary>How many more bullets it can take.</summary>
    public int Left => _left;
    /// <summary>The space it fills, as the rules measure space.</summary>
    public Box Bounds => new((GlobalPosition + new Vector3(0, Size.Y / 2, 0)).ToRules(), (Size / 2).ToRules());
    private Node3D _look = null!;
    private CollisionShape3D _shape = null!;
    private ShaderMaterial _material = null!;

    public override void _Ready()
    {
        CollisionLayer = Fighter.CoverLayer; CollisionMask = 0;
        _material = Arena.Surface(Kind switch { CoverKind.Barrier => 1, CoverKind.Crates => 2, _ => 3 },
            Kind switch { CoverKind.Barrier => new Color(0.62f, 0.61f, 0.58f), CoverKind.Crates => new Color(0.56f, 0.4f, 0.22f), _ => new Color(0.6f, 0.52f, 0.36f) });
        _look = new Node3D();
        AddChild(_look);
        switch (Kind)
        {
            case CoverKind.Barrier:
                // The familiar road barrier: a wide foot narrowing to a thin top.
                Part(new BoxMesh { Size = new Vector3(Size.X * 1.5f, Size.Y * 0.22f, Size.Z) }, new Vector3(0, Size.Y * 0.11f, 0));
                Part(new PrismMesh { Size = new Vector3(Size.X * 1.5f, Size.Y * 0.5f, Size.Z), LeftToRight = 0.5f }, new Vector3(0, Size.Y * 0.44f, 0));
                Part(new BoxMesh { Size = new Vector3(Size.X * 0.55f, Size.Y * 0.78f, Size.Z) }, new Vector3(0, Size.Y * 0.61f, 0));
                break;
            case CoverKind.Crates:
                // Three crates stacked, each turned a little, as stacked crates are.
                var each = Size.Y / 3;
                for (var i = 0; i < 3; i++)
                    Part(new BoxMesh { Size = new Vector3(Size.X, each - 0.02f, Size.Z) }, new Vector3(0, each * (i + 0.5f), 0)).RotationDegrees = new Vector3(0, (i - 1) * 4, 0);
                break;
            default:
                // Sandbags laid like bricks, three courses high.
                var rows = 3; var bag = Size.Y / rows;
                for (var row = 0; row < rows; row++)
                    for (var n = 0; n < 3; n++)
                    {
                        var z = (n - 1 + (row % 2 == 0 ? 0 : 0.5f)) * Size.Z / 3;
                        if (Mathf.Abs(z) > Size.Z / 2) continue;
                        Part(new CapsuleMesh { Radius = bag * 0.56f, Height = Size.Z / 3 * 1.05f, RadialSegments = 10, Rings = 3 }, new Vector3(0, bag * (row + 0.5f), z), new Vector3(90, 0, 0)).Scale = new Vector3(Size.X / bag * 0.85f, 1, 1);
                    }
                break;
        }
        _shape = new CollisionShape3D { Shape = new BoxShape3D { Size = Size }, Position = new Vector3(0, Size.Y / 2, 0) };
        AddChild(_shape);
        Restore();
    }

    private MeshInstance3D Part(PrimitiveMesh mesh, Vector3 at, Vector3 turn = default)
    {
        mesh.Material = _material;
        var part = new MeshInstance3D { Mesh = mesh, Position = at, RotationDegrees = turn };
        _look.AddChild(part);
        return part;
    }

    public void Restore()
    {
        Broken = false; _left = Strength; _look.Visible = true;
        _shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
        _material.SetShaderParameter("damage", 0f);
    }

    /// <summary>Takes one bullet. Returns true if that broke it.</summary>
    public bool Take(Vector3 direction)
    {
        if (Broken) return false;
        _left--;
        if (_left > 0)
        {
            _material.SetShaderParameter("damage", 1f);
            return false;
        }
        Broken = true; _look.Visible = false;
        _shape.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
        // Remembered, so a replay can break it the same way.
        _burst = GD.Randi(); _blow = direction;
        Shatter(direction);
        return true;
    }

    /// <summary>
    /// Shows the cover as it was when it could take <paramref name="left"/> more bullets, without changing what it can
    /// really take. With <paramref name="breaking"/>, cover that goes from standing to gone flies apart as it did.
    /// </summary>
    public void Display(int left, bool breaking)
    {
        var standing = left > 0;
        if (breaking && !standing && _look.Visible && Broken) Shatter(_blow);
        _look.Visible = standing;
        _material.SetShaderParameter("damage", standing && left < Strength ? 1f : 0f);
    }

    private void Shatter(Vector3 direction)
    {
        var random = new RandomNumberGenerator { Seed = _burst };
        for (var i = 0; i < 14; i++)
        {
            var size = new Vector3(random.RandfRange(0.12f, 0.34f), random.RandfRange(0.1f, 0.3f), random.RandfRange(0.12f, 0.34f));
            var piece = new RigidBody3D { CollisionLayer = 0, CollisionMask = Fighter.WorldLayer, Mass = 2 };
            piece.AddToGroup(Debris);
            piece.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = _material } });
            piece.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            GetParent().AddChild(piece);
            piece.GlobalPosition = GlobalPosition + new Vector3(random.RandfRange(-Size.X, Size.X) / 2, random.RandfRange(0.1f, Size.Y), random.RandfRange(-Size.Z, Size.Z) / 2);
            piece.ApplyImpulse((direction + new Vector3(random.RandfRange(-0.6f, 0.6f), random.RandfRange(0.2f, 0.9f), random.RandfRange(-0.6f, 0.6f))) * random.RandfRange(4, 11));
            piece.ApplyTorqueImpulse(new Vector3(random.Randf(), random.Randf(), random.Randf()) * 2);
            GetTree().CreateTimer(5).Timeout += piece.QueueFree;
        }
    }

    /// <summary>Where to stand to be sheltered from the other side.</summary>
    public Vector3 Spot => GlobalPosition + new Vector3(Side == Side.Left ? -(Size.X / 2 + 0.6f) : Size.X / 2 + 0.6f, 0, 0);
}

/// <summary>The range the duel is fought on: a concrete pad in a yard of shipping containers, late in the afternoon.</summary>
public partial class Arena : Node3D
{
    public const float HalfLength = 12, HalfWidth = 7, NoMansLand = 3;
    public readonly List<Cover> Covers = new();
    /// <summary>Everything that never moves and a camera must not sit inside, as the rules measure space.</summary>
    public readonly List<Box> Solids = new();
    /// <summary>The player's colour, the opponent's colour, and the accent used for calls to action.</summary>
    public static readonly Color Mine = new(0.45f, 0.86f, 0.42f), Theirs = new(0.93f, 0.3f, 0.24f), Accent = new(0.97f, 0.75f, 0.26f);

    public static ShaderMaterial Surface(int kind, Color tint)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/surface.gdshader") };
        material.SetShaderParameter("kind", kind);
        material.SetShaderParameter("tint", tint);
        return material;
    }

    public override void _Ready()
    {
        Light();
        Ground();
        Yard();
        Place(Side.Left);
        Place(Side.Right);
    }

    private void Light()
    {
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.2f, 0.36f, 0.62f), SkyHorizonColor = new Color(0.86f, 0.74f, 0.6f), SkyCurve = 0.12f,
            GroundBottomColor = new Color(0.2f, 0.18f, 0.15f), GroundHorizonColor = new Color(0.78f, 0.68f, 0.56f),
            SunAngleMax = 26, SunCurve = 0.1f,
        };
        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightEnergy = 0.9f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Filmic, TonemapExposure = 1.0f, TonemapWhite = 6,
            GlowEnabled = true, GlowIntensity = 0.35f, GlowBloom = 0.02f, GlowHdrThreshold = 1.4f,
            SsaoEnabled = true, SsaoIntensity = 1.6f, SsaoRadius = 0.8f,
            FogEnabled = true, FogLightColor = new Color(0.8f, 0.72f, 0.62f), FogDensity = 0.0035f, FogSkyAffect = 0.15f, FogSunScatter = 0.25f,
            AdjustmentEnabled = true, AdjustmentContrast = 1.06f, AdjustmentSaturation = 0.94f,
        };
        AddChild(new WorldEnvironment { Environment = environment });
        // A low sun from behind the open side, so both fighters are lit and throw long shadows across the pad.
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-33, 24, 0), LightColor = new Color(1f, 0.89f, 0.74f), LightEnergy = 1.9f,
            ShadowEnabled = true, DirectionalShadowMaxDistance = 60, ShadowBlur = 1.2f, LightAngularDistance = 0.6f,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
        });
    }

    private void Ground()
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };
        var ground = new StaticBody3D { CollisionLayer = Fighter.WorldLayer };
        ground.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(260, 260), Material = material } });
        ground.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D() });
        AddChild(ground);
    }

    private void Yard()
    {
        var red = new Color(0.5f, 0.16f, 0.11f); var blue = new Color(0.14f, 0.24f, 0.38f); var green = new Color(0.17f, 0.3f, 0.2f);
        var grey = new Color(0.42f, 0.43f, 0.44f); var ochre = new Color(0.62f, 0.45f, 0.14f);
        // A wall of containers along the far side and one at each end, some stacked two high.
        Container(new Vector3(-6.3f, 0, -HalfWidth - 2.0f), 0, blue);
        Container(new Vector3(6.3f, 0, -HalfWidth - 2.0f), 0, red);
        Container(new Vector3(-6.3f, 2.6f, -HalfWidth - 2.2f), 0, grey);
        Container(new Vector3(8.6f, 2.6f, -HalfWidth - 2.1f), 0, green);
        Container(new Vector3(-HalfLength - 2.0f, 0, -1.2f), 90, green);
        Container(new Vector3(HalfLength + 2.0f, 0, 1.2f), 90, ochre);
        Container(new Vector3(-HalfLength - 2.1f, 2.6f, -3.0f), 90, red);
        Container(new Vector3(HalfLength + 2.2f, 2.6f, 2.0f), 90, blue);
        // More of the yard in the distance, for depth.
        Container(new Vector3(-24, 0, -22), 20, ochre, false); Container(new Vector3(-4, 0, -26), -8, grey, false);
        Container(new Vector3(19, 0, -24), 12, blue, false); Container(new Vector3(-4, 2.6f, -26.2f), -8, red, false);
        Container(new Vector3(30, 0, -6), 80, green, false); Container(new Vector3(-31, 0, -4), 95, blue, false);
        // The near side is open for the cameras but still stops the fighters, as does the strip down the middle.
        Fence(new Vector3(0, 3, HalfWidth + 0.5f), new Vector3(HalfLength * 2 + 2, 6, 1));
        Fence(new Vector3(0, 3, -HalfWidth - 0.5f), new Vector3(HalfLength * 2 + 2, 6, 1));
        Fence(new Vector3(-HalfLength - 0.5f, 3, 0), new Vector3(1, 6, HalfWidth * 2));
        Fence(new Vector3(HalfLength + 0.5f, 3, 0), new Vector3(1, 6, HalfWidth * 2));
        Fence(new Vector3(-NoMansLand + 0.5f, 3, 0), new Vector3(1, 6, HalfWidth * 2));
        Fence(new Vector3(NoMansLand - 0.5f, 3, 0), new Vector3(1, 6, HalfWidth * 2));
        // Oil drums and a tyre stack in the corners.
        var drum = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.2f, 0.3f), Metallic = 0.7f, Roughness = 0.55f };
        foreach (var at in new[] { new Vector3(-11.3f, 0, -6.3f), new Vector3(-10.4f, 0, -6.5f), new Vector3(11.2f, 0, -6.4f), new Vector3(11.4f, 0, 6.2f) })
            Solid(new CylinderMesh { TopRadius = 0.29f, BottomRadius = 0.29f, Height = 0.88f, Material = drum }, at + new Vector3(0, 0.44f, 0), new Vector3(0.58f, 0.88f, 0.58f));
        var rubber = new StandardMaterial3D { AlbedoColor = new Color(0.035f, 0.035f, 0.035f), Roughness = 0.95f };
        for (var i = 0; i < 4; i++) AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.2f, OuterRadius = 0.36f, Material = rubber }, Position = new Vector3(-11.2f, 0.11f + i * 0.21f, 6.3f) });
        Solids.Add(new Box(new System.Numerics.Vector3(-11.2f, 0.48f, 6.3f), new System.Numerics.Vector3(0.36f, 0.48f, 0.36f)));

        void Fence(Vector3 at, Vector3 size)
        {
            var fence = new StaticBody3D { CollisionLayer = Fighter.BoundsLayer, Position = at };
            fence.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
            AddChild(fence);
        }
    }

    private void Solid(PrimitiveMesh mesh, Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { CollisionLayer = Fighter.WorldLayer, Position = at };
        body.AddChild(new MeshInstance3D { Mesh = mesh });
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
        Solids.Add(new Box(at.ToRules(), (size / 2).ToRules()));
    }

    /// <summary>A forty-foot shipping container: ribbed walls, corner posts, and door bars on one end.</summary>
    private void Container(Vector3 at, float turn, Color colour, bool solid = true)
    {
        var size = new Vector3(12.2f, 2.6f, 2.44f);
        var steel = Surface(0, colour);
        var frame = new StandardMaterial3D { AlbedoColor = colour.Darkened(0.35f), Metallic = 0.5f, Roughness = 0.6f };
        Node3D root = solid ? new StaticBody3D { CollisionLayer = Fighter.WorldLayer } : new Node3D();
        root.Position = at + new Vector3(0, size.Y / 2, 0); root.RotationDegrees = new Vector3(0, turn, 0);
        Solids.Add(new Box(root.Position.ToRules(), (size / 2).ToRules(), Mathf.DegToRad(turn)));
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = steel } });
        if (solid) root.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        foreach (var x in new[] { -1f, 1f })
            foreach (var z in new[] { -1f, 1f })
                root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, size.Y + 0.04f, 0.16f), Material = frame }, Position = new Vector3(x * (size.X / 2 - 0.06f), 0, z * (size.Z / 2 - 0.06f)) });
        foreach (var y in new[] { -1f, 1f })
            foreach (var z in new[] { -1f, 1f })
                root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(size.X, 0.14f, 0.14f), Material = frame }, Position = new Vector3(0, y * (size.Y / 2 - 0.05f), z * (size.Z / 2 - 0.05f)) });
        var bar = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.55f, 0.55f), Metallic = 0.8f, Roughness = 0.4f };
        foreach (var z in new[] { -0.75f, -0.3f, 0.3f, 0.75f })
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.02f, Height = size.Y - 0.3f, Material = bar }, Position = new Vector3(size.X / 2 + 0.03f, 0, z) });
        AddChild(root);
    }

    private void Place(Side side)
    {
        // Laid out for the left side and turned half way round for the right, so both sides get the same ground.
        var plan = new (Vector3 At, Vector3 Size, int Strength, CoverKind Kind, Stance Shelter)[]
        {
            (new Vector3(-9.2f, 0, -4.2f), new Vector3(1.0f, 2.25f, 1.1f), 2, CoverKind.Crates, Stance.Stand),
            (new Vector3(-8.8f, 0, 3.9f), new Vector3(1.0f, 2.25f, 1.1f), 2, CoverKind.Crates, Stance.Stand),
            (new Vector3(-5.0f, 0, 2.1f), new Vector3(0.45f, 1.1f, 2.6f), 2, CoverKind.Barrier, Stance.Crouch),
            (new Vector3(-6.0f, 0, -1.9f), new Vector3(0.45f, 1.1f, 2.2f), 2, CoverKind.Barrier, Stance.Crouch),
            (new Vector3(-4.6f, 0, -5.1f), new Vector3(0.6f, 0.66f, 1.8f), 1, CoverKind.Sandbags, Stance.Prone),
        };
        foreach (var (at, size, strength, kind, shelter) in plan)
        {
            var cover = new Cover { Size = size, Strength = strength, Kind = kind, Shelter = shelter, Side = side, Position = side == Side.Left ? at : new Vector3(-at.X, 0, -at.Z) };
            AddChild(cover);
            Covers.Add(cover);
        }
    }

    public void Restore() { foreach (var cover in Covers) cover.Restore(); }
}
