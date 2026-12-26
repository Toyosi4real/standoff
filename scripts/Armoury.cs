using Godot;
using Standoff.Rules;

namespace Standoff;

/// <summary>A handgun built part by part. The barrel points along +Z and the grip hangs down at the back.</summary>
public partial class Gun : Node3D
{
    /// <summary>The end of the barrel, where the bullet leaves.</summary>
    public Marker3D Muzzle { get; private set; } = null!;
    /// <summary>The front of the laser sight under the barrel, where the beam starts.</summary>
    public Marker3D Lens { get; private set; } = null!;

    private static StandardMaterial3D Metal(Color colour, float rough = 0.34f) => new() { AlbedoColor = colour, Metallic = 0.92f, Roughness = rough, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    private static StandardMaterial3D Polymer(Color colour, float rough = 0.78f) => new() { AlbedoColor = colour, Metallic = 0.05f, Roughness = rough, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    private static StandardMaterial3D Glow(Color colour, float energy) => new() { AlbedoColor = colour, EmissionEnabled = true, Emission = colour, EmissionEnergyMultiplier = energy };
    private static readonly Color Blued = new(0.075f, 0.08f, 0.09f), Black = new(0.035f, 0.035f, 0.04f), Steel = new(0.46f, 0.47f, 0.49f), Tan = new(0.5f, 0.42f, 0.3f), Walnut = new(0.3f, 0.16f, 0.08f);

    public static Gun Make(Weapon weapon, Color laser)
    {
        var gun = new Gun();
        switch (weapon.Id)
        {
            case "compact": gun.Pistol(0.165f, Metal(Blued), Polymer(Tan), Polymer(new Color(0.36f, 0.3f, 0.2f), 0.95f), 0.088f, false); break;
            case "magnum": gun.Revolver(); break;
            case "match": gun.Pistol(0.225f, Metal(Steel, 0.46f), Polymer(Black), Polymer(new Color(0.015f, 0.015f, 0.017f), 0.95f), 0.105f, true); break;
            default: gun.Pistol(0.186f, Metal(Blued), Polymer(Black), Polymer(new Color(0.015f, 0.015f, 0.017f), 0.95f), 0.095f, false); break;
        }
        gun.Sight(laser);
        return gun;
    }

    private MeshInstance3D Box(Vector3 size, Vector3 at, Material material, float tilt = 0)
    {
        var part = new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = material }, Position = at, RotationDegrees = new Vector3(tilt, 0, 0) };
        AddChild(part);
        return part;
    }

    /// <summary>A round part lying along the barrel.</summary>
    private MeshInstance3D Tube(float radius, float length, Vector3 at, Material material, int sides = 20)
    {
        var part = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = sides, Material = material }, Position = at, RotationDegrees = new Vector3(90, 0, 0) };
        AddChild(part);
        return part;
    }

    /// <summary>A round part lying across the gun: a pin, a button, a screw head.</summary>
    private MeshInstance3D Pin(float radius, float length, Vector3 at, Material material)
    {
        var part = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = 14, Material = material }, Position = at, RotationDegrees = new Vector3(0, 0, 90) };
        AddChild(part);
        return part;
    }

    /// <summary>
    /// A part cut from its side view: the outline, given as (forward, up) points, is given thickness across the gun,
    /// with its edges chamfered so it catches the light like a machined or moulded piece and not like a block.
    /// </summary>
    private MeshInstance3D Slab(Vector2[] outline, float width, float bevel, Material material, float offset = 0)
    {
        var count = outline.Length;
        float area = 0;
        for (var i = 0; i < count; i++) { var a = outline[i]; var b = outline[(i + 1) % count]; area += a.X * b.Y - b.X * a.Y; }
        var turn = area > 0 ? 1f : -1f;
        // The same outline pulled inwards, for the faces at each side.
        // On a thin part a full chamfer would fold the face over itself, so it is eased off until the face can be filled.
        var inner = outline; var triangles = System.Array.Empty<int>();
        for (var inset = bevel; ; inset *= 0.5f)
        {
            if (inset < bevel * 0.1f) inset = 0;
            inner = new Vector2[count];
            for (var i = 0; i < count; i++)
            {
                var before = (outline[i] - outline[(i + count - 1) % count]).Normalized();
                var after = (outline[(i + 1) % count] - outline[i]).Normalized();
                var normal = (new Vector2(-before.Y, before.X) + new Vector2(-after.Y, after.X)) * turn;
                var length = normal.Length();
                inner[i] = length < 0.2f ? outline[i] : outline[i] + normal / length * Mathf.Min(inset / Mathf.Max(length / 2, 0.5f), inset * 2);
            }
            triangles = Simple(inner) ? Geometry2D.TriangulatePolygon(inner) : System.Array.Empty<int>();
            if (triangles.Length > 0 || inset == 0) break;
        }
        var half = width / 2; var shoulder = half - bevel;
        Vector3 At(Vector2 point, float x) => new(x + offset, point.Y, point.X);
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        tool.SetSmoothGroup(uint.MaxValue);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { tool.AddVertex(a); tool.AddVertex(b); tool.AddVertex(c); tool.AddVertex(a); tool.AddVertex(c); tool.AddVertex(d); }
        for (var i = 0; i < count; i++)
        {
            var next = (i + 1) % count;
            Quad(At(outline[i], -shoulder), At(outline[next], -shoulder), At(outline[next], shoulder), At(outline[i], shoulder));
            if (bevel <= 0) continue;
            Quad(At(outline[i], shoulder), At(outline[next], shoulder), At(inner[next], half), At(inner[i], half));
            Quad(At(outline[next], -shoulder), At(outline[i], -shoulder), At(inner[i], -half), At(inner[next], -half));
        }
        var face = inner;
        if (triangles.Length == 0) GD.PushWarning("A gun part's outline could not be filled.");
        for (var i = 0; i < triangles.Length; i += 3)
            foreach (var x in new[] { half, -half })
                for (var k = 0; k < 3; k++) tool.AddVertex(At(face[triangles[i + (x > 0 ? k : 2 - k)]], x));
        tool.GenerateNormals();
        var mesh = tool.Commit();
        mesh.SurfaceSetMaterial(0, material);
        var part = new MeshInstance3D { Mesh = mesh };
        AddChild(part);
        return part;
    }

    private static Vector2 P(float forward, float up) => new(forward, up);

    /// <summary>Whether an outline is free of edges that cross one another.</summary>
    private static bool Simple(Vector2[] points)
    {
        var count = points.Length;
        for (var i = 0; i < count; i++)
            for (var j = i + 2; j < count; j++)
            {
                if (i == 0 && j == count - 1) continue;
                if (Geometry2D.SegmentIntersectsSegment(points[i], points[(i + 1) % count], points[j], points[(j + 1) % count]).VariantType != Variant.Type.Nil) return false;
            }
        return true;
    }

    private float _front, _rail;

    private void Pistol(float slide, Material metal, Material frame, Material grain, float grip, bool match)
    {
        var back = -0.045f;
        _front = back + slide;
        var dark = Metal(Black, 0.5f);
        var bright = Metal(new Color(0.55f, 0.55f, 0.57f), 0.2f);
        var white = Glow(new Color(0.9f, 0.9f, 0.85f), 0.5f);

        // The slide: flat sides, a chamfered top, the nose cut back under the muzzle.
        Slab(new[] { P(back, 0.0185f), P(_front - 0.005f, 0.0185f), P(_front, 0.0235f), P(_front, 0.041f), P(_front - 0.004f, 0.0465f), P(back + 0.004f, 0.0465f), P(back, 0.043f) }, 0.0265f, 0.0045f, metal);
        // Grooves at the back to rack it by, leaning forward as cut ones do.
        for (var i = 0; i < 8; i++) Box(new Vector3(0.0272f, 0.02f, 0.0019f), new Vector3(0, 0.031f, back + 0.008f + i * 0.0046f), dark, 12);
        // The ejection port, with the barrel's chamber showing in it.
        Box(new Vector3(0.0125f, 0.0075f, 0.036f), new Vector3(0.0075f, 0.0432f, back + slide * 0.52f), Metal(new Color(0.02f, 0.02f, 0.02f), 0.7f));
        Box(new Vector3(0.0105f, 0.0075f, 0.026f), new Vector3(0.0072f, 0.0424f, back + slide * 0.52f - 0.003f), match ? Metal(new Color(0.72f, 0.55f, 0.25f), 0.25f) : bright);
        Box(new Vector3(0.0015f, 0.004f, 0.012f), new Vector3(0.0134f, 0.034f, back + slide * 0.52f - 0.02f), dark);   // extractor
        // Muzzle: the barrel inside the slide, its bore, and the recoil spring's guide rod beneath.
        Tube(0.0072f, 0.006f, new Vector3(0, 0.034f, _front + (match ? 0.008f : 0.001f)), match ? Metal(new Color(0.72f, 0.55f, 0.25f), 0.25f) : bright);
        if (match) Tube(0.0078f, 0.004f, new Vector3(0, 0.034f, _front + 0.012f), dark);
        Tube(0.0046f, 0.0064f, new Vector3(0, 0.034f, _front + (match ? 0.0125f : 0.0012f)), Metal(new Color(0.01f, 0.01f, 0.01f), 0.9f));
        Tube(0.0034f, 0.003f, new Vector3(0, 0.0235f, _front - 0.0008f), bright);
        if (match)
        {
            // Lightening cuts through the slide, showing the barrel, and a fibre-optic front sight.
            for (var i = 0; i < 3; i++)
            {
                Box(new Vector3(0.0272f, 0.0085f, 0.014f), new Vector3(0, 0.035f, _front - 0.03f - i * 0.022f), Metal(new Color(0.72f, 0.55f, 0.25f), 0.3f), 0);
                Box(new Vector3(0.012f, 0.004f, 0.014f), new Vector3(0, 0.0452f, _front - 0.03f - i * 0.022f), Metal(new Color(0.02f, 0.02f, 0.02f), 0.7f));
            }
            Tube(0.0013f, 0.014f, new Vector3(0, 0.0515f, _front - 0.012f), Glow(new Color(1f, 0.22f, 0.08f), 1.6f), 8);
        }
        // Sights: a ramped front post and a notched rear, each with white dots.
        Slab(new[] { P(_front - 0.018f, 0.0465f), P(_front - 0.006f, 0.0465f), P(_front - 0.007f, 0.0525f), P(_front - 0.012f, 0.0525f) }, 0.0036f, 0.0004f, dark);
        if (!match) Tube(0.0011f, 0.0006f, new Vector3(0, 0.0505f, _front - 0.0125f), white, 8);
        foreach (var x in new[] { -0.0068f, 0.0068f })
        {
            Slab(new[] { P(back + 0.004f, 0.0465f), P(back + 0.017f, 0.0465f), P(back + 0.012f, 0.0528f), P(back + 0.004f, 0.0528f) }, 0.0058f, 0.0005f, dark, x);
            Tube(0.0011f, 0.0006f, new Vector3(x, 0.0505f, back + 0.0038f), white, 8);
        }
        // Frame: the dust cover under the slide, with its accessory rail.
        Slab(new[] { P(back, 0.004f), P(_front - 0.016f, 0.004f), P(_front - 0.008f, 0.011f), P(_front - 0.008f, 0.0185f), P(back, 0.0185f) }, 0.0272f, 0.003f, frame);
        _rail = _front - 0.05f;
        Box(new Vector3(0.0215f, 0.006f, 0.064f), new Vector3(0, 0.0015f, _rail), frame);
        for (var i = 0; i < 4; i++) Box(new Vector3(0.0225f, 0.0032f, 0.0034f), new Vector3(0, -0.0002f, _rail - 0.022f + i * 0.0125f), grain);
        // Controls: takedown lever, slide stop, magazine release.
        Box(new Vector3(0.0015f, 0.0035f, 0.012f), new Vector3(-0.0138f, 0.014f, 0.028f), dark);
        Slab(new[] { P(-0.03f, 0.0135f), P(-0.004f, 0.0135f), P(-0.004f, 0.0165f), P(-0.022f, 0.018f), P(-0.03f, 0.018f) }, 0.0018f, 0.0003f, dark, -0.0142f);
        Pin(0.0036f, 0.0296f, new Vector3(0, -0.0085f, 0.0045f), grain);
        foreach (var z in new[] { 0.012f, -0.034f }) Pin(0.0014f, 0.0276f, new Vector3(0, 0.0095f, z), dark);
        // Trigger guard: one piece, undercut where the middle finger sits, squared at the front.
        Slab(new[] { P(0.008f, 0.005f), P(0.012f, -0.026f), P(0.018f, -0.033f), P(0.043f, -0.033f), P(0.05f, -0.027f), P(0.052f, 0.005f), P(0.0475f, 0.005f), P(0.046f, -0.025f), P(0.0415f, -0.029f), P(0.02f, -0.029f), P(0.016f, -0.024f), P(0.0135f, 0.005f) }, 0.0125f, 0.002f, frame);
        // Trigger: a curved blade, with the safety tab in its face.
        Slab(new[] { P(0.024f, 0.004f), P(0.031f, 0.004f), P(0.0315f, -0.008f), P(0.035f, -0.021f), P(0.0325f, -0.0225f), P(0.028f, -0.012f), P(0.025f, -0.006f) }, 0.0062f, 0.001f, dark);
        Slab(new[] { P(0.0312f, -0.004f), P(0.0326f, -0.004f), P(0.0352f, -0.017f), P(0.034f, -0.0175f) }, 0.002f, 0, bright);
        // Grip: raked back, swelling into the palm, with a beavertail over the web of the hand.
        var rake = grip * 0.3f;
        var body = new[]
        {
            P(0.0135f, 0.0185f), P(0.0135f, 0.002f), P(0.0105f, -0.014f), P(0.007f - rake * 0.45f, -grip * 0.5f), P(0.005f - rake, -grip + 0.003f),
            P(0.003f - rake, -grip), P(-0.043f - rake, -grip), P(-0.046f - rake, -grip + 0.006f), P(-0.0505f - rake * 0.55f, -grip * 0.56f),
            P(-0.0495f - rake * 0.2f, -grip * 0.27f), P(-0.052f, -0.012f), P(-0.061f, -0.002f), P(-0.064f, 0.0055f), P(-0.058f, 0.0125f), P(back, 0.0185f),
        };
        Slab(body, 0.0282f, 0.0065f, frame);
        // Stippled panels each side, and three grooves on the front strap.
        var panel = new[]
        {
            P(0.004f, -0.02f), P(0.002f - rake * 0.45f, -grip * 0.5f), P(-0.001f - rake, -grip + 0.012f), P(-0.039f - rake, -grip + 0.012f),
            P(-0.0435f - rake * 0.55f, -grip * 0.56f), P(-0.0425f - rake * 0.2f, -grip * 0.27f), P(-0.043f, -0.02f),
        };
        Slab(panel, 0.0288f, 0.0052f, grain);
        // The magazine's base plate, wider on the match pistol, where it becomes a flared well.
        var plate = match ? 0.012f : 0.007f;
        Slab(new[] { P(0.009f - rake, -grip + 0.001f), P(0.009f - rake - 0.002f, -grip - plate), P(-0.047f - rake, -grip - plate), P(-0.049f - rake, -grip + 0.001f) }, match ? 0.034f : 0.0296f, 0.004f, match ? metal : Polymer(Black));
        Muzzle = new Marker3D { Position = new Vector3(0, 0.034f, _front + (match ? 0.016f : 0.008f)) };
        AddChild(Muzzle);
    }

    private void Revolver()
    {
        var steel = Metal(new Color(0.46f, 0.47f, 0.49f), 0.44f);
        var shade = Metal(new Color(0.3f, 0.31f, 0.33f), 0.32f);
        var dark = Metal(Black, 0.45f);
        var wood = new StandardMaterial3D { AlbedoColor = Walnut, Roughness = 0.5f, Metallic = 0, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        var darkWood = new StandardMaterial3D { AlbedoColor = Walnut * 0.6f, Roughness = 0.85f, Metallic = 0, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        var centre = 0.024f;   // height of the cylinder's axis
        // The frame, in one piece around the cylinder's window: recoil shield behind, top strap above, crane below, barrel boss ahead.
        Slab(new[] { P(-0.0215f, -0.008f), P(-0.0215f, 0.053f), P(-0.03f, 0.053f), P(-0.043f, 0.043f), P(-0.052f, 0.024f), P(-0.052f, 0.004f), P(-0.04f, -0.008f) }, 0.03f, 0.008f, steel);
        Slab(new[] { P(-0.03f, 0.047f), P(0.044f, 0.047f), P(0.044f, 0.0535f), P(-0.03f, 0.0535f) }, 0.015f, 0.002f, steel);
        Slab(new[] { P(-0.04f, -0.008f), P(0.03f, -0.008f), P(0.044f, 0.002f), P(0.044f, 0.006f), P(0.025f, 0.0f), P(-0.0215f, 0.0f) }, 0.016f, 0.002f, steel);
        Slab(new[] { P(0.0255f, 0.0f), P(0.044f, 0.006f), P(0.044f, 0.047f), P(0.0255f, 0.047f) }, 0.018f, 0.003f, steel);
        // The cylinder: six flutes at the front, a stop notch for each chamber, the ejector star at the back.
        Tube(0.0218f, 0.0435f, new Vector3(0, centre, 0.002f), steel, 36);
        Tube(0.0222f, 0.004f, new Vector3(0, centre, -0.0165f), shade, 36);
        for (var i = 0; i < 6; i++)
        {
            var angle = Mathf.Tau * (i + 0.5f) / 6;
            var across = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            Tube(0.0072f, 0.027f, across * 0.0238f + new Vector3(0, centre, 0.0105f), shade, 14);
            var notch = Mathf.Tau * i / 6;
            var cut = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.0036f, 0.0012f, 0.006f), Material = dark }, Position = new Vector3(Mathf.Cos(notch) * 0.0216f, centre + Mathf.Sin(notch) * 0.0216f, -0.01f), Rotation = new Vector3(0, 0, notch + Mathf.Pi / 2) };
            AddChild(cut);
            // The chambers, seen from the front.
            Tube(0.0052f, 0.0008f, new Vector3(Mathf.Cos(notch) * 0.0135f, centre + Mathf.Sin(notch) * 0.0135f, 0.0238f), Metal(new Color(0.01f, 0.01f, 0.01f), 0.9f), 12);
        }
        Tube(0.0045f, 0.047f, new Vector3(0, centre, 0.002f), shade, 12);
        // Barrel with a full underlug that shrouds the ejector rod, and a ventilated rib along the top.
        _front = 0.176f;
        var barrel = 0.036f;
        Tube(0.0098f, _front - 0.042f, new Vector3(0, barrel, (_front + 0.042f) / 2), steel, 24);
        Slab(new[] { P(0.044f, 0.006f), P(_front - 0.008f, 0.006f), P(_front, 0.014f), P(_front, 0.03f), P(0.044f, 0.03f) }, 0.0145f, 0.0045f, steel);
        Tube(0.0034f, 0.02f, new Vector3(0, 0.0135f, 0.036f), shade, 10);   // the ejector rod, where it shows
        Slab(new[] { P(0.044f, 0.044f), P(_front - 0.002f, 0.044f), P(_front - 0.002f, 0.049f), P(0.044f, 0.0535f) }, 0.0085f, 0.0012f, steel);
        for (var i = 0; i < 5; i++) Box(new Vector3(0.0095f, 0.0028f, 0.013f), new Vector3(0, 0.0452f, 0.058f + i * 0.021f), Metal(new Color(0.02f, 0.02f, 0.02f), 0.8f));
        // Muzzle crown and bore.
        Tube(0.0086f, 0.0016f, new Vector3(0, barrel, _front + 0.0004f), shade, 24);
        Tube(0.0052f, 0.002f, new Vector3(0, barrel, _front + 0.0006f), Metal(new Color(0.01f, 0.01f, 0.01f), 0.9f), 16);
        // Sights: a ramped blade with a red insert, and an adjustable rear.
        Slab(new[] { P(_front - 0.03f, 0.049f), P(_front - 0.004f, 0.049f), P(_front - 0.006f, 0.0585f), P(_front - 0.011f, 0.0585f) }, 0.0034f, 0.0004f, dark);
        Box(new Vector3(0.0036f, 0.004f, 0.0012f), new Vector3(0, 0.0562f, _front - 0.0108f), Glow(new Color(1f, 0.18f, 0.08f), 1.2f), -28);
        Slab(new[] { P(-0.031f, 0.0535f), P(-0.012f, 0.0535f), P(-0.016f, 0.059f), P(-0.031f, 0.059f) }, 0.013f, 0.001f, dark);
        Box(new Vector3(0.0034f, 0.0034f, 0.003f), new Vector3(0, 0.0585f, -0.0305f), Metal(new Color(0.01f, 0.01f, 0.01f), 0.9f));
        // Hammer with a chequered spur, the cylinder latch, and the side-plate screws.
        Slab(new[] { P(-0.04f, 0.036f), P(-0.034f, 0.05f), P(-0.04f, 0.06f), P(-0.054f, 0.064f), P(-0.056f, 0.06f), P(-0.046f, 0.055f), P(-0.048f, 0.04f) }, 0.007f, 0.0012f, dark);
        Slab(new[] { P(-0.04f, 0.018f), P(-0.028f, 0.018f), P(-0.027f, 0.027f), P(-0.04f, 0.029f) }, 0.0025f, 0.0006f, dark, -0.0152f);
        foreach (var (z, y) in new[] { (-0.036f, 0.004f), (0.012f, -0.004f), (-0.046f, 0.03f) }) Pin(0.0017f, 0.0165f + (z < -0.03f ? 0.014f : 0), new Vector3(0, y, z), shade);
        // Trigger guard and a smooth, curved trigger.
        Slab(new[] { P(-0.024f, -0.008f), P(-0.02f, -0.034f), P(-0.014f, -0.04f), P(0.014f, -0.04f), P(0.024f, -0.03f), P(0.03f, -0.008f), P(0.026f, -0.008f), P(0.0205f, -0.028f), P(0.0125f, -0.036f), P(-0.0125f, -0.036f), P(-0.0165f, -0.031f), P(-0.019f, -0.008f) }, 0.0115f, 0.002f, steel);
        Slab(new[] { P(-0.006f, -0.008f), P(0.002f, -0.008f), P(0.0025f, -0.018f), P(0.007f, -0.03f), P(0.0045f, -0.0315f), P(-0.001f, -0.022f), P(-0.005f, -0.016f) }, 0.0068f, 0.0012f, dark);
        // Walnut grips: a swelling palm, a flared butt, chequered panels and a brass medallion.
        var stock = new[]
        {
            P(-0.0225f, -0.008f), P(-0.0235f, -0.03f), P(-0.03f, -0.058f), P(-0.033f, -0.088f), P(-0.03f, -0.106f), P(-0.036f, -0.112f),
            P(-0.084f, -0.108f), P(-0.09f, -0.1f), P(-0.084f, -0.072f), P(-0.07f, -0.04f), P(-0.062f, -0.012f), P(-0.06f, 0.006f), P(-0.05f, 0.012f), P(-0.04f, -0.008f),
        };
        Slab(stock, 0.031f, 0.0085f, wood);
        Slab(new[] { P(-0.036f, -0.05f), P(-0.04f, -0.094f), P(-0.076f, -0.094f), P(-0.072f, -0.068f), P(-0.062f, -0.044f) }, 0.0316f, 0.0075f, darkWood);
        Pin(0.0042f, 0.0314f, new Vector3(0, -0.026f, -0.045f), Metal(new Color(0.75f, 0.58f, 0.22f), 0.3f));
        Pin(0.002f, 0.0318f, new Vector3(0, -0.072f, -0.056f), shade);
        _rail = 0.112f;
        // A short rail clamped under the lug for the laser.
        Box(new Vector3(0.016f, 0.005f, 0.05f), new Vector3(0, 0.0035f, _rail), dark);
        Muzzle = new Marker3D { Position = new Vector3(0, barrel, _front + 0.006f) };
        AddChild(Muzzle);
    }

    /// <summary>The laser sight: a small housing clamped under the barrel with a lit lens at the front.</summary>
    private void Sight(Color colour)
    {
        var body = Polymer(Black);
        // The housing, chamfered, with its rail clamp, a cross bolt, a switch and the lit lens in a bezel.
        Slab(new[] { P(_rail - 0.023f, -0.005f), P(_rail + 0.023f, -0.005f), P(_rail + 0.023f, -0.019f), P(_rail + 0.016f, -0.0225f), P(_rail - 0.017f, -0.0225f), P(_rail - 0.023f, -0.017f) }, 0.0195f, 0.0035f, body);
        Box(new Vector3(0.0235f, 0.0062f, 0.015f), new Vector3(0, -0.0045f, _rail - 0.008f), Metal(Black, 0.5f));
        Pin(0.0021f, 0.0262f, new Vector3(0, -0.0045f, _rail - 0.008f), Metal(new Color(0.4f, 0.4f, 0.42f), 0.3f));
        Box(new Vector3(0.0215f, 0.0045f, 0.007f), new Vector3(0, -0.015f, _rail - 0.02f), Polymer(new Color(0.28f, 0.28f, 0.28f)));
        Tube(0.0062f, 0.003f, new Vector3(0, -0.0135f, _rail + 0.0232f), Metal(new Color(0.2f, 0.2f, 0.21f), 0.3f), 16);
        Tube(0.0042f, 0.0032f, new Vector3(0, -0.0135f, _rail + 0.0236f), new StandardMaterial3D { AlbedoColor = Colors.Black, EmissionEnabled = true, Emission = colour, EmissionEnergyMultiplier = 5 }, 12);
        Lens = new Marker3D { Position = new Vector3(0, -0.0135f, _rail + 0.027f) };
        AddChild(Lens);
    }
}
