using System.Collections.Generic;
using UnityEngine;

/// Рівень складності ворога. Міняється лише швидкість реакції: чорнило й правила в усіх рівнів однакові.
public enum AIDifficulty { Easy, Normal, Hard }

/// Ворожий «гравець»: має своє чорнило, сам вибирає карту й дорогу та випускає юніта (розділ 8 плану).
/// Грає за тими самими правилами, що й гравець: платить чорнилом, юніти з'являються на початку дороги.
///
/// Логіка проста:
///   1. Випадково вибирає, яку карту зіграє наступною.
///   2. Чекає, поки мине пауза «подумати» і назбирається достатньо чорнила.
///   3. Випадково вибирає дорогу, випускає юніта і вибирає наступну карту.
///
/// Закляття (необов'язково, список Spells):
///   * раз на 14-24 секунди ворог дивиться, чи є куди кинути закляття;
///   * Кіфрі (шкода) летить у центр найбільшої групи твоїх юнітів, печатка (лікування) у групу його поранених;
///   * якщо ціль є, а чорнила ще мало, ворог на кілька секунд перестає випускати юнітів і збирає чорнило.
public class AIController : MonoBehaviour
{
    const float SpellScanInterval = 0.4f;    // як часто ворог шукає, куди кинути закляття
    const float MaxSavingTime = 14f;         // довше за це чорнило на закляття не збирає

    [Header("Зв'язки")]
    [SerializeField] UnitSpawner spawner;

    [Header("Колода ворога: UnitData Крислатих")]
    [SerializeField] UnitData[] deck;

    [Header("Чорнило ворога (як у гравця)")]
    [SerializeField] float startInk = 5f;
    [SerializeField] float maxInk = 10f;
    [Tooltip("Скільки чорнила за секунду. Більше число = складніша гра")]
    [SerializeField] float regenRate = 0.5f;

    [Header("Поведінка")]
    [Tooltip("Через скільки секунд після старту ворог зіграє першу карту")]
    [SerializeField] float firstPlayDelay = 6f;
    [Tooltip("Пауза між картами: випадкове число секунд від мінімуму до максимуму")]
    [SerializeField] float minThinkTime = 2f;
    [SerializeField] float maxThinkTime = 5f;
    [Tooltip("За скільки секунд до появи юніта ворога на його дорозі спалахує рожеве коло-попередження (0 = без попередження)")]
    [SerializeField] float warnTime = 0.9f;

    [Header("Складність")]
    [Tooltip("Easy: ворог думає повільніше й рідше кидає закляття. Normal: як налаштовано нижче. Hard: думає швидше й частіше кидає закляття. Чорнило й правила в усіх рівнів однакові.")]
    [SerializeField] AIDifficulty difficulty = AIDifficulty.Normal;

    [Header("Закляття ворога (необов'язково)")]
    [Tooltip("Які закляття вміє кидати ворог: перетягни сюди KifriData і HealSealData. Порожньо = закляттів немає")]
    [SerializeField] SpellData[] spells;
    [Tooltip("Через скільки секунд після старту ворог уперше може кинути закляття")]
    [SerializeField] float firstSpellDelay = 25f;
    [Tooltip("Пауза між закляттями: випадкове число секунд від мінімуму до максимуму")]
    [SerializeField] float minSpellGap = 14f;
    [SerializeField] float maxSpellGap = 24f;
    [Tooltip("Скільки цілей має бути в колі, щоб кидок вартував чорнила. 1 = кине навіть в одного юніта")]
    [SerializeField] int minTargets = 2;
    [Tooltip("Свого юніта вважаємо пораненим (вартим лікування), якщо в нього лишилось менше такої частки HP")]
    [SerializeField, Range(0.1f, 1f)] float healBelow = 0.65f;

    float ink;
    float wastedInk;                  // скільки чорнила ворога пропало, бо шкала була повна
    float timer;
    UnitData nextCard;
    UnitData pendingCard;             // юніт, що «готується»: гравець уже бачить попередження, а сам юніт ще не з'явився
    int pendingLane;
    float pendingTimer;
    GameManager game;                 // від нього беремо множник чорнила в кінці матчу

    float spellTimer;                 // скільки ще чекати до наступного закляття
    float spellScan;
    SpellData savingFor;              // закляття, на яке ворог зараз збирає чорнило (null = ні на яке)
    float savingTime;

    // Лише для читання: це бере панель MatchHud для налагодження.
    public int InkInt { get { return Mathf.FloorToInt(ink); } }
    public float WastedInk { get { return wastedInk; } }
    public UnitData NextCard { get { return nextCard; } }
    public int SpellsCast { get; private set; }

    public AIDifficulty Difficulty { get { return difficulty; } }

    // Множник усіх пауз ворога: Easy думає в 1.6 раза довше, Hard майже вдвічі швидше (0.6).
    float ThinkScale
    {
        get { return difficulty == AIDifficulty.Easy ? 1.6f : difficulty == AIDifficulty.Hard ? 0.6f : 1f; }
    }

    void Start()
    {
        game = FindAnyObjectByType<GameManager>();

        if (spawner == null || deck == null || deck.Length == 0)
        {
            Debug.LogError("AIController: заповни Spawner і Deck в Inspector");
            enabled = false;
            return;
        }

        ink = startInk;
        timer = firstPlayDelay * ThinkScale;
        spellTimer = firstSpellDelay * ThinkScale;
        nextCard = PickCard(null);
    }

    void Update()
    {
        // Чорнило відновлюється з часом (Time.deltaTime = 0 після кінця гри, тож ворог сам зупиняється).
        // В останню хвилину матчу чорнило відновлюється швидше, у ворога так само, як у гравця.
        float speed = game != null ? game.InkMultiplier : 1f;
        float total = ink + regenRate * speed * Time.deltaTime;
        if (total > maxInk)
        {
            wastedInk += total - maxInk;
            total = maxInk;
        }
        ink = total;
        timer -= Time.deltaTime;

        if (pendingCard != null)                                     // попередження горить: чекаємо, потім випускаємо юніта
        {
            pendingTimer -= Time.deltaTime;
            if (pendingTimer <= 0f) FinishPlay();
            return;
        }

        if (UpdateSpells()) return;                                  // збирає чорнило на закляття

        if (timer > 0f || nextCard == null) return;                 // ще думає
        if (Mathf.FloorToInt(ink) < nextCard.cost) return;           // збирає чорнило на цю карту

        PlayCard(nextCard);
    }

    // Ворог вибрав карту й дорогу: платить чорнилом одразу, а сам юніт з'являється через warnTime секунд.
    // За цей час LaneGuide малює на його дорозі рожеве коло-попередження, щоб гравець устиг відреагувати.
    void PlayCard(UnitData card)
    {
        pendingLane = Random.Range(0, spawner.LaneCount);            // 0 = верхня, 1 = нижня
        ink -= card.cost;
        pendingCard = card;
        pendingTimer = Mathf.Max(0f, warnTime);

        if (pendingTimer > 0f) LaneGuide.Telegraph(pendingLane, pendingTimer);
        else FinishPlay();
    }

    void FinishPlay()
    {
        UnitData card = pendingCard;
        pendingCard = null;
        spawner.SpawnAtLaneStart(card, Team.Enemy, pendingLane);

        nextCard = PickCard(card);
        timer = Random.Range(minThinkTime, maxThinkTime) * ThinkScale;
    }

    // Випадкова карта з колоди; одну й ту саму двічі поспіль не беремо (якщо в колоді є інші).
    UnitData PickCard(UnitData previous)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            UnitData card = deck[Random.Range(0, deck.Length)];
            if (card != null && (card != previous || deck.Length == 1)) return card;
        }
        return deck[0];
    }

    // ---------- Закляття ----------

    // Повертає true, якщо ворог зараз збирає чорнило на закляття (тоді юнітів він на цей час не випускає).
    bool UpdateSpells()
    {
        if (spells == null || spells.Length == 0) return false;

        float dt = Time.deltaTime;
        spellTimer -= dt;
        if (spellTimer > 0f) return false;                          // ще рано

        if (savingFor != null)
        {
            savingTime += dt;
            if (savingTime > MaxSavingTime)                         // надто довго чекав: відкладаємо на потім
            {
                savingFor = null;
                ScheduleNextSpell();
                return false;
            }
        }

        spellScan -= dt;
        if (spellScan > 0f) return savingFor != null;               // ціль шукаємо не щокадру
        spellScan = SpellScanInterval;

        SpellData waitFor = null;
        int start = Random.Range(0, spells.Length);                  // з якого закляття почати, щоб не кидати одне й те саме
        for (int k = 0; k < spells.Length; k++)
        {
            SpellData spell = spells[(start + k) % spells.Length];
            Vector2 point = Vector2.zero;
            if (spell == null || !FindSpellTarget(spell, out point)) continue;

            if (Mathf.FloorToInt(ink) >= spell.cost)
            {
                ink -= spell.cost;
                SoundFx.Play(SoundId.Spell, 0.8f);
                SpellInstance.Cast(spell, Team.Enemy, point);
                SpellsCast++;
                savingFor = null;
                ScheduleNextSpell();
                return false;
            }

            if (waitFor == null) waitFor = spell;                    // ціль є, але чорнила ще замало
        }

        savingFor = waitFor;
        if (waitFor == null) savingTime = 0f;
        return savingFor != null;
    }

    void ScheduleNextSpell()
    {
        spellTimer = Random.Range(minSpellGap, maxSpellGap) * ThinkScale;
        savingTime = 0f;
        spellScan = 0f;
    }

    // Шукає, куди кинути закляття: центр групи, де цілей найбільше.
    //   Шкода:     цілі = юніти гравця.
    //   Лікування: цілі = його власні юніти, які вже поранені.
    // true, якщо в колі набралось хоча б minTargets цілей.
    bool FindSpellTarget(SpellData spell, out Vector2 point)
    {
        point = Vector2.zero;
        bool heal = spell.effect == SpellEffect.Heal;
        Team side = heal ? Team.Enemy : Team.Player;

        IReadOnlyList<ITargetable> all = UnitRegistry.All;
        int bestCount = 0;

        for (int i = 0; i < all.Count; i++)
        {
            Unit center = all[i] as Unit;
            if (!IsSpellTarget(center, side, heal)) continue;

            int count = 0;
            for (int j = 0; j < all.Count; j++)
            {
                Unit other = all[j] as Unit;
                if (IsSpellTarget(other, side, heal) &&
                    UnitRegistry.EdgeDistance(center.Position, other) <= spell.radius) count++;
            }

            if (count > bestCount)
            {
                bestCount = count;
                point = center.Position;
            }
        }

        return bestCount >= Mathf.Max(1, minTargets);
    }

    bool IsSpellTarget(Unit unit, Team side, bool heal)
    {
        if (unit == null || unit.IsDead || unit.Team != side) return false;
        return !heal || unit.Health.Fraction < healBelow;
    }
}
