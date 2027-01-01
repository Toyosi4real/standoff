using System;
using System.Collections.Generic;
using Godot;
using Standoff.Rules;
using Side = Standoff.Rules.Side;

namespace Standoff;

/// <summary>What a fighter is told to do this instant, whether a person or the computer decided it.</summary>
public struct Orders
{
    public Vector3 Wish;
    public bool Sprint, Roll, Fire;
    public Vector3 RollDirection;
    public Stance Stance;
}

/// <summary>What a fighter can know about the moment: whether it sees its opponent, and where the opponent's laser is.</summary>
public struct Sight
{
    public bool Sees, FoeCharging;
    public Cover? Blocker;
    /// <summary>How far the opponent's laser passes from this fighter's middle, in metres.</summary>
    public float LaserMiss;
    /// <summary>The direction on the ground that leads away from the laser.</summary>
    public Vector3 LaserAway;
    public List<Cover> Covers;
}

/// <summary>The computer opponent. To dodge it goes by what a person would see: where the laser is, and whether a shot is being charged. To shoot it reads where the other fighter is, in sight or not.</summary>
public sealed class Bot
{
    /// <param name="Track">How quickly the aim follows the target.</param>
    /// <param name="Wander">How far the aim strays, in metres at the target.</param>
    /// <param name="Lead">How well it aims ahead of a moving target, from 0 to 1.</param>
    /// <param name="React">Seconds before it responds to a shot being charged.</param>
    /// <param name="Gap">Seconds it waits between shots.</param>
    /// <param name="Dodge">How often it responds to a charged shot at all.</param>
    public readonly record struct Level(string Name, string About, float Track, float Wander, float Lead, float React, float Gap, float Dodge);

    public static readonly Level[] Levels =
    {
        new("Rookie", "Slow hands, aims where you were", 3.2f, 0.7f, 0.25f, 0.34f, 2.0f, 0.45f),
        new("Marksman", "Leads its shots, dodges most of yours", 5.5f, 0.38f, 0.7f, 0.22f, 1.5f, 0.75f),
        new("Deadeye", "Reads your run and rarely stands still", 8.5f, 0.2f, 0.95f, 0.14f, 1.15f, 0.93f),
    };

    private readonly Level _level;
    private readonly Side _side;
    private readonly RandomNumberGenerator _random = new();
    private Vector3 _stray, _goal;
    private float _strayClock, _wait, _hidden, _goalClock, _reactIn, _strafe = 1, _strafeClock;
    private bool _sprint, _alerted, _willDodge;
    private Stance _stance;
    private (Phase, Side, int) _moment;

    public Bot(Level level, Side side, ulong seed = 0)
    {
        _level = level; _side = side;
        if (seed != 0) _random.Seed = seed; else _random.Randomize();
    }

    public Orders Think(Fighter me, Fighter foe, Duel duel, Sight sight, float dt)
    {
        var moment = (duel.Phase, duel.Shooter, duel.Turn);
        if (moment != _moment)
        {
            _moment = moment; _wait = _level.React + _random.RandfRange(0.5f, 0.9f); _hidden = 0; _goalClock = 0; _alerted = false;
        }
        if (duel.Phase != Phase.Turn) return new Orders { Stance = Stance.Stand };
        return duel.Shooter == _side ? Shoot(me, foe, duel, sight, dt) : Evade(me, sight, dt);
    }

    private Orders Shoot(Fighter me, Fighter foe, Duel duel, Sight sight, float dt)
    {
        var orders = new Orders { Stance = Stance.Stand };
        _strayClock -= dt;
        if (_strayClock <= 0)
        {
            _stray = new Vector3(_random.RandfRange(-1, 1), _random.RandfRange(-0.6f, 0.6f), _random.RandfRange(-1, 1)) * _level.Wander;
            _strayClock = _random.RandfRange(0.3f, 0.7f);
        }
        var flight = me.GlobalPosition.DistanceTo(foe.GlobalPosition) / me.Kit.Velocity + me.Kit.Squeeze * 0.5f;
        var target = foe.Centre + foe.Velocity * flight * _level.Lead + _stray;
        if (sight.Sees) _hidden = 0; else _hidden += dt;
        // Someone who will not come out gets their hiding place shot away.
        var breaking = !sight.Sees && sight.Blocker != null && _hidden > 1.6f && duel.Bullets >= 2;
        if (breaking) target = sight.Blocker!.GlobalPosition + new Vector3(0, sight.Blocker.Size.Y * 0.5f, 0);

        var to = target - me.AimOrigin;
        var yaw = Mathf.Atan2(to.X, to.Z);
        var pitch = Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
        var ease = 1 - Mathf.Exp(-_level.Track * dt);
        me.Aim = new Vector2(Mathf.LerpAngle(me.Aim.X, yaw, ease), Mathf.Lerp(me.Aim.Y, pitch, ease));

        var error = me.AimDirection.AngleTo(to.Normalized());
        _wait -= dt;
        var steady = error < 0.02f;
        var lastChance = duel.Clock < 1.0f && sight.Sees;
        if (_wait <= 0 && ((sight.Sees && steady) || (breaking && steady) || lastChance))
        {
            orders.Fire = true;
            _wait = _level.Gap * _random.RandfRange(0.8f, 1.35f);
        }
        // With no clear line, step sideways to find one.
        _strafeClock -= dt;
        if (_strafeClock <= 0 || Mathf.Abs(me.GlobalPosition.Z) > Arena.HalfWidth - 1.2f)
        {
            _strafe = Mathf.Abs(me.GlobalPosition.Z) > Arena.HalfWidth - 1.2f ? -Mathf.Sign(me.GlobalPosition.Z) : (_random.Randf() < 0.5f ? -1 : 1);
            _strafeClock = _random.RandfRange(1.2f, 2.4f);
        }
        if (!sight.Sees) orders.Wish = new Vector3(0, 0, _strafe);
        return orders;
    }

    private Orders Evade(Fighter me, Sight sight, float dt)
    {
        var orders = new Orders();
        var sign = _side == Side.Left ? -1f : 1f;
        _goalClock -= dt;
        var there = (_goal - me.GlobalPosition) with { Y = 0 };
        if (_goalClock <= 0)
        {
            var shelters = sight.Covers.FindAll(c => c.Side == _side && !c.Broken);
            if (shelters.Count > 0 && _random.Randf() < 0.38f)
            {
                var cover = shelters[_random.RandiRange(0, shelters.Count - 1)];
                _goal = cover.Spot; _stance = cover.Shelter; _goalClock = _random.RandfRange(2.0f, 3.4f);
            }
            else
            {
                _goal = new Vector3(sign * _random.RandfRange(Arena.NoMansLand + 1, Arena.HalfLength - 1.2f), 0, _random.RandfRange(-Arena.HalfWidth + 1, Arena.HalfWidth - 1));
                _stance = _random.Randf() < 0.22f ? Stance.Crouch : Stance.Stand; _goalClock = _random.RandfRange(0.7f, 1.9f);
            }
            _sprint = _random.Randf() < 0.45f && me.Stamina > 0.35f;
            there = (_goal - me.GlobalPosition) with { Y = 0 };
        }
        var arrived = there.Length() < 0.35f;
        orders.Wish = arrived ? Vector3.Zero : there.Normalized();
        // Run to the hiding place upright, then take its shape.
        orders.Stance = arrived || _stance == Stance.Crouch ? _stance : Stance.Stand;
        orders.Sprint = _sprint && !arrived;

        // The tell: the laser brightens just before a shot. React to it a moment later, as a person would.
        if (sight.FoeCharging && !_alerted)
        {
            _alerted = true; _willDodge = _random.Randf() < _level.Dodge; _reactIn = _level.React * _random.RandfRange(0.75f, 1.3f);
        }
        if (!sight.FoeCharging) _alerted = false;
        if (_alerted && _willDodge)
        {
            _reactIn -= dt;
            if (_reactIn <= 0 && sight.LaserMiss < 1.4f)
            {
                _willDodge = false;
                var away = sight.LaserAway.LengthSquared() > 0.01f ? sight.LaserAway : new Vector3(0, 0, _random.Randf() < 0.5f ? -1 : 1);
                // Never roll into a wall.
                if (Mathf.Abs(me.GlobalPosition.Z + away.Z * 2.5f) > Arena.HalfWidth - 0.6f) away = away with { Z = -away.Z };
                if (me.Stamina >= me.RollCost) { orders.Roll = true; orders.RollDirection = away; }
                else { _goal = me.GlobalPosition + away * 4; _goalClock = 0.9f; _sprint = true; _stance = Stance.Stand; }
            }
        }
        return orders;
    }
}
