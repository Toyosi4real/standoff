using System;
using System.Collections.Generic;
using System.Numerics;
using Standoff.Rules;
using V2 = System.Numerics.Vector2;

// A small test runner with no packages to download: each test is a name and a function that throws if it fails.
var tests = new List<(string Name, Action Run)>
{
    ("a round opens with a countdown, then the opener shoots", () =>
    {
        var d = Started();
        Same(Phase.Intro, d.Phase);
        d.Tick(Duel.IntroSeconds + 0.01f);
        Same(Phase.Turn, d.Phase); Same(Side.Left, d.Shooter); Same(Duel.Magazine, d.Bullets);
    }),
    ("nobody can fire during the countdown", () =>
    {
        var d = Started();
        True(!d.Fire()); Same(Duel.Magazine, d.Bullets);
    }),
    ("three misses hand the gun over with a full magazine", () =>
    {
        var d = InTurn();
        for (var i = 0; i < 3; i++) { True(d.Fire()); d.Landed(false); }
        Same(Phase.Swap, d.Phase);
        d.Tick(Duel.SwapSeconds + 0.01f);
        Same(Phase.Turn, d.Phase); Same(Side.Right, d.Shooter); Same(Duel.Magazine, d.Bullets); Same(2, d.Turn);
    }),
    ("a fourth bullet does not exist", () =>
    {
        var d = InTurn();
        d.Fire(); d.Fire(); d.Fire();
        True(!d.Fire()); Same(0, d.Bullets); Same(3, d.InFlight);
    }),
    ("the gun is not handed over while a bullet is still in the air", () =>
    {
        var d = InTurn();
        d.Fire(); d.Fire(); d.Fire();
        d.Landed(false); d.Landed(false);
        Same(Phase.Turn, d.Phase);
        d.Landed(true);
        Same(Phase.RoundOver, d.Phase); Same(Side.Left, d.RoundWinner);
    }),
    ("a hit wins the round and scores one", () =>
    {
        var d = InTurn();
        d.Fire(); d.Landed(true);
        Same(Phase.RoundOver, d.Phase); Same(1, d.Score(Side.Left)); Same(0, d.Score(Side.Right));
    }),
    ("running out of time hands the gun over", () =>
    {
        var d = InTurn();
        d.Fire(); d.Landed(false);
        d.Tick(Duel.TurnSeconds + 0.01f);
        Same(Phase.Swap, d.Phase);
    }),
    ("the clock waits for a bullet fired at the last moment", () =>
    {
        var d = InTurn();
        d.Tick(Duel.TurnSeconds - 0.05f);
        True(d.Fire());
        d.Tick(0.2f);
        Same(Phase.Turn, d.Phase);
        d.Landed(true);
        Same(Phase.RoundOver, d.Phase);
    }),
    ("no new shot can be started once the clock has run out", () =>
    {
        var d = InTurn();
        d.Tick(Duel.TurnSeconds - 0.05f);
        True(d.Fire());
        d.Tick(0.2f);
        True(!d.CanFire); True(!d.Fire()); Same(Duel.Magazine - 1, d.Bullets); Same(1, d.InFlight);
        d.Landed(false);
        d.Tick(0.01f);
        Same(Phase.Swap, d.Phase);
    }),
    ("a late bullet cannot score after the round is over", () =>
    {
        var d = InTurn();
        d.Fire(); d.Fire();
        d.Landed(true); d.Landed(true);
        Same(1, d.Score(Side.Left));
    }),
    ("the opening shot alternates between rounds", () =>
    {
        var d = InTurn();
        d.Fire(); d.Landed(true);
        d.Tick(Duel.RoundOverSeconds + 0.01f);
        Same(Phase.Intro, d.Phase); Same(2, d.Round); Same(Side.Right, d.Shooter);
    }),
    ("the match ends when one side has won enough rounds", () =>
    {
        var d = new Duel(2);
        d.StartMatch(Side.Right);
        for (var round = 0; round < 3 && d.Phase != Phase.MatchOver; round++)
        {
            d.Tick(Duel.IntroSeconds + 0.01f);
            if (d.Shooter != Side.Right) { for (var i = 0; i < 3; i++) { d.Fire(); d.Landed(false); } d.Tick(Duel.SwapSeconds + 0.01f); }
            d.Fire(); d.Landed(true);
            d.Tick(Duel.RoundOverSeconds + 0.01f);
        }
        Same(Phase.MatchOver, d.Phase); Same(Side.Right, d.MatchWinner); Same(2, d.Score(Side.Right));
    }),
    ("a new match clears the score", () =>
    {
        var d = InTurn();
        d.Fire(); d.Landed(true);
        d.StartMatch(Side.Left);
        Same(0, d.Score(Side.Left)); Same(1, d.Round);
    }),
    ("every change of phase is announced once", () =>
    {
        var seen = new List<Phase>();
        var d = new Duel();
        d.Changed += seen.Add;
        d.StartMatch(Side.Left);
        d.Tick(Duel.IntroSeconds + 0.01f);
        d.Fire(); d.Landed(true);
        Same("Intro,Turn,RoundOver", string.Join(",", seen));
    }),
    ("a miss with bullets left keeps the turn going", () =>
    {
        var d = InTurn();
        d.Fire(); d.Landed(false);
        Same(Phase.Turn, d.Phase); Same(Side.Left, d.Shooter); Same(Duel.Magazine - 1, d.Bullets); True(d.CanFire);
    }),
    ("a landing with nothing in the air is ignored", () =>
    {
        var d = InTurn();
        d.Landed(true);
        Same(Phase.Turn, d.Phase); Same(0, d.Score(Side.Left)); Same(0, d.InFlight);
    }),
    ("a stray bullet from the last round cannot score in the next", () =>
    {
        var d = InTurn();
        d.Fire(); d.Fire(); d.Landed(true);
        d.Tick(Duel.RoundOverSeconds + 0.01f);
        d.Tick(Duel.IntroSeconds + 0.01f);
        d.Landed(true);
        Same(Phase.Turn, d.Phase); Same(1, d.Score(Side.Left)); Same(0, d.Score(Side.Right));
    }),
    ("leaving a match stops the clock and the gun", () =>
    {
        var d = InTurn();
        d.Stop();
        Same(Phase.Idle, d.Phase); True(!d.Fire());
        d.Tick(Duel.TurnSeconds * 2);
        Same(Phase.Idle, d.Phase);
    }),
    ("a finished match stays finished", () =>
    {
        var d = new Duel(1);
        d.StartMatch(Side.Left);
        d.Tick(Duel.IntroSeconds + 0.01f);
        d.Fire(); d.Landed(true);
        d.Tick(Duel.RoundOverSeconds + 0.01f);
        Same(Phase.MatchOver, d.Phase); Same(Side.Left, d.MatchWinner);
        d.Tick(60); True(!d.Fire());
        Same(Phase.MatchOver, d.Phase); Same(1, d.Score(Side.Left)); Same(1, d.Round);
    }),
    ("a match needs at least one round to win", () =>
    {
        try { _ = new Duel(0); } catch (ArgumentOutOfRangeException) { return; }
        throw new Exception("expected a refusal");
    }),
    ("a new player has the service pistol and nothing else", () =>
    {
        var p = new Profile();
        True(p.Owns("service")); True(!p.Owns("magnum")); Same(0, p.Credits);
        Same("Service 9", p.Loadout().Weapon.Name); Same(0, p.Loadout().Plates);
    }),
    ("a gun cannot be bought without the credits, or twice", () =>
    {
        var p = new Profile { Credits = 899 };
        var compact = Weapon.Find("compact");
        True(!p.Buy(compact)); Same(899, p.Credits);
        p.Credits = 1000;
        True(p.Buy(compact)); Same(100, p.Credits);
        True(!p.Buy(compact)); Same(100, p.Credits);
    }),
    ("only an owned gun can be equipped", () =>
    {
        var p = new Profile { Credits = 5000 };
        True(!p.Equip(Weapon.Find("magnum")));
        p.Buy(Weapon.Find("magnum"));
        True(p.Equip(Weapon.Find("magnum"))); Same("Magnum Six", p.Loadout().Weapon.Name);
    }),
    ("an unknown or unowned gun falls back to the service pistol", () =>
    {
        Same("service", Weapon.Find("tank").Id);
        var p = new Profile { Equipped = "magnum" };
        Same("Service 9", p.Loadout().Weapon.Name);
    }),
    ("tuning costs more each level, and more for a dearer gun", () =>
    {
        var service = Weapon.Find("service"); var match = Weapon.Find("match");
        for (var level = 1; level < Weapon.TopLevel; level++) True(service.TuneCost(level) > service.TuneCost(level - 1));
        True(match.TuneCost(0) > service.TuneCost(0));
    }),
    ("training costs more each level and stops at the top", () =>
    {
        var p = new Profile { Credits = 100000 };
        var last = 0;
        for (var i = 0; i < Profile.SkillTop; i++) { var cost = p.Cost(Skill.Stamina)!.Value; True(cost > last); last = cost; True(p.Train(Skill.Stamina)); }
        True(p.Cost(Skill.Stamina) == null); True(!p.Train(Skill.Stamina)); Same(Profile.SkillTop, p.Level(Skill.Stamina));
    }),
    ("armour stops at three plates", () =>
    {
        var p = new Profile { Credits = 100000 };
        while (p.Train(Skill.Armour)) { }
        Same(3, p.Loadout().Plates);
    }),
    ("training without the credits changes nothing", () =>
    {
        var p = new Profile { Credits = 10 };
        True(!p.Train(Skill.Strength)); Same(0, p.Level(Skill.Strength)); Same(10, p.Credits);
    }),
    ("upgrades make the fighter measurably better", () =>
    {
        var p = new Profile { Credits = 100000 };
        var before = p.Loadout();
        p.Train(Skill.Strength); p.Train(Skill.Stamina); p.Train(Skill.Focus); p.Tune(Weapon.Find("service"));
        var after = p.Loadout();
        True(after.Speed > before.Speed); True(after.StaminaPool > before.StaminaPool); True(after.Sway < before.Sway);
        True(after.Velocity > before.Velocity); True(after.Squeeze < before.Squeeze);
    }),
    ("a gun can be tuned three times and no more", () =>
    {
        var p = new Profile { Credits = 100000 };
        var gun = Weapon.Find("service");
        for (var i = 0; i < Weapon.TopLevel; i++) True(p.Tune(gun));
        True(!p.Tune(gun)); True(p.TuneCost(gun) == null);
        True(p.TuneCost(Weapon.Find("match")) == null);
    }),
    ("winning pays more than losing, and harder opponents pay more", () =>
    {
        var a = new Profile(); var b = new Profile(); var c = new Profile();
        var won = a.Reward(true, 3, 0); var lost = b.Reward(false, 1, 0); var hard = c.Reward(true, 3, 2);
        True(won > lost); True(lost > 0); True(hard > won);
        Same(1, a.Wins); Same(0, b.Wins); Same(1, b.Duels); Same(won, a.Credits);
        Same(hard, new Profile().Reward(true, 3, 9)); Same(won, new Profile().Reward(true, 3, -1));
    }),
    ("a payout never takes credits away", () =>
    {
        var p = Profile.Load("{\"Credits\":2147483647,\"Wins\":2147483647,\"Duels\":2147483647}");
        True(p.Reward(true, 3, 2) > 0);
        Same(int.MaxValue, p.Credits); Same(int.MaxValue, p.Duels); Same(int.MaxValue, p.Wins);
        var q = new Profile();
        Same(80, q.Reward(false, -5, 0)); Same(80, q.Credits);
    }),
    ("a profile survives being saved and read back", () =>
    {
        var p = new Profile { Credits = 5000 };
        p.Buy(Weapon.Find("compact")); p.Equip(Weapon.Find("compact")); p.Train(Skill.Armour); p.Tune(Weapon.Find("compact"));
        var q = Profile.Load(p.Save());
        Same(p.Credits, q.Credits); Same("compact", q.Equipped); Same(1, q.Level(Skill.Armour)); Same(1, q.GunLevel("compact"));
    }),
    ("a damaged or edited save cannot give impossible kit", () =>
    {
        Same(0, Profile.Load("not a save at all").Credits);
        Same(0, Profile.Load("").Credits);
        var q = Profile.Load("{\"Credits\":-50,\"Equipped\":\"tank\",\"Guns\":{\"tank\":9,\"magnum\":99},\"Skills\":{\"Armour\":40,\"Stamina\":-3}}");
        Same(0, q.Credits); Same("service", q.Equipped); True(!q.Owns("tank")); Same(Weapon.TopLevel, q.GunLevel("magnum"));
        Same(Profile.ArmourTop, q.Level(Skill.Armour)); Same(0, q.Level(Skill.Stamina)); True(q.Owns("service"));
    }),
    ("a save with its fields blanked out still loads", () =>
    {
        var q = Profile.Load("{\"Credits\":40,\"Equipped\":null,\"Guns\":null,\"Skills\":null}");
        Same(40, q.Credits); Same("service", q.Equipped); True(q.Owns("service")); Same(0, q.Level(Skill.Focus));
        Same("Service 9", q.Loadout().Weapon.Name);
    }),
    ("a save that an editor marked with a byte order mark still loads", () =>
    {
        var q = Profile.Load("\uFEFF{\"Credits\":40,\"Guns\":{\"compact\":2}}");
        Same(40, q.Credits); Same(2, q.GunLevel("compact"));
    }),
    ("skills that do not exist are dropped from a loaded save", () =>
    {
        var q = Profile.Load("{\"Skills\":{\"Luck\":9,\"focus\":4,\"2\":3,\"Focus\":2}}");
        Same(1, q.Skills.Count); Same(2, q.Level(Skill.Focus)); Same(0, q.Level(Skill.Stamina));
    }),
    ("an edited save cannot claim more wins than duels", () =>
    {
        var q = Profile.Load("{\"Wins\":12,\"Duels\":5}");
        Same(5, q.Wins); Same(5, q.Duels);
        q = Profile.Load("{\"Wins\":-4,\"Duels\":-9}");
        Same(0, q.Wins); Same(0, q.Duels);
    }),
    ("replays are on for a new player and the setting survives saving", () =>
    {
        var q = new Profile();
        True(q.Shows(Outcome.Hit) && q.Shows(Outcome.Yard)); Same("Replays: all", q.ReplaysLabel);
        q.NextReplays();
        True(q.Shows(Outcome.Hit) && !q.Shows(Outcome.Yard) && !q.Shows(Outcome.Cover)); Same("Replays: hits", q.ReplaysLabel);
        q.NextReplays();
        True(!q.Shows(Outcome.Hit) && !q.Shows(Outcome.Gone)); Same("Replays: off", Profile.Load(q.Save()).ReplaysLabel);
        q.NextReplays();
        Same(Profile.ReplaysAll, q.Replays);
    }),
    ("the sound goes from on to quiet to off and round again, and the choice survives saving", () =>
    {
        var q = new Profile();
        Same("Sound: on", q.SoundLabel);
        q.NextSound(); Same("Sound: quiet", Profile.Load(q.Save()).SoundLabel);
        q.NextSound(); Same("Sound: off", Profile.Load(q.Save()).SoundLabel);
        q.NextSound(); Same(Profile.SoundFull, q.Sound);
        // A save from before there was a choice has the sound on, and a nonsense one is brought into range.
        Same(Profile.SoundFull, Profile.Load("{\"Credits\":5}").Sound); Same(Profile.SoundFull, Profile.Load("{\"Sound\":40}").Sound); Same(Profile.SoundOff, Profile.Load("{\"Sound\":-1}").Sound);
    }),
    ("the aim speed goes up a step at a time, comes round to the slowest, and survives saving", () =>
    {
        var q = new Profile();
        Near(1, q.AimSpeed); Same("Aim speed: 100%", q.AimLabel);
        q.NextAim(); True(q.AimSpeed > 1); Near(q.AimSpeed, Profile.Load(q.Save()).AimSpeed);
        q.NextAim(); q.NextAim(); Same("Aim speed: 50%", q.AimLabel);
        q.NextAim(); q.NextAim(); Near(1, q.AimSpeed);
        Near(1, Profile.Load("{\"AimStep\":\"fast\"}").AimSpeed); Near(2, Profile.Load("{\"AimStep\":99}").AimSpeed); Near(0.5f, Profile.Load("{\"AimStep\":-9}").AimSpeed);
    }),
    ("a save from before replays, or with a nonsense setting, still loads", () =>
    {
        Same(Profile.ReplaysAll, Profile.Load("{\"Credits\":5}").Replays);
        Same(Profile.ReplaysAll, Profile.Load("{\"Replays\":77}").Replays);
        Same(Profile.ReplaysOff, Profile.Load("{\"Replays\":-3}").Replays);
    }),
    ("a bullet passing beside a standing body misses by the gap to its side", () =>
    {
        // The box is 0.46 deep, so its side is 0.23 from the middle. A path 0.5 out is 0.27 away.
        var gap = Ballistics.Gap(new Vector3(-5, 1, 0.5f), new Vector3(5, 1, 0.5f), Standing(), out var along, out var on);
        Near(0.27f, gap); Near(0.5f, along); Near(0.23f, on.Z); Near(1, on.Y);
    }),
    ("a bullet over the head misses by its height above the box", () =>
    {
        Near(0.2f, Ballistics.Gap(new Vector3(-5, 2, 0), new Vector3(5, 2, 0), Standing(), out _, out var on));
        Near(1.8f, on.Y);
    }),
    ("a bullet past the top corner misses by the diagonal", () =>
    {
        // 0.4 beyond the side and 0.3 above the top: a 3-4-5 triangle.
        Near(0.5f, Ballistics.Gap(new Vector3(-5, 2.1f, 0.63f), new Vector3(5, 2.1f, 0.63f), Standing(), out _, out _));
    }),
    ("a bullet through the body misses by nothing", () =>
    {
        Near(0, Ballistics.Gap(new Vector3(-5, 1, 0.1f), new Vector3(5, 1, 0.1f), Standing(), out _, out _));
    }),
    ("a bullet stopped short is measured from where it stopped", () =>
    {
        // The front of the box is at x = -0.28. Stopping at -1.28 leaves a metre.
        Near(1, Ballistics.Gap(new Vector3(-5, 1, 0), new Vector3(-1.28f, 1, 0), Standing(), out var along, out _));
        Near(1, along);
    }),
    ("a body turned a quarter round presents its other side", () =>
    {
        // Turned, the 0.56 width lies across the path: 0.5 - 0.28.
        var turned = Hitbox.At(Vector3.Zero, MathF.PI / 2, Posture.Stand);
        Near(0.22f, Ballistics.Gap(new Vector3(-5, 1, 0.5f), new Vector3(5, 1, 0.5f), turned, out _, out _));
    }),
    ("a box turned an eighth round is nearest at its corner", () =>
    {
        // A two metre cube turned 45 degrees has a corner at root two from its middle.
        var cube = new Box(new Vector3(0, 1, 0), new Vector3(1, 1, 1), MathF.PI / 4);
        Near(2 - MathF.Sqrt(2), Ballistics.Gap(new Vector3(2, 1, -6), new Vector3(2, 1, 6), cube, out _, out var on));
        Near(MathF.Sqrt(2), on.X); Near(0, on.Z);
    }),
    ("lying down is a lower target than standing", () =>
    {
        var prone = Hitbox.At(Vector3.Zero, 0, Posture.Prone);
        // A chest-high shot clears someone 0.42 high by 0.78.
        Near(0.78f, Ballistics.Gap(new Vector3(-5, 1.2f, 0), new Vector3(5, 1.2f, 0), prone, out _, out _));
    }),
    ("the recorder keeps only its newest ticks", () =>
    {
        var r = new Recorder(4);
        for (var i = 0; i < 10; i++) r.Add(new Frame { Time = i });
        Same(4, r.Count); Near(6, r[0].Time); Near(9, r[3].Time);
        r.Clear(); Same(0, r.Count);
    }),
    ("each tick remembers how much every piece of cover has left", () =>
    {
        var f = new Frame();
        f.SetCover(0, 2); f.SetCover(9, 1); f.SetCover(3, 2); f.SetCover(3, 0);
        Same(2, f.CoverLeft(0)); Same(1, f.CoverLeft(9)); Same(0, f.CoverLeft(3)); Same(0, f.CoverLeft(5));
    }),
    ("a bullet lands between ticks, when it had flown the distance", () =>
    {
        var r = new Recorder();
        var id = r.Fire(Side.Left, 1, new Vector3(-7, 1.4f, 0), Vector3.UnitX, 60);
        True(r.Latest(1.2f, 1) == null);
        r.Land(id, new Vector3(8, 1.4f, 0), -Vector3.UnitX, Outcome.Yard);
        var shot = r.Find(id)!;
        Near(1.25f, shot.EndTime); Near(-1, shot.At(1.1f).X); Near(8, shot.At(5).X); Near(-7, shot.At(0).X);
        Same(id, r.Latest(1.26f, 0.05f)!.Id);
        True(r.Latest(2, 0.05f) == null);
    }),
    ("a shot still in the air has no clip", () =>
    {
        var r = new Recorder();
        for (var i = 0; i <= 10; i++) r.Add(new Frame { Time = i / 60f });
        var id = r.Fire(Side.Left, 0, Vector3.Zero, Vector3.UnitX, 60);
        True(r.Cut(id, 0.5f) == null); True(r.Cut(99, 0.5f) == null);
    }),
    ("a clip starts the asked time before the shot and runs to the newest tick", () =>
    {
        var r = new Recorder(600);
        for (var i = 0; i <= 300; i++) r.Add(Tick(i, 0));
        var id = r.Fire(Side.Left, 200 / 60f, new Vector3(-7.5f, 1, 0), Vector3.UnitX, 60);
        r.Land(id, new Vector3(13, 1, 0), -Vector3.UnitX, Outcome.Yard);
        var clip = r.Cut(id, 0.5f)!;
        Near(170 / 60f, clip.Start); Near(300 / 60f, clip.End); Same(131, clip.Frames.Count); Same(1, clip.Shots.Count);
        Same(Side.Right, clip.Target);
    }),
    ("a still target is missed by the distance from the path to its side", () =>
    {
        // The target stands 0.9 to one side of the line: 0.9 - 0.23 = 0.67.
        var clip = Flight(i => 0.9f);
        Near(0.67f, clip.Verdict.Gap); Same(67, clip.Verdict.Centimetres);
        Same("MISSED BY 67 CM", clip.Verdict.Headline); Same("It passed wide of the waist", clip.Verdict.Detail);
        // It is nearest as it crosses the body, a quarter of a second out at 60 metres a second.
        True(clip.Verdict.Time > 0.24f && clip.Verdict.Time < 0.26f);
    }),
    ("a target running into the line is measured where it was at each tick", () =>
    {
        // The bullet covers a metre a tick and is passing the body, 7.22 to 7.78 along, in ticks 15 and 16.
        // Each tick's stretch is tested against the body where the tick before left it, and the target's middle is
        // 2.0 - 0.1 a tick from the line: 0.6 for tick 15 and 0.5 for tick 16, so 0.5 - 0.23.
        var clip = Flight(i => 2.0f - 0.1f * i);
        Near(0.27f, clip.Verdict.Gap); Same("MISSED BY 27 CM", clip.Verdict.Headline);
        True(clip.Verdict.Time > 15 / 60f && clip.Verdict.Time <= 16 / 60f);
    }),
    ("a shot over a crouching target says so", () =>
    {
        var clip = Flight(i => 0, 1.4f, Posture.Crouch);
        Near(0.28f, clip.Verdict.Gap); Same("It passed overhead", clip.Verdict.Detail);
    }),
    ("misses are worded by their size", () =>
    {
        Same("UNDER 1 CM", new Verdict(Outcome.Yard, 0.004f, 0, default, default, 1, Posture.Stand).Distance);
        Same("9 CM", new Verdict(Outcome.Yard, 0.09f, 0, default, default, 1, Posture.Stand).Distance);
        Same("1.4 M", new Verdict(Outcome.Yard, 1.44f, 0, default, default, 1, Posture.Stand).Distance);
    }),
    ("a hit reports where on the body it struck", () =>
    {
        var clip = Flight(i => 0, 1.3f, Posture.Stand, Outcome.Hit);
        Near(0, clip.Verdict.Gap); Same("HIT", clip.Verdict.Headline); Same("Struck the chest, 1.30 m up", clip.Verdict.Detail);
        Near(7.22f, clip.Verdict.OnPath.X);
        Same("head", (clip.Verdict with { Height = 1.6f }).Zone); Same("legs", (clip.Verdict with { Height = 0.4f }).Zone);
    }),
    ("a bullet stopped by cover is measured from where it stopped", () =>
    {
        // Stopped two metres short of the front of the body.
        var clip = Flight(i => 0, 1, Posture.Stand, Outcome.Cover, 5.22f);
        Near(2, clip.Verdict.Gap); Same("STOPPED BY COVER", clip.Verdict.Headline);
        Same("It was 2.0 m from the waist when it stopped", clip.Verdict.Detail);
    }),
    ("between ticks the clip shows part way from one to the next", () =>
    {
        var clip = Flight(i => 2.0f - 0.1f * i);
        var half = clip.Sample(10.5f / 60);
        Near(0.95f, half.Right.Position.Z); Near(10.5f / 60, half.Time);
        Near(2, clip.Sample(-5).Right.Position.Z); Near(clip.Last.Right.Position.Z, clip.Sample(99).Right.Position.Z);
    }),
    ("a looping animation is not blended across its restart", () =>
    {
        var a = Tick(0, 0); a.Right.Motion = "Jog"; a.Right.MotionTime = 0.9f;
        var b = Tick(1, 0); b.Right.Motion = "Jog"; b.Right.MotionTime = 0.1f;
        var shot = new Shot(1, Side.Left, 0, Vector3.Zero, Vector3.UnitX, 60) { Outcome = Outcome.Gone, EndTime = 0.01f };
        Near(0.9f, new Clip(new[] { a, b }, new[] { shot }, shot).Sample(0.5f / 60).Right.MotionTime);
    }),
    ("a replay plays the aim, the flight, a held moment and the aftermath in turn", () =>
    {
        var t = new Timeline(0, 0.6f, 0.85f, 2);
        Same(Beat.Aim, t.Beat); Near(0, t.Time); Near(1.15f, t.End);
        t.Advance(0.6f); Near(0.3f, t.Time);
        t.Advance(0.6f); Same(Beat.Flight, t.Beat); Near(0.6f, t.Time);
        // A quarter second of flight is stretched over 1.9 seconds.
        t.Advance(0.95f); Near(0.725f, t.Time);
        t.Advance(0.95f); Same(Beat.Verdict, t.Beat); Near(0.85f, t.Time);
        t.Advance(1); Same(Beat.Verdict, t.Beat); Near(0.85f, t.Time); Near(1, t.Held);
        t.Advance(0.25f); Same(Beat.Aftermath, t.Beat);
        t.Advance(0.5f); Near(1.0f, t.Time);
        t.Advance(5); True(t.Done); Near(1.15f, t.Time);
    }),
    ("a replay takes as long as its parts whatever the frame rate", () =>
    {
        var t = new Timeline(0, 0.6f, 0.85f, 2);
        Near(1.2f + 1.9f + 1.25f + 1, t.Length);
        var watched = 0f; var last = t.Time;
        while (!t.Done && watched < 30) { t.Advance(1 / 37f); watched += 1 / 37f; True(t.Time >= last); last = t.Time; }
        True(Math.Abs(watched - t.Length) < 0.06f);
        var one = new Timeline(0, 0.6f, 0.85f, 2);
        one.Advance(60); True(one.Done); Near(1.15f, one.Time);
    }),
    ("a replay can be skipped at any moment", () =>
    {
        var t = new Timeline(0, 0.6f, 0.85f, 2);
        t.Advance(0.4f); t.Skip();
        True(t.Done); Near(t.End, t.Time);
        t.Advance(3); Near(t.End, t.Time);
    }),
    ("a shot decided at the muzzle still has a replay that ends", () =>
    {
        var t = new Timeline(1, 1, 1, 1);
        t.Advance(Timeline.HoldSeconds + 0.1f); True(t.Done);
    }),
    ("the camera stands further back on a narrow screen", () =>
    {
        // At 38 degrees, 1.5 metres above and below the bullet need 4.36 metres of distance.
        Near(4.356f, Director.Distance(16f / 9), 0.01f);
        True(Director.Distance(9f / 16) > Director.Distance(1) && Director.Distance(1) > Director.Distance(16f / 9));
        Near(13, Director.Distance(0.2f));
    }),
    ("the camera films from the open side when nothing is in the way", () =>
    {
        // The target stands on the far side of the line, so the near side has the clear view.
        var d = new Director(Flight(i => -0.9f), Yard(), Covers(), 16f / 9);
        var (eye, look) = d.At(0.1f, 16f / 9);
        True(d.Side.Z > 0.99f);
        Near(-1.5f, look.X, 0.01f); True(eye.Z > 3.5f && eye.Y > 0.4f);
    }),
    ("the camera goes round to the far side when the target would block the view", () =>
    {
        True(new Director(Flight(i => 0.9f), Yard(), Covers(), 16f / 9).Side.Z < -0.99f);
    }),
    ("the camera travels with the bullet and stops where the shot was decided", () =>
    {
        var clip = Flight(i => 0.9f);
        var d = new Director(clip, Yard(), Covers(), 16f / 9);
        Near(-7.5f, d.Focus(-1).X); Near(-1.5f, d.Focus(0.1f).X);
        Near(clip.Verdict.OnPath.X, d.Focus(5).X);
    }),
    ("the camera is never inside a container, cover or a fighter", () =>
    {
        var solids = Yard(); var covers = Covers();
        var checkedPlaces = 0;
        foreach (var aspect in new[] { 16f / 9, 4f / 3, 9f / 16 })
            for (var lane = -6.5f; lane <= 6.5f; lane += 1)
                foreach (var height in new[] { 0.3f, 1.0f, 1.5f })
                    foreach (var side in new[] { 0.6f, -2.5f })
                    {
                        var clip = Flight(i => side, height, Posture.Stand, Outcome.Yard, 12.6f, lane);
                        var d = new Director(clip, solids, covers, aspect);
                        for (var time = clip.Start; time <= clip.End; time += 0.02f)
                        {
                            var (eye, look) = d.At(time, aspect);
                            var frame = clip.Sample(time);
                            foreach (var box in solids) True(Ballistics.Gap(eye, box) >= Director.Margin - 0.001f);
                            for (var i = 0; i < covers.Count; i++) True(frame.CoverLeft(i) == 0 || Ballistics.Gap(eye, covers[i]) >= Director.Margin - 0.001f);
                            True(Ballistics.Gap(eye, frame.Left.Box) >= Director.Elbow - 0.001f && Ballistics.Gap(eye, frame.Right.Box) >= Director.Elbow - 0.001f);
                            True(eye.Y >= 0.39f && Vector3.Distance(eye, look) >= 1);
                            checkedPlaces++;
                        }
                    }
        True(checkedPlaces > 5000);
    }),
    ("cover that has been shot away no longer keeps the camera back", () =>
    {
        // A crate stack right beside the bullet's path on the camera's side.
        var crate = new[] { new Box(new Vector3(0, 1.1f, 2.2f), new Vector3(0.5f, 1.1f, 0.55f)) };
        var whole = Flight(i => -0.9f);
        var broken = Flight(i => -0.9f, coverLeft: 0);
        var none = Array.Empty<Box>();
        var wide = new Director(broken, none, crate, 16f / 9).At(0.125f, 16f / 9).Eye;
        var kept = new Director(whole, none, crate, 16f / 9).At(0.125f, 16f / 9).Eye;
        True(Ballistics.Gap(kept, crate[0]) >= Director.Margin - 0.001f);
        True(Vector3.Distance(wide, kept) > 0.5f);
    }),
    ("a thumb landing on the left takes the stick where it lands, and one on the right takes the aim", () =>
    {
        var f = new Fingers();
        Same(null, f.Down(0, new V2(300, 500), NoPads(), 1600));
        True(f.Steering && !f.Aiming); Same(new V2(300, 500), f.StickHome); Same(V2.Zero, f.Move);
        Same(null, f.Down(1, new V2(1200, 400), NoPads(), 1600));
        True(f.Aiming);
        // Only the aiming finger's movement is aim. The stick's is steering.
        True(f.Drag(1, new V2(1210, 400))); True(!f.Drag(0, new V2(300, 500))); True(!f.Drag(5, new V2(0, 0)));
    }),
    ("a small push of the stick is ignored and the rest of its travel runs from nothing to full", () =>
    {
        var f = new Fingers();
        f.Down(0, new V2(300, 500), NoPads(), 1600);
        f.Drag(0, new V2(300 + Fingers.StickReach * 0.1f, 500));
        Same(V2.Zero, f.Move);
        // Half way between the dead middle and the rim is half speed, not 0.56 of it.
        f.Drag(0, new V2(300, 500 - Fingers.StickReach * (Fingers.Dead + (1 - Fingers.Dead) / 2)));
        Near(0, f.Move.X); Near(-0.5f, f.Move.Y);
        f.Drag(0, new V2(300 + Fingers.StickReach, 500));
        Near(1, f.Move.X); Near(0, f.Move.Y);
    }),
    ("a gamepad's stick at rest is still, even when it does not come back quite to the middle", () =>
    {
        Same(V2.Zero, Stick.Shape(V2.Zero, 0.2f)); Same(V2.Zero, Stick.Shape(new V2(0.14f, -0.14f), 0.2f)); Same(V2.Zero, Stick.Aim(new V2(0, 0.2f), 0.2f));
        // Just past the dead middle it starts from nothing, with no jump.
        True(Stick.Shape(new V2(0.21f, 0), 0.2f).X is > 0 and < 0.02f);
        // A corner past full is full and no more, and keeps its direction.
        var corner = Stick.Shape(new V2(1, -1), 0.2f);
        Near(1, corner.Length()); Near(-corner.X, corner.Y);
        // Aim is finer in the middle and the same at the rim.
        Near(0.25f, Stick.Aim(new V2(0.6f, 0), 0.2f).X); Near(-1, Stick.Aim(new V2(-1, 0), 0.2f).X);
    }),
    ("the stick means run only near its rim", () =>
    {
        var f = new Fingers();
        f.Down(0, new V2(300, 500), NoPads(), 1600);
        f.Drag(0, new V2(300 + Fingers.StickReach * 0.9f, 500));
        True(!f.Sprint);
        f.Drag(0, new V2(300 + Fingers.StickReach * 0.97f, 500));
        True(f.Sprint);
    }),
    ("a thumb dragged past the rim takes the stick with it", () =>
    {
        var f = new Fingers();
        f.Down(0, new V2(300, 500), NoPads(), 1600);
        f.Drag(0, new V2(500, 500));
        Near(1, f.Move.Length()); Near(500 - Fingers.StickReach, f.StickHome.X, 0.01f);
        // So coming back a little is felt at once, without first returning the whole way.
        f.Drag(0, new V2(500 - Fingers.StickReach, 500));
        Same(V2.Zero, f.Move);
        f.Drag(0, new V2(500 - Fingers.StickReach * 2, 500));
        Near(-1, f.Move.X);
    }),
    ("lifting the thumb centres the stick and frees it for the next thumb", () =>
    {
        var f = new Fingers();
        f.Down(0, new V2(300, 500), NoPads(), 1600);
        f.Drag(0, new V2(380, 500));
        // A second finger on the stick's side does not take the stick from the first.
        f.Down(2, new V2(100, 100), NoPads(), 1600);
        Same(new V2(300, 500), f.StickHome);
        f.Up(2); True(f.Steering);
        f.Up(0);
        True(!f.Steering); Same(V2.Zero, f.Move);
        f.Down(3, new V2(200, 600), NoPads(), 1600);
        True(f.Steering); Same(new V2(200, 600), f.StickHome);
    }),
    ("a button is pressed from a little outside it, and held until that finger lifts", () =>
    {
        var f = new Fingers();
        var pads = new[] { new Pad("roll", "ROLL", new V2(1400, 700), 84), new Pad("crouch", "CROUCH", new V2(1240, 730), 62) };
        Same("roll", f.Down(0, new V2(1400 + 84 + Fingers.Slack - 1, 700), pads, 1600));
        True(f.Holds("roll") && !f.Holds("crouch") && !f.Aiming);
        Same(null, f.Down(1, new V2(1400 + 84 + Fingers.Slack + 40, 500), pads, 1600));
        True(f.Aiming);
        Same("crouch", f.Down(2, new V2(1240, 730), pads, 1600));
        f.Up(0);
        True(!f.Holds("roll") && f.Holds("crouch"));
    }),
    ("a button on the stick's side is a button, not the stick", () =>
    {
        var f = new Fingers();
        Same("fire", f.Down(0, new V2(100, 400), new[] { new Pad("fire", "FIRE", new V2(96, 400), 58) }, 1600));
        True(!f.Steering);
    }),
    ("a finger that comes down again without having lifted starts afresh", () =>
    {
        var f = new Fingers();
        var pads = new[] { new Pad("fire", "FIRE", new V2(1400, 700), 88) };
        f.Down(0, new V2(300, 500), NoPads(), 1600);
        f.Drag(0, new V2(380, 500));
        // The lift was lost, as happens when the system takes a touch away. The same finger now presses a button.
        Same("fire", f.Down(0, new V2(1400, 700), pads, 1600));
        True(!f.Steering); Same(V2.Zero, f.Move);
        Same(null, f.Down(0, new V2(250, 450), pads, 1600));
        True(f.Steering && !f.Holds("fire")); Same(new V2(250, 450), f.StickHome);
    }),
    ("letting go of everything leaves nothing held", () =>
    {
        var f = new Fingers();
        var pads = new[] { new Pad("roll", "ROLL", new V2(1400, 700), 84) };
        f.Down(0, new V2(300, 500), pads, 1600); f.Drag(0, new V2(380, 500));
        f.Down(1, new V2(1000, 300), pads, 1600); f.Down(2, new V2(1400, 700), pads, 1600);
        f.Release();
        True(!f.Steering && !f.Aiming && !f.Holds("roll")); Same(V2.Zero, f.Move);
        // Fingers still on the glass from before do nothing more until they land again.
        True(!f.Drag(1, new V2(1010, 300))); f.Drag(0, new V2(400, 500)); Same(V2.Zero, f.Move);
    }),
    ("the opponent and the fighter chosen on the menu are remembered", () =>
    {
        var fresh = new Profile();
        Same(1, fresh.Opponent); Same(0, fresh.Fighter);
        fresh.Opponent = 2; fresh.Fighter = 1;
        var back = Profile.Load(fresh.Save());
        Same(2, back.Opponent); Same(1, back.Fighter);
    }),
    ("a save from before the choices were kept, or with choices that do not exist, still loads", () =>
    {
        var old = Profile.Load("{\"Credits\":40,\"Replays\":1}");
        Same(1, old.Opponent); Same(0, old.Fighter); Same(40, old.Credits);
        var edited = Profile.Load("{\"Opponent\":9,\"Fighter\":-3}");
        Same(Profile.OpponentTop, edited.Opponent); Same(0, edited.Fighter);
        Same(0, Profile.Load("{\"Opponent\":-1,\"Fighter\":7}").Opponent); Same(Profile.FighterTop, Profile.Load("{\"Fighter\":7}").Fighter);
    }),
    ("one unreadable entry in an edited save does not cost the rest of it", () =>
    {
        var q = Profile.Load("{\"Credits\":5000,\"Wins\":\"many\",\"Duels\":7,\"Equipped\":3,\"Guns\":{\"service\":\"x\",\"compact\":2,\"magnum\":null},\"Skills\":{\"Focus\":true,\"Stamina\":4,\"Armour\":[1]}}");
        Same(5000, q.Credits); Same(7, q.Duels); Same(0, q.Wins); Same("service", q.Equipped);
        Same(2, q.GunLevel("compact")); True(!q.Owns("magnum")); Same(0, q.GunLevel("service"));
        Same(4, q.Level(Skill.Stamina)); Same(0, q.Level(Skill.Focus)); Same(0, q.Level(Skill.Armour));
        // The wrong kind of thing where the guns or the skills should be is the same as none.
        q = Profile.Load("{\"Credits\":900,\"Guns\":\"all of them\",\"Skills\":7,\"Replays\":\"off\"}");
        Same(900, q.Credits); Same(1, q.Guns.Count); Same(0, q.Skills.Count); Same(Profile.ReplaysAll, q.Replays);
    }),
    ("numbers written with a fraction, or too large to hold, are still numbers", () =>
    {
        var q = Profile.Load("{\"Credits\":1250.0,\"Duels\":1e20,\"Wins\":3.9,\"Guns\":{\"compact\":1.0},\"Skills\":{\"Focus\":99999999999}}");
        Same(1250, q.Credits); Same(int.MaxValue, q.Duels); Same(3, q.Wins); Same(1, q.GunLevel("compact")); Same(Profile.SkillTop, q.Level(Skill.Focus));
        Same(0, Profile.Load("{\"Credits\":-1e30}").Credits);
    }),
    ("a hand edit that leaves a trailing comma or a comment still loads", () =>
    {
        var q = Profile.Load("{\n  // topped up\n  \"Credits\": 700,\n  \"Guns\": { \"compact\": 1, },\n}");
        Same(700, q.Credits); Same(1, q.GunLevel("compact"));
    }),
    ("a save that is some other kind of text gives a fresh start", () =>
    {
        foreach (var text in new[] { "[1,2,3]", "7", "\"profile\"", "null", "{\"Credits\":500", "{\"Credits\":500}{\"Credits\":900}", "\0\0\0\0" })
        {
            var q = Profile.Load(text, out var readable);
            True(!readable);
            Same(0, q.Credits); Same("service", q.Equipped); True(q.Owns("service")); Same(1, q.Guns.Count);
        }
    }),
    ("a save with odd entries still counts as readable, and one that is empty does not", () =>
    {
        Profile.Load("{\"Credits\":\"lots\",\"Guns\":7}", out var readable); True(readable);
        Profile.Load(new Profile().Save(), out readable); True(readable);
        Profile.Load("  ", out readable); True(!readable);
        Profile.Load(null, out readable); True(!readable);
    }),
    ("every level of gunsmith work betters every gun in each respect, and leaves it a gun", () =>
    {
        foreach (var gun in Weapon.All)
            for (var level = 1; level <= Weapon.TopLevel; level++)
            {
                True(gun.VelocityAt(level) > gun.VelocityAt(level - 1));
                True(gun.SqueezeAt(level) < gun.SqueezeAt(level - 1)); True(gun.SwayAt(level) < gun.SwayAt(level - 1));
                // The squeeze is the dodger's warning and the sway is the shooter's difficulty: neither may be tuned away.
                True(gun.SqueezeAt(level) >= 0.15f); True(gun.SwayAt(level) > 0);
            }
        var best = Loadout.Build(Weapon.Find("match"), Weapon.TopLevel, Profile.ArmourTop, Profile.SkillTop, Profile.SkillTop, Profile.SkillTop);
        True(best.Sway > 0); True(best.Steadiness > 0);
    }),
    ("no gun is outdone in every respect by a cheaper one, and only the first is free", () =>
    {
        foreach (var gun in Weapon.All)
        {
            Same(gun.Id == "service", gun.Price == 0);
            foreach (var cheaper in Weapon.All)
            {
                if (cheaper.Price >= gun.Price) continue;
                True(gun.Velocity > cheaper.Velocity || gun.Squeeze < cheaper.Squeeze || gun.Sway < cheaper.Sway);
                // Nor does tuning the cheaper one all the way make the dearer one pointless once it is tuned too.
                True(gun.VelocityAt(Weapon.TopLevel) > cheaper.VelocityAt(Weapon.TopLevel) || gun.SqueezeAt(Weapon.TopLevel) < cheaper.SqueezeAt(Weapon.TopLevel) || gun.SwayAt(Weapon.TopLevel) < cheaper.SwayAt(Weapon.TopLevel));
            }
        }
    }),
    ("a harder opponent is at least as well equipped in everything but the trigger", () =>
    {
        for (var level = 1; level <= Profile.OpponentTop; level++)
        {
            var easier = Loadout.Rival(level - 1); var harder = Loadout.Rival(level);
            True(harder.Plates >= easier.Plates); True(harder.Velocity > easier.Velocity); True(harder.Sway < easier.Sway);
            True(harder.Speed >= easier.Speed); True(harder.StaminaPool >= easier.StaminaPool); True(harder.Recovery >= easier.Recovery);
        }
        // The first opponent has what a new player has, and levels that do not exist are the nearest that does.
        Same(new Profile().Loadout(), Loadout.Rival(0));
        Same(Loadout.Rival(0), Loadout.Rival(-4)); Same(Loadout.Rival(Profile.OpponentTop), Loadout.Rival(9));
        // No opponent carries more than can be bought.
        True(Loadout.Rival(Profile.OpponentTop).Plates <= Profile.ArmourTop);
    }),
    ("everything can be bought with what duels pay, in a number of wins a person would play", () =>
    {
        // Buy the lot and see what it came to.
        var p = new Profile { Credits = int.MaxValue };
        foreach (var gun in Weapon.All) { p.Buy(gun); while (p.Tune(gun)) { } }
        foreach (var skill in Enum.GetValues<Skill>()) while (p.Train(skill)) { }
        var all = int.MaxValue - p.Credits;
        foreach (var gun in Weapon.All) Same(Weapon.TopLevel, p.GunLevel(gun.Id));
        foreach (var skill in Enum.GetValues<Skill>()) Same(Profile.Top(skill), p.Level(skill));
        for (var level = 0; level <= Profile.OpponentTop; level++)
        {
            var win = new Profile().Reward(true, 3, level);
            True(all / win >= 20); True(all / win <= 60);
            // A single win always buys something, and a single loss never buys the dearest gun.
            True(win >= new Profile().Cost(Skill.Strength)!.Value);
            True(new Profile().Reward(false, 2, level) < Weapon.Find("match").Price);
        }
    }),
    ("when two bullets stop in the same tick, the one that stopped last in the game is the one that settled it", () =>
    {
        var r = new Recorder();
        // The first is fired early at the far target. The second is fired late and stops in cover close by, a shade later.
        var far = r.Fire(Side.Left, 1.0f, new Vector3(-7.5f, 1, 0), Vector3.UnitX, 60);
        var near = r.Fire(Side.Left, 1.2f, new Vector3(-7.5f, 1, 0), Vector3.UnitX, 60);
        // The game works through its bullets newest first, so the hit is reported after the miss although it struck before it.
        r.Land(near, new Vector3(-3.9f, 1, 0), -Vector3.UnitX, Outcome.Cover, 2);
        r.Land(far, new Vector3(7.2f, 1, 0), -Vector3.UnitX, Outcome.Hit);
        True(r.Find(near)!.EndTime > r.Find(far)!.EndTime);
        Same(far, r.Latest(1.27f, 0.05f)!.Id);
        // A new round starts with nothing settled.
        r.Clear();
        True(r.Latest(1.27f, 0.05f) == null);
    }),
    ("holding sprint on an empty bar gives a walk and then a proper run, not a change every tick", () =>
    {
        var s = new Stamina();
        var changes = 0; var was = true; var shortest = int.MaxValue; var since = 0;
        for (var i = 0; i < 60 * 30; i++)
        {
            var now = s.Pass(1 / 60f, true);
            True(s.Left is > 0 and <= 1);
            if (now == was) { since++; continue; }
            if (changes++ > 0) shortest = Math.Min(shortest, since);
            was = now; since = 0;
        }
        // Each spell of running or walking lasts at least half a second.
        True(changes >= 4 && changes < 40); True(shortest >= 30);
    }),
    ("sprinting lasts as long as the bar, and a full bar comes back with rest", () =>
    {
        var s = new Stamina();
        var ran = 0f;
        while (s.Pass(0.01f, true)) ran += 0.01f;
        Near((1 - Stamina.Spent) / Stamina.SprintDrain, ran, 0.05f);
        // Out of breath: asking again straight away is refused, and is a rest all the same.
        var low = s.Left; True(!s.Pass(0.01f, true)); True(s.Left > low);
        s.Pass(60, false); Near(1, s.Left); True(s.Pass(0.01f, true));
    }),
    ("a roll is paid for in full or not made", () =>
    {
        var s = new Stamina();
        True(s.Roll() && s.Roll() && s.Roll()); Near(0.1f, s.Left);
        True(!s.Roll()); Near(0.1f, s.Left);
        s.Fill(); Near(1, s.Left);
        // A pool nearly twice the size holds twice as many rolls.
        var trained = new Stamina(1.9f, 1.6f); var rolls = 0;
        while (trained.Roll()) rolls++;
        Same(6, rolls);
    }),
    ("training makes a sprint longer and what it cost come back faster", () =>
    {
        var plain = new Stamina(); var kit = Loadout.Build(Weapon.All[0], 0, 0, 0, Profile.SkillTop, 0);
        var trained = new Stamina(kit.StaminaPool, kit.Recovery);
        plain.Pass(2, true); trained.Pass(2, true);
        True(trained.Left > plain.Left);
        True((1 - trained.Left) / (Stamina.Rest * kit.Recovery / kit.StaminaPool) < (1 - plain.Left) / Stamina.Rest);
    }),
};

var failed = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine($"  ok    {name}"); }
    catch (Exception e) { failed++; Console.WriteLine($"  FAIL  {name}: {e.Message}"); }
}
Console.WriteLine($"{tests.Count - failed} of {tests.Count} passed");
return failed == 0 ? 0 : 1;

static Duel Started() { var d = new Duel(); d.StartMatch(Side.Left); return d; }
static Duel InTurn() { var d = Started(); d.Tick(Duel.IntroSeconds + 0.01f); return d; }
static void True(bool condition) { if (!condition) throw new Exception("expected true"); }
static void Same<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}"); }
static void Near(float expected, float actual, float within = 0.002f) { if (!(MathF.Abs(expected - actual) <= within)) throw new Exception($"expected {expected}, got {actual}"); }
static Pad[] NoPads() => Array.Empty<Pad>();
static Box Standing() => Hitbox.At(Vector3.Zero, 0, Posture.Stand);

// One tick of a duel fought along the X axis: the shooter stands still on the left, the target is `aside` from the line.
static Frame Tick(int i, float aside, Posture posture = Posture.Stand, int coverLeft = 2, float lane = 0)
{
    var frame = new Frame { Time = i / 60f };
    frame.Left.Position = new Vector3(-8, 0, lane);
    frame.Right.Position = new Vector3(7.5f, 0, lane + aside); frame.Right.Posture = posture;
    for (var c = 0; c < 10; c++) frame.SetCover(c, coverLeft);
    return frame;
}

// A shot at 60 metres a second, a metre a tick, from 7.5 on the left towards a target 15 metres away.
static Clip Flight(Func<int, float> aside, float height = 1, Posture posture = Posture.Stand, Outcome outcome = Outcome.Yard, float stop = 13, float lane = 0, int coverLeft = 2)
{
    var frames = new Frame[31];
    for (var i = 0; i <= 30; i++) frames[i] = Tick(i, aside(i), posture, coverLeft, lane);
    if (outcome == Outcome.Hit) stop = 7.22f;
    var shot = new Shot(1, Side.Left, 0, new Vector3(-7.5f, height, lane), Vector3.UnitX, 60) { Outcome = outcome, End = new Vector3(stop, height, lane), Normal = -Vector3.UnitX, EndTime = (stop + 7.5f) / 60 };
    return new Clip(frames, new[] { shot }, shot);
}

// The yard as the game lays it out: containers along the far side and at each end, drums and tyres in the corners.
static List<Box> Yard()
{
    var half = new Vector3(6.1f, 1.3f, 1.22f);
    var list = new List<Box>
    {
        new(new Vector3(-6.3f, 1.3f, -9), half), new(new Vector3(6.3f, 1.3f, -9), half),
        new(new Vector3(-6.3f, 3.9f, -9.2f), half), new(new Vector3(8.6f, 3.9f, -9.1f), half),
        new(new Vector3(-14, 1.3f, -1.2f), half, MathF.PI / 2), new(new Vector3(14, 1.3f, 1.2f), half, MathF.PI / 2),
        new(new Vector3(-14.1f, 3.9f, -3), half, MathF.PI / 2), new(new Vector3(14.2f, 3.9f, 2), half, MathF.PI / 2),
        new(new Vector3(-11.2f, 0.48f, 6.3f), new Vector3(0.36f, 0.48f, 0.36f)),
    };
    foreach (var (x, z) in new[] { (-11.3f, -6.3f), (-10.4f, -6.5f), (11.2f, -6.4f), (11.4f, 6.2f) }) list.Add(new Box(new Vector3(x, 0.44f, z), new Vector3(0.29f, 0.44f, 0.29f)));
    return list;
}

static List<Box> Covers()
{
    var plan = new[]
    {
        (new Vector3(-9.2f, 0, -4.2f), new Vector3(1.0f, 2.25f, 1.1f)), (new Vector3(-8.8f, 0, 3.9f), new Vector3(1.0f, 2.25f, 1.1f)),
        (new Vector3(-5.0f, 0, 2.1f), new Vector3(0.45f, 1.1f, 2.6f)), (new Vector3(-6.0f, 0, -1.9f), new Vector3(0.45f, 1.1f, 2.2f)),
        (new Vector3(-4.6f, 0, -5.1f), new Vector3(0.6f, 0.66f, 1.8f)),
    };
    var list = new List<Box>();
    foreach (var sign in new[] { 1f, -1f })
        foreach (var (at, size) in plan) list.Add(new Box(new Vector3(at.X * sign, size.Y / 2, at.Z * sign), size / 2));
    return list;
}
