using System;
using System.Collections.Generic;
using Standoff.Rules;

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
