using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Усі «великі» екрани гри, намальовані кодом із піксельних картинок (Assets/StreamingAssets/UI):
///   Стартовий екран  : нічне небо, місяць, руїни Ательє й Крислатих, логотип, кнопка «ГРАТИ». Поки він відкритий, гра на паузі.
///   Перемога         : золоті промені, конфеті, стрічка «ПЕРЕМОГА», зірки (1-3) і підсумок матчу.
///   Поразка / нічия  : той самий підсумок, але спокійніший: стрічка іншого кольору, «попіл» замість конфеті, без зірок.
///
/// У сцені нічого створювати не треба: скрипт запускається сам, коли завантажується сцена MainArena
/// (так само, як ArenaSkin). Результат матчу він бере з події GameManager.Ended.
/// Вимкнути все й повернути старий екран результату = ArtStyle.Pixel = false.
///
/// Усі рухи рахуються за справжнім часом (unscaledDeltaTime), бо на екрані результату гра стоїть на паузі (timeScale = 0).
public class GameScreens : MonoBehaviour
{
    const string SceneName = "MainArena";

    /// «Ще раз» не показує стартовий екран знову (GameManager.Restart ставить це перед перезавантаженням сцени).
    public static bool SkipStartOnce;

    /// Гравець натиснув «ГРАТИ» на стартовому екрані (на нього підписаний туторіал).
    public static event System.Action MatchStarted;

    static bool hooked;

    // Рухомі дрібниці: зірки на небі, світлячки, конфеті, попіл.
    enum Flow { Fall, Rise, Twinkle }

    class Mote
    {
        public RectTransform rt;
        public Image image;
        public Flow flow;
        public float x, y, speed, sway, swayRate, phase;
        public Color baseColor;
    }

    GameManager game;
    UnitSpawner spawner;
    EnergySystem energy;             // від нього беремо, скільки чорнила пропало даремно
    Canvas canvas;
    RectTransform root;

    Tower[] towers = new Tower[0];
    int playerTowerCount;
    int enemyTowerCount;

    RectTransform startRoot;
    CanvasGroup startGroup;
    RectTransform logoRt;
    RectTransform playRt;
    float logoBaseY;
    float playBaseY;
    bool starting;

    RectTransform endRoot;
    RectTransform rays;
    bool leaving;

    RectTransform muteRt;            // кнопка «звук увімк/вимк» у правому верхньому куті
    Image muteIcon;

    readonly List<Mote> motes = new List<Mote>();

    // ---------- Запуск ----------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        hooked = false;
        SkipStartOnce = false;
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
        if (scene.name != SceneName || !ArtStyle.Pixel) return;
        if (FindAnyObjectByType<GameScreens>() != null) return;

        if (!UiKit.HasAssets())
        {
            Debug.LogWarning("GameScreens: у Assets/StreamingAssets/UI не вистачає картинок, лишається старий екран результату.");
            return;
        }
        new GameObject("GameScreens").AddComponent<GameScreens>();
    }

    void Start()
    {
        game = FindAnyObjectByType<GameManager>();
        canvas = UiKit.FindOverlayCanvas();
        if (game == null || canvas == null)
        {
            Debug.LogError("GameScreens: не знайдено GameManager або головний Canvas (Screen Space - Overlay)");
            Destroy(gameObject);
            return;
        }

        spawner = FindAnyObjectByType<UnitSpawner>();
        energy = FindAnyObjectByType<EnergySystem>();
        towers = FindObjectsByType<Tower>();
        for (int i = 0; i < towers.Length; i++)
        {
            if (towers[i].Team == Team.Player) playerTowerCount++;
            else enemyTowerCount++;
        }

        UiKit.Font = game.UiFont;           // шрифт, яким у сцені вже написано «Перемога!»: він точно знає кирилицю

        root = UiKit.Rect("GameScreens_UI", canvas.transform);
        UiKit.Stretch(root);
        root.SetAsLastSibling();            // поверх карт і решти інтерфейсу

        game.Ended += OnEnded;
        BuildMuteButton();

        if (SkipStartOnce)
        {
            SkipStartOnce = false;
            SoundFx.PlayMusic("music_battle");
        }
        else
        {
            ShowStart();
            SoundFx.PlayMusic("music_menu");
        }
        RaiseMute();
    }

    void OnDestroy()
    {
        if (game != null) game.Ended -= OnEnded;
    }

    void Update()
    {
        if (root == null) return;

        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;
        float w = root.rect.width;
        float h = root.rect.height;

        for (int i = 0; i < motes.Count; i++)
        {
            Mote m = motes[i];
            if (m.rt == null) continue;

            if (m.flow == Flow.Fall)
            {
                m.y -= m.speed * dt;
                if (m.y < -h * 0.5f - 24f)
                {
                    m.y = h * 0.5f + 24f;
                    m.x = Random.Range(-w * 0.5f, w * 0.5f);
                }
            }
            else if (m.flow == Flow.Rise)
            {
                m.y += m.speed * dt;
                if (m.y > h * 0.5f + 24f)
                {
                    m.y = -h * 0.5f - 24f;
                    m.x = Random.Range(-w * 0.5f, w * 0.5f);
                }
            }

            if (m.flow != Flow.Twinkle)
            {
                float px = m.x + Mathf.Sin(now * m.swayRate + m.phase) * m.sway;
                m.rt.anchoredPosition = new Vector2(Mathf.Round(px), Mathf.Round(m.y));        // цілі пікселі = чіткий вигляд
            }

            if (m.flow != Flow.Fall)
            {
                Color c = m.baseColor;
                c.a = m.baseColor.a * (0.3f + 0.7f * (0.5f + 0.5f * Mathf.Sin(now * m.swayRate * 2f + m.phase)));
                m.image.color = c;
            }
        }

        if (rays != null) rays.localRotation = Quaternion.Euler(0f, 0f, -now * 6f);

        if (logoRt != null) logoRt.anchoredPosition = new Vector2(0f, logoBaseY + Mathf.Round(Mathf.Sin(now * 1.6f) * 5f));
        if (playRt != null && !starting) playRt.anchoredPosition = new Vector2(0f, playBaseY + Mathf.Round(Mathf.Sin(now * 2.4f) * 3f));
    }

    // ---------- Стартовий екран ----------

    void ShowStart()
    {
        Time.timeScale = 0f;                 // гра чекає, поки гравець натисне «ГРАТИ»

        startRoot = UiKit.Rect("StartScreen", root);
        UiKit.Stretch(startRoot);
        startGroup = startRoot.gameObject.AddComponent<CanvasGroup>();

        // Небо: сходинками від майже чорного до рожевого біля обрію.
        Image sky = UiKit.Solid(startRoot, "Sky", Color.white);
        sky.sprite = UiKit.Gradient(24, UiKit.Night0, UiKit.Night2, UiKit.Plum2, UiKit.Plum3, UiKit.Lav0, UiKit.Rose2);
        UiKit.Stretch(sky.rectTransform);
        sky.raycastTarget = true;            // закриває арену: клацання не доходять до карт

        // Зірки: прив'язані до відсотків екрана, тому розкладаються однаково на будь-якому розмірі вікна.
        for (int i = 0; i < 46; i++)
        {
            float size = i % 7 == 0 ? 8f : 4f;
            Color32 tint = i % 3 == 0 ? UiKit.Gold3 : UiKit.Lav2;
            AddStar(startRoot, Random.value, Random.Range(0.4f, 0.99f), size, tint);
        }

        Image moon = UiKit.Picture(startRoot, "Moon", UiKit.Disc(24, UiKit.Cream, UiKit.Lav1), 6);
        moon.rectTransform.anchorMin = moon.rectTransform.anchorMax = new Vector2(0.86f, 0.8f);
        moon.rectTransform.anchoredPosition = Vector2.zero;

        // Земля: три смуги трави.
        RectTransform ground = UiKit.Rect("Ground", startRoot);
        Band(ground, 0f, 64f, UiKit.Mint0);
        Band(ground, 64f, 134f, UiKit.Mint1);
        Band(ground, 134f, 142f, UiKit.Mint2);
        ground.anchorMin = new Vector2(0f, 0f);
        ground.anchorMax = new Vector2(1f, 0f);
        ground.pivot = new Vector2(0.5f, 0f);
        ground.sizeDelta = new Vector2(0f, 142f);
        ground.anchoredPosition = Vector2.zero;

        // Руїни Ательє (зліва) і Крислатих (справа).
        Image ruinLeft = UiKit.Picture(startRoot, "RuinAtelier", UiKit.Load("ruin_atelier"), 3);
        UiKit.Place(ruinLeft.rectTransform, new Vector2(0.5f, 0f), ruinLeft.rectTransform.sizeDelta, new Vector2(-560f, 96f));
        Image ruinRight = UiKit.Picture(startRoot, "RuinLair", UiKit.Load("ruin_lair"), 3);
        UiKit.Place(ruinRight.rectTransform, new Vector2(0.5f, 0f), ruinRight.rectTransform.sizeDelta, new Vector2(560f, 96f));

        // Світлячки, що піднімаються вгору.
        Color32[] glow = { UiKit.Gold3, UiKit.Lav2, UiKit.Mint2 };
        AddMotes(startRoot, 24, Flow.Rise, glow, 6f, 10f, 18f, 40f, 30f, 0.9f);

        // Логотип, кнопка, підписи.
        Image logo = UiKit.Picture(startRoot, "Logo", UiKit.Load("logo"), 3);
        logoRt = logo.rectTransform;
        logoBaseY = 190f;
        logoRt.anchoredPosition = new Vector2(0f, logoBaseY);

        Button play = UiKit.PictureButton(startRoot, "PlayButton", UiKit.Load("btn_play"), 3, OnPlay);
        playRt = (RectTransform)play.transform;
        playBaseY = -40f;
        playRt.anchoredPosition = new Vector2(0f, playBaseY);

        TMP_Text tagline = UiKit.Label(startRoot, "Tagline", "Захисти Ательє від Забороненої Магії", 30f, UiKit.Cream,
                                       TextAlignmentOptions.Center, FontStyles.Normal);
        tagline.enableAutoSizing = true;                 // піксельний шрифт широкий: підпис стискається, але не лізе в два рядки
        tagline.fontSizeMin = 16f;
        tagline.fontSizeMax = 30f;
        tagline.rectTransform.sizeDelta = new Vector2(1300f, 44f);
        tagline.rectTransform.anchoredPosition = new Vector2(0f, -150f);

        TMP_Text hint = UiKit.Label(startRoot, "Hint", "Обери карту, перетягни її на дорогу та знищ Джерело Забороненої Магії", 20f,
                                    UiKit.Cream, TextAlignmentOptions.Center, FontStyles.Normal);
        hint.enableAutoSizing = true;
        hint.fontSizeMin = 12f;
        hint.fontSizeMax = 20f;
        hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        hint.rectTransform.sizeDelta = new Vector2(1700f, 36f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, 34f);
    }

    void OnPlay()
    {
        if (startRoot == null || starting) return;
        starting = true;

        SoundFx.Play(SoundId.Click);
        SoundFx.PlayMusic("music_battle");

        Time.timeScale = 1f;                             // матч іде одразу, а екран ще тане
        startGroup.interactable = false;
        startGroup.blocksRaycasts = false;

        StartCoroutine(Tween(0f, 0.4f, k => { startGroup.alpha = 1f - k; }, () =>
        {
            Destroy(startRoot.gameObject);
            startRoot = null;
            logoRt = null;
            playRt = null;
            motes.Clear();
        }));

        if (MatchStarted != null) MatchStarted();        // після Time.timeScale = 1: туторіал за потреби знову ставить гру на паузу
    }

    // ---------- Екран результату ----------

    void OnEnded(MatchOutcome outcome)
    {
        if (endRoot != null) return;
        ShowEnd(outcome);
    }

    void ShowEnd(MatchOutcome outcome)
    {
        bool win = outcome == MatchOutcome.Victory;
        bool lose = outcome == MatchOutcome.Defeat;

        motes.Clear();
        root.SetAsLastSibling();

        // Звук: музика бою стихає, з'являється панель, потім фанфари (або сумна мелодія).
        SoundFx.DuckMusic(0.2f);
        StartCoroutine(After(0.1f, () => SoundFx.Play(SoundId.Whoosh)));
        StartCoroutine(After(0.5f, () => SoundFx.Play(win ? SoundId.Victory : (lose ? SoundId.Defeat : SoundId.Draw))));

        endRoot = UiKit.Rect("EndScreen", root);
        UiKit.Stretch(endRoot);

        // Затемнення арени (воно ж ловить клацання, щоб карти позаду не реагували).
        Color dimTarget = win ? new Color(0.09f, 0.06f, 0.16f, 0.72f)
                              : lose ? new Color(0.06f, 0.03f, 0.08f, 0.86f)
                                     : new Color(0.07f, 0.07f, 0.14f, 0.78f);
        Image dim = UiKit.Solid(endRoot, "Dim", new Color(dimTarget.r, dimTarget.g, dimTarget.b, 0f));
        UiKit.Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        StartCoroutine(Tween(0f, 0.45f, k =>
        {
            Color c = dim.color;
            c.a = dimTarget.a * k;
            dim.color = c;
        }));

        // Промені (лише перемога), конфеті / попіл / іскри: вони під панеллю.
        if (win)
        {
            Image rayImage = UiKit.Picture(endRoot, "Rays", UiKit.Rays(256, 14), 1);
            rayImage.rectTransform.sizeDelta = new Vector2(1500f, 1500f);
            rayImage.rectTransform.anchoredPosition = new Vector2(0f, 20f);
            Color rayColor = UiKit.Gold3;
            rayColor.a = 0f;
            rayImage.color = rayColor;
            rays = rayImage.rectTransform;
            StartCoroutine(Tween(0.2f, 0.8f, k =>
            {
                Color c = rayImage.color;
                c.a = 0.42f * k;
                rayImage.color = c;
            }));

            Color32[] confetti = { UiKit.Gold3, UiKit.Rose1, UiKit.Mint2, UiKit.Lav1, UiKit.Teal1, UiKit.Gold2 };
            AddMotes(endRoot, 80, Flow.Fall, confetti, 8f, 16f, 220f, 480f, 70f, 1f);
        }
        else if (lose)
        {
            Color32[] ash = { UiKit.Lav0, UiKit.Plum3, UiKit.Lav1 };
            AddMotes(endRoot, 40, Flow.Fall, ash, 6f, 10f, 40f, 90f, 24f, 0.6f);
        }
        else
        {
            Color32[] sparks = { UiKit.Teal2, UiKit.Lav2 };
            AddMotes(endRoot, 24, Flow.Rise, sparks, 6f, 10f, 20f, 44f, 30f, 0.9f);
        }

        // Панель-пергамент.
        Image panel = UiKit.Frame(endRoot, "Panel", UiKit.Load("panel", 6), 3, new Vector2(640f, 680f));
        RectTransform panelRt = panel.rectTransform;
        panelRt.anchoredPosition = new Vector2(0f, -30f);
        panelRt.localScale = Vector3.zero;
        if (lose) panel.color = new Color(0.86f, 0.82f, 0.92f, 1f);
        StartCoroutine(Tween(0.1f, 0.45f, k => { panelRt.localScale = Vector3.one * EaseOutBack(k); }));

        // Підпис під стрічкою.
        string sub = win ? "Джерело Забороненої Магії зруйновано!"
                         : lose ? "Ательє впало, але чарівниці повернуться!"
                                : "Сили рівні. Хто кого?";
        TMP_Text subtitle = UiKit.Label(panelRt, "Subtitle", sub, 20f, UiKit.Wood1, TextAlignmentOptions.Center, FontStyles.Normal);
        subtitle.enableAutoSizing = true;
        subtitle.fontSizeMin = 12f;
        subtitle.fontSizeMax = 20f;
        subtitle.rectTransform.sizeDelta = new Vector2(580f, 64f);
        subtitle.rectTransform.anchoredPosition = new Vector2(0f, 205f);

        // Зірки.
        int stars = win ? Mathf.Clamp(1 + AliveSideTowers(Team.Player), 1, 3) : (lose ? 0 : 1);
        Vector2[] starPos = { new Vector2(-100f, 100f), new Vector2(0f, 114f), new Vector2(100f, 100f) };
        for (int i = 0; i < 3; i++)
        {
            bool filled = i < stars;
            Image star = UiKit.Picture(panelRt, "Star" + i, UiKit.Load(filled ? "star_full" : "star_empty"), 4);
            star.rectTransform.anchoredPosition = starPos[i];

            if (filled)
            {
                RectTransform starRt = star.rectTransform;
                starRt.localScale = Vector3.zero;
                StartCoroutine(Tween(1.0f + i * 0.4f, 0.45f, k => { starRt.localScale = Vector3.one * EaseOutBack(k); }));

                int order = i;                       // кожна наступна зірка дзвенить трохи вище
                StartCoroutine(After(1.0f + i * 0.4f, () => SoundFx.Play(SoundId.Star, 1f, 1f + order * 0.12f)));
            }
            else
            {
                Image emptyStar = star;
                emptyStar.color = new Color(1f, 1f, 1f, 0f);
                StartCoroutine(Tween(1.0f, 0.4f, k => { emptyStar.color = new Color(1f, 1f, 1f, k); }));
            }
        }

        // Підсумок матчу: п'ять рядків «назва ........ число».
        int enemyAlive = AliveTowers(Team.Enemy);
        int playerAlive = AliveTowers(Team.Player);
        string[] labels = { "Час матчу", "Знищено ворожих веж", "Втрачено своїх веж", "Викликано юнітів", "Чорнила пропало даремно" };
        string[] values =
        {
            FormatTime(game.Elapsed),
            (enemyTowerCount - enemyAlive) + " / " + enemyTowerCount,
            (playerTowerCount - playerAlive) + " / " + playerTowerCount,
            (spawner != null ? spawner.PlayerSpawned : 0).ToString(),
            Mathf.FloorToInt(energy != null ? energy.WastedInk : 0f).ToString()
        };
        for (int i = 0; i < labels.Length; i++)
        {
            RectTransform row = UiKit.Rect("Row" + i, panelRt);
            UiKit.Center(row, new Vector2(520f, 46f), new Vector2(0f, 20f - i * 46f));
            CanvasGroup rowGroup = row.gameObject.AddComponent<CanvasGroup>();
            rowGroup.alpha = 0f;

            TMP_Text label = UiKit.Label(row, "Label", labels[i], 15f, UiKit.Wood1, TextAlignmentOptions.Left, FontStyles.Normal);
            label.enableAutoSizing = true;
            label.fontSizeMin = 10f;
            label.fontSizeMax = 15f;
            label.rectTransform.sizeDelta = new Vector2(370f, 50f);
            label.rectTransform.anchoredPosition = new Vector2(-70f, 0f);

            TMP_Text value = UiKit.Label(row, "Value", values[i], 22f, UiKit.Plum2, TextAlignmentOptions.Right, FontStyles.Normal);
            value.enableAutoSizing = true;
            value.fontSizeMin = 12f;
            value.fontSizeMax = 22f;
            value.rectTransform.sizeDelta = new Vector2(150f, 50f);
            value.rectTransform.anchoredPosition = new Vector2(180f, 0f);

            Image line = UiKit.Solid(row, "Line", new Color32(0xCE, 0xB8, 0x92, 0xFF));
            UiKit.Center(line.rectTransform, new Vector2(520f, 2f), new Vector2(0f, -25f));

            StartCoroutine(Tween(0.75f + i * 0.12f, 0.25f, k => { rowGroup.alpha = k; }));
        }

        // Кнопки з'являються останніми, щоб їх не натиснули випадково.
        RectTransform buttons = UiKit.Rect("Buttons", panelRt);
        UiKit.Center(buttons, Vector2.zero, Vector2.zero);
        CanvasGroup buttonsGroup = buttons.gameObject.AddComponent<CanvasGroup>();
        buttonsGroup.alpha = 0f;
        buttonsGroup.blocksRaycasts = false;

        Button again = UiKit.PictureButton(buttons, "AgainButton", UiKit.Load("btn_again"), 3, OnAgain);
        Button menu = UiKit.PictureButton(buttons, "MenuButton", UiKit.Load("btn_menu"), 3, OnMenu);
        RectTransform againRt = (RectTransform)again.transform;
        RectTransform menuRt = (RectTransform)menu.transform;
        float buttonGap = 18f;
        float buttonsWidth = againRt.sizeDelta.x + menuRt.sizeDelta.x + buttonGap;   // обидві кнопки стоять рівно по центру панелі
        againRt.anchoredPosition = new Vector2(-buttonsWidth / 2f + againRt.sizeDelta.x / 2f, -250f);
        menuRt.anchoredPosition = new Vector2(buttonsWidth / 2f - menuRt.sizeDelta.x / 2f, -250f);

        StartCoroutine(Tween(1.9f, 0.3f, k => { buttonsGroup.alpha = k; }, () => { buttonsGroup.blocksRaycasts = true; }));

        // Стрічка падає зверху й підстрибує.
        Image ribbon = UiKit.Picture(endRoot, "Ribbon",
                                     UiKit.Load(win ? "ribbon_victory" : (lose ? "ribbon_defeat" : "ribbon_draw")), 3);
        RectTransform ribbonRt = ribbon.rectTransform;
        float ribbonY = panelRt.anchoredPosition.y + 340f;
        ribbonRt.anchoredPosition = new Vector2(0f, ribbonY + 900f);
        StartCoroutine(Tween(0.45f, 0.6f, k =>
        {
            float fall = 1f - EaseOutBounce(k);
            ribbonRt.anchoredPosition = new Vector2(0f, ribbonY + Mathf.Round(fall * 900f));
        }));

        RaiseMute();                         // кнопка звуку лишається поверх екрана результату
    }

    void OnAgain()
    {
        if (leaving) return;
        leaving = true;
        SoundFx.Play(SoundId.Click);
        game.Restart();                      // GameManager сам скаже, що стартовий екран показувати не треба
    }

    void OnMenu()
    {
        if (leaving) return;
        leaving = true;
        SoundFx.Play(SoundId.Click);
        SkipStartOnce = false;               // у меню: стартовий екран знову
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // ---------- Кнопка звуку ----------

    // Маленька кнопка-динамік у правому верхньому куті: вмикає й вимикає всі звуки та музику.
    void BuildMuteButton()
    {
        Sprite on = UiKit.Load("icon_sound_on");
        if (on == null) return;                          // немає іконок: кнопки просто не буде

        Button button = UiKit.PictureButton(root, "MuteButton", on, 3, OnMute);
        muteRt = (RectTransform)button.transform;
        muteRt.anchorMin = new Vector2(1f, 1f);
        muteRt.anchorMax = new Vector2(1f, 1f);
        muteRt.pivot = new Vector2(0.5f, 0.5f);
        muteRt.anchoredPosition = new Vector2(-44f, -44f);
        muteIcon = button.GetComponent<Image>();
        RefreshMuteIcon();
    }

    void OnMute()
    {
        SoundFx.Muted = !SoundFx.Muted;
        RefreshMuteIcon();
        SoundFx.Play(SoundId.Click);
    }

    void RefreshMuteIcon()
    {
        if (muteIcon == null) return;
        Sprite sprite = UiKit.Load(SoundFx.Muted ? "icon_sound_off" : "icon_sound_on");
        if (sprite != null) muteIcon.sprite = sprite;
    }

    // Екрани створюються пізніше за кнопку й лягали б поверх неї: піднімаємо її нагору.
    void RaiseMute()
    {
        if (muteRt != null) muteRt.SetAsLastSibling();
    }

    // ---------- Підрахунки ----------

    // Скільки веж цієї сторони ще стоїть (разом із Головною спорудою).
    int AliveTowers(Team team)
    {
        int alive = 0;
        for (int i = 0; i < towers.Length; i++)
        {
            Tower tower = towers[i];
            if (tower == null || tower.IsDead || tower.Team != team) continue;
            alive++;
        }
        return alive;
    }

    // Скільки бічних веж цієї сторони ще стоїть (без Головної споруди): від цього залежать зірки.
    int AliveSideTowers(Team team)
    {
        int alive = 0;
        for (int i = 0; i < towers.Length; i++)
        {
            Tower tower = towers[i];
            if (tower == null || tower.IsDead || tower.IsMainBuilding || tower.Team != team) continue;
            alive++;
        }
        return alive;
    }

    static string FormatTime(float seconds)
    {
        int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    // ---------- Малі помічники ----------

    // Горизонтальна смуга на всю ширину батька: від yFrom до yTo пікселів від низу.
    static void Band(RectTransform parent, float yFrom, float yTo, Color color)
    {
        Image band = UiKit.Solid(parent, "Band", color);
        RectTransform rt = band.rectTransform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.offsetMin = new Vector2(0f, yFrom);
        rt.offsetMax = new Vector2(0f, yTo);
    }

    // Зірка на небі: прив'язана до відсотків екрана (u, v від 0 до 1).
    void AddStar(RectTransform parent, float u, float v, float size, Color32 tint)
    {
        Image image = UiKit.Solid(parent, "Star", tint);
        RectTransform rt = image.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(u, v);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        rt.anchoredPosition = Vector2.zero;

        Mote mote = new Mote();
        mote.rt = rt;
        mote.image = image;
        mote.flow = Flow.Twinkle;
        mote.swayRate = Random.Range(0.6f, 1.6f);
        mote.phase = Random.Range(0f, 6.28f);
        mote.baseColor = tint;
        motes.Add(mote);
    }

    // Купа дрібних квадратиків, що падають, піднімаються або мерехтять.
    void AddMotes(RectTransform parent, int count, Flow flow, Color32[] palette, float sizeMin, float sizeMax,
                  float speedMin, float speedMax, float sway, float alpha)
    {
        RectTransform holder = UiKit.Rect("Motes", parent);
        UiKit.Stretch(holder);

        Vector2 area = root.rect.size;
        if (area.x < 100f || area.y < 100f) area = new Vector2(1920f, 1080f);

        for (int i = 0; i < count; i++)
        {
            Color c = palette[i % palette.Length];
            c.a = alpha;

            Image image = UiKit.Solid(holder, "Mote", c);
            RectTransform rt = image.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            float size = Mathf.Round(Random.Range(sizeMin, sizeMax) / 2f) * 2f;
            rt.sizeDelta = new Vector2(size, flow == Flow.Fall ? Mathf.Round(size * Random.Range(0.5f, 1f)) : size);

            Mote mote = new Mote();
            mote.rt = rt;
            mote.image = image;
            mote.flow = flow;
            mote.x = Random.Range(-area.x * 0.5f, area.x * 0.5f);
            mote.y = Random.Range(-area.y * 0.5f, area.y * 0.5f);
            mote.speed = Random.Range(speedMin, speedMax);
            mote.sway = Random.Range(sway * 0.4f, sway);
            mote.swayRate = Random.Range(0.8f, 2.2f);
            mote.phase = Random.Range(0f, 6.28f);
            mote.baseColor = c;
            motes.Add(mote);
        }
    }

    // Проста «анімація»: чекає delay секунд, потім duration секунд викликає step(0..1). Рахує справжній час.
    IEnumerator Tween(float delay, float duration, System.Action<float> step, System.Action done = null)
    {
        float clock = 0f;
        while (clock < delay)
        {
            clock += Time.unscaledDeltaTime;
            yield return null;
        }

        clock = 0f;
        step(0f);
        while (clock < duration)
        {
            clock += Time.unscaledDeltaTime;
            step(Mathf.Clamp01(clock / duration));
            yield return null;
        }

        step(1f);
        if (done != null) done();
    }

    // Виконує дію через delay секунд справжнього часу (працює й на паузі).
    IEnumerator After(float delay, System.Action action)
    {
        float clock = 0f;
        while (clock < delay)
        {
            clock += Time.unscaledDeltaTime;
            yield return null;
        }
        action();
    }

    // 0..1 з легким «перельотом» (виринає й трохи перебирає розмір, потім стає на місце).
    static float EaseOutBack(float x)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float u = x - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }

    // 0..1 з підстрибуванням у кінці (як м'яч, що падає).
    static float EaseOutBounce(float x)
    {
        const float n1 = 7.5625f;
        const float d1 = 2.75f;
        if (x < 1f / d1) return n1 * x * x;
        if (x < 2f / d1) { x -= 1.5f / d1; return n1 * x * x + 0.75f; }
        if (x < 2.5f / d1) { x -= 2.25f / d1; return n1 * x * x + 0.9375f; }
        x -= 2.625f / d1;
        return n1 * x * x + 0.984375f;
    }
}
