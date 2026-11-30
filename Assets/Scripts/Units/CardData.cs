using UnityEngine;

public enum CardKind { Unit, Spell }

/// Спільна частина будь-якої карти. Від неї успадковуються UnitData і (пізніше) SpellData.
public abstract class CardData : ScriptableObject
{
    public abstract CardKind Kind { get; }

    [Header("Загальне")]
    public string displayName = "Нова карта";
    [Tooltip("Назва дзеркальної карти Крислатих, напр. Тіньовий Звір")]
    public string enemyDisplayName = "";
    [Min(0)] public int cost = 3;
    public Sprite portrait;
}
