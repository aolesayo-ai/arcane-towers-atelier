using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Коротке навчання при першому запуску: три підказки зі стрілкою на потрібну частину екрана.
///   1. Карти: перетягни на дорогу.      2. Чорнило: чим платиш за карти.      3. Мета: вежі Крислатих і пауза.
/// З'являється, коли гравець уперше натиснув «ГРАТИ». Гра на цей час стоїть. Далі: клік або Пробіл/Enter.
/// Після проходження запам'ятовується в PlayerPrefs, більше саме не показується.
/// Клавіша H в бою показує підказки знову (гра ставиться на паузу).
///
/// Як і решта «обгортки» гри, скрипт запускається сам у сцені MainArena (ArtStyle.Pixel = false вимикає).
/// Щоб побачити навчання як уперше: Edit → Clear All PlayerPrefs (або натисни H у грі).
public class Tutorial : MonoBehaviour
{
    const string SceneName = "MainArena";
    const string DoneKey = "arcane_tutorial_done";
    const int ArrowScale = 4;

    static bool hooked;

    static readonly string[] Titles =
    {
        "Обери карту",
        "Стеж за чорнилом",
        "Знищ Джерело Магії"
    };

    static readonly string[] Texts =
    {
        "Перетягни карту з нижньої панелі на дорогу, і чарівниця вирушить у бій від Ательє. " +
            "Можна й просто клікнути карту, а потім дорогу.",
        "Кожна карта коштує чорнила. Воно відновлюється саме, а в останню хвилину матчу вдвічі швидше " +
            "(на шкалі з'являється x2).",
        "Руйнуй вежі Крислатих і Головну споруду справа, а своє Ательє захищай. " +
            "Esc або кнопка || ставить гру на паузу, а H знову показує ці підказки."
    };

    // Куди показує стрілка: прив'язка до краю екрана, зсув від неї й чи повернута вгору (для верху екрана).
    static readonly Vector2[] ArrowAnchor = { new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(0.5f, 1f) };
    static readonly Vector2[] ArrowPos = { new Vector2(0f, 300f), new Vector2(200f, 150f), new Vector2(0f, -130f) };
    static readonly bool[] ArrowUp = { false, false, true };

    GameManager game;
    Canvas canvas;
    RectTransform root;
    TMP_Text titleText;
    TMP_Text bodyText;
    TMP_Text hintText;
    Image[] dots;
    RectTransform arrowRt;

    bool active;
    int step;
    float savedScale = 1f;

    // ---------- Запуск ----------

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
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
        Create(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Create(scene);
    }

    static void Create(Scene scene)
    {
        if (scene.name != SceneName || !ArtStyle.Pixel) return;
        if (FindAnyObjectByType<Tutorial>() != null) return;
        if (!UiKit.HasAssets()) return;
        new GameObject("Tutorial").AddComponent<Tutorial>();
    }

    void Start()
    {
        game = FindAnyObjectByType<GameManager>();
        canvas = UiKit.FindOverlayCanvas();
        if (game == null || canvas == null)
        {
            Destroy(gameObject);
            return;
        }
        GameScreens.MatchStarted += OnMatchStarted;
    }

    void OnDestroy()
    {
        GameScreens.MatchStarted -= OnMatchStarted;
        if (active)
        {
            active = false;
            Time.timeScale = 1f;
        }
    }

    void OnMatchStarted()
    {
        if (PlayerPrefs.GetInt(DoneKey, 0) == 1) return;     // уже проходили
        Begin();
    }

    // ---------- Показ ----------

    void Begin()
    {
        if (active || game == null || game.IsGameOver || game.IsEnding) return;

        EnsureUi();
        active = true;
        step = 0;
        savedScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;                                  // поки читаєш, гра стоїть

        root.gameObject.SetActive(true);
        root.SetAsLastSibling();
        SoundFx.Play(SoundId.Whoosh, 0.6f);
        ShowStep();
    }

    void Next()
    {
        if (!active) return;
        SoundFx.Play(SoundId.Click);
        step++;
        if (step >= Titles.Length) Finish();
        else ShowStep();
    }

    void Finish()
    {
        active = false;
        PlayerPrefs.SetInt(DoneKey, 1);
        PlayerPrefs.Save();
        Time.timeScale = savedScale;
        if (root != null) root.gameObject.SetActive(false);
    }

    void ShowStep()
    {
        titleText.text = Titles[step];
        bodyText.text = Texts[step];
        hintText.text = step < Titles.Length - 1 ? "Клікни або натисни Пробіл: далі" : "Клікни або натисни Пробіл: почати бій";

        for (int i = 0; i < dots.Length; i++)
        {
            Color color = i == step ? (Color)UiKit.Plum2 : (Color)UiKit.Plum3;
            color.a = i == step ? 1f : 0.45f;
            dots[i].color = color;
        }

        arrowRt.anchorMin = ArrowAnchor[step];
        arrowRt.anchorMax = ArrowAnchor[step];
        arrowRt.localRotation = Quaternion.Euler(0f, 0f, ArrowUp[step] ? 180f : 0f);     // піксельну стрілку крутимо лише на 180
    }

    void Update()
    {
        if (game == null) return;

        if (active)
        {
            if (root == null) return;

            // Стрілка підстрибує в бік цілі (справжній час: гра стоїть).
            float bounce = Mathf.Round(Mathf.Sin(Time.unscaledTime * 6f) * 8f);
            Vector2 pos = ArrowPos[step];
            pos.y += ArrowUp[step] ? -bounce : bounce;
            arrowRt.anchoredPosition = pos;

            if (NextPressed()) Next();
            return;
        }

        // Показати підказки знову: H, коли йде звичайний бій.
        if (HelpPressed() && Time.timeScale > 0f && !PauseMenu.IsPaused && !game.IsGameOver && !game.IsEnding) Begin();
    }

#if ENABLE_INPUT_SYSTEM
    static bool NextPressed()
    {
        Keyboard kb = Keyboard.current;
        return kb != null && (kb[Key.Space].wasPressedThisFrame || kb[Key.Enter].wasPressedThisFrame);
    }

    static bool HelpPressed()
    {
        Keyboard kb = Keyboard.current;
        return kb != null && kb[Key.H].wasPressedThisFrame;
    }
#else
    static bool NextPressed()
    {
        return Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return);
    }

    static bool HelpPressed()
    {
        return Input.GetKeyDown(KeyCode.H);
    }
#endif

    // ---------- Інтерфейс (будуємо при першому показі: шрифт для кирилиці вже виставлений) ----------

    void EnsureUi()
    {
        if (root != null) return;
        if (UiKit.Font == null) UiKit.Font = game.UiFont;

        root = UiKit.Rect("Tutorial_UI", canvas.transform);
        UiKit.Stretch(root);

        // Затемнення на весь екран: воно ж кнопка «далі» й ловить клацання, щоб карти позаду не реагували.
        Image dim = UiKit.Solid(root, "Dim", new Color(0.05f, 0.03f, 0.1f, 0.5f));
        UiKit.Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        Button next = dim.gameObject.AddComponent<Button>();
        next.targetGraphic = dim;
        next.transition = Selectable.Transition.None;
        Navigation nav = new Navigation();
        nav.mode = Navigation.Mode.None;
        next.navigation = nav;
        next.onClick.AddListener(Next);

        Image panel = UiKit.Frame(root, "Panel", UiKit.Load("panel", 6), 3, new Vector2(780f, 330f));
        RectTransform panelRt = panel.rectTransform;
        panelRt.anchoredPosition = new Vector2(0f, 70f);

        titleText = UiKit.Label(panelRt, "Title", "", 46f, UiKit.Plum2, TextAlignmentOptions.Center, FontStyles.Bold);
        titleText.rectTransform.sizeDelta = new Vector2(700f, 60f);
        titleText.rectTransform.anchoredPosition = new Vector2(0f, 110f);

        bodyText = UiKit.Label(panelRt, "Body", "", 30f, UiKit.Wood1, TextAlignmentOptions.Top, FontStyles.Normal);
        bodyText.rectTransform.sizeDelta = new Vector2(680f, 150f);
        bodyText.rectTransform.anchoredPosition = new Vector2(0f, 20f);

        hintText = UiKit.Label(panelRt, "Hint", "", 24f, UiKit.Plum3, TextAlignmentOptions.Center, FontStyles.Normal);
        hintText.rectTransform.sizeDelta = new Vector2(700f, 34f);
        hintText.rectTransform.anchoredPosition = new Vector2(0f, -112f);

        // Крапки прогресу: де ми зараз з трьох.
        dots = new Image[Titles.Length];
        for (int i = 0; i < dots.Length; i++)
        {
            Image dot = UiKit.Solid(panelRt, "Dot" + i, UiKit.Plum2);
            UiKit.Center(dot.rectTransform, new Vector2(14f, 14f), new Vector2((i - (dots.Length - 1) * 0.5f) * 30f, -142f));
            dots[i] = dot;
        }

        // Стрілка «вниз» (піксельна, з контуром). Куди вона дивиться, залежить від кроку.
        string[] arrow =
        {
            "..#####..",
            "..#####..",
            "..#####..",
            "..#####..",
            "#########",
            ".#######.",
            "..#####..",
            "...###...",
            "....#....",
        };
        Sprite arrowSprite = LaneGuide.SpriteFromRows(arrow, "tutorial_arrow");
        Image arrowImage = UiKit.Picture(root, "Arrow", arrowSprite, ArrowScale);
        arrowImage.color = UiKit.Gold3;
        arrowRt = arrowImage.rectTransform;

        root.gameObject.SetActive(false);
    }
}
