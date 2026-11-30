using System;
using UnityEngine;

/// Види цілей (розділ 6 плану). [Flags] дозволяє складати маску: GroundUnit | Building.
[Flags]
public enum TargetMask
{
    None = 0,
    GroundUnit = 1,
    AirUnit = 2,
    Building = 4
}

public enum Team
{
    Player = 0,   // ліва сторона, Ательє
    Enemy = 1     // права сторона, лігво Крислатих
}

public static class TeamExtensions
{
    public static Team Opponent(this Team team)
    {
        return team == Team.Player ? Team.Enemy : Team.Player;
    }

    /// Напрям руху по осі X: гравець іде праворуч, ворог ліворуч.
    public static float Direction(this Team team)
    {
        return team == Team.Player ? 1f : -1f;
    }
}

/// Усе, що можна атакувати: юніти й споруди.
public interface ITargetable
{
    TargetMask Kind { get; }
    Team Team { get; }
    Vector2 Position { get; }
    float Radius { get; }      // «розмір» цілі: відстань рахується до краю, а не до центру
    float CurrentHp { get; }
    bool IsDead { get; }
    void TakeDamage(float amount);
}
