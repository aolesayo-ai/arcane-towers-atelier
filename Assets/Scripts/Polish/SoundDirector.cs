using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// «Звукорежисер» бою. Сам стежить за всіма юнітами й вежами та вмикає звуки: поява юніта, удар, смерть, падіння веж.
/// Нічого в сцені створювати не треба: запускається сам, коли завантажується сцена MainArena (як ArenaSkin).
///
/// Як він дізнається про нових юнітів, не чіпаючи їхніх скриптів: кожні 0.1 с заглядає в UnitRegistry (там усі живі
/// цілі). Нового бійця він бачить уперше, грає звук появи й підписується на події його Health (Damaged, Died, Healed).
/// Закляття й постріли грають свої звуки самі (один рядок SoundFx.Play у CardSystem, AIController і Projectile).
public class SoundDirector : MonoBehaviour
{
    const string SceneName = "MainArena";
    const float ScanInterval = 0.1f;

    static bool hooked;

    readonly HashSet<ITargetable> seen = new HashSet<ITargetable>();
    float scanClock;
    GameManager manager;          // від нього знаємо, коли почалась остання хвилина (подвійне чорнило)
    bool tense;                   // напружена музика вже ввімкнена

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        hooked = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!hooked)
        {
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;        // «Ще раз» перезавантажує сцену
        }
        Create(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Create(scene);
    }

    static void Create(Scene scene)
    {
        if (scene.name != SceneName) return;
        if (FindAnyObjectByType<SoundDirector>() != null) return;
        new GameObject("SoundDirector").AddComponent<SoundDirector>();
    }

    void Start()
    {
        // Бойова музика за замовчуванням. Якщо буде стартовий екран, GameScreens одразу змінить її на музику меню.
        SoundFx.PlayMusic("music_battle");
    }

    void Update()
    {
        UpdateMusicTension();

        scanClock -= Time.unscaledDeltaTime;
        if (scanClock > 0f) return;
        scanClock = ScanInterval;

        IReadOnlyList<ITargetable> all = UnitRegistry.All;
        for (int i = 0; i < all.Count; i++)
        {
            ITargetable target = all[i];
            if (target == null || seen.Contains(target)) continue;
            Watch(target);
        }
    }

    // В останню хвилину (коли чорнило відновлюється вдвічі швидше) плавно переходимо на прискорену версію бойової музики.
    void UpdateMusicTension()
    {
        if (manager == null)
        {
            manager = FindAnyObjectByType<GameManager>();
            if (manager == null) return;
        }

        if (manager.Elapsed < 1f) tense = false;             // новий матч: знову звичайна музика
        if (tense || !manager.DoubleInk) return;

        tense = true;
        SoundFx.PlayMusic("music_battle_fast");
    }

    // Новий боєць або вежа: підписуємось на її події й граємо звук появи (лише для юнітів).
    void Watch(ITargetable target)
    {
        seen.Add(target);

        Component component = target as Component;
        if (component == null) return;
        Health health = component.GetComponent<Health>();
        if (health == null) return;

        Tower tower = component as Tower;
        if (tower != null)
        {
            bool main = tower.IsMainBuilding;
            health.Damaged += amount => SoundFx.PlayVaried(SoundId.TowerHit, main ? 1f : 0.85f, 0.1f);
            health.Died += () => SoundFx.Play(main ? SoundId.TowerCollapse : SoundId.TowerBreak);
            return;
        }

        bool mine = target.Team == Team.Player;
        SoundFx.PlayVaried(mine ? SoundId.Spawn : SoundId.SpawnEnemy, 0.9f, 0.06f);
        health.Damaged += amount => SoundFx.PlayVaried(SoundId.Hit, 0.8f, 0.15f);
        health.Healed += amount => SoundFx.Play(SoundId.Heal, 0.6f);
        health.Died += () => SoundFx.PlayVaried(SoundId.Death, 0.9f, 0.1f);
    }
}
