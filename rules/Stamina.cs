using System;

namespace Standoff.Rules;

/// <summary>
/// How much running and rolling a fighter has left, as a share of a full bar. A bigger pool makes everything cost a
/// smaller share of it, and training brings it back faster.
/// </summary>
public sealed class Stamina
{
    /// <summary>What a second of sprinting and one roll cost, and what a second without either gives back, for someone untrained.</summary>
    public const float SprintDrain = 0.22f, RollCost = 0.3f, Rest = 0.16f;
    /// <summary>Someone who runs down to the first of these is out of breath, and cannot sprint again until they are back to the second.</summary>
    public const float Spent = 0.05f, Ready = 0.25f;

    private readonly float _pool, _recovery;
    private bool _winded;

    public Stamina(float pool = 1, float recovery = 1) { _pool = pool; _recovery = recovery; }

    /// <summary>What is left, from 0 to 1.</summary>
    public float Left { get; private set; } = 1;
    /// <summary>The share of the bar one roll takes.</summary>
    public float RollShare => RollCost / _pool;

    public void Fill() { Left = 1; _winded = false; }

    /// <summary>Pays for a roll. False, and nothing spent, if there is not enough.</summary>
    public bool Roll()
    {
        if (Left < RollShare) return false;
        Left = MathF.Max(0, Left - RollShare);
        return true;
    }

    /// <summary>
    /// Passes some time on foot. Returns whether it was spent sprinting, which is what was asked for unless the fighter is
    /// out of breath. Without the wait for breath, someone holding sprint down on an empty bar would change between a run
    /// and a walk every tick.
    /// </summary>
    public bool Pass(float seconds, bool sprint)
    {
        if (Left <= Spent) _winded = true; else if (Left >= Ready) _winded = false;
        var running = sprint && !_winded;
        Left = Math.Clamp(Left + seconds * (running ? -SprintDrain : Rest * _recovery) / _pool, 0, 1);
        return running;
    }
}
