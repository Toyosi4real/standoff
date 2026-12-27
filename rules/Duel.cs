using System;

namespace Standoff.Rules;

public enum Side { Left, Right }

public enum Phase { Idle, Intro, Turn, Swap, RoundOver, MatchOver }

/// <summary>
/// The rules of the duel, with nothing of the engine in them so they can be tested on their own.
/// One side shoots, at most three bullets and for at most a few seconds, while the other dodges.
/// A hit wins the round. Three misses, or the clock, hand the gun over.
/// </summary>
public sealed class Duel
{
    public const int Magazine = 3;
    public const float TurnSeconds = 12, IntroSeconds = 3.2f, SwapSeconds = 1.7f, RoundOverSeconds = 4.2f;

    public int RoundsToWin { get; }
    public Phase Phase { get; private set; } = Phase.Idle;
    public Side Shooter { get; private set; }
    public int Bullets { get; private set; }
    public int InFlight { get; private set; }
    public float Clock { get; private set; }
    public int Round { get; private set; }
    public int Turn { get; private set; }
    public Side? RoundWinner { get; private set; }
    public Side? MatchWinner { get; private set; }
    private readonly int[] _score = new int[2];
    private Side _opener;

    /// <summary>Raised whenever the phase changes.</summary>
    public event Action<Phase>? Changed;

    public Duel(int roundsToWin = 3)
    {
        if (roundsToWin < 1) throw new ArgumentOutOfRangeException(nameof(roundsToWin));
        RoundsToWin = roundsToWin;
    }

    public int Score(Side side) => _score[(int)side];
    public static Side Other(Side side) => side == Side.Left ? Side.Right : Side.Left;
    /// <summary>The trigger can be pulled: it is the shooter's turn, a bullet is left and the clock has not run out.</summary>
    public bool CanFire => Phase == Phase.Turn && Bullets > 0 && Clock > 0;

    public void StartMatch(Side opener)
    {
        _score[0] = _score[1] = 0; Round = 0; MatchWinner = null; _opener = opener;
        StartRound();
    }

    private void StartRound()
    {
        Round++; Turn = 0; RoundWinner = null; InFlight = 0;
        // The opening shot alternates, so neither side keeps the advantage of going first.
        Shooter = Round % 2 == 1 ? _opener : Other(_opener);
        Bullets = Magazine;
        Enter(Phase.Intro, IntroSeconds);
    }

    /// <summary>The shooter pulled the trigger. False if that is not allowed right now.</summary>
    public bool Fire()
    {
        if (!CanFire) return false;
        Bullets--; InFlight++;
        return true;
    }

    /// <summary>A bullet has landed somewhere. <paramref name="hit"/> is true if it struck the other fighter.</summary>
    public void Landed(bool hit)
    {
        if (InFlight == 0) return;
        InFlight--;
        if (Phase != Phase.Turn) return;
        if (hit)
        {
            RoundWinner = Shooter;
            _score[(int)Shooter]++;
            Enter(Phase.RoundOver, RoundOverSeconds);
        }
        else if (Bullets == 0 && InFlight == 0) Enter(Phase.Swap, SwapSeconds);
    }

    public void Tick(float seconds)
    {
        if (Phase is Phase.Idle or Phase.MatchOver) return;
        Clock -= seconds;
        if (Clock > 0) return;
        switch (Phase)
        {
            case Phase.Intro:
                Turn = 1; Enter(Phase.Turn, TurnSeconds); break;
            case Phase.Turn:
                // Out of time. A bullet still in the air is allowed to finish first.
                if (InFlight == 0) Enter(Phase.Swap, SwapSeconds); else Clock = 0;
                break;
            case Phase.Swap:
                Shooter = Other(Shooter); Bullets = Magazine; Turn++; Enter(Phase.Turn, TurnSeconds); break;
            case Phase.RoundOver:
                if (_score[(int)RoundWinner!.Value] >= RoundsToWin) { MatchWinner = RoundWinner; Enter(Phase.MatchOver, 0); }
                else StartRound();
                break;
        }
    }

    public void Stop() => Enter(Phase.Idle, 0);

    private void Enter(Phase phase, float seconds)
    {
        Phase = phase; Clock = seconds;
        Changed?.Invoke(phase);
    }
}
