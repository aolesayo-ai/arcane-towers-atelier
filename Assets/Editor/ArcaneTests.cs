using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// Прості автоматичні перевірки ядра гри. Запуск: меню Arcane → Run Tests (працює, коли гра НЕ запущена).
///
/// Що перевіряється:
///   Health          : шкода, смерть (один раз), лікування (не вище максимуму, мертвого не воскрешає), події.
///   UnitRegistry    : FindNearest (найближча ворожа ціль, радіус, маска цілей, мертві, нічия за HP, фільтр доріг).
///   EnergySystem    : витрата чорнила (TrySpendInk) і ціле значення для екрана.
///   GameManager     : InkMultiplierAt, тобто коли чорнило відновлюється вдвічі швидше.
///   Team            : Opponent і Direction.
///
/// Чому свій маленький «ранер», а не NUnit/Test Runner: увесь код гри лежить в одній збірці (Assembly-CSharp)
/// без .asmdef, а Test Runner бачить лише збірки з asmdef. Щоб перейти на NUnit, достатньо додати asmdef
/// у Assets/Scripts і папку Tests; самі перевірки (Check/Near) переносяться майже без змін.
///
/// Кожен тест працює з власними об'єктами: HideAndDontSave, тож сцена не «брудниться», і все знищується в кінці.
public static class ArcaneTests
{
    // Проста ціль без Unity: для перевірок реєстру цього досить (ITargetable — звичайний інтерфейс).
    sealed class Fake : ITargetable
    {
        public string Name;
        public TargetMask Kind { get; set; }
        public Team Team { get; set; }
        public Vector2 Position { get; set; }
        public float Radius { get; set; }
        public float CurrentHp { get; set; }
        public bool IsDead { get; set; }
        public void TakeDamage(float amount) { CurrentHp -= amount; }
    }

    static int passed;
    static int failed;
    static string current;
    static readonly List<string> failures = new List<string>();
    static readonly List<GameObject> created = new List<GameObject>();

    // ---------- Запуск ----------

    [MenuItem("Arcane/Run Tests")]
    static void RunFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Arcane tests", "Зупини гру (Play) і запусти тести ще раз: вони очищають список юнітів.", "OK");
            return;
        }

        int bad = RunAll();
        string message = bad == 0
            ? "Усі перевірки пройдено: " + passed + "."
            : "Не пройдено: " + bad + " із " + (passed + bad) + ". Подробиці в Console.";
        EditorUtility.DisplayDialog("Arcane tests", message, "OK");
    }

    /// Запускає всі перевірки. Повертає, скільки з них не пройдено (0 = усе гаразд). Можна викликати з командного рядка:
    /// Unity -batchmode -quit -executeMethod ArcaneTests.RunAll
    public static int RunAll()
    {
        passed = 0;
        failed = 0;
        failures.Clear();
        UnitRegistry.Clear();

        try
        {
            HealthTests();
            RegistryTests();
            EnergyTests();
            MatchTests();
        }
        finally
        {
            UnitRegistry.Clear();
            for (int i = 0; i < created.Count; i++)
            {
                if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        for (int i = 0; i < failures.Count; i++) Debug.LogError("[Arcane tests] FAIL  " + failures[i]);
        string summary = "[Arcane tests] пройдено " + passed + ", не пройдено " + failed;
        if (failed == 0) Debug.Log(summary);
        else Debug.LogError(summary);
        return failed;
    }

    // ---------- Дрібні помічники ----------

    static void Test(string name, Action body)
    {
        current = name;
        try
        {
            body();
        }
        catch (Exception e)
        {
            failed++;
            failures.Add(name + ": виняток " + e.GetType().Name + ": " + e.Message);
        }
    }

    static void Check(bool ok, string what)
    {
        if (ok) { passed++; return; }
        failed++;
        failures.Add(current + ": " + what);
    }

    static void Near(float actual, float expected, string what)
    {
        Check(Mathf.Abs(actual - expected) < 0.0001f, what + " (очікувалось " + expected + ", отримано " + actual + ")");
    }

    static T Make<T>() where T : Component
    {
        GameObject go = new GameObject("ArcaneTest_" + typeof(T).Name);
        go.hideFlags = HideFlags.HideAndDontSave;
        created.Add(go);
        return go.AddComponent<T>();
    }

    static Fake Target(string name, Team team, float x, TargetMask kind, float radius, float hp)
    {
        Fake f = new Fake();
        f.Name = name;
        f.Team = team;
        f.Position = new Vector2(x, 0f);
        f.Kind = kind;
        f.Radius = radius;
        f.CurrentHp = hp;
        return f;
    }

    // Ворог гравця на відстані x від початку координат (звичайний наземний юніт радіусом 0.5, 100 HP).
    static Fake Enemy(string name, float x)
    {
        return Target(name, Team.Enemy, x, TargetMask.GroundUnit, 0.5f, 100f);
    }

    // ---------- Health ----------

    static void HealthTests()
    {
        Test("Health: старт", () =>
        {
            Health h = Make<Health>();
            h.Init(100f);
            Near(h.MaxHp, 100f, "MaxHp");
            Near(h.CurrentHp, 100f, "CurrentHp");
            Near(h.Fraction, 1f, "Fraction");
            Check(!h.IsDead, "новий об'єкт живий");
        });

        Test("Health: шкода й події", () =>
        {
            Health h = Make<Health>();
            h.Init(100f);
            List<float> hits = new List<float>();
            float seenCurrent = -1f;
            float seenMax = -1f;
            h.Damaged += d => hits.Add(d);
            h.Changed += (c, m) => { seenCurrent = c; seenMax = m; };

            h.TakeDamage(30f);

            Near(h.CurrentHp, 70f, "HP після 30 шкоди");
            Near(h.Fraction, 0.7f, "Fraction");
            Check(!h.IsDead, "ще живий");
            Check(hits.Count == 1 && Mathf.Approximately(hits[0], 30f), "подія Damaged(30) рівно один раз");
            Near(seenCurrent, 70f, "Changed: поточне HP");
            Near(seenMax, 100f, "Changed: максимум");
        });

        Test("Health: нульова й від'ємна шкода ігнорується", () =>
        {
            Health h = Make<Health>();
            h.Init(100f);
            int events = 0;
            h.Damaged += d => events++;
            h.TakeDamage(0f);
            h.TakeDamage(-25f);
            Near(h.CurrentHp, 100f, "HP не змінилось");
            Check(events == 0, "подій немає");
        });

        Test("Health: смерть настає один раз", () =>
        {
            Health h = Make<Health>();
            h.Init(50f);
            int died = 0;
            bool deadInsideEvent = false;
            h.Died += () => { died++; deadInsideEvent = h.IsDead; };

            h.TakeDamage(500f);

            Near(h.CurrentHp, 0f, "HP не нижче нуля");
            Check(h.IsDead, "IsDead = true");
            Check(died == 1, "Died спрацював один раз");
            Check(deadInsideEvent, "у момент Died прапорець IsDead уже стоїть");

            int damaged = 0;
            h.Damaged += d => damaged++;
            h.TakeDamage(10f);
            Check(died == 1, "мертвий вдруге не помирає");
            Check(damaged == 0, "по мертвому шкоди немає");
        });

        Test("Health: рівно смертельний удар", () =>
        {
            Health h = Make<Health>();
            h.Init(50f);
            h.TakeDamage(50f);
            Check(h.IsDead, "50 шкоди при 50 HP вбиває");
            Near(h.CurrentHp, 0f, "HP = 0");
        });

        Test("Health: лікування", () =>
        {
            Health h = Make<Health>();
            h.Init(100f);
            h.TakeDamage(30f);

            List<float> healed = new List<float>();
            h.Healed += x => healed.Add(x);

            h.Heal(20f);
            Near(h.CurrentHp, 90f, "70 + 20");
            Check(healed.Count == 1 && Mathf.Approximately(healed[0], 20f), "Healed(20)");

            h.Heal(50f);
            Near(h.CurrentHp, 100f, "не вище максимуму");
            Check(healed.Count == 2 && Mathf.Approximately(healed[1], 10f), "Healed повідомляє, скільки реально відновлено (10)");

            h.Heal(5f);
            Check(healed.Count == 2, "при повному HP подій немає");

            h.TakeDamage(10f);
            h.Heal(-5f);
            Near(h.CurrentHp, 90f, "від'ємне лікування ігнорується");
        });

        Test("Health: мертвого лікування не воскрешає", () =>
        {
            Health h = Make<Health>();
            h.Init(40f);
            h.TakeDamage(40f);
            h.Heal(30f);
            Check(h.IsDead, "лишається мертвим");
            Near(h.CurrentHp, 0f, "HP = 0");
        });

        Test("Health: Init після смерті оживляє (повторне використання)", () =>
        {
            Health h = Make<Health>();
            h.Init(40f);
            h.TakeDamage(40f);
            h.Init(60f);
            Check(!h.IsDead, "знову живий");
            Near(h.CurrentHp, 60f, "HP = новий максимум");
            Near(h.MaxHp, 60f, "MaxHp оновився");
        });
    }

    // ---------- UnitRegistry ----------

    static void RegistryTests()
    {
        const TargetMask Ground = TargetMask.GroundUnit;
        const TargetMask GroundAndBuilding = TargetMask.GroundUnit | TargetMask.Building;

        Test("UnitRegistry: обирає найближчого ворога", () =>
        {
            UnitRegistry.Clear();
            Fake far = Enemy("far", 3f);
            Fake near = Enemy("near", 1f);
            UnitRegistry.Register(far);
            UnitRegistry.Register(near);

            ITargetable found = UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 10f);
            Check(found == near, "найближчий (x = 1), а не перший у списку");
        });

        Test("UnitRegistry: своїх не чіпає", () =>
        {
            UnitRegistry.Clear();
            Fake ally = Target("ally", Team.Player, 0.5f, Ground, 0.5f, 100f);
            Fake enemy = Enemy("enemy", 4f);
            UnitRegistry.Register(ally);
            UnitRegistry.Register(enemy);

            ITargetable found = UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 10f);
            Check(found == enemy, "союзник ближче, але ціль лише ворог");

            UnitRegistry.Unregister(enemy);
            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 10f) == null, "самі свої: цілі немає");
        });

        Test("UnitRegistry: радіус рахується до краю цілі", () =>
        {
            UnitRegistry.Clear();
            UnitRegistry.Register(Target("big", Team.Enemy, 2.4f, Ground, 0.5f, 100f));

            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 2f) != null, "центр на 2.4, край на 1.9: у радіусі 2");
            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 1.5f) == null, "у радіусі 1.5 краю ще не видно");
        });

        Test("UnitRegistry: маска цілей (як у Агати, що б'є лише споруди)", () =>
        {
            UnitRegistry.Clear();
            Fake unit = Enemy("unit", 1f);
            Fake tower = Target("tower", Team.Enemy, 5f, TargetMask.Building, 1f, 500f);
            UnitRegistry.Register(unit);
            UnitRegistry.Register(tower);

            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, TargetMask.Building, 20f) == tower,
                  "маска Building: юніт ближче, але береться вежа");
            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, GroundAndBuilding, 20f) == unit,
                  "маска Ground|Building: ближчий юніт");
            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, TargetMask.AirUnit, 20f) == null,
                  "маска AirUnit: повітряних цілей немає");
            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, TargetMask.None, 20f) == null,
                  "порожня маска: цілей немає");
        });

        Test("UnitRegistry: мертвих пропускає", () =>
        {
            UnitRegistry.Clear();
            Fake dead = Enemy("dead", 1f);
            dead.IsDead = true;
            Fake alive = Enemy("alive", 4f);
            UnitRegistry.Register(dead);
            UnitRegistry.Register(alive);

            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 10f) == alive, "мертвий ближче, але його не беремо");
        });

        Test("UnitRegistry: при однаковій відстані береться той, у кого менше HP", () =>
        {
            UnitRegistry.Clear();
            Fake healthy = Target("healthy", Team.Enemy, 2f, Ground, 0.5f, 100f);
            Fake weak = Target("weak", Team.Enemy, 2f, Ground, 0.5f, 40f);
            UnitRegistry.Register(healthy);
            UnitRegistry.Register(weak);

            Check(UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 10f) == weak, "слабший першим");
        });

        Test("UnitRegistry: додатковий фільтр (правило доріг)", () =>
        {
            UnitRegistry.Clear();
            Fake blocked = Enemy("otherLane", 1f);
            Fake allowed = Enemy("sameLane", 3f);
            UnitRegistry.Register(blocked);
            UnitRegistry.Register(allowed);

            ITargetable found = UnitRegistry.FindNearest(Vector2.zero, Team.Player, Ground, 10f, t => t != blocked);
            Check(found == allowed, "відфільтрований ближчий пропускається");
        });

        Test("UnitRegistry: Register без дублів, Unregister прибирає", () =>
        {
            UnitRegistry.Clear();
            Fake f = Enemy("f", 1f);
            UnitRegistry.Register(f);
            UnitRegistry.Register(f);
            Check(UnitRegistry.All.Count == 1, "двічі зареєстрований = один запис");

            UnitRegistry.Unregister(f);
            Check(UnitRegistry.All.Count == 0, "після Unregister порожньо");

            UnitRegistry.Register(f);
            UnitRegistry.Clear();
            Check(UnitRegistry.All.Count == 0, "Clear очищає все");
        });

        Test("UnitRegistry: EdgeDistance", () =>
        {
            Fake f = Target("f", Team.Enemy, 3f, Ground, 0.5f, 100f);
            Near(UnitRegistry.EdgeDistance(Vector2.zero, f), 2.5f, "3 мінус радіус 0.5");
            Near(UnitRegistry.EdgeDistance(new Vector2(3f, 0f), f), 0f, "усередині цілі відстань не від'ємна");
        });

        UnitRegistry.Clear();
    }

    // ---------- EnergySystem (чорнило) ----------

    static void EnergyTests()
    {
        Test("EnergySystem: витрата чорнила", () =>
        {
            EnergySystem e = Make<EnergySystem>();
            e.currentInk = 5f;

            Check(e.TrySpendInk(3), "5 чорнила: карта за 3 доступна");
            Near(e.currentInk, 2f, "лишилось 2");

            Check(!e.TrySpendInk(3), "2 чорнила: карта за 3 недоступна");
            Near(e.currentInk, 2f, "після відмови чорнило не змінилось");
        });

        Test("EnergySystem: ціла частина чорнила", () =>
        {
            EnergySystem e = Make<EnergySystem>();
            e.currentInk = 2.9f;
            Check(e.GetCurrentInkInt() == 2, "2.9 показується як 2");
            Check(!e.TrySpendInk(3), "2.9 ще не дорівнює 3");

            e.currentInk = 3f;
            Check(e.TrySpendInk(3), "рівно 3: можна");
            Near(e.currentInk, 0f, "витрачено все");
        });
    }

    // ---------- Матч: подвійне чорнило, команди ----------

    static void MatchTests()
    {
        Test("GameManager: подвійне чорнило в останню хвилину", () =>
        {
            Near(GameManager.InkMultiplierAt(0f, 180f, 60f, 2f), 1f, "початок матчу");
            Near(GameManager.InkMultiplierAt(119.9f, 180f, 60f, 2f), 1f, "за мить до останньої хвилини");
            Near(GameManager.InkMultiplierAt(120f, 180f, 60f, 2f), 2f, "рівно на межі");
            Near(GameManager.InkMultiplierAt(179f, 180f, 60f, 2f), 2f, "наприкінці матчу");
        });

        Test("GameManager: подвійне чорнило вимкнене в особливих випадках", () =>
        {
            Near(GameManager.InkMultiplierAt(170f, 0f, 60f, 2f), 1f, "матч без ліміту часу");
            Near(GameManager.InkMultiplierAt(170f, 180f, 0f, 2f), 1f, "остання хвилина = 0 секунд");
            Near(GameManager.InkMultiplierAt(170f, 180f, 60f, 1f), 1f, "множник 1 нічого не міняє");
        });

        Test("Team: суперник і напрям", () =>
        {
            Check(Team.Player.Opponent() == Team.Enemy, "суперник гравця: ворог");
            Check(Team.Enemy.Opponent() == Team.Player, "суперник ворога: гравець");
            Near(Team.Player.Direction(), 1f, "гравець іде праворуч");
            Near(Team.Enemy.Direction(), -1f, "ворог іде ліворуч");
        });
    }
}
