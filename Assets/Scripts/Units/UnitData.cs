using UnityEngine;

/// Усі числа юніта живуть тут, а не в коді (розділ 14 плану).
/// Змінити параметр або додати нову карту = змінити чи продублювати ассет.
[CreateAssetMenu(menuName = "Arcane/Unit Data", fileName = "NewUnit")]
public class UnitData : CardData
{
    public override CardKind Kind { get { return CardKind.Unit; } }

    [Header("Характеристики")]
    public float maxHp = 650f;
    public float damage = 75f;
    public float attackInterval = 1f;
    public float attackRange = 1.3f;
    public float detectionRadius = 5f;
    public float moveSpeed = 2f;
    public float bodyRadius = 0.4f;
    public bool isFlying;

    [Header("Допустимі цілі")]
    public TargetMask canTarget = TargetMask.GroundUnit | TargetMask.Building;

    [Header("Атака")]
    [Tooltip("Через скільки секунд після початку атаки завдається шкода (час до ключового кадру анімації)")]
    public float hitDelay = 0.25f;
    [Tooltip("Якщо задано, юніт стріляє снарядом, якщо порожньо, б'є зблизька")]
    public Projectile projectilePrefab;
    public float projectileSpeed = 9f;

    [Header("Чарівна куля (малюється кодом, якщо немає Projectile Prefab)")]
    [Tooltip("Увімкни, щоб юніт стріляв кулею, намальованою кодом, а не бив миттєво")]
    public bool shootsBolt;
    public Color boltColor = new Color(0.55f, 0.85f, 1f);
    [Tooltip("Діаметр кулі у світових одиницях")]
    public float boltSize = 0.35f;
    [Tooltip("Висота вильоту й влучання над точкою юніта (щоб куля летіла від рук і в груди)")]
    public float boltHeight = 0.5f;

    [Header("Анімація кодом (дихання, політ, замах, удар, смерть)")]
    [Range(0f, 2f)]
    [Tooltip("Наскільки жваво рухається спрайт: 0 = нерухомий, 1 = звичайно, 2 = дуже жваво. Не діє, якщо в префаба є свій Animator")]
    public float animationStrength = 1f;

    [Header("Піксельні кадри (необов'язково, замість звичайного спрайта)")]
    [Tooltip("Папка в Assets/StreamingAssets з PNG-кадрами: idle_0.png, move_0.png, attack_0.png, hit_0.png, death_0.png (кадрів може бути скільки завгодно). Порожньо = звичайний спрайт з префаба")]
    public string framesFolder;
    [Tooltip("Скільки кадрів за секунду програється в циклах idle і move")]
    public float framesPerSecond = 6f;
    [Tooltip("Окрема швидкість кадрів для стану спокою (дихання), зазвичай повільніша. 0 = така сама, як Frames Per Second")]
    public float idleFramesPerSecond = 0f;
    [Tooltip("Розмір кадрів відносно звичайного спрайта: 1 = такий самий, 0.7 = менший")]
    public float framesScale = 1f;
    [Tooltip("Скільки пікселів кадру припадає на 1 одиницю світу. Більше число = менший персонаж. Постав однакове число кільком юнітам, щоб вони були однакового розміру. 0 = розмір беруть зі звичайного спрайта")]
    public float framesPixelsPerUnit = 0f;

    [Header("Візуал і звук")]
    public GameObject playerPrefab;
    public GameObject enemyPrefab;
    public AudioClip attackSfx;
}
