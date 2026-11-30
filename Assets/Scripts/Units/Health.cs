using System;
using UnityEngine;

/// HP, шкода й лікування (розділ 6 плану).
/// Нічого не знає про юнітів чи споруди, тому однаково працює для обох.
public class Health : MonoBehaviour
{
    public float MaxHp { get; private set; }
    public float CurrentHp { get; private set; }
    public bool IsDead { get; private set; }
    public float Fraction { get { return MaxHp > 0f ? CurrentHp / MaxHp : 0f; } }

    public event Action<float, float> Changed;   // (поточне, максимум): для HP-барів і стадій руйнування
    public event Action<float> Damaged;          // скільки шкоди отримано: для чисел над ціллю
    public event Action<float> Healed;           // скільки реально відновлено
    public event Action Died;

    public void Init(float maxHp)
    {
        MaxHp = maxHp;
        CurrentHp = maxHp;
        IsDead = false;
        if (Changed != null) Changed(CurrentHp, MaxHp);
    }

    public void TakeDamage(float amount)
    {
        if (IsDead || amount <= 0f) return;      // мертвий вдруге не помирає

        CurrentHp = Mathf.Max(0f, CurrentHp - amount);
        if (CurrentHp <= 0f) IsDead = true;      // прапорець ставимо ДО подій

        if (Damaged != null) Damaged(amount);
        if (Changed != null) Changed(CurrentHp, MaxHp);
        if (IsDead && Died != null) Died();
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;      // лікування не воскрешає

        float before = CurrentHp;
        CurrentHp = Mathf.Min(MaxHp, CurrentHp + amount);
        float healed = CurrentHp - before;
        if (healed <= 0f) return;

        if (Healed != null) Healed(healed);
        if (Changed != null) Changed(CurrentHp, MaxHp);
    }
}
