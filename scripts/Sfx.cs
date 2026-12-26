using System;
using Godot;

namespace Standoff;

/// <summary>Every sound is made here from arithmetic, so the game ships no audio files.</summary>
public partial class Sfx : Node
{
    private const int Rate = 22050;
    private readonly System.Collections.Generic.Dictionary<string, AudioStreamWav> _sounds = new();
    private readonly AudioStreamPlayer[] _voices = new AudioStreamPlayer[8];
    private int _next;
    /// <summary>Added to every sound's volume, in decibels. The trailer turns effects down under its music.</summary>
    public float Gain;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        for (var i = 0; i < _voices.Length; i++) { _voices[i] = new AudioStreamPlayer(); AddChild(_voices[i]); }
        var random = new Random(7);
        _sounds["shot"] = Make(0.5f, t => (float)((random.NextDouble() * 2 - 1) * Math.Exp(-t * 16) * 0.9 + Math.Sin(2 * Math.PI * (120 - t * 160) * t) * Math.Exp(-t * 9) * 0.8));
        _sounds["hit"] = Make(0.35f, t => (float)(Math.Sin(2 * Math.PI * (90 - t * 120) * t) * Math.Exp(-t * 10) + (random.NextDouble() * 2 - 1) * Math.Exp(-t * 40) * 0.5));
        _sounds["break"] = Make(0.4f, t => (float)((random.NextDouble() * 2 - 1) * Math.Exp(-t * 9) * (0.6 + 0.4 * Math.Sin(t * 180))));
        _sounds["tick"] = Make(0.05f, t => (float)(Math.Sin(2 * Math.PI * 1900 * t) * Math.Exp(-t * 90) * 0.5));
        _sounds["charge"] = Make(0.34f, t => (float)(Math.Sin(2 * Math.PI * (500 + t * 2600) * t) * Math.Min(1, t * 12) * 0.35));
        _sounds["roll"] = Make(0.3f, t => (float)((random.NextDouble() * 2 - 1) * Math.Sin(Math.PI * t / 0.3) * 0.25));
        _sounds["go"] = Make(0.3f, t => (float)(Math.Sin(2 * Math.PI * 880 * t) * Math.Exp(-t * 8) * 0.4));
        _sounds["win"] = Make(0.9f, t => (float)(Math.Sin(2 * Math.PI * (t < 0.2 ? 523 : t < 0.4 ? 659 : 784) * t) * Math.Exp(-(t % 0.2) * 5) * 0.4));
        _sounds["lose"] = Make(0.8f, t => (float)(Math.Sin(2 * Math.PI * (220 - t * 90) * t) * Math.Exp(-t * 3) * 0.45));
        _sounds["click"] = Make(0.06f, t => (float)(Math.Sin(2 * Math.PI * 700 * t) * Math.Exp(-t * 60) * 0.4));
    }

    private static AudioStreamWav Make(float seconds, Func<double, float> wave)
    {
        var count = (int)(seconds * Rate);
        var data = new byte[count * 2];
        for (var i = 0; i < count; i++)
        {
            var s = (short)(Math.Clamp(wave(i / (double)Rate), -1f, 1f) * short.MaxValue);
            data[i * 2] = (byte)(s & 0xff); data[i * 2 + 1] = (byte)((s >> 8) & 0xff);
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Stereo = false, Data = data };
    }

    public void Play(string name, float volumeDb = 0, float pitch = 1)
    {
        var voice = _voices[_next++ % _voices.Length];
        voice.Stream = _sounds[name]; voice.VolumeDb = volumeDb + Gain; voice.PitchScale = pitch; voice.Play();
    }
}
