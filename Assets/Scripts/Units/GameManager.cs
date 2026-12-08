using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

/// Чим закінчився матч (розділ 6 плану). Це читають екрани результату (GameScreens).
public enum MatchOutcome { Victory, Defeat, Draw }

/// Керує перебігом гри: стежить за Головними спорудами й часом матчу, оголошує перемогу,
/// поразку чи нічию і перезапускає сцену (розділ 6 плану).
public class GameManager : MonoBehaviour
{
    [Header("Екран результату (скрипт сам вимкне його на старті)")]
    [Tooltip("Старий простий екран. Якщо працюють нові екрани (GameScreens), він лишається схованим.")]
    [SerializeField] GameObject resultPanel;
    [SerializeField] TMP_Text resultText;

    [Header("Написи")]
    [SerializeField] string victoryMessage = "Перемога!";
    [SerializeField] string defeatMessage = "Поразка";
    [SerializeField] string drawMessage = "Нічия";

    [Header("Обвал Головної споруди")]
    [Tooltip("Скільки секунд (справжнього часу) гра ще триває після знищення Головної споруди, перш ніж з'явиться екран результату. За цей час споруда встигає красиво зруйнуватися. 0 = показати результат одразу.")]
    [SerializeField] float endScreenDelay = 2f;

    [Header("Таймер матчу")]
    [Tooltip("Тривалість матчу в секундах (300 = 5 хвилин). Таймер іде від цього числа до нуля. Коли час вийшов, перемагає той, у кого більше сумарного HP веж, а при рівності буде нічия. 0 = без ліміту: таймер рахує вгору.")]
    [SerializeField] float matchSeconds = 300f;

    [Header("Подвійне чорнило в кінці матчу")]
    [Tooltip("За скільки секунд до кінця матчу чорнило починає відновлюватися швидше (як у Clash Royale). 0 = вимкнути")]
    [SerializeField] float overtimeSeconds = 60f;
    [Tooltip("У скільки разів швидше відновлюється чорнило в цей час (і в гравця, і в ворога)")]
    [SerializeField] float overtimeInkMultiplier = 2f;

    public bool IsGameOver { get; private set; }
    public float Elapsed { get; private set; }                       // скільки секунд триває матч
    public float TimeLimit { get { return matchSeconds; } }

    /// У скільки разів зараз прискорене чорнило (1 = звичайна швидкість). Це множать на швидкість відновлення
    /// EnergySystem (гравець) і AIController (ворог), тож правила для обох однакові.
    public float InkMultiplier { get { return InkMultiplierAt(Elapsed, matchSeconds, overtimeSeconds, overtimeInkMultiplier); } }

    /// Чи йде зараз «подвійне чорнило»: це показує MatchHud (позначка ×2).
    public bool DoubleInk { get { return !IsGameOver && InkMultiplier > 1.001f; } }

    /// Головну споруду вже знесено, триває обвал перед екраном результату (в цей час паузу вмикати не можна).
    public bool IsEnding { get { return ending; } }

    /// Чиста формула множника (без стану гри), тому її легко перевірити тестом.
    /// У останні overtimeSeconds секунд матчу повертає multiplier, інакше 1. Без ліміту часу множника немає.
    public static float InkMultiplierAt(float elapsed, float matchSeconds, float overtimeSeconds, float multiplier)
    {
        if (matchSeconds <= 0f || overtimeSeconds <= 0f || multiplier <= 1f) return 1f;
        return elapsed >= matchSeconds - overtimeSeconds ? multiplier : 1f;
    }

    /// Чим закінчився матч (має сенс, коли IsGameOver = true).
    public MatchOutcome Result { get; private set; }

    /// Спрацьовує один раз, коли матч закінчився й гра стала на паузу. На неї підписані красиві екрани результату.
    public event System.Action<MatchOutcome> Ended;

    /// Шрифт напису результату: він точно вміє кирилицю, тому інші екрани беруть його ж.
    public TMP_FontAsset UiFont
    {
        get
        {
            TMP_FontAsset styled = GameFont.Asset;      // піксельний шрифт гри, якщо його файл лежить у Resources/Fonts
            if (styled != null) return styled;
            return resultText != null ? resultText.font : null;
        }
    }

    Tower[] towers = new Tower[0];
    bool ending;                     // Головну споруду вже знесено: чекаємо, поки доіграє обвал, і лише тоді оголошуємо результат

    void Awake()
    {
        Time.timeScale = 1f;       // після рестарту знімаємо паузу
        UnitRegistry.Clear();      // статичний список переживає перезавантаження сцени, тому чистимо його
        if (resultPanel != null) resultPanel.SetActive(false);
    }

    void Start()
    {
        // Запам'ятовуємо всі вежі (для підрахунку за часом) і підписуємось на знищення Головних споруд
        // (Tower.OnDied викликає подію Destroyed).
        towers = FindObjectsByType<Tower>();
        foreach (Tower tower in towers)
        {
            if (tower.IsMainBuilding) tower.Destroyed += OnMainBuildingDestroyed;
        }
    }

    void Update()
    {
        if (IsGameOver || ending) return;

        Elapsed += Time.deltaTime;
        if (matchSeconds > 0f && Elapsed >= matchSeconds) EndByTime();
    }

    void OnMainBuildingDestroyed(Tower tower)
    {
        if (IsGameOver || ending) return;     // якщо обидві впали майже одночасно, рахуємо лише першу

        // Знищено ворожу Головну споруду = перемога гравця.
        bool playerWon = tower.Team == Team.Enemy;
        MatchOutcome outcome = playerWon ? MatchOutcome.Victory : MatchOutcome.Defeat;

        if (endScreenDelay <= 0f)
        {
            Finish(outcome);
            return;
        }

        ending = true;
        StartCoroutine(FinishAfterDelay(outcome));
    }

    // Даємо споруді красиво завалитися (тремтіння, пил, уламки), потім показуємо результат.
    IEnumerator FinishAfterDelay(MatchOutcome outcome)
    {
        yield return new WaitForSecondsRealtime(endScreenDelay);
        Finish(outcome);
    }

    // Час вийшов. Спочатку порівнюємо, хто знищив більше бічних веж; якщо порівну, перемагає той,
    // у кого більше сумарного HP веж; і якщо знову порівну, це нічия.
    void EndByTime()
    {
        float player = 0f;
        float enemy = 0f;
        int playerLost = 0;
        int enemyLost = 0;
        foreach (Tower tower in towers)
        {
            if (tower == null) continue;
            bool lost = tower.IsDead && !tower.IsMainBuilding;
            if (tower.Team == Team.Player)
            {
                player += tower.CurrentHp;
                if (lost) playerLost++;
            }
            else
            {
                enemy += tower.CurrentHp;
                if (lost) enemyLost++;
            }
        }

        if (enemyLost != playerLost) Finish(enemyLost > playerLost ? MatchOutcome.Victory : MatchOutcome.Defeat);
        else if (Mathf.Approximately(player, enemy)) Finish(MatchOutcome.Draw);
        else Finish(player > enemy ? MatchOutcome.Victory : MatchOutcome.Defeat);
    }

    void Finish(MatchOutcome outcome)
    {
        IsGameOver = true;
        Result = outcome;

        string message = outcome == MatchOutcome.Victory ? victoryMessage
                       : outcome == MatchOutcome.Defeat ? defeatMessage
                       : drawMessage;
        if (resultText != null) resultText.text = message;

        // Якщо на подію підписані нові екрани (GameScreens), вони самі покажуть результат, а старий простий екран лишається схованим.
        if (Ended == null && resultPanel != null) resultPanel.SetActive(true);

        Time.timeScale = 0f;        // пауза: юніти й вежі більше не діють

        if (Ended != null) Ended(outcome);
    }

    /// Викликається кнопкою «Ще раз».
    public void Restart()
    {
        Time.timeScale = 1f;
        GameScreens.SkipStartOnce = true;      // після «Ще раз» стартовий екран не потрібен: одразу в бій
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}
