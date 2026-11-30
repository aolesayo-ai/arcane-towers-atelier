using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// Нові шкали HP над юнітами й спорудами та літаючі числа шкоди (як у Clash Royale).
///
/// Додавати на сцену нічого не треба: скрипт сам створюється разом зі сценою MainArena.
/// Старі шкали (HealthBar з чорним числом) він не видаляє, а лише вимикає їхній Canvas:
/// з них беремо тільки висоту, на якій шкала стояла.
///
/// Як це працює:
///   1. Раз на 0.1 с дивимось у UnitRegistry: з'явився новий юніт чи споруда, робимо їм нову шкалу.
///   2. Кожен кадр ставимо шкалу над ціллю (світові координати -> координати Canvas) і ширину заливки
///      вибираємо цілою кількістю «пікселів» малюнка, щоб смужка рухалась кроками, як справжній піксель-арт.
///   3. Health.Damaged і Health.Healed запускають блиск шкали, «хвіст» втраченого HP і число, що вилітає вгору.
/// Усе малюється шарами Canvas (Overlay): шкали й числа лежать під картами та екраном результату.
public class BattleBars : MonoBehaviour
{
    // ===== вмикачі =====
    static readonly bool UnitBarsOnlyWhenHurt = true;   // шкала юніта видна лише коли його вже поранено
    static readonly bool TowerNumbers = true;           // маленьке число HP на шкалі вежі
    static readonly bool DamageNumbers = true;          // числа шкоди, що вилітають
    static readonly bool HealNumbers = true;            // зелені числа лікування

    const string SceneName = "MainArena";
    const int Scale = 2;                                 // пікселів Canvas на піксель малюнка
    const int MaxFloaters = 60;
    const float ScanInterval = 0.1f;
    const float MergeWindow = 0.18f;                     // удари, що прийшли майже разом, зливаємо в одне число
    const float FloatLife = 0.9f;
    const float FloatRise = 70f;                         // на скільки пікселів Canvas число злітає вгору

    // ---------- форми шкал (розміри береться з малюнків UI/hp_*.png) ----------
    sealed class BarSpec
    {
        public readonly string sprite;
        public readonly int w, h, innerX, innerY, innerW, innerH;
        public readonly int centerShift;       // на скільки пікселів малюнка зсунути, щоб сама смужка стояла по центру цілі
        public readonly float numberSize;      // 0 = числа немає

        public BarSpec(string sprite, int w, int h, int innerX, int innerY, int innerW, int innerH,
                       int centerShift, float numberSize)
        {
            this.sprite = sprite;
            this.w = w; this.h = h;
            this.innerX = innerX; this.innerY = innerY;
            this.innerW = innerW; this.innerH = innerH;
            this.centerShift = centerShift;
            this.numberSize = numberSize;
        }
    }

    static readonly BarSpec UnitSpec = new BarSpec("hp_unit", 28, 8, 2, 2, 24, 4, 0, 0f);
    static readonly BarSpec TowerSpec = new BarSpec("hp_tower", 46, 11, 2, 2, 42, 7, 0, 15f);
    static readonly BarSpec MainSpec = new BarSpec("hp_main", 78, 13, 12, 2, 64, 9, -5, 18f);

    // Кольори команд: бірюзовий (наші) і рожевий (вороги), світла смужка зверху й темна знизу дають об'єм.
    static readonly Color32 AllyBase = UiKit.Teal1;
    static readonly Color32 AllyLight = UiKit.Teal2;
    static readonly Color32 AllyDark = new Color32(0x3E, 0x78, 0x84, 0xFF);
    static readonly Color32 EnemyBase = UiKit.Rose1;
    static readonly Color32 EnemyLight = UiKit.Rose2;
    static readonly Color32 EnemyDark = new Color32(0xA8, 0x48, 0x68, 0xFF);

    // ---------- шкала однієї цілі ----------
    sealed class Bar
    {
        public BattleBars host;
        public Component owner;
        public Health health;
        public Transform anchor;               // стара шкала: звідси беремо висоту
        public SpriteRenderer body;            // запасний варіант, якщо старої шкали немає
        public BarSpec spec;
        public bool ally;
        public bool isUnit;

        public RectTransform root;
        public RectTransform fillRt;
        public RectTransform trailRt;
        public Image fill;
        public TMP_Text number;
        public Color32 baseColor;

        public float trail = 1f;               // «хвіст»: скільки HP було щойно (частка 0..1)
        public float trailHold;                // скільки ще секунд хвіст стоїть, перш ніж доганяти
        public float flash;                    // блиск від удару 0..1
        public bool wasFlashing;
        public int shownNumber = -1;
        public bool visible = true;
        public Floater last;

        public void OnDamaged(float amount)
        {
            flash = 1f;
            trailHold = 0.35f;
            if (host != null) host.SpawnNumber(this, amount, false);
        }

        public void OnHealed(float amount)
        {
            if (host != null) host.SpawnNumber(this, amount, true);
        }

        public void Unhook()
        {
            if (health == null) return;
            health.Damaged -= OnDamaged;
            health.Healed -= OnHealed;
        }
    }

    // ---------- число, що летить ----------
    sealed class Floater
    {
        public RectTransform rt;
        public TMP_Text text;
        public Bar bar;                        // чия це шкода (щоб зливати лише удари по одній цілі)
        public bool active;
        public bool heal;
        public float age;
        public float x, y;
        public float amount;
    }

    static bool hooked;

    /// true, поки працюють нові шкали: тоді HealthBar одразу ховає свій старий Canvas.
    public static bool ReplacesOldBars { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        hooked = false;
        ReplacesOldBars = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!hooked)
        {
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;   // «Ще раз» перезавантажує сцену: тоді створюємо знову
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
        if (FindAnyObjectByType<BattleBars>() != null) return;
        new GameObject("BattleBars").AddComponent<BattleBars>();
    }

    // ---------- стан ----------
    readonly List<Bar> bars = new List<Bar>();
    readonly HashSet<Component> known = new HashSet<Component>();
    readonly List<Floater> floaters = new List<Floater>();

    Camera cam;
    RectTransform barsRoot;
    RectTransform numbersRoot;
    float scanTimer;

    Sprite unitFrame, towerFrame, mainFrame;

    void Start()
    {
        unitFrame = UiKit.Load(UnitSpec.sprite);
        towerFrame = UiKit.Load(TowerSpec.sprite);
        mainFrame = UiKit.Load(MainSpec.sprite);
        if (unitFrame == null || towerFrame == null || mainFrame == null)
        {
            // Немає малюнків у StreamingAssets/UI: лишаємо старі шкали, нічого не ламаємо.
            Debug.LogWarning("BattleBars: немає UI/hp_unit.png, hp_tower.png або hp_main.png. Лишаються старі шкали HP.");
            enabled = false;
            return;
        }

        Canvas canvas = UiKit.FindOverlayCanvas();
        if (canvas == null)
        {
            Debug.LogWarning("BattleBars: не знайдено головний Canvas (Screen Space - Overlay).");
            enabled = false;
            return;
        }

        if (UiKit.Font == null)
        {
            GameManager game = FindAnyObjectByType<GameManager>();
            if (game != null) UiKit.Font = game.UiFont;       // шрифт сцени, який точно є
        }

        barsRoot = UiKit.Rect("BattleBars_UI", canvas.transform);
        UiKit.Stretch(barsRoot);
        barsRoot.SetAsFirstSibling();                          // позаду карт, плашок і екрана результату

        numbersRoot = UiKit.Rect("DamageNumbers", barsRoot);
        UiKit.Stretch(numbersRoot);

        // Нові шкали працюють: ховаємо всі старі, що вже є на сцені, а ті, що з'являться пізніше
        // (юніти після виходу з карти), сховає сам HealthBar.Awake через ReplacesOldBars.
        ReplacesOldBars = true;
        HealthBar[] olds = FindObjectsByType<HealthBar>();
        for (int i = 0; i < olds.Length; i++)
        {
            Canvas oldCanvas = olds[i].GetComponentInParent<Canvas>();
            if (oldCanvas != null) oldCanvas.enabled = false;
        }
    }

    void OnDestroy()
    {
        for (int i = 0; i < bars.Count; i++) bars[i].Unhook();
        ReplacesOldBars = false;
    }

    void LateUpdate()
    {
        if (barsRoot == null) return;

        if (cam == null) cam = Camera.main != null ? Camera.main : FindAnyObjectByType<Camera>();
        if (cam == null) return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

        scanTimer -= dt;
        if (scanTimer <= 0f)
        {
            scanTimer = ScanInterval;
            ScanForNew();
        }

        Vector2 canvasSize = barsRoot.rect.size;
        float kx = canvasSize.x / Mathf.Max(1, Screen.width);
        float ky = canvasSize.y / Mathf.Max(1, Screen.height);

        for (int i = bars.Count - 1; i >= 0; i--)
        {
            Bar b = bars[i];
            if (b.owner == null || b.health == null)
            {
                RemoveBar(i);
                continue;
            }
            UpdateBar(b, dt, kx, ky, canvasSize.y);
        }

        UpdateFloaters(dt);
    }

    // ---------- нові цілі ----------

    void ScanForNew()
    {
        IReadOnlyList<ITargetable> all = UnitRegistry.All;
        for (int i = 0; i < all.Count; i++)
        {
            Component c = all[i] as Component;                 // і Unit, і Tower це компоненти
            if (c == null || known.Contains(c)) continue;

            Unit unit = c as Unit;
            if (unit != null)
            {
                known.Add(c);
                AddBar(c, unit.Health, unit.Team == Team.Player, UnitSpec, unitFrame, true);
                continue;
            }

            Tower tower = c as Tower;
            if (tower != null)
            {
                known.Add(c);
                if (tower.IsMainBuilding) AddBar(c, tower.Health, tower.Team == Team.Player, MainSpec, mainFrame, false);
                else AddBar(c, tower.Health, tower.Team == Team.Player, TowerSpec, towerFrame, false);
            }
        }
    }

    void AddBar(Component owner, Health health, bool ally, BarSpec spec, Sprite frameSprite, bool isUnit)
    {
        if (health == null) return;

        Bar b = new Bar();
        b.host = this;
        b.owner = owner;
        b.health = health;
        b.spec = spec;
        b.ally = ally;
        b.isUnit = isUnit;
        b.baseColor = ally ? AllyBase : EnemyBase;
        b.body = owner.GetComponentInChildren<SpriteRenderer>();

        // Стару шкалу ховаємо, але її Transform лишається: з нього беремо висоту.
        HealthBar old = owner.GetComponentInChildren<HealthBar>(true);
        if (old != null)
        {
            b.anchor = old.transform;
            Canvas oldCanvas = old.GetComponentInParent<Canvas>();
            if (oldCanvas != null) oldCanvas.enabled = false;
        }

        // Картинки: рамка, «хвіст», заливка (зі світлою смужкою зверху й темною знизу), число.
        b.root = UiKit.Rect("Bar", barsRoot);
        b.root.anchorMin = b.root.anchorMax = Vector2.zero;
        b.root.pivot = new Vector2(0.5f, 0.5f);
        b.root.sizeDelta = new Vector2(spec.w * Scale, spec.h * Scale);
        b.root.SetSiblingIndex(0);                             // шкали під числами шкоди

        UiKit.Picture(b.root, "Frame", frameSprite, Scale);

        Image trailImage = UiKit.Solid(b.root, "Trail", UiKit.Cream);
        b.trailRt = trailImage.rectTransform;
        PlaceInner(b.trailRt, spec);

        b.fill = UiKit.Solid(b.root, "Fill", b.baseColor);
        b.fillRt = b.fill.rectTransform;
        PlaceInner(b.fillRt, spec);

        int lightRows = spec.innerH >= 9 ? 2 : 1;
        Image light = UiKit.Solid(b.fillRt, "Light", ally ? AllyLight : EnemyLight);
        Band(light.rectTransform, true, lightRows * Scale);
        Image dark = UiKit.Solid(b.fillRt, "Dark", ally ? AllyDark : EnemyDark);
        Band(dark.rectTransform, false, Scale);

        if (spec.numberSize > 0f && TowerNumbers)
        {
            TMP_Text t = UiKit.Label(b.root, "Hp", "", spec.numberSize, UiKit.Cream,
                                     TextAlignmentOptions.Center, FontStyles.Bold);
            t.outlineWidth = 0.3f;
            t.outlineColor = UiKit.Ink;
            RectTransform tr = t.rectTransform;
            tr.anchorMin = tr.anchorMax = Vector2.zero;
            tr.pivot = new Vector2(0.5f, 0.5f);
            tr.sizeDelta = new Vector2(spec.innerW * Scale, spec.innerH * Scale + 10f);
            tr.anchoredPosition = new Vector2((spec.innerX + spec.innerW * 0.5f) * Scale,
                                              (spec.innerY + spec.innerH * 0.5f) * Scale);
            b.number = t;
        }

        health.Damaged += b.OnDamaged;
        health.Healed += b.OnHealed;

        b.visible = false;
        b.root.gameObject.SetActive(false);                    // перший кадр UpdateBar сам вирішить, чи показувати
        bars.Add(b);
    }

    static void PlaceInner(RectTransform rt, BarSpec spec)
    {
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = Vector2.zero;
        rt.anchoredPosition = new Vector2(spec.innerX * Scale, spec.innerY * Scale);
        rt.sizeDelta = new Vector2(spec.innerW * Scale, spec.innerH * Scale);
    }

    // Смужка на всю ширину заливки: угорі (top = true) або внизу, заданої висоти.
    static void Band(RectTransform rt, bool top, float height)
    {
        float y = top ? 1f : 0f;
        rt.anchorMin = new Vector2(0f, y);
        rt.anchorMax = new Vector2(1f, y);
        rt.pivot = new Vector2(0.5f, y);
        rt.sizeDelta = new Vector2(0f, height);
        rt.anchoredPosition = Vector2.zero;
    }

    void RemoveBar(int index)
    {
        Bar b = bars[index];
        b.Unhook();
        if (b.owner != null) known.Remove(b.owner);
        else known.RemoveWhere(IsDestroyed);                   // власник уже знищений: прибираємо його зі списку відомих
        b.last = null;                                         // число, що ще летить, доліта само: шкала йому не потрібна
        if (b.root != null) Destroy(b.root.gameObject);
        bars.RemoveAt(index);
    }

    static bool IsDestroyed(Component c)
    {
        return c == null;
    }

    // ---------- оновлення шкали ----------

    void UpdateBar(Bar b, float dt, float kx, float ky, float canvasHeight)
    {
        Health health = b.health;
        float max = Mathf.Max(0.01f, health.MaxHp);
        float frac = Mathf.Clamp01(health.CurrentHp / max);

        bool show = !health.IsDead;
        if (show && b.isUnit && UnitBarsOnlyWhenHurt && frac >= 0.999f) show = false;

        if (show != b.visible)
        {
            b.visible = show;
            b.root.gameObject.SetActive(show);
        }
        if (!show) return;

        // Де шкала: над ціллю. x беремо від власника, висоту від старої шкали.
        Vector2 cp = CanvasPoint(b, kx, ky);
        float x = Mathf.Round((cp.x + b.spec.centerShift * Scale) / Scale) * Scale;
        float y = Mathf.Round(cp.y / Scale) * Scale;
        float limit = canvasHeight - b.spec.h * Scale * 0.5f - 4f;      // не вилазимо за верх екрана
        if (y > limit) y = limit;
        b.root.anchoredPosition = new Vector2(x, y);

        // Заливка: ціла кількість «пікселів» малюнка, щоб смужка рухалась кроками.
        int fillPx = Mathf.RoundToInt(frac * b.spec.innerW);
        if (frac > 0f && fillPx < 1) fillPx = 1;
        b.fillRt.sizeDelta = new Vector2(fillPx * Scale, b.spec.innerH * Scale);

        // «Хвіст»: показує, скільки HP щойно втрачено, трохи стоїть і тоді доганяє заливку.
        if (b.trail < frac)
        {
            b.trail = frac;
        }
        else if (b.trailHold > 0f)
        {
            b.trailHold -= dt;
        }
        else
        {
            b.trail = Mathf.MoveTowards(b.trail, frac, dt * 1.1f);
        }
        int trailPx = Mathf.Clamp(Mathf.CeilToInt(b.trail * b.spec.innerW), fillPx, b.spec.innerW);
        b.trailRt.sizeDelta = new Vector2(trailPx * Scale, b.spec.innerH * Scale);

        // Блиск від удару: заливка на мить біліє.
        if (b.flash > 0f || b.wasFlashing)
        {
            b.flash = Mathf.MoveTowards(b.flash, 0f, dt * 6f);
            b.wasFlashing = b.flash > 0f;
            b.fill.color = Color.Lerp((Color)b.baseColor, Color.white, b.flash * 0.85f);
        }

        if (b.number != null)
        {
            int whole = Mathf.CeilToInt(health.CurrentHp);
            if (whole != b.shownNumber)
            {
                b.shownNumber = whole;
                b.number.text = whole.ToString();
            }
        }
    }

    // Центр шкали у координатах Canvas (початок у лівому нижньому куті).
    Vector2 CanvasPoint(Bar b, float kx, float ky)
    {
        Vector3 p = b.owner.transform.position;
        float worldY;
        if (b.anchor != null) worldY = b.anchor.position.y;
        else if (b.body != null) worldY = b.body.bounds.max.y + 0.25f;
        else worldY = p.y + 1.2f;

        Vector3 sp = cam.WorldToScreenPoint(new Vector3(p.x, worldY, p.z));
        return new Vector2(sp.x * kx, sp.y * ky);
    }

    // ---------- числа шкоди ----------

    void SpawnNumber(Bar b, float amount, bool heal)
    {
        if (amount <= 0.01f || cam == null || numbersRoot == null) return;
        if (heal ? !HealNumbers : !DamageNumbers) return;

        // Удари, що прилетіли майже одночасно, зливаємо в одне число: так екран не засипає цифрами.
        Floater f = b.last;
        if (f != null && f.active && f.bar == b && f.heal == heal && f.age < MergeWindow)
        {
            f.amount += amount;
            f.age = Mathf.Min(f.age, 0.05f);                   // число ще раз «підстрибує»
            StyleFloater(f, b.ally);
            return;
        }

        Vector2 canvasSize = barsRoot.rect.size;
        Vector2 cp = CanvasPoint(b, canvasSize.x / Mathf.Max(1, Screen.width), canvasSize.y / Mathf.Max(1, Screen.height));

        f = GetFloater();
        f.active = true;
        f.bar = b;
        f.heal = heal;
        f.age = 0f;
        f.amount = amount;
        f.x = cp.x + Random.Range(-16f, 16f);
        f.y = cp.y + b.spec.h * Scale * 0.5f + 8f;
        f.rt.gameObject.SetActive(true);
        StyleFloater(f, b.ally);
        PoseFloater(f, 0f);
        b.last = f;
    }

    // Розмір і колір за величиною удару та тим, чия це ціль: золотистий по ворогах, рожевий по наших, зелений для лікування.
    static void StyleFloater(Floater f, bool targetIsAlly)
    {
        int shown = Mathf.Max(1, Mathf.RoundToInt(f.amount));
        f.text.text = f.heal ? "+" + shown : shown.ToString();
        f.text.fontSize = Mathf.Clamp(24f + f.amount * 0.14f, 24f, 46f);
        Color c = f.heal ? (Color)UiKit.Mint2 : (targetIsAlly ? (Color)UiKit.Rose2 : (Color)UiKit.Gold3);
        c.a = 1f;
        f.text.color = c;
    }

    Floater GetFloater()
    {
        for (int i = 0; i < floaters.Count; i++)
        {
            if (!floaters[i].active) return floaters[i];
        }

        if (floaters.Count < MaxFloaters)
        {
            Floater created = new Floater();
            created.text = UiKit.Label(numbersRoot, "Num", "", 28f, UiKit.Gold3,
                                       TextAlignmentOptions.Center, FontStyles.Bold);
            created.text.outlineWidth = 0.32f;                // товста чорнильна обводка, як у Clash Royale
            created.text.outlineColor = UiKit.Ink;
            created.rt = created.text.rectTransform;
            created.rt.anchorMin = created.rt.anchorMax = Vector2.zero;
            created.rt.pivot = new Vector2(0.5f, 0.5f);
            created.rt.sizeDelta = new Vector2(240f, 80f);
            floaters.Add(created);
            return created;
        }

        // Усі зайняті: забираємо найстаріше число.
        Floater oldest = floaters[0];
        for (int i = 1; i < floaters.Count; i++)
        {
            if (floaters[i].age > oldest.age) oldest = floaters[i];
        }
        return oldest;
    }

    void UpdateFloaters(float dt)
    {
        for (int i = 0; i < floaters.Count; i++)
        {
            Floater f = floaters[i];
            if (!f.active) continue;

            f.age += dt;
            if (f.age >= FloatLife)
            {
                f.active = false;
                f.rt.gameObject.SetActive(false);
                continue;
            }
            PoseFloater(f, f.age);
        }
    }

    // Положення, розмір і прозорість числа в момент age: спершу «підстрибує», потім злітає й гасне.
    static void PoseFloater(Floater f, float age)
    {
        float t = age / FloatLife;

        float rise = 1f - (1f - t) * (1f - t) * (1f - t);        // швидко стартує, під кінець майже стоїть
        f.rt.anchoredPosition = new Vector2(f.x, f.y + rise * FloatRise);

        float pop = Mathf.Clamp01(age / 0.14f);
        float scale = Mathf.Lerp(1.55f, 1f, 1f - (1f - pop) * (1f - pop));
        f.rt.localScale = new Vector3(scale, scale, 1f);

        if (t > 0.65f) f.text.alpha = Mathf.Clamp01(1f - (t - 0.65f) / 0.35f);
    }
}
