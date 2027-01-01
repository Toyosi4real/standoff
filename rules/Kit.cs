using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Standoff.Rules;

/// <summary>A handgun a fighter can carry. Every one has a laser sight under the barrel.</summary>
/// <param name="Velocity">How fast the bullet travels, in metres a second.</param>
/// <param name="Squeeze">Seconds between pulling the trigger and the shot.</param>
/// <param name="Sway">How much the aim drifts in the hand, in thousandths of a radian.</param>
public sealed record Weapon(string Id, string Name, string About, int Price, float Velocity, float Squeeze, float Sway)
{
    public const int TopLevel = 3;

    public static readonly IReadOnlyList<Weapon> All = new[]
    {
        new Weapon("service", "Service 9", "9 mm duty pistol. Dependable and free.", 0, 56, 0.34f, 9),
        new Weapon("compact", "Compact 45", "Heavier round, quicker trigger.", 900, 60, 0.28f, 8),
        new Weapon("magnum", "Magnum Six", "Six-shot revolver. Very fast bullet, heavy in the hand.", 2200, 78, 0.36f, 11),
        new Weapon("match", "Longslide Match", "Competition pistol. Steady, quick and fast.", 4200, 72, 0.22f, 5),
    };

    public static Weapon Find(string id) => All.FirstOrDefault(w => w.Id == id) ?? All[0];

    /// <summary>What it costs to take this gun from <paramref name="level"/> to the next.</summary>
    public int TuneCost(int level) => 350 + Price / 6 + level * 450;

    // Each level of gunsmith work: a faster bullet, a lighter trigger, a steadier hold.
    public float VelocityAt(int level) => Velocity * (1 + 0.06f * level);
    public float SqueezeAt(int level) => Squeeze * (1 - 0.08f * level);
    public float SwayAt(int level) => Sway * (1 - 0.15f * level);
}

/// <summary>The things about a fighter that training improves.</summary>
public enum Skill { Armour, Strength, Stamina, Focus }

/// <summary>What a fighter takes into a duel, worked out from their upgrades.</summary>
public readonly record struct Loadout(Weapon Weapon, int WeaponLevel, int Plates, float Speed, float RollReach, float StaminaPool, float Recovery, float Steadiness)
{
    public float Velocity => Weapon.VelocityAt(WeaponLevel);
    public float Squeeze => Weapon.SqueezeAt(WeaponLevel);
    /// <summary>How far the aim wanders, in radians.</summary>
    public float Sway => Weapon.SwayAt(WeaponLevel) * Steadiness / 1000f;

    public static Loadout Build(Weapon weapon, int weaponLevel, int armour, int strength, int stamina, int focus) => new(
        weapon, weaponLevel,
        Plates: armour,
        Speed: 1 + 0.04f * strength,
        RollReach: 1 + 0.06f * strength,
        StaminaPool: 1 + 0.18f * stamina,
        Recovery: 1 + 0.12f * stamina,
        Steadiness: 1 - 0.14f * focus);

    /// <summary>What the computer opponent brings at each level. Harder opponents are better equipped as well as better shots.</summary>
    public static Loadout Rival(int level) => level switch
    {
        <= 0 => Build(Weapon.Find("service"), 0, 0, 0, 0, 0),
        1 => Build(Weapon.Find("compact"), 1, 1, 1, 2, 2),
        _ => Build(Weapon.Find("magnum"), 2, 2, 3, 3, 4),
    };
}

/// <summary>
/// The player's progress: credits earned, guns owned and how far each skill has been trained.
/// It turns into text and back so it can be kept between sessions. Nothing here costs real money.
/// </summary>
public sealed class Profile
{
    public const int ArmourTop = 3, SkillTop = 5;

    public int Credits { get; set; }
    public string Equipped { get; set; } = "service";
    public Dictionary<string, int> Guns { get; set; } = new() { ["service"] = 0 };
    public Dictionary<string, int> Skills { get; set; } = new();
    public int Wins { get; set; }
    public int Duels { get; set; }
    /// <summary>Which deciding shots are shown again: none, only the hits that win a round, or the last miss of a turn as well.</summary>
    public int Replays { get; set; } = ReplaysAll;
    public const int ReplaysOff = 0, ReplaysHits = 1, ReplaysAll = 2;

    /// <summary>How loud the game is: silent, quiet or full.</summary>
    public int Sound { get; set; } = SoundFull;
    public const int SoundOff = 0, SoundQuiet = 1, SoundFull = 2;
    [JsonIgnore] public string SoundLabel => Sound switch { SoundOff => "Sound: off", SoundQuiet => "Sound: quiet", _ => "Sound: on" };
    /// <summary>Moves the setting on to its next choice.</summary>
    public void NextSound() => Sound = Sound <= SoundOff ? SoundFull : Sound - 1;

    /// <summary>How far the aim turns for a movement of the mouse or a finger, as a place in <see cref="AimSpeeds"/>.</summary>
    public int AimStep { get; set; } = AimNormal;
    public const int AimNormal = 2;
    private static readonly float[] AimSpeeds = { 0.5f, 0.75f, 1, 1.4f, 2 };
    /// <summary>What a movement is multiplied by before it becomes aim.</summary>
    [JsonIgnore] public float AimSpeed => AimSpeeds[Math.Clamp(AimStep, 0, AimSpeeds.Length - 1)];
    [JsonIgnore] public string AimLabel => $"Aim speed: {MathF.Round(AimSpeed * 100)}%";
    /// <summary>Moves the setting on to the next faster choice, and from the fastest to the slowest.</summary>
    public void NextAim() => AimStep = (AimStep + 1) % AimSpeeds.Length;

    /// <summary>The opponent last chosen on the menu, from the easiest at 0 to the hardest at <see cref="OpponentTop"/>.</summary>
    public int Opponent { get; set; } = 1;
    /// <summary>Which of the fighters the player last chose to play as.</summary>
    public int Fighter { get; set; }
    public const int OpponentTop = 2, FighterTop = 1;

    /// <summary>Whether a shot that ended this way gets a replay.</summary>
    public bool Shows(Outcome outcome) => Replays == ReplaysAll || (Replays == ReplaysHits && outcome == Outcome.Hit);
    public string ReplaysLabel => Replays switch { ReplaysOff => "Replays: off", ReplaysHits => "Replays: hits", _ => "Replays: all" };
    /// <summary>Moves the setting on to its next choice.</summary>
    public void NextReplays() => Replays = Replays <= ReplaysOff ? ReplaysAll : Replays - 1;

    public int Level(Skill skill) => Skills.GetValueOrDefault(skill.ToString());
    public static int Top(Skill skill) => skill == Skill.Armour ? ArmourTop : SkillTop;
    public bool Owns(string gun) => Guns.ContainsKey(gun);
    public int GunLevel(string gun) => Guns.GetValueOrDefault(gun);

    /// <summary>What the next level of a skill costs, or null if it is already at the top.</summary>
    public int? Cost(Skill skill)
    {
        var level = Level(skill);
        if (level >= Top(skill)) return null;
        return skill == Skill.Armour ? 700 + level * 900 : 300 + level * 350;
    }

    public bool Train(Skill skill)
    {
        if (Cost(skill) is not { } cost || Credits < cost) return false;
        Credits -= cost;
        Skills[skill.ToString()] = Level(skill) + 1;
        return true;
    }

    public bool Buy(Weapon weapon)
    {
        if (Owns(weapon.Id) || Credits < weapon.Price) return false;
        Credits -= weapon.Price;
        Guns[weapon.Id] = 0;
        return true;
    }

    public bool Equip(Weapon weapon)
    {
        if (!Owns(weapon.Id)) return false;
        Equipped = weapon.Id;
        return true;
    }

    public int? TuneCost(Weapon weapon) => Owns(weapon.Id) && GunLevel(weapon.Id) < Weapon.TopLevel ? weapon.TuneCost(GunLevel(weapon.Id)) : null;

    public bool Tune(Weapon weapon)
    {
        if (TuneCost(weapon) is not { } cost || Credits < cost) return false;
        Credits -= cost;
        Guns[weapon.Id]++;
        return true;
    }

    public Loadout Loadout()
    {
        var weapon = Owns(Equipped) ? Weapon.Find(Equipped) : Weapon.All[0];
        return Rules.Loadout.Build(weapon, GunLevel(weapon.Id), Level(Skill.Armour), Level(Skill.Strength), Level(Skill.Stamina), Level(Skill.Focus));
    }

    /// <summary>Pays out for a finished match and returns the amount. Harder opponents pay more, and losing still pays a little.</summary>
    public int Reward(bool won, int roundsWon, int difficulty)
    {
        var pay = (int)((Math.Max(0, roundsWon) * 120 + (won ? 400 : 80)) * (1 + 0.5f * Math.Clamp(difficulty, 0, 2)));
        // A save edited up to the largest number there is must not wrap round to a debt, nor the record to a negative count.
        Credits = (int)Math.Min((long)Credits + pay, int.MaxValue);
        if (Duels < int.MaxValue) { Duels++; if (won) Wins++; }
        return pay;
    }

    public string Save() => JsonSerializer.Serialize(this, ProfileJson.Default.Profile);

    /// <summary>
    /// Reads a saved profile. Text that is not a save at all gives a fresh start rather than a crash. In text that is one,
    /// each entry is read on its own, so one that makes no sense is passed over and the rest of the progress is kept.
    /// </summary>
    public static Profile Load(string? text) => Load(text, out _);

    /// <param name="readable">False if the text is not a save, and what came back is a fresh start in its place.</param>
    public static Profile Load(string? text, out bool readable)
    {
        readable = false;
        var profile = new Profile();
        if (string.IsNullOrWhiteSpace(text)) return profile;
        try
        {
            // Some editors put a byte order mark in front of the text when the file is saved by hand, and a hand leaves commas and notes.
            using var saved = JsonDocument.Parse(text.TrimStart('\uFEFF'), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (saved.RootElement.ValueKind != JsonValueKind.Object) return profile;
            foreach (var entry in saved.RootElement.EnumerateObject())
            {
                var value = entry.Value;
                switch (entry.Name)
                {
                    case nameof(Credits): profile.Credits = Whole(value) ?? profile.Credits; break;
                    case nameof(Wins): profile.Wins = Whole(value) ?? profile.Wins; break;
                    case nameof(Duels): profile.Duels = Whole(value) ?? profile.Duels; break;
                    case nameof(Replays): profile.Replays = Whole(value) ?? profile.Replays; break;
                    case nameof(Sound): profile.Sound = Whole(value) ?? profile.Sound; break;
                    case nameof(AimStep): profile.AimStep = Whole(value) ?? profile.AimStep; break;
                    case nameof(Opponent): profile.Opponent = Whole(value) ?? profile.Opponent; break;
                    case nameof(Fighter): profile.Fighter = Whole(value) ?? profile.Fighter; break;
                    case nameof(Equipped): if (value.ValueKind == JsonValueKind.String) profile.Equipped = value.GetString()!; break;
                    case nameof(Guns): profile.Guns = Levels(value); break;
                    case nameof(Skills): profile.Skills = Levels(value); break;
                }
            }
        }
        catch (JsonException) { return new Profile(); }
        readable = true;

        profile.Credits = Math.Max(0, profile.Credits);
        profile.Duels = Math.Max(0, profile.Duels);
        profile.Wins = Math.Clamp(profile.Wins, 0, profile.Duels);
        profile.Replays = Math.Clamp(profile.Replays, ReplaysOff, ReplaysAll);
        profile.Sound = Math.Clamp(profile.Sound, SoundOff, SoundFull);
        profile.AimStep = Math.Clamp(profile.AimStep, 0, AimSpeeds.Length - 1);
        profile.Opponent = Math.Clamp(profile.Opponent, 0, OpponentTop);
        profile.Fighter = Math.Clamp(profile.Fighter, 0, FighterTop);
        foreach (var gun in profile.Guns.Keys.ToList())
        {
            if (Weapon.All.All(w => w.Id != gun)) profile.Guns.Remove(gun);
            else profile.Guns[gun] = Math.Clamp(profile.Guns[gun], 0, Weapon.TopLevel);
        }
        profile.Guns.TryAdd("service", 0);
        foreach (var name in profile.Skills.Keys.ToList())
        {
            // Only the exact names count, so a number in place of a name is no skill either.
            if (Enum.TryParse<Skill>(name, out var skill) && skill.ToString() == name) profile.Skills[name] = Math.Clamp(profile.Skills[name], 0, Top(skill));
            else profile.Skills.Remove(name);
        }
        if (!profile.Owns(profile.Equipped)) profile.Equipped = "service";
        return profile;
    }

    /// <summary>A whole number from a save: fractions are dropped and a number too large to hold becomes the largest there is. Null if it is no number.</summary>
    private static int? Whole(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number) return null;
        if (value.TryGetInt32(out var whole)) return whole;
        return value.TryGetDouble(out var number) && !double.IsNaN(number) ? (int)Math.Clamp(Math.Truncate(number), int.MinValue, int.MaxValue) : null;
    }

    /// <summary>The names and levels in one part of a save, leaving out any entry whose level is not a number.</summary>
    private static Dictionary<string, int> Levels(JsonElement value)
    {
        var levels = new Dictionary<string, int>();
        if (value.ValueKind != JsonValueKind.Object) return levels;
        foreach (var entry in value.EnumerateObject()) if (Whole(entry.Value) is { } level) levels[entry.Name] = level;
        return levels;
    }
}

/// <summary>Written out at build time, so saving works on phones, where code cannot be inspected while it runs.</summary>
[JsonSerializable(typeof(Profile))]
internal sealed partial class ProfileJson : JsonSerializerContext;
