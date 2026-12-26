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

    private static StandardMaterial3D Metal(Color colour, float rough = 0.34f) => new() { AlbedoColor = colour, Metallic = 0.92f, Roughness = rough };
    private static StandardMaterial3D Polymer(Color colour) => new() { AlbedoColor = colour, Metallic = 0.05f, Roughness = 0.78f };
    private static readonly Color Blued = new(0.075f, 0.08f, 0.09f), Black = new(0.035f, 0.035f, 0.04f), Steel = new(0.62f, 0.63f, 0.65f), Tan = new(0.5f, 0.42f, 0.3f), Walnut = new(0.3f, 0.16f, 0.08f);

    public static Gun Make(Weapon weapon, Color laser)
    {
        var gun = new Gun();
        switch (weapon.Id)
        {
            case "compact": gun.Pistol(0.165f, Metal(Blued), Polymer(Tan), 0.088f, false); break;
            case "magnum": gun.Revolver(); break;
            case "match": gun.Pistol(0.225f, Metal(Steel, 0.26f), Polymer(Black), 0.105f, true); break;
            default: gun.Pistol(0.186f, Metal(Blued), Polymer(Black), 0.095f, false); break;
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
    private MeshInstance3D Tube(float radius, float length, Vector3 at, Material material, int sides = 16)
    {
        var part = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = sides, Material = material }, Position = at, RotationDegrees = new Vector3(90, 0, 0) };
        AddChild(part);
        return part;
    }

    private float _front, _rail;

    private void Pistol(float slide, Material metal, Material frame, float grip, bool match)
    {
        var back = -0.045f;
        var middle = back + slide / 2;
        _front = back + slide;
        Box(new Vector3(0.027f, 0.027f, slide), new Vector3(0, 0.031f, middle), metal);
        // Bevelled top of the slide, and the grooves you rack it by.
        Box(new Vector3(0.019f, 0.006f, slide - 0.004f), new Vector3(0, 0.046f, middle), metal);
        for (var i = 0; i < 7; i++) Box(new Vector3(0.0285f, 0.019f, 0.0022f), new Vector3(0, 0.031f, back + 0.008f + i * 0.0052f), Metal(Black, 0.5f));
        // The ejection port shows the barrel inside.
        Box(new Vector3(0.012f, 0.007f, 0.034f), new Vector3(0.0085f, 0.0415f, middle + 0.012f), Metal(new Color(0.5f, 0.5f, 0.52f), 0.2f));
        Tube(0.0068f, 0.012f, new Vector3(0, 0.031f, _front + 0.002f), Metal(Black, 0.3f));
        if (match)
        {
            for (var i = 0; i < 3; i++) Box(new Vector3(0.0285f, 0.008f, 0.01f), new Vector3(0, 0.04f, _front - 0.02f - i * 0.018f), Metal(Black, 0.5f));
            Box(new Vector3(0.003f, 0.004f, 0.012f), new Vector3(0, 0.0525f, _front - 0.01f), new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.2f, 0.1f), EmissionEnabled = true, Emission = new Color(0.9f, 0.2f, 0.1f), EmissionEnergyMultiplier = 0.6f });
        }
        // Sights.
        Box(new Vector3(0.0035f, 0.006f, 0.006f), new Vector3(0, 0.051f, _front - 0.008f), Metal(Black, 0.5f));
        foreach (var x in new[] { -0.0065f, 0.0065f }) Box(new Vector3(0.005f, 0.006f, 0.007f), new Vector3(x, 0.051f, back + 0.008f), Metal(Black, 0.5f));
        // Frame, the rail under the barrel, and the trigger guard.
        var frameLength = slide - 0.012f;
        Box(new Vector3(0.026f, 0.017f, frameLength), new Vector3(0, 0.0095f, back + frameLength / 2), frame);
        _rail = _front - 0.05f;
        Box(new Vector3(0.021f, 0.007f, 0.062f), new Vector3(0, -0.002f, _rail), frame);
        Box(new Vector3(0.011f, 0.0035f, 0.05f), new Vector3(0, -0.031f, 0.02f), frame);
        Box(new Vector3(0.011f, 0.034f, 0.0035f), new Vector3(0, -0.015f, 0.045f), frame, -8);
        Box(new Vector3(0.005f, 0.017f, 0.005f), new Vector3(0, -0.011f, 0.02f), Metal(Black, 0.4f), 18);
        // Grip, with a textured panel each side and the magazine's base plate.
        var down = -(grip / 2) - 0.002f;
        Box(new Vector3(0.027f, grip, 0.043f), new Vector3(0, down, -0.022f - grip * 0.13f), frame, -14);
        foreach (var x in new[] { -0.0138f, 0.0138f }) Box(new Vector3(0.0012f, grip * 0.62f, 0.03f), new Vector3(x, down - 0.006f, -0.022f - grip * 0.14f), Polymer(new Color(0.02f, 0.02f, 0.022f)), -14);
        Box(new Vector3(0.029f, 0.008f, match ? 0.056f : 0.047f), new Vector3(0, -grip - 0.004f, -0.022f - grip * 0.26f), Polymer(Black), -14);
        // The back of the slide and the beavertail above the hand.
        Box(new Vector3(0.02f, 0.008f, 0.02f), new Vector3(0, 0.006f, back - 0.006f), frame, 20);
        Muzzle = new Marker3D { Position = new Vector3(0, 0.031f, _front + 0.01f) };
        AddChild(Muzzle);
    }

    private void Revolver()
    {
        var steel = Metal(new Color(0.5f, 0.51f, 0.53f), 0.22f);
        var dark = Metal(Black, 0.45f);
        var wood = new StandardMaterial3D { AlbedoColor = Walnut, Roughness = 0.55f, Metallic = 0 };
        // Frame around the cylinder, top strap, and the cylinder with its flutes.
        Box(new Vector3(0.016f, 0.05f, 0.03f), new Vector3(0, 0.02f, -0.036f), steel);
        Box(new Vector3(0.014f, 0.007f, 0.066f), new Vector3(0, 0.0495f, 0), steel);
        Box(new Vector3(0.014f, 0.012f, 0.06f), new Vector3(0, -0.004f, 0.002f), steel);
        Tube(0.0215f, 0.042f, new Vector3(0, 0.023f, 0.002f), steel, 24);
        for (var i = 0; i < 6; i++)
        {
            var angle = Mathf.Tau * i / 6;
            Tube(0.006f, 0.03f, new Vector3(Mathf.Cos(angle) * 0.0205f, 0.023f + Mathf.Sin(angle) * 0.0205f, 0.008f), dark, 8);
        }
        // Barrel, the rib on top and the lug underneath.
        _front = 0.17f;
        Box(new Vector3(0.016f, 0.03f, 0.014f), new Vector3(0, 0.03f, 0.03f), steel);
        Tube(0.0095f, _front - 0.03f, new Vector3(0, 0.034f, (_front + 0.03f) / 2), steel);
        Box(new Vector3(0.007f, 0.005f, _front - 0.034f), new Vector3(0, 0.0455f, (_front + 0.034f) / 2), steel);
        Box(new Vector3(0.012f, 0.012f, _front - 0.05f), new Vector3(0, 0.02f, (_front + 0.036f) / 2), steel);
        Tube(0.0062f, 0.006f, new Vector3(0, 0.034f, _front), dark);
        Box(new Vector3(0.003f, 0.008f, 0.012f), new Vector3(0, 0.052f, _front - 0.01f), dark);
        Box(new Vector3(0.012f, 0.006f, 0.008f), new Vector3(0, 0.055f, -0.03f), dark);
        // Hammer, trigger and guard.
        Box(new Vector3(0.006f, 0.02f, 0.008f), new Vector3(0, 0.05f, -0.052f), dark, -30);
        Box(new Vector3(0.01f, 0.0035f, 0.046f), new Vector3(0, -0.036f, 0.004f), steel);
        Box(new Vector3(0.01f, 0.03f, 0.0035f), new Vector3(0, -0.022f, 0.027f), steel, -10);
        Box(new Vector3(0.005f, 0.018f, 0.005f), new Vector3(0, -0.02f, 0.004f), dark, 20);
        // A wooden grip in two angled pieces, so it curves like the real thing.
        Box(new Vector3(0.026f, 0.06f, 0.034f), new Vector3(0, -0.03f, -0.05f), wood, -22);
        Box(new Vector3(0.027f, 0.055f, 0.038f), new Vector3(0, -0.075f, -0.07f), wood, -10);
        Box(new Vector3(0.004f, 0.004f, 0.004f), new Vector3(0.0135f, -0.045f, -0.056f), steel);
        _rail = 0.105f;
        Muzzle = new Marker3D { Position = new Vector3(0, 0.034f, _front + 0.006f) };
        AddChild(Muzzle);
    }

    /// <summary>The laser sight: a small housing clamped under the barrel with a lit lens at the front.</summary>
    private void Sight(Color colour)
    {
        var body = Polymer(Black);
        Box(new Vector3(0.019f, 0.017f, 0.046f), new Vector3(0, -0.0135f, _rail), body);
        Box(new Vector3(0.023f, 0.006f, 0.014f), new Vector3(0, -0.006f, _rail - 0.008f), Metal(Black, 0.5f));
        Box(new Vector3(0.006f, 0.004f, 0.008f), new Vector3(0.011f, -0.014f, _rail - 0.012f), Polymer(new Color(0.25f, 0.25f, 0.25f)));
        var lens = new StandardMaterial3D { AlbedoColor = Colors.Black, EmissionEnabled = true, Emission = colour, EmissionEnergyMultiplier = 5 };
        Tube(0.0042f, 0.003f, new Vector3(0, -0.0135f, _rail + 0.024f), lens, 10);
        Lens = new Marker3D { Position = new Vector3(0, -0.0135f, _rail + 0.027f) };
        AddChild(Lens);
    }
}
