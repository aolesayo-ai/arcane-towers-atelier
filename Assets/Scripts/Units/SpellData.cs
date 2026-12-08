using UnityEngine;

public enum SpellEffect
{
    Damage,   // завдає шкоду ворогам у колі (Втручання Кіфрі)
    Heal      // лікує своїх юнітів у колі (Лікувальна печатка)
}

/// Паспорт закляття. Усі числа живуть тут, а не в коді (як і в UnitData):
/// змінити радіус чи шкоду = змінити ассет в Inspector.
/// Створення: Project → ПКМ → Create → Arcane → Spell Data.
[CreateAssetMenu(menuName = "Arcane/Spell Data", fileName = "NewSpell")]
public class SpellData : CardData
{
    public override CardKind Kind { get { return CardKind.Spell; } }

    [Header("Дія")]
    public SpellEffect effect = SpellEffect.Damage;
    [Tooltip("Радіус кола дії в одиницях світу (арена завширшки ~32)")]
    public float radius = 2.5f;
    [Tooltip("Damage: шкода кожному ворогу. Heal: скільки HP відновить кожному своєму юніту за весь час")]
    public float amount = 300f;

    [Header("Лише для Damage")]
    [Range(0f, 1f)]
    [Tooltip("Яка частка шкоди йде по спорудах (0.4 = 40%)")]
    public float buildingMultiplier = 0.4f;
    [Tooltip("Через скільки секунд після кидка вихор завдає шкоду")]
    public float hitDelay = 0.6f;
    [Range(0.1f, 1f)]
    [Tooltip("Сповільнення ворожих військ після удару: 0.7 = швидкість 70% (на 30% повільніше). 1 = без сповільнення")]
    public float slowMultiplier = 0.7f;
    [Tooltip("Скільки секунд триває сповільнення")]
    public float slowDuration = 2f;

    [Header("Лише для Heal")]
    [Tooltip("За скільки секунд розтягнути лікування")]
    public float healDuration = 3f;

    [Header("Колір ефекту")]
    public Color mainColor = new Color(0.30f, 0.65f, 1f);
    public Color accentColor = new Color(0.87f, 0.95f, 1f);
}
