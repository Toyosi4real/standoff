using System;
using Godot;

namespace Standoff;

/// <summary>
/// The trailer's music, written as arithmetic: four minutes at 120 beats a minute in D minor.
/// Drums, a pulsing bass, a pad and an arpeggio come and go by section, so the picture can be cut to it.
/// </summary>
public static class Score
{
    public const int Rate = 44100;
    public const float Beat = 0.5f, Bar = 2f, Length = 240f;

    /// <summary>How hard the music is playing at a given second, as a set of switches for each instrument.</summary>
    private readonly record struct Mix(float Kick, float Snare, float Hat, float Bass, float Pad, float Arp, bool Half, bool Sixteenths);

    private static Mix At(double t) => t switch
    {
        < 16 => new(0.55f, 0, 0, 0.25f, 0.8f, 0, true, false),          // cold open: a heartbeat and a drone
        < 24 => new(1, 0.9f, 0.6f, 1, 0.5f, 0.5f, false, true),         // the title lands
        < 64 => new(1, 0.8f, 0.55f, 1, 0.4f, 0.25f, false, false),      // the duel
        < 104 => new(1, 0.85f, 0.7f, 1, 0.35f, 0.75f, false, false),    // movement
        < 128 => new(1, 1, 0.35f, 1.1f, 0.5f, 0, true, false),          // cover breaks: heavy, half time
        < 168 => new(0.8f, 0, 0.5f, 0.8f, 0.7f, 0.9f, false, false),    // the armoury: cooler
        < 196 => new(0.9f, 0.6f, 0.7f, 0.9f, 0.5f, 0.6f, false, false), // phone controls: building
        < 228 => new(1, 1, 0.8f, 1.1f, 0.45f, 1, false, true),          // the last run: everything
        _ => new(0, 0, 0, 0.3f, 1, 0.3f, true, false),                  // end card
    };

    // One chord to a bar: D minor, D minor, B flat, C. Root for the bass, three notes for pad and arpeggio.
    private static readonly double[][] Chords =
    {
        new[] { 73.42, 146.83, 174.61, 220.00 },
        new[] { 73.42, 146.83, 174.61, 220.00 },
        new[] { 58.27, 116.54, 146.83, 174.61 },
        new[] { 65.41, 130.81, 164.81, 196.00 },
    };

    public static AudioStreamWav Compose()
    {
        var count = (int)(Length * Rate);
        var left = new float[count]; var right = new float[count];
        var random = new Random(11);
        double hatPrevious = 0, bassLow = 0, arpLow = 0;
        for (var i = 0; i < count; i++)
        {
            var t = i / (double)Rate;
            var mix = At(t);
            var beat = t / Beat;
            var inBeat = (beat - Math.Floor(beat)) * Beat;          // seconds since the last beat
            var beatInBar = (int)Math.Floor(beat) % 4;
            var bar = (int)(t / Bar);
            var chord = Chords[bar % 4];
            var noise = random.NextDouble() * 2 - 1;

            // Kick: every beat, or beats one and three when the section is half time. A sine that falls in pitch.
            double kick = 0;
            var kickOn = mix.Half ? beatInBar % 2 == 0 : true;
            if (kickOn && mix.Kick > 0) kick = Math.Sin(2 * Math.PI * (48 * inBeat + 70 * (1 - Math.Exp(-inBeat * 28)) / 28)) * Math.Exp(-inBeat * 7.5) * mix.Kick;
            // Everything else ducks out of the kick's way, which is what makes the track pump.
            var duck = kickOn && mix.Kick > 0 ? 1 - 0.65 * Math.Exp(-inBeat * 9) : 1;

            // Snare on two and four (on three when half time): noise over a short tone.
            double snare = 0;
            var snareOn = mix.Half ? beatInBar == 2 : beatInBar % 2 == 1;
            if (snareOn && mix.Snare > 0) snare = (noise * 0.7 * Math.Exp(-inBeat * 17) + Math.Sin(2 * Math.PI * 185 * inBeat) * 0.45 * Math.Exp(-inBeat * 24)) * mix.Snare;

            // Hats: the hiss left when each random number has the one before taken from it. Eighths, or sixteenths when it gets busy.
            var step = mix.Sixteenths ? Beat / 4 : Beat / 2;
            var inStep = t % step;
            var accent = (int)(t / step) % 2 == 1 ? 1.0 : 0.55;
            var hat = (noise - hatPrevious) * 0.5 * Math.Exp(-inStep * 55) * mix.Hat * accent;
            hatPrevious = noise;

            // Bass: eighth notes on the chord's root, a rough wave run through a simple low-pass.
            var inEighth = t % (Beat / 2);
            var phase = t * chord[0];
            var raw = 2 * (phase - Math.Floor(phase + 0.5)) + 0.5 * Math.Sin(2 * Math.PI * phase);
            bassLow += (raw - bassLow) * 0.09;
            var bass = bassLow * Math.Min(1, inEighth * 300) * Math.Exp(-inEighth * 5) * mix.Bass * duck * 0.9;

            // Pad: the chord held, each note doubled a hair out of tune, swelling slowly.
            double pad = 0;
            for (var n = 1; n < 4; n++) pad += Math.Sin(2 * Math.PI * chord[n] * t) + Math.Sin(2 * Math.PI * chord[n] * 1.006 * t + n);
            pad *= 0.045 * mix.Pad * duck * (0.8 + 0.2 * Math.Sin(t * 0.7));

            // Arpeggio: sixteenths walking up and down the chord two octaves up.
            var sixteenth = (int)(t / (Beat / 4));
            var inSixteenth = t % (Beat / 4);
            var order = new[] { 1, 2, 3, 2, 1, 3, 2, 3 };
            var note = chord[order[sixteenth % 8]] * (sixteenth % 16 < 8 ? 2 : 4);
            var pluck = Math.Asin(Math.Sin(2 * Math.PI * note * t)) * 0.6;
            arpLow += (pluck - arpLow) * 0.35;
            var arp = arpLow * Math.Exp(-inSixteenth * 16) * mix.Arp * 0.22;

            // A rising hiss into each change of section, and a deep hit where the title and the last run land.
            double extra = 0;
            foreach (var change in new[] { 16.0, 24, 64, 104, 128, 168, 196, 228 })
            {
                var before = change - t;
                if (before is > 0 and < 2) extra += noise * 0.16 * Math.Pow(1 - before / 2, 2.2);
                var after = t - change;
                if (after is >= 0 and < 2.5 && change is 16 or 196 or 104 or 228) extra += Math.Sin(2 * Math.PI * 41 * after) * Math.Exp(-after * 1.6) * 0.8 + noise * 0.25 * Math.Exp(-after * 3.5);
            }

            var centre = kick * 0.95 + snare * 0.6 + bass * 0.75 + extra;
            var fade = Math.Min(1, t / 1.5) * Math.Min(1, (Length - t) / 3.0);
            // Hats and arpeggio lean to opposite sides; the pad is spread a little by delaying one side.
            left[i] = (float)Math.Tanh((centre + hat * 0.75 + arp * 0.6 + pad) * fade * 1.15);
            right[i] = (float)Math.Tanh((centre + hat * 0.45 + arp * 1.0 + pad) * fade * 1.15);
        }
        // An echo on the right, a dotted eighth late, to give it some room.
        var delay = (int)(Beat * 0.75f * Rate);
        for (var i = delay; i < count; i++) { right[i] += left[i - delay] * 0.12f; left[i] += right[i - delay] * 0.08f; }

        var data = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            var l = (short)(Math.Clamp(left[i] * 0.8f, -1f, 1f) * short.MaxValue);
            var r = (short)(Math.Clamp(right[i] * 0.8f, -1f, 1f) * short.MaxValue);
            data[i * 4] = (byte)(l & 0xff); data[i * 4 + 1] = (byte)((l >> 8) & 0xff);
            data[i * 4 + 2] = (byte)(r & 0xff); data[i * 4 + 3] = (byte)((r >> 8) & 0xff);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = true, Data = data };
    }
}
