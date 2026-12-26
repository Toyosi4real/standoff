using System;
using Godot;
using Standoff.Rules;

namespace Standoff;

/// <summary>The trailer's graphics: titles that assemble letter by letter, section cards that wipe across, lower thirds, stat panels and the end card.</summary>
public partial class Promo : Control
{
    /// <summary>Seconds into the trailer.</summary>
    public float T;
    /// <summary>Set to the moment of each camera cut, for the brief flash that sells it.</summary>
    public float CutAt = -9;

    private Font _bold = null!, _medium = null!;
    private static readonly Color Ink = new(0.97f, 0.96f, 0.93f), Amber = Arena.Accent, Night = new(0.04f, 0.04f, 0.04f);

    private readonly record struct Line(float At, float For, string Text, int Size = 96, float Y = 0.5f);
    private readonly record struct Card(float At, string Number, string Title);
    private readonly record struct Lower(float At, float For, string Title, string Sub);
    private readonly record struct Tag(float At, float For, string Word, string Count);
    private readonly record struct Skill(float At, float For, string Title, string Sub, int Pips);

    private static readonly Line[] Lines =
    {
        new(2, 3.6f, "THREE BULLETS."), new(6, 3.6f, "ONE LASER."), new(10, 5.2f, "NOWHERE TO HIDE FOR LONG.", 76),
        new(198, 2.4f, "AIM.", 150), new(202, 2.4f, "SQUEEZE.", 150), new(206, 2.4f, "MOVE.", 150), new(210, 2.6f, "BREAK COVER.", 120),
        new(214, 4.6f, "HOLD YOUR NERVE.", 110), new(220.5f, 6.6f, "THREE BULLETS. ONE LASER.", 78),
    };
    private static readonly Card[] Cards =
    {
        new(24, "01", "THE DUEL"), new(64, "02", "MOVE OR GET HIT"), new(104, "03", "COVER WEARS OUT"), new(128, "04", "THE ARMOURY"), new(168, "05", "BUILT FOR THUMBS"),
    };
    private static readonly Lower[] Lowers =
    {
        new(27, 6, "YOU SHOOT", "Three bullets. Twelve seconds."),
        new(34.5f, 6, "THEY DODGE", "The laser shows exactly where the gun is pointing."),
        new(42, 7, "MISS THREE TIMES", "and the gun changes hands."),
        new(51, 7.5f, "ONE HIT", "wins the round. First to three wins the match."),
        new(107, 6.5f, "CONCRETE. TIMBER. SANDBAGS.", "Each stops a bullet or two. Then it is gone."),
        new(116, 8, "HIDE TOO LONG", "and your hiding place is shot away."),
        new(171, 7.5f, "TOUCH CONTROLS", "A thumb stick, drag to aim, and buttons under your thumb."),
        new(180, 8, "OR KEYBOARD AND MOUSE", "The same game on a computer."),
        new(189, 6.2f, "THREE OPPONENTS", "Rookie. Marksman. Deadeye."),
    };
    private static readonly Tag[] Tags =
    {
        new(66, 5.6f, "RUN", "01"), new(72, 7.6f, "SPRINT", "02"), new(80, 7.6f, "CROUCH", "03"), new(88, 7.6f, "CRAWL", "04"), new(96, 7.6f, "ROLL", "05"),
    };
    private static readonly Skill[] Skills =
    {
        new(149, 4.3f, "BODY ARMOUR", "Up to three plates a match. Each stops one bullet.", 3),
        new(153.5f, 4.3f, "STRENGTH", "Move faster. Roll further.", 5),
        new(158, 4.3f, "STAMINA", "More to spend, and back sooner.", 5),
        new(162.5f, 4.8f, "FOCUS", "A steadier hand. Earned by playing: nothing costs real money.", 5),
    };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var file = GD.Load<FontFile>("res://assets/fonts/Archivo.woff2");
        var tag = TextServerManager.GetPrimaryInterface().NameToTag("wght");
        _bold = new FontVariation { BaseFont = file, VariationOpentype = new Godot.Collections.Dictionary { { tag, 900 } } };
        _medium = new FontVariation { BaseFont = file, VariationOpentype = new Godot.Collections.Dictionary { { tag, 500 } } };
    }

    public override void _Process(double delta) => QueueRedraw();

    private static float Out(float x) { x = Mathf.Clamp(x, 0, 1); return 1 - Mathf.Pow(1 - x, 4); }
    private static float In(float x) { x = Mathf.Clamp(x, 0, 1); return x * x * x; }

    public override void _Draw()
    {
        var size = Size;
        var phone = T is >= 169.6f and < 196;
        // Cinema bars, except where the picture is being shown as a phone screen.
        if (!phone)
        {
            var bar = 74 * Out((T - 0.2f) / 1.2f);
            DrawRect(new Rect2(0, 0, size.X, bar), Night);
            DrawRect(new Rect2(0, size.Y - bar, size.X, bar), Night);
            if (T is > 24 and < 228)
            {
                Write(_bold, "STANDOFF", new Vector2(56, 46), 17, new Color(Ink, 0.75f), 0, 5);
                // A thin line that crosses the top bar once every bar of music.
                var sweep = T % 2 / 2;
                DrawRect(new Rect2(size.X - 356, 40, 300, 2), new Color(1, 1, 1, 0.15f));
                DrawRect(new Rect2(size.X - 356, 40, 300 * sweep, 2), Amber);
            }
        }
        else Phone(size);

        // The cold open fades up from black; the very end fades back to it.
        if (T < 2.2f) DrawRect(new Rect2(Vector2.Zero, size), new Color(Night, 1 - Out(T / 2.2f)));

        foreach (var tag in Tags) if (T >= tag.At && T < tag.At + tag.For) Label(tag, size);
        foreach (var lower in Lowers) if (T >= lower.At && T < lower.At + lower.For) Third(lower, size);
        foreach (var skill in Skills) if (T >= skill.At && T < skill.At + skill.For) Train(skill, size);
        for (var i = 0; i < 4; i++) { var at = 130.4f + i * 4.4f; if (T >= at && T < at + 4.4f) GunPanel(Weapon.All[i], T - at, 4.4f, size); }
        foreach (var line in Lines) if (T >= line.At && T < line.At + line.For) Kinetic(line.Text, T - line.At, line.For, new Vector2(size.X / 2, size.Y * line.Y + line.Size * 0.34f), line.Size, Ink, true);
        if (T is >= 16 and < 24) Logo(T - 16, 8, size, "A 3D DUEL OF NERVE");
        if (T >= 228) End(T - 228, size);

        // A two-frame flash on each cut.
        var since = T - CutAt;
        if (since is >= 0 and < 0.07f) DrawRect(new Rect2(Vector2.Zero, size), new Color(1, 1, 1, 0.22f * (1 - since / 0.07f)));
        foreach (var card in Cards) if (T >= card.At - 0.35f && T < card.At + 1.5f) Wipe(card, T - card.At + 0.35f, size);
        if (T > 237.5f) DrawRect(new Rect2(Vector2.Zero, size), new Color(Night, In((T - 237.5f) / 2.3f)));
    }

    /// <summary>Text that builds letter by letter, each rising into place, then spreads and fades as it leaves.</summary>
    private void Kinetic(string text, float age, float life, Vector2 centre, int size, Color colour, bool underline)
    {
        var leaving = Mathf.Clamp((age - (life - 0.45f)) / 0.45f, 0, 1);
        var spread = (int)(size * 0.04f + 26 * In(leaving));
        var font = new FontVariation { BaseFont = _bold, SpacingGlyph = spread };
        var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var x = centre.X - width / 2;
        for (var i = 0; i < text.Length; i++)
        {
            var letter = text[i].ToString();
            var arrive = Out((age - i * 0.028f) / 0.34f);
            var alpha = arrive * (1 - leaving);
            var advance = font.GetStringSize(letter, HorizontalAlignment.Left, -1, size).X;
            if (letter != " " && alpha > 0.01f)
            {
                var at = new Vector2(x, centre.Y + (1 - arrive) * size * 0.5f);
                DrawString(font, at + new Vector2(3, 4), letter, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, alpha * 0.5f));
                DrawString(font, at, letter, HorizontalAlignment.Left, -1, size, new Color(colour, alpha));
            }
            x += advance;
        }
        if (!underline) return;
        var grow = Out((age - 0.25f) / 0.5f) * (1 - leaving);
        DrawRect(new Rect2(centre.X - 60 * grow, centre.Y + size * 0.22f, 120 * grow, 5), new Color(Amber, 1 - leaving));
    }

    /// <summary>A section card: an amber slab sweeps across carrying the number and name, and the scene changes underneath it.</summary>
    private void Wipe(Card card, float age, Vector2 size)
    {
        var enter = Out(age / 0.38f); var leave = In((age - 1.3f) / 0.5f);
        var lean = 220f;
        var left = -lean - size.X + (size.X + lean) * enter + (size.X + lean * 2) * leave;
        var slab = new[] { new Vector2(left + lean, 0), new Vector2(left + size.X + lean * 2, 0), new Vector2(left + size.X + lean, size.Y), new Vector2(left, size.Y) };
        DrawColoredPolygon(slab, Amber);
        // A darker stripe leads the slab in.
        var lead = left + size.X + lean * 1.4f;
        DrawColoredPolygon(new[] { new Vector2(lead + 60, 0), new Vector2(lead + 120, 0), new Vector2(lead + 120 - lean, size.Y), new Vector2(lead + 60 - lean, size.Y) }, new Color(Night, 0.85f));
        var show = Mathf.Clamp((age - 0.22f) / 0.25f, 0, 1) * (1 - Mathf.Clamp((age - 1.2f) / 0.2f, 0, 1));
        if (show <= 0) return;
        var slide = (1 - Out((age - 0.22f) / 0.4f)) * 90;
        Write(_bold, card.Number, new Vector2(size.X / 2 - 330 + slide, size.Y / 2 + 70), 230, new Color(Night, 0.16f * show), 0, 0);
        Write(_bold, card.Title, new Vector2(size.X / 2 - slide, size.Y / 2 + 30), 92, new Color(Night, show), 1, 6);
        DrawRect(new Rect2(size.X / 2 - 90, size.Y / 2 + 62, 180 * show, 6), new Color(Night, show));
    }

    private void Third(Lower lower, Vector2 size)
    {
        var age = T - lower.At;
        var leave = 1 - In((age - (lower.For - 0.4f)) / 0.4f);
        var x = 96f; var y = size.Y - 200;
        var grow = Out(age / 0.3f) * leave;
        DrawRect(new Rect2(x, y - 62 * grow, 7, 96 * grow), Amber);
        var reveal = Out((age - 0.12f) / 0.45f);
        var font = new FontVariation { BaseFont = _bold, SpacingGlyph = 3 };
        var width = font.GetStringSize(lower.Title, HorizontalAlignment.Left, -1, 58).X;
        // A dark plate behind the words keeps them readable over any shot.
        DrawRect(new Rect2(x + 7, y - 62, (width + 60) * reveal * leave, 96), new Color(Night, 0.72f * leave));
        DrawString(font, new Vector2(x + 30 - (1 - reveal) * 40, y - 6), lower.Title, HorizontalAlignment.Left, -1, 58, new Color(Ink, reveal * leave));
        var sub = Out((age - 0.45f) / 0.5f) * leave;
        DrawString(_medium, new Vector2(x + 32, y + 26), lower.Sub, HorizontalAlignment.Left, -1, 26, new Color(Ink, sub * 0.9f));
    }

    private void Label(Tag tag, Vector2 size)
    {
        var age = T - tag.At;
        var leave = 1 - In((age - (tag.For - 0.35f)) / 0.35f);
        var y = size.Y - 150;
        // The word twice: huge and faint behind, solid in front.
        var ghost = new FontVariation { BaseFont = _bold, SpacingGlyph = 8 }.GetStringSize(tag.Word, HorizontalAlignment.Left, -1, 210).X;
        Kinetic(tag.Word, age, tag.For, new Vector2(size.X - 70 - ghost / 2, y - 40), 210, new Color(Ink, 0.16f), false);
        var arrive = Out(age / 0.35f) * leave;
        var font = new FontVariation { BaseFont = _bold, SpacingGlyph = 8 };
        DrawString(font, new Vector2(100 - (1 - arrive) * 60, y), tag.Word, HorizontalAlignment.Left, -1, 104, new Color(Ink, arrive));
        DrawRect(new Rect2(100, y + 20, 150 * arrive, 6), new Color(Amber, leave));
        DrawString(_bold, new Vector2(102, y - 96), $"{tag.Count} / 05", HorizontalAlignment.Left, -1, 20, new Color(Amber, arrive));
        DrawString(_medium, new Vector2(102, y + 56), "Every stance changes what can be hit.", HorizontalAlignment.Left, -1, 24, new Color(Ink, arrive * 0.85f));
    }

    private void GunPanel(Weapon gun, float age, float life, Vector2 size)
    {
        var leave = 1 - In((age - (life - 0.35f)) / 0.35f);
        var x = size.X * 0.56f; var y = size.Y * 0.3f;
        var arrive = Out(age / 0.4f) * leave;
        DrawRect(new Rect2(x - 34, y - 70, 7, 330 * arrive), Amber);
        var font = new FontVariation { BaseFont = _bold, SpacingGlyph = 3 };
        DrawString(font, new Vector2(x - (1 - arrive) * 50, y), gun.Name.ToUpperInvariant(), HorizontalAlignment.Left, -1, 66, new Color(Ink, arrive));
        DrawString(_medium, new Vector2(x, y + 38), gun.About, HorizontalAlignment.Left, -1, 24, new Color(Ink, arrive * 0.85f));
        var rows = new[]
        {
            ("BULLET SPEED", gun.Velocity / 80f, $"{gun.Velocity:0} m/s"),
            ("TRIGGER", 1 - (gun.Squeeze - 0.18f) / 0.24f, $"{gun.Squeeze:0.00} s"),
            ("STEADINESS", 1 - (gun.Sway - 3) / 10f, gun.Sway <= 6 ? "rock steady" : gun.Sway <= 9 ? "steady" : "heavy"),
        };
        for (var i = 0; i < rows.Length; i++)
        {
            var top = y + 92 + i * 50;
            var fill = Out((age - 0.35f - i * 0.12f) / 0.7f) * Mathf.Clamp(rows[i].Item2, 0.08f, 1) * leave;
            DrawString(_bold, new Vector2(x, top), rows[i].Item1, HorizontalAlignment.Left, -1, 14, new Color(Ink, 0.65f * arrive));
            var value = _medium.GetStringSize(rows[i].Item3, HorizontalAlignment.Left, -1, 15).X;
            DrawString(_medium, new Vector2(x + 420 - value, top), rows[i].Item3, HorizontalAlignment.Left, -1, 15, new Color(Ink, 0.9f * arrive));
            DrawRect(new Rect2(x, top + 10, 420, 6), new Color(1, 1, 1, 0.14f * arrive));
            DrawRect(new Rect2(x, top + 10, 420 * fill, 6), Amber);
        }
        DrawString(_bold, new Vector2(x, y + 262), gun.Price == 0 ? "YOURS FROM THE START" : $"{gun.Price:N0} CREDITS, EARNED BY PLAYING", HorizontalAlignment.Left, -1, 16, new Color(Amber, arrive));
        DrawString(_medium, new Vector2(x, y + 288), "Laser sight fitted. Three levels of gunsmith tuning.", HorizontalAlignment.Left, -1, 16, new Color(Ink, arrive * 0.7f));
    }

    private void Train(Skill skill, Vector2 size)
    {
        var age = T - skill.At;
        var leave = 1 - In((age - (skill.For - 0.35f)) / 0.35f);
        DrawRect(new Rect2(Vector2.Zero, size), new Color(Night, 0.45f * Out(age / 0.3f) * leave));
        var y = size.Y * 0.47f;
        Kinetic(skill.Title, age, skill.For, new Vector2(size.X / 2, y), 120, Ink, false);
        // The levels light up one after another.
        var gap = 46f; var start = size.X / 2 - (skill.Pips - 1) * gap / 2;
        for (var i = 0; i < skill.Pips; i++)
        {
            var lit = Out((age - 0.6f - i * 0.22f) / 0.25f) * leave;
            var centre = new Vector2(start + i * gap, y + 56);
            DrawArc(centre, 13, 0, Mathf.Tau, 32, new Color(1, 1, 1, 0.4f * leave), 2, true);
            if (lit > 0) DrawCircle(centre, 13 * lit, new Color(Amber, lit));
        }
        Write(_medium, skill.Sub, new Vector2(size.X / 2, y + 116), 24, new Color(Ink, Out((age - 0.5f) / 0.5f) * leave), 1, 0);
    }

    private void Logo(float age, float life, Vector2 size, string sub)
    {
        var hit = Out(age / 0.25f);
        var leave = 1 - In((age - (life - 0.5f)) / 0.5f);
        DrawRect(new Rect2(Vector2.Zero, size), new Color(Night, 0.5f * leave));
        if (age < 0.12f) DrawRect(new Rect2(Vector2.Zero, size), new Color(1, 1, 1, 0.8f * (1 - age / 0.12f)));
        var big = (int)(230 + 60 * (1 - hit));
        var font = new FontVariation { BaseFont = _bold, SpacingGlyph = (int)(14 + age * 3) };
        var width = font.GetStringSize("STANDOFF", HorizontalAlignment.Left, -1, big).X;
        var at = new Vector2(size.X / 2 - width / 2, size.Y / 2 + big * 0.3f);
        DrawString(font, at + new Vector2(6, 8), "STANDOFF", HorizontalAlignment.Left, -1, big, new Color(0, 0, 0, 0.6f * leave));
        DrawString(font, at, "STANDOFF", HorizontalAlignment.Left, -1, big, new Color(Ink, hit * leave));
        // Two amber rules slide out from the middle, above and below.
        var rule = Out((age - 0.2f) / 0.6f) * leave;
        DrawRect(new Rect2(size.X / 2 - 420 * rule, size.Y / 2 - 128, 840 * rule, 5), Amber);
        DrawRect(new Rect2(size.X / 2 - 420 * rule, size.Y / 2 + 112, 840 * rule, 5), Amber);
        Write(_medium, sub, new Vector2(size.X / 2, size.Y / 2 + 164), 26, new Color(Ink, Out((age - 0.7f) / 0.6f) * leave), 1, 10);
    }

    private void End(float age, Vector2 size)
    {
        DrawRect(new Rect2(Vector2.Zero, size), new Color(Night, 0.78f * Out(age / 0.8f)));
        Logo(age, 99, size, "THREE BULLETS.  ONE LASER.  NOWHERE TO HIDE FOR LONG.");
        Write(_bold, "BUILT IN C# ON GODOT 4", new Vector2(size.X / 2, size.Y - 150), 18, new Color(Amber, Out((age - 1.6f) / 0.8f)), 1, 6);
        Write(_medium, "by Toyosi4real", new Vector2(size.X / 2, size.Y - 118), 18, new Color(Ink, 0.8f * Out((age - 2.0f) / 0.8f)), 1, 2);
    }

    /// <summary>Frames the picture as a phone held sideways: a black bezel with rounded corners and a camera cut-out.</summary>
    private void Phone(Vector2 size)
    {
        var bezel = new StyleBoxFlat { DrawCenter = false, BorderColor = Night, BorderWidthBottom = 90, BorderWidthTop = 90, BorderWidthLeft = 90, BorderWidthRight = 90, CornerRadiusBottomLeft = 150, CornerRadiusBottomRight = 150, CornerRadiusTopLeft = 150, CornerRadiusTopRight = 150, CornerDetail = 16, AntiAliasing = true };
        DrawStyleBox(bezel, new Rect2(-62, -62, size.X + 124, size.Y + 124));
        DrawStyleBox(new StyleBoxFlat { BgColor = Night, CornerRadiusBottomLeft = 20, CornerRadiusBottomRight = 20, CornerRadiusTopLeft = 20, CornerRadiusTopRight = 20 }, new Rect2(34, size.Y / 2 - 62, 34, 124));
    }

    private void Write(Font font, string text, Vector2 at, int size, Color colour, int align, int spacing)
    {
        var drawn = spacing == 0 ? font : new FontVariation { BaseFont = font, SpacingGlyph = spacing };
        var width = drawn.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        DrawString(drawn, new Vector2(align == 1 ? at.X - width / 2 : at.X, at.Y), text, HorizontalAlignment.Left, -1, size, colour);
    }
}
