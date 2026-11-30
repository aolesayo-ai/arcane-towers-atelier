using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Інтерфейс бою, що малюється кодом. У сцені нічого створювати не треба: скрипт лежить на об'єкті GameManager.
///   Вгорі по центру: плашка таймера, а обабіч неї два рахунки (скільки веж знищила кожна сторона).
///   Знизу зліва:     шкала чорнила з цифрою і підказка «Наступна» (яка карта прийде в руку).
///   F3 під час гри:  вмикає й вимикає таблицю налагодження (чорнило ШІ, скільки юнітів випущено).
///
/// Усі плашки мають один стиль із картами внизу: слива, бронзова рамка з золотою ниткою й заклепками.
/// Картинка плашки лежить у Assets/StreamingAssets/UI/plate.png (9-slice); якщо її немає, плашка малюється кодом.
public class MatchHud : MonoBehaviour
{
    /// Чи видно таблицю налагодження. Читає й DebugSpawnInput, щоб теж ховати свою підказку.
    public static bool DebugVisible { get; private set; }

    [Header("Шрифт")]
    [Tooltip("Шрифт цифр і підписів. Порожньо = шрифт напису результату (він точно вміє кирилицю)")]
    [SerializeField] TMP_FontAsset font;

    [Header("Кольори")]
    [SerializeField] Color textColor = new Color32(0xF3, 0xE9, 0xD0, 0xFF);
    [SerializeField] Color warningColor = new Color32(0xFF, 0x6B, 0x5C, 0xFF);   // коли часу лишилось мало

    [Header("Таймер і рахунок (вгорі по центру, у пікселях Canvas 1920x1080)")]
    [Tooltip("Останні скільки секунд таймер червоніє й пульсує (працює, коли в GameManager задано ліміт часу)")]
    [SerializeField] float warningSeconds = 30f;
    [SerializeField] Vector2 timerPlateSize = new Vector2(210f, 66f);
    [SerializeField] float timerTextSize = 40f;
    [SerializeField] bool showScore = true;
    [SerializeField] Vector2 scorePlateSize = new Vector2(130f, 66f);
    [SerializeField] float scoreTextSize = 40f;
    [SerializeField] float plateGap = 4f;
    [Tooltip("Відступ плашок від верхнього краю екрана")]
    [SerializeField] float topMargin = 6f;

    [Header("Шкала чорнила (знизу зліва)")]
    [SerializeField] bool showInkBar = true;
    [Tooltip("Сховати старий напис InkText, який показує UIManager (нова шкала його замінює)")]
    [SerializeField] bool hideOldInkText = true;
    [SerializeField] Color inkColor = new Color32(0x8E, 0x6C, 0xFF, 0xFF);        // фіолетове чорнило
    [SerializeField] Color inkFullColor = new Color32(0xFF, 0xB0, 0xEE, 0xFF);    // шкала повна: чорнило вже пропадає
    [SerializeField] Color inkBackColor = new Color32(0x1B, 0x12, 0x2E, 0xFF);
    [Tooltip("Відстань від лівого й нижнього краю екрана до кута шкали")]
    [SerializeField] Vector2 inkBarOffset = new Vector2(24f, 20f);
    [SerializeField] Vector2 inkBarSize = new Vector2(340f, 58f);

    [Header("Підказка «Наступна» (знизу зліва, над шкалою)")]
    [SerializeField] bool showNextCard = true;
    [SerializeField] Vector2 nextCardOffset = new Vector2(24f, 88f);
    [SerializeField] Vector2 nextCardSize = new Vector2(150f, 158f);

    [Header("Подвійне чорнило (останні секунди матчу, див. GameManager)")]
    [Tooltip("Показувати позначку ×2 біля шкали чорнила й напис-оголошення, коли чорнило прискорюється")]
    [SerializeField] bool showDoubleInk = true;
    [SerializeField] Color doubleInkColor = new Color32(0xFA, 0xDE, 0x82, 0xFF);   // золотий

    [Header("Налагодження")]
    [Tooltip("Чи видно таблицю під таймером на старті гри. Під час гри її вмикає й вимикає F3")]
    [SerializeField] bool debugPanelAtStart = false;
    [SerializeField] Vector2 debugSize = new Vector2(720f, 78f);
    [SerializeField] float debugFontSize = 19f;

    const int PlateScale = 2;          // пікселів Canvas на піксель малюнка плашки
    const int PlateBorder = 7;         // ширина рамки плашки в пікселях малюнка (9-slice)
    const float PlateInset = 12f;      // відступ вмісту від краю плашки, у пікселях Canvas

    static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
    static readonly Vector2 BottomLeft = Vector2.zero;

    GameManager game;
    UnitSpawner spawner;
    EnergySystem playerEnergy;
    AIController ai;
    CardSystem cards;
    Tower[] towers = new Tower[0];

    TMP_Text timerText;
    TMP_Text statsText;
    GameObject statsPanel;

    // Рахунок: [0] = веж знищено нами (ліва плашка), [1] = веж знищено ворогом (права плашка)
    readonly int[] scores = new int[2];
    readonly float[] scorePop = new float[2];
    readonly TMP_Text[] scoreTexts = new TMP_Text[2];

    // Шкала чорнила
    TMP_Text inkNumber;
    RectTransform inkFill;
    Image inkFillImage;
    int shownInk = -1;
    float shownFraction = -1f;

    // Підказка «Наступна»
    GameObject nextPanel;
    Image nextIcon;
    TMP_Text nextName;
    TMP_Text nextCost;
    CardData shownNext;
    bool nextDirty = true;

    // Подвійне чорнило: позначка ×2 біля шкали й напис, що на кілька секунд з'являється під таймером
    GameObject doubleBadge;
    TMP_Text doubleBadgeText;
    TMP_Text announceText;
    bool doubleShown;
    float announceTimer;

    int shownSeconds = -1;      // яке число секунд зараз написано (щоб не переписувати текст щокадру)
    float statsTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        DebugVisible = false;
    }

    void Start()
    {
        game = GetComponent<GameManager>();
        if (game == null) game = FindAnyObjectByType<GameManager>();
        spawner = FindAnyObjectByType<UnitSpawner>();
        playerEnergy = FindAnyObjectByType<EnergySystem>();
        ai = FindAnyObjectByType<AIController>();
        cards = FindAnyObjectByType<CardSystem>();

        Canvas canvas = UiKit.FindOverlayCanvas();
        if (game == null || canvas == null)
        {
            Debug.LogError("MatchHud: не знайдено GameManager або головний Canvas (Screen Space - Overlay)");
            enabled = false;
            return;
        }

        DebugVisible = debugPanelAtStart;
        Build(canvas);
        HideOldInkUi();

        // Рахунок: кожна знищена вежа (і Головна споруда теж) додає очко тому, хто її знищив.
        towers = FindObjectsByType<Tower>();
        for (int i = 0; i < towers.Length; i++) towers[i].Destroyed += OnTowerDestroyed;
    }

    void OnDestroy()
    {
        for (int i = 0; i < towers.Length; i++)
        {
            if (towers[i] != null) towers[i].Destroyed -= OnTowerDestroyed;
        }
    }

    void Update()
    {
        HandleDebugKey();
        UpdateTimer();
        UpdateScorePop();
        if (showDoubleInk) UpdateDoubleInk();
        if (inkFill != null) UpdateInk();
        if (nextPanel != null) UpdateNextCard();

        if (statsPanel == null) return;
        statsPanel.SetActive(DebugVisible);
        if (DebugVisible) UpdateStats();
    }

    // ---------- Дані ----------

    void HandleDebugKey()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && kb[Key.F3].wasPressedThisFrame) DebugVisible = !DebugVisible;
#else
        if (Input.GetKeyDown(KeyCode.F3)) DebugVisible = !DebugVisible;
#endif
    }

    void UpdateTimer()
    {
        bool countdown = game.TimeLimit > 0f;
        float value = countdown ? Mathf.Max(0f, game.TimeLimit - game.Elapsed) : game.Elapsed;
        int seconds = countdown ? Mathf.CeilToInt(value) : Mathf.FloorToInt(value);

        if (seconds != shownSeconds)
        {
            shownSeconds = seconds;
            timerText.text = (seconds / 60) + ":" + (seconds % 60).ToString("00");
        }

        bool warning = countdown && value <= warningSeconds;
        timerText.color = warning ? warningColor : textColor;

        // Коли часу мало, цифри раз на секунду «б'ються».
        float pulse = warning ? 1f + 0.08f * Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f)) : 1f;
        timerText.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
    }

    void OnTowerDestroyed(Tower tower)
    {
        // Знищили ворожу вежу: очко нам (ліва плашка). Знищили нашу: очко ворогу (права).
        int side = tower.Team == Team.Enemy ? 0 : 1;
        scores[side]++;
        scorePop[side] = 1f;
        if (scoreTexts[side] != null) scoreTexts[side].text = scores[side].ToString();
    }

    // Число рахунку на мить збільшується, коли воно змінилось.
    void UpdateScorePop()
    {
        for (int side = 0; side < 2; side++)
        {
            if (scoreTexts[side] == null || scorePop[side] <= 0f) continue;
            scorePop[side] = Mathf.MoveTowards(scorePop[side], 0f, Time.unscaledDeltaTime * 3f);
            float s = 1f + 0.5f * scorePop[side];
            scoreTexts[side].rectTransform.localScale = new Vector3(s, s, 1f);
        }
    }

    // Позначка ×2 біля шкали чорнила й оголошення, коли в останню хвилину чорнило стає швидшим.
    void UpdateDoubleInk()
    {
        bool on = game.DoubleInk;
        if (on != doubleShown)
        {
            doubleShown = on;
            if (doubleBadge != null) doubleBadge.SetActive(on);
            if (on && announceText != null)
            {
                announceText.gameObject.SetActive(true);
                announceTimer = 2.8f;
                SoundFx.Play(SoundId.Whoosh, 0.9f);
            }
            else if (!on && announceText != null)
            {
                announceTimer = 0f;                                         // матч скінчився: оголошення зникає разом з ×2
                announceText.gameObject.SetActive(false);
            }
        }

        if (on && doubleBadgeText != null)
        {
            float pulse = 1f + 0.12f * Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f));
            doubleBadgeText.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
        }

        if (announceText != null && announceTimer > 0f)
        {
            announceTimer -= Time.deltaTime;                                // у паузі напис завмирає разом з грою
            if (announceTimer <= 0f)
            {
                announceText.gameObject.SetActive(false);
                return;
            }

            float born = 2.8f - announceTimer;                              // скільки секунд напис уже видно
            float pop = Mathf.Clamp01(born / 0.25f);
            float scale = Mathf.Lerp(1.6f, 1f, 1f - (1f - pop) * (1f - pop));   // спершу «підстрибує»
            announceText.rectTransform.localScale = new Vector3(scale, scale, 1f);
            announceText.alpha = Mathf.Clamp01(announceTimer / 0.6f);           // в останні 0.6 с тане
        }
    }

    void UpdateInk()
    {
        float max = Mathf.Max(0.01f, playerEnergy.maxInk);
        float fraction = Mathf.Clamp01(playerEnergy.currentInk / max);

        if (Mathf.Abs(fraction - shownFraction) > 0.001f)
        {
            shownFraction = fraction;
            inkFill.anchorMax = new Vector2(fraction, 1f);       // права межа смуги = скільки чорнила є
            inkFillImage.color = fraction >= 0.999f ? inkFullColor : inkColor;
        }

        int whole = playerEnergy.GetCurrentInkInt();
        if (whole != shownInk)
        {
            shownInk = whole;
            inkNumber.text = whole.ToString();
        }
    }

    void UpdateNextCard()
    {
        CardData next = cards != null ? cards.NextCard : null;
        if (!nextDirty && next == shownNext) return;       // нова карта не з'явилась: нічого міняти
        nextDirty = false;
        shownNext = next;

        nextPanel.SetActive(next != null);
        if (next == null) return;

        Sprite sprite = CardView.SpriteFor(next);
        nextIcon.sprite = sprite;
        nextIcon.enabled = sprite != null;
        nextName.text = next.displayName;
        nextCost.text = next.cost.ToString();
    }

    void UpdateStats()
    {
        statsTimer -= Time.unscaledDeltaTime;
        if (statsTimer > 0f) return;
        statsTimer = 0.25f;

        string units = spawner != null
            ? "Юніти: ти " + spawner.PlayerSpawned + " | ворог " + spawner.EnemySpawned
            : "Юніти: ?";
        string mineWasted = playerEnergy != null ? playerEnergy.WastedInk.ToString("0.0") : "?";
        string theirWasted = ai != null ? ai.WastedInk.ToString("0.0") : "?";
        string enemy = ai != null && ai.NextCard != null
            ? "Ворог: чорнило " + ai.InkInt + " | далі " + ai.NextCard.displayName + " (" + ai.NextCard.cost + ")"
              + " | закл. " + ai.SpellsCast
            : "Ворог: ?";

        statsText.text = units + "     Згаяно: ти " + mineWasted + " | ворог " + theirWasted + "\n" + enemy;
    }

    // Старий напис чорнила (UIManager.InkText) стояв якраз там, де тепер нова шкала. Ховаємо його,
    // але лише якщо нова шкала справді намалювалась.
    void HideOldInkUi()
    {
        if (!hideOldInkText || inkFill == null) return;

        UIManager ui = FindAnyObjectByType<UIManager>();
        if (ui == null) return;
        if (ui.InkText != null) ui.InkText.gameObject.SetActive(false);
        if (ui.InkBar != null) ui.InkBar.gameObject.SetActive(false);
    }

    // ---------- Побудова інтерфейсу ----------

    void Build(Canvas canvas)
    {
        GameObject root = new GameObject("MatchHud_UI", typeof(RectTransform));
        RectTransform rootRt = (RectTransform)root.transform;
        rootRt.SetParent(canvas.transform, false);
        Stretch(rootRt, 0f);
        rootRt.SetAsFirstSibling();            // позаду решти інтерфейсу: карти й екран результату завжди зверху

        Sprite plate = UiKit.Load("plate", PlateBorder);
        if (plate == null) plate = MakePlateSprite();

        // Таймер: по центру вгорі.
        RectTransform timerContent;
        MakePlate(rootRt, "TimerPlate", plate, TopCenter, timerPlateSize, new Vector2(0f, -topMargin), out timerContent);
        timerText = MakeText(timerContent, "TimerText", timerTextSize, FontStyles.Bold, 0.3f);
        timerText.text = "0:00";

        if (showScore) BuildScore(rootRt, plate);

        // Таблиця налагодження: одразу під таймером (F3 вмикає й вимикає).
        RectTransform statsContent;
        Vector2 statsOffset = new Vector2(0f, -(topMargin + timerPlateSize.y + plateGap));
        RectTransform statsRt = MakePlate(rootRt, "DebugPanel", plate, TopCenter, debugSize, statsOffset, out statsContent);
        statsPanel = statsRt.gameObject;
        statsText = MakeText(statsContent, "DebugText", debugFontSize, FontStyles.Normal, 0.15f);
        statsPanel.SetActive(DebugVisible);

        if (showInkBar && playerEnergy != null) BuildInkBar(rootRt, plate);
        if (showNextCard && cards != null) BuildNextCard(rootRt, plate);
        if (showDoubleInk) BuildDoubleInk(rootRt, plate);
    }

    // Позначка ×2 праворуч від шкали чорнила й велике оголошення під таймером. Обидва сховані, доки чорнило звичайне.
    void BuildDoubleInk(RectTransform root, Sprite plate)
    {
        if (showInkBar && playerEnergy != null)
        {
            RectTransform content;
            Vector2 offset = new Vector2(inkBarOffset.x + inkBarSize.x + 6f, inkBarOffset.y);
            RectTransform badge = MakePlate(root, "DoubleInkBadge", plate, BottomLeft,
                                            new Vector2(92f, inkBarSize.y), offset, out content);
            doubleBadge = badge.gameObject;
            doubleBadgeText = MakeText(content, "DoubleInkText", 36f, FontStyles.Bold, 0.3f);
            doubleBadgeText.text = "×2";
            doubleBadgeText.color = doubleInkColor;
            doubleBadge.SetActive(false);
        }

        announceText = MakeText(root, "DoubleInkAnnounce", 46f, FontStyles.Bold, 0.35f);
        announceText.text = "ПОДВІЙНЕ ЧОРНИЛО!";
        announceText.color = doubleInkColor;
        Place(announceText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
              new Vector2(900f, 64f), new Vector2(0f, -(topMargin + timerPlateSize.y + 14f)));
        announceText.gameObject.SetActive(false);
    }

    // Два рахунки по боках таймера: зліва наш (бірюзова вежа), справа ворожий (рожева вежа).
    void BuildScore(RectTransform root, Sprite plate)
    {
        Sprite icon = UiKit.Load("icon_tower");
        float x = timerPlateSize.x * 0.5f + plateGap + scorePlateSize.x * 0.5f;

        for (int side = 0; side < 2; side++)
        {
            bool mine = side == 0;
            RectTransform content;
            MakePlate(root, mine ? "ScoreMine" : "ScoreEnemy", plate, TopCenter, scorePlateSize,
                      new Vector2(mine ? -x : x, -topMargin), out content);

            if (icon != null)
            {
                Image img = UiKit.Picture(content, "TowerIcon", icon, PlateScale);
                img.color = mine ? (Color)UiKit.Teal1 : (Color)UiKit.Rose1;     // біла вежа фарбується кольором команди
                float ax = mine ? 0f : 1f;
                Place(img.rectTransform, new Vector2(ax, 0.5f), new Vector2(ax, 0.5f), new Vector2(ax, 0.5f),
                      icon.rect.size * PlateScale, new Vector2(mine ? 6f : -6f, 0f));
            }

            TMP_Text number = MakeText(content, "ScoreNumber", scoreTextSize, FontStyles.Bold, 0.3f);
            number.text = "0";
            number.color = mine ? (Color)UiKit.Teal2 : (Color)UiKit.Rose2;
            float bx = mine ? 1f : 0f;                          // число стоїть біля краю, протилежного до вежі
            Place(number.rectTransform, new Vector2(bx, 0.5f), new Vector2(bx, 0.5f), new Vector2(0.5f, 0.5f),
                  new Vector2(66f, 50f), new Vector2(mine ? -35f : 35f, 0f));   // pivot по центру: число збільшується від середини
            scoreTexts[side] = number;
        }
    }

    // Шкала чорнила: зліва велика цифра, справа смуга з рисочками (одна рисочка = одна одиниця чорнила).
    void BuildInkBar(RectTransform root, Sprite plate)
    {
        RectTransform content;
        MakePlate(root, "InkPanel", plate, BottomLeft, inkBarSize, inkBarOffset, out content);

        inkNumber = MakeText(content, "InkNumber", 34f, FontStyles.Bold, 0.3f);
        inkNumber.text = "0";
        Place(inkNumber.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
              new Vector2(46f, 0f), Vector2.zero);

        // Смужка в чорнильній рамці (рамку малює темний прямокутник, світліший лежить усередині).
        Image frame = MakeImage(content, "InkFrame", UiKit.Ink);
        Inset(frame.rectTransform, 52f, 0f, 0f, 0f);

        Image back = MakeImage(frame.rectTransform, "InkBack", inkBackColor);
        Inset(back.rectTransform, 3f, 3f, 3f, 3f);

        inkFillImage = MakeImage(back.rectTransform, "InkFill", inkColor);
        inkFill = inkFillImage.rectTransform;
        Inset(inkFill, 0f, 0f, 0f, 0f);                        // ширину потім міняємо через anchorMax.x

        int segments = Mathf.Max(1, Mathf.RoundToInt(playerEnergy.maxInk));
        for (int i = 1; i < segments; i++)
        {
            Image tick = MakeImage(back.rectTransform, "Tick" + i, inkBackColor);
            float x = (float)i / segments;
            Place(tick.rectTransform, new Vector2(x, 0f), new Vector2(x, 1f), new Vector2(0.5f, 0.5f),
                  new Vector2(3f, 0f), Vector2.zero);
        }
    }

    // Підказка «Наступна»: підпис, значок карти, її вартість і назва.
    void BuildNextCard(RectTransform root, Sprite plate)
    {
        RectTransform content;
        RectTransform panel = MakePlate(root, "NextCardPanel", plate, BottomLeft, nextCardSize, nextCardOffset, out content);
        nextPanel = panel.gameObject;

        TMP_Text label = MakeText(content, "NextLabel", 19f, FontStyles.Bold, 0.25f);
        label.text = "Наступна";
        label.color = UiKit.Gold3;
        Place(label.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
              new Vector2(0f, 26f), new Vector2(0f, -1f));

        nextIcon = MakeImage(content, "NextIcon", Color.white);
        nextIcon.preserveAspect = true;
        Place(nextIcon.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
              new Vector2(72f, 72f), new Vector2(0f, -28f));

        nextCost = MakeText(content, "NextCost", 26f, FontStyles.Bold, 0.3f);
        nextCost.color = UiKit.Lav1;
        Place(nextCost.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
              new Vector2(34f, 34f), new Vector2(2f, -26f));

        nextName = MakeText(content, "NextName", 18f, FontStyles.Normal, 0.2f);
        nextName.enableAutoSizing = true;                      // довга назва сама стає дрібнішою
        nextName.fontSizeMin = 11f;
        nextName.fontSizeMax = 18f;
        Place(nextName.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
              new Vector2(0f, 34f), Vector2.zero);
    }

    // Плашка в стилі карт: слива з бронзовою рамкою. Повертає саму плашку, а content = місце для вмісту всередині.
    // anchor = у який кут екрана прив'язати плашку (верх по центру, низ зліва...), offset = відступ від нього.
    RectTransform MakePlate(RectTransform parent, string name, Sprite sprite, Vector2 anchor, Vector2 size,
                            Vector2 offset, out RectTransform content)
    {
        Image frame = UiKit.Frame(parent, name, sprite, PlateScale, size);   // рамка потовщується рівно у PlateScale разів
        RectTransform rt = frame.rectTransform;
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = offset;

        RectTransform inner = UiKit.Rect("Content", rt);
        Inset(inner, PlateInset, PlateInset, PlateInset, PlateInset);
        content = inner;
        return rt;
    }

    TMP_Text MakeText(RectTransform parent, string name, float size, FontStyles style, float outline)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Stretch(rt, 2f);

        TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
        TMP_FontAsset useFont = font != null ? font : (UiKit.Font != null ? UiKit.Font : game.UiFont);
        if (useFont != null) text.font = useFont;
        text.fontSize = size;
        text.fontStyle = style;
        text.alignment = TextAlignmentOptions.Center;
        text.color = textColor;
        text.overflowMode = TextOverflowModes.Overflow;
        text.raycastTarget = false;
        text.outlineWidth = outline;                   // чорнильна обводка: цифри читаються на будь-якому тлі
        text.outlineColor = UiKit.Ink;
        return text;
    }

    // Проста кольорова картинка без спрайта (суцільний прямокутник).
    static Image MakeImage(RectTransform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    // Розтягує об'єкт на весь батьківський, відступивши inset пікселів з усіх боків.
    static void Stretch(RectTransform rt, float inset)
    {
        Inset(rt, inset, inset, inset, inset);
    }

    // Те саме, але з різним відступом з кожного боку.
    static void Inset(RectTransform rt, float left, float bottom, float right, float top)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    // Ставить об'єкт: до яких країв прив'язаний, розмір і зсув від прив'язки.
    static void Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
                      Vector2 size, Vector2 position)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
    }

    // Запасна плашка 21x21 (така сама, як UI/plate.png), якщо файлу немає: чорнильний контур, бронза, золота нитка,
    // скошений край всередині, слива й золоті заклепки по кутах. Розтягується як 9-slice.
    static Sprite MakePlateSprite()
    {
        const int n = 21;
        Color32 ink = UiKit.Ink;
        Color32 bronzeLight = new Color32(0xBC, 0x8C, 0x5C, 0xFF);
        Color32 bronzeMid = new Color32(0x9C, 0x6C, 0x46, 0xFF);
        Color32 gold = new Color32(0xB0, 0x80, 0x28, 0xFF);

        Color32[] px = new Color32[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                int dTop = n - 1 - y;                          // у текстурі y = 0 унизу
                int d = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, dTop));
                bool lit = d == dTop || d == x;                // верхній і лівий край світліші

                Color32 c;
                if (d == 0) c = ink;
                else if (d == 1) c = bronzeLight;
                else if (d == 2) c = bronzeMid;
                else if (d == 3) c = gold;
                else if (d == 4) c = ink;
                else if (d == 5) c = lit ? UiKit.Plum3 : UiKit.Plum1;
                else c = UiKit.Plum2;
                px[y * n + x] = c;
            }
        }

        // Заокруглені кути: найзовніші пікселі прозорі, а наступний по діагоналі чорнильний.
        int[] cut = { 0, 0, 1, 0, 0, 1 };
        for (int k = 0; k < cut.Length; k += 2)
        {
            int dx = cut[k];
            int dy = cut[k + 1];
            px[dy * n + dx] = default(Color32);
            px[dy * n + (n - 1 - dx)] = default(Color32);
            px[(n - 1 - dy) * n + dx] = default(Color32);
            px[(n - 1 - dy) * n + (n - 1 - dx)] = default(Color32);
        }
        px[1 * n + 1] = ink;
        px[1 * n + (n - 2)] = ink;
        px[(n - 2) * n + 1] = ink;
        px[(n - 2) * n + (n - 2)] = ink;

        // Заклепки.
        px[3 * n + 3] = UiKit.Gold4;
        px[3 * n + (n - 4)] = UiKit.Gold4;
        px[(n - 4) * n + 3] = UiKit.Gold4;
        px[(n - 4) * n + (n - 4)] = UiKit.Gold4;

        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.name = "hud_plate";
        tex.filterMode = FilterMode.Point;               // чіткі пікселі
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0,
                             SpriteMeshType.FullRect, new Vector4(PlateBorder, PlateBorder, PlateBorder, PlateBorder));
    }
}
