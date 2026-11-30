using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

/// Вежа й Головна споруда (isMainBuilding). Не рухається, не лікується,
/// стріляє по найближчій наземній чи повітряній цілі в радіусі (розділ 2 плану).
/// Ще керує тим, як споруда руйнується: плавно, без стрибків, з тремтінням, пилом і обвалом.
[RequireComponent(typeof(Health))]
public class Tower : MonoBehaviour, ITargetable
{
    [Header("Сторона й тип")]
    [SerializeField] Team team = Team.Player;
    [SerializeField] bool isMainBuilding;

    [Header("Характеристики (вежа: 1500/60/0.9/5.5, Головна: 3000/80/1.0/6.5)")]
    [SerializeField] float maxHp = 1500f;
    [SerializeField] float damage = 60f;
    [SerializeField] float attackInterval = 0.9f;
    [SerializeField] float attackRange = 5.5f;
    [SerializeField] float bodyRadius = 1f;
    [SerializeField] float hitDelay = 0.15f;
    [SerializeField] Projectile projectilePrefab;   // порожньо = миттєва шкода
    [SerializeField] float projectileSpeed = 12f;

    [Header("Руйнування: 8 спрайтів від цілого (0) до руїн (7)")]
    [SerializeField] SpriteRenderer spriteRenderer;
    [SerializeField] Sprite[] stageSprites;

    [Header("Плавне руйнування")]
    [Tooltip("Папка в Assets/StreamingAssets з готовими кадрами руйнування (frame_0.png, frame_1.png ... і info.txt). Порожньо: Головна споруда гравця бере AtelierRuin, ворожа бере LairRuin, а звичайна вежа шукає папку з таким самим іменем, як у її об'єкта в сцені (наприклад Atelier_LeftTower). Якщо папки немає, споруда руйнується по спрайтах зі списку вище (теж плавно, але з меншою кількістю кадрів)")]
    [SerializeField] string ruinFramesFolder = "";
    [Tooltip("Тільки для звичайних веж із готовими кадрами: на скільки одиниць HP-бар стоїть вище верхівки цілої вежі. 0 = не чіпати, бар лишається там, де його поставили в сцені")]
    [SerializeField] float healthBarGap = 0.3f;
    [Tooltip("Скільки секунд триває остаточний обвал, коли HP впало до нуля")]
    [SerializeField] float collapseTime = 1.6f;

    const float ScanInterval = 0.2f;
    const float HitTolerance = 0.3f;

    // Скільки «станів» між цілою спорудою (0) і останнім станом перед обвалом (6): так намальовано 7 перших картинок.
    const int StandingStages = 6;

    Health health;
    ITargetable target;
    float scanTimer;
    float cooldown;
    bool hitPending;
    float hitTimer;
    ITargetable hitTarget;

    // ---- плавне руйнування ----
    Sprite[] frames;              // усі кадри від цілої споруди до руїн (з файлів або зі спрайтів сцени)
    bool ownsFrames;              // кадри створені тут (з файлів): їх треба прибрати з пам'яті, коли об'єкт зникає
    int standingLast;             // індекс останнього кадру «ще стоїть»; далі йдуть кадри обвалу
    float stepsPerStage;          // скільки кадрів припадає на один стан
    float pos;                    // кадр, який показується зараз (дробове число: між двома сусідніми кадрами)
    Transform visual;             // дочірній об'єкт з двома шарами, саме він тремтить
    SpriteRenderer layerA;        // нижній шар: поточний кадр
    SpriteRenderer layerB;        // другий шар: більше не використовується (вимкнений), лишився з часів перетікання кадрів
    Color baseColor = Color.white;
    float barTop = -1f;           // з info.txt: на скільки одиниць верхівка цілої споруди над пивотом (-1 = не задано)
    int lastStage;                // у якому стані споруда була минулого разу (щоб помітити перехід)
    bool collapseStarted;
    float collapseBurstTimer;
    int collapseBursts;
    float shakeAmp;               // сила тремтіння зараз (одиниць світу), швидко згасає
    float shakeClock;
    Color dustColor;
    Color[] debrisColors;

    public event System.Action<Tower> Destroyed;

    public bool IsMainBuilding { get { return isMainBuilding; } }
    public Health Health { get { return health; } }

    // ---- ITargetable ----
    public TargetMask Kind { get { return TargetMask.Building; } }
    public Team Team { get { return team; } }
    public Vector2 Position { get { return transform.position; } }
    public float Radius { get { return bodyRadius; } }
    public float CurrentHp { get { return health.CurrentHp; } }
    public bool IsDead { get { return health.IsDead; } }
    public void TakeDamage(float amount) { health.TakeDamage(amount); }

    void Awake()
    {
        health = GetComponent<Health>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
    }

    void Start()
    {
        health.Init(maxHp);
        health.Damaged += OnDamaged;
        health.Died += OnDied;
        UnitRegistry.Register(this);
        SetupVisual();
        scanTimer = Random.Range(0f, ScanInterval);
    }

    void Update()
    {
        UpdateVisual();                        // руйнування малюємо й після смерті (обвал), тому до перевірки IsDead

        if (health.IsDead) return;
        float dt = Time.deltaTime;

        cooldown = Mathf.Max(0f, cooldown - dt);

        if (hitPending)
        {
            hitTimer -= dt;
            if (hitTimer <= 0f)
            {
                hitPending = false;
                ApplyHit();
            }
        }

        // Ціль тримаємо, доки вона жива й у радіусі.
        if (target != null && (target.IsDead || UnitRegistry.EdgeDistance(Position, target) > attackRange))
        {
            target = null;
            scanTimer = 0f;
        }

        scanTimer -= dt;
        if (target == null && scanTimer <= 0f)
        {
            scanTimer = ScanInterval;
            target = UnitRegistry.FindNearest(Position, team,
                TargetMask.GroundUnit | TargetMask.AirUnit, attackRange);
        }

        if (target != null && !hitPending && cooldown <= 0f)
        {
            hitPending = true;
            hitTarget = target;
            hitTimer = hitDelay;
            cooldown = attackInterval;
        }
    }

    void ApplyHit()
    {
        ITargetable t = hitTarget;
        hitTarget = null;

        if (health.IsDead || t == null || t.IsDead) return;
        if (UnitRegistry.EdgeDistance(Position, t) > attackRange + HitTolerance) return;

        if (projectilePrefab != null)
        {
            Projectile p = Instantiate(projectilePrefab, transform.position, Quaternion.identity);
            p.Init(t, damage, projectileSpeed);
        }
        else
        {
            t.TakeDamage(damage);
        }
    }

    void OnDamaged(float amount)
    {
        if (frames == null) return;
        // Кожне влучання трохи сіпає споруду: чим більша шкода, тим сильніше (але в межах).
        shakeAmp = Mathf.Max(shakeAmp, Mathf.Min(0.05f, 0.01f + amount / Mathf.Max(1f, maxHp) * 0.5f));
    }

    void OnDied()
    {
        UnitRegistry.Unregister(this);
        if (Destroyed != null) Destroyed(this);   // GameManager підпишеться на це для перемоги
        // Сам обвал малює UpdateVisual: він бачить, що Health.IsDead, і доводить споруду до руїн.
    }

    void OnDestroy()
    {
        UnitRegistry.Unregister(this);

        if (ownsFrames && frames != null)
        {
            foreach (Sprite s in frames)
            {
                if (s == null) continue;
                Texture2D tex = s.texture;
                Destroy(s);
                if (tex != null) Destroy(tex);
            }
        }
    }

    // =====================================================================================
    //                              ПЛАВНЕ РУЙНУВАННЯ
    //
    // Ідея: споруда має багато кадрів від цілої до руїн (кожен наступний трохи зруйнованіший).
    // «Позиція» pos це номер кадру, але дробовий: 12.4 означає «між кадром 12 і 13, на 40% до 13-го».
    // Позиція не стрибає до потрібного значення, а доганяє його з обмеженою швидкістю, тому навіть різке
    // падіння HP програється як швидке, але плавне руйнування через усі проміжні кадри.
    // Показується найближчий до позиції кадр, цілий і непрозорий: споруда не стає «напівпрозорою» під час руйнування.
    // =====================================================================================

    void SetupVisual()
    {
        if (spriteRenderer == null) return;

        // 1) Готові кадри з файлів (вирівняні, з проміжними) або запасний варіант: спрайти зі сцени.
        string folder = ruinFramesFolder;
        if (string.IsNullOrEmpty(folder) && isMainBuilding) folder = team == Team.Player ? "AtelierRuin" : "LairRuin";
        else if (string.IsNullOrEmpty(folder)) folder = gameObject.name;   // звичайна вежа: папка з іменем об'єкта (немає такої папки: тихо беремо спрайти зі сцени)

        int collapseSteps = 1;
        folder = ArtStyle.Folder(folder);                                  // піксельна папка *_px, якщо вона є й стиль піксельний
        if (!string.IsNullOrEmpty(folder)) frames = LoadFrames(folder, out collapseSteps, out barTop);
        ownsFrames = frames != null;

        if (frames == null)
        {
            if (stageSprites == null || stageSprites.Length < 3) return;   // звичайна вежа без стадій: нічого не змінюємо
            frames = stageSprites;
            collapseSteps = 1;
        }

        standingLast = Mathf.Max(1, frames.Length - 1 - collapseSteps);
        stepsPerStage = standingLast / (float)StandingStages;

        // 2) Два шари у спільному дочірньому об'єкті (його ми й трусимо). Старий SpriteRenderer вимикаємо.
        GameObject go = new GameObject("StageVisual");
        visual = go.transform;
        visual.SetParent(spriteRenderer.transform, false);
        baseColor = spriteRenderer.color;
        layerA = MakeLayer("StageA", 0);
        layerB = MakeLayer("StageB", 1);
        spriteRenderer.enabled = false;

        // 3) Кольори пилу й уламків залежать від того, чия це споруда.
        if (team == Team.Player)
        {
            dustColor = new Color(0.66f, 0.6f, 0.52f, 0.55f);
            debrisColors = new Color[]
            {
                new Color(0.45f, 0.4f, 0.36f), new Color(0.72f, 0.32f, 0.22f),
                new Color(0.86f, 0.72f, 0.34f), new Color(0.3f, 0.25f, 0.2f)
            };
        }
        else
        {
            dustColor = new Color(0.34f, 0.3f, 0.37f, 0.6f);
            debrisColors = new Color[]
            {
                new Color(0.16f, 0.14f, 0.18f), new Color(0.3f, 0.27f, 0.33f),
                new Color(0.45f, 0.22f, 0.65f), new Color(0.12f, 0.1f, 0.14f)
            };
        }

        if (ownsFrames) PlaceHealthBar();

        pos = TargetPos();
        lastStage = StageOf(pos);
        ShowFrames();
    }

    // Справжній малюнок вежі набагато вищий за жовтий квадрат-заглушку, тому HP-бар, виставлений для квадрата,
    // опиняється посеред вежі. Піднімаємо його над верхівкою цілої вежі (кадр 0).
    // Головну споруду не чіпаємо: її бар уже налаштований у префабі.
    void PlaceHealthBar()
    {
        if (isMainBuilding || healthBarGap <= 0f) return;
        Canvas barCanvas = GetComponentInChildren<Canvas>();
        if (barCanvas == null) return;
        RectTransform rt = barCanvas.transform as RectTransform;
        if (rt == null) return;

        float top = barTop > 0f ? barTop : frames[0].bounds.max.y;   // від центру вежі (пивота) до її верхівки, у локальних одиницях
        Vector2 p = rt.anchoredPosition;
        p.y = top + healthBarGap;
        rt.anchoredPosition = p;
    }

    SpriteRenderer MakeLayer(string layerName, int orderOffset)
    {
        GameObject go = new GameObject(layerName);
        go.transform.SetParent(visual, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sharedMaterial = spriteRenderer.sharedMaterial;
        sr.sortingLayerID = spriteRenderer.sortingLayerID;
        sr.sortingOrder = spriteRenderer.sortingOrder + orderOffset;   // верхній шар вище, але нижче за HP-бар
        sr.flipX = spriteRenderer.flipX;
        sr.flipY = spriteRenderer.flipY;
        sr.maskInteraction = spriteRenderer.maskInteraction;
        sr.color = baseColor;
        return sr;
    }

    // Куди «прагне» позиція за поточним HP: від кадру 0 (ціла) до останнього кадру «ще стоїть».
    float TargetPos()
    {
        return (1f - health.Fraction) * standingLast;
    }

    // У якому з 7 станів (0..6) знаходиться позиція; після останнього стану це 7 (обвал).
    int StageOf(float p)
    {
        if (p >= standingLast) return StandingStages + 1;
        return Mathf.Min(StandingStages, Mathf.FloorToInt(p / stepsPerStage));
    }

    void UpdateVisual()
    {
        if (frames == null || layerA == null) return;

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);   // справжній час: обвал доігрується навіть після паузи
        int last = frames.Length - 1;

        // ---- швидкість руху позиції (кадрів за секунду) ----
        float targetPos;
        float speed;
        if (health.IsDead)
        {
            targetPos = last;
            if (pos < standingLast)
            {
                // Знесли одним ударом: швидко пролітаємо стани, щоб одразу дійти до обвалу.
                speed = Mathf.Max(10f, (standingLast - pos) / 0.7f);
            }
            else
            {
                // Обвал: починається повільніше й набирає швидкість (споруда «піддається»).
                float span = Mathf.Max(1f, last - standingLast);
                float progress = Mathf.Clamp01((pos - standingLast) / span);
                speed = span / Mathf.Max(0.3f, collapseTime) * Mathf.Lerp(0.5f, 1.5f, progress);
            }
        }
        else
        {
            targetPos = TargetPos();
            float diff = targetPos - pos;
            speed = Mathf.Clamp(Mathf.Abs(diff) * 2.5f, 2f, 10f);   // чим більший розрив, тим швидше (до 10 кадрів/с)
        }

        pos = Mathf.MoveTowards(pos, targetPos, speed * dt);

        // ---- ефекти на переходах між станами ----
        int stage = StageOf(pos);
        if (stage > lastStage)
        {
            if (stage > StandingStages) BeginCollapse();
            else StageBreak();
            lastStage = stage;
        }
        else if (stage < lastStage)
        {
            lastStage = stage;
        }

        if (collapseStarted && collapseBursts > 0)
        {
            collapseBurstTimer -= dt;
            if (collapseBurstTimer <= 0f)
            {
                collapseBurstTimer = 0.22f;
                collapseBursts--;
                SpawnDust(5, 0.1f, 1.5f, 0.4f, 0.1f, 1.1f);
                SpawnDebris(4, 3.5f, 0.2f, 0.7f);
                shakeAmp = Mathf.Max(shakeAmp, 0.06f);
            }
        }

        ShowFrames();
        ApplyShake(dt);
    }

    // Показує один кадр, повністю непрозорий. Раніше два сусідні кадри перетікали один в одного через прозорість,
    // і споруда в момент удару ставала напівпрозорою («блідла»). Тепер кадри просто змінюють один одного:
    // для піксель-арту так і має бути, а колір вежі завжди насичений.
    void ShowFrames()
    {
        int last = frames.Length - 1;
        int index = Mathf.Clamp(Mathf.RoundToInt(pos), 0, last);   // найближчий кадр до дробової позиції pos

        if (layerA.sprite != frames[index]) layerA.sprite = frames[index];

        Color solid = baseColor;
        solid.a = 1f;                                              // жодної прозорості
        layerA.color = solid;
        if (layerB != null) layerB.enabled = false;                // другий шар більше не потрібен
    }

    void ApplyShake(float dt)
    {
        if (visual == null) return;

        // Під час обвалу споруда ще й гуде: невелика тяга, що слабшає до кінця.
        if (collapseStarted && pos < frames.Length - 1)
        {
            float span = Mathf.Max(1f, frames.Length - 1 - standingLast);
            float left = 1f - Mathf.Clamp01((pos - standingLast) / span);
            shakeAmp = Mathf.Max(shakeAmp, 0.07f * left);
        }

        shakeAmp *= Mathf.Exp(-dt * 7f);
        if (shakeAmp < 0.0015f)
        {
            shakeAmp = 0f;
            visual.localPosition = Vector3.zero;
            return;
        }

        shakeClock += dt * 45f;
        float ox = (Mathf.PerlinNoise(shakeClock, 0.37f) - 0.5f) * 2f * shakeAmp;
        float oy = (Mathf.PerlinNoise(7.1f, shakeClock) - 0.5f) * 2f * shakeAmp * 0.6f;
        visual.position = visual.parent.position + new Vector3(ox, oy, 0f);   // зсув у світових одиницях
    }

    // Споруда перейшла в наступний стан: трохи пилу, кілька уламків, поштовх.
    void StageBreak()
    {
        SpawnDust(4, 0.09f, 1.1f, 0.38f, 0.1f, 0.9f);
        SpawnDebris(6, 3f, 0.35f, 0.85f);
        shakeAmp = Mathf.Max(shakeAmp, 0.09f);
    }

    // Початок остаточного обвалу: велика хмара пилу, злива уламків, сильний струс.
    void BeginCollapse()
    {
        collapseStarted = true;
        collapseBursts = 5;
        collapseBurstTimer = 0.22f;
        SpawnDust(22, 0.13f, 2f, 0.45f, 0.08f, 1.3f);
        SpawnDebris(26, 4.5f, 0.15f, 0.85f);
        shakeAmp = Mathf.Max(shakeAmp, 0.2f);
    }

    // Хмаринки пилу вздовж підніжжя споруди.
    void SpawnDust(int count, float sizeK, float life, float spreadK, float heightK, float rise)
    {
        if (layerA == null) return;
        Bounds b = layerA.bounds;
        for (int i = 0; i < count; i++)
        {
            Vector2 p = new Vector2(
                b.center.x + Random.Range(-spreadK, spreadK) * b.size.x,
                b.min.y + b.size.y * (heightK + Random.Range(-0.03f, 0.1f)));
            Vector2 v = new Vector2(Random.Range(-0.8f, 0.8f), Random.Range(0.2f, 1f) * rise);
            float size = b.size.x * sizeK * Random.Range(0.7f, 1.3f);
            PixelFx.Dust(p, dustColor, size, life * Random.Range(0.8f, 1.2f), v, true);
        }
    }

    // Уламки вилітають зі стін на різній висоті й падають.
    void SpawnDebris(int count, float speed, float lowK, float highK)
    {
        if (layerA == null) return;
        Bounds b = layerA.bounds;
        for (int i = 0; i < count; i++)
        {
            Vector2 p = new Vector2(
                b.center.x + Random.Range(-0.28f, 0.28f) * b.size.x,
                b.min.y + b.size.y * Random.Range(lowK, highK));
            Vector2 v = new Vector2(Random.Range(-1f, 1f) * speed, Random.Range(0.4f, 1f) * speed * 1.4f);
            Color c = debrisColors[Random.Range(0, debrisColors.Length)];
            float size = b.size.x * Random.Range(0.012f, 0.028f);
            PixelFx.Debris(p, c, size, Random.Range(0.7f, 0.95f), v, true);
        }
    }

    // ---------- завантаження кадрів з Assets/StreamingAssets/<папка>/ ----------
    // frame_0.png, frame_1.png ... (від цілої споруди до руїн) і info.txt:
    //     ppu=100            скільки пікселів кадру на одиницю світу
    //     pivotx, pivoty     де в кадрі центр оригінальної картинки (0..1)
    //     collapse=6         скільки кадрів займає остаточний обвал (останні кадри)
    // Усі кадри мають однакове полотно й вирівняні між собою, тому споруда не «стрибає» при зміні кадру.
    static Sprite[] LoadFrames(string folder, out int collapseSteps, out float barTopUnits)
    {
        collapseSteps = 1;
        barTopUnits = -1f;
        bool pixel = false;
        float barTopPixels = -1f;
        int sheetCols = 0, cellW = 0, cellH = 0, sheetCount = 0;      // якщо кадри лежать в одній картинці sheet.png
        string dir = Path.Combine(Application.streamingAssetsPath, folder);
        if (!Directory.Exists(dir)) return null;

        float ppu = 100f;
        Vector2 pivot = new Vector2(0.5f, 0.5f);

        string infoPath = Path.Combine(dir, "info.txt");
        if (File.Exists(infoPath))
        {
            foreach (string line in File.ReadAllLines(infoPath))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                float value;
                if (!float.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;

                if (key == "ppu") ppu = Mathf.Max(1f, value);
                else if (key == "pivotx") pivot.x = value;
                else if (key == "pivoty") pivot.y = value;
                else if (key == "collapse") collapseSteps = Mathf.Max(1, Mathf.RoundToInt(value));
                else if (key == "pixel") pixel = value > 0.5f;             // піксельний малюнок: фільтр Point
                else if (key == "sheetcols") sheetCols = Mathf.RoundToInt(value);   // кадри в одній картинці: стовпців, розмір клітинки, кількість
                else if (key == "cellw") cellW = Mathf.RoundToInt(value);
                else if (key == "cellh") cellH = Mathf.RoundToInt(value);
                else if (key == "count") sheetCount = Mathf.RoundToInt(value);
                else if (key == "bartop") barTopPixels = value;            // пікселів від пивота до верхівки цілої споруди
            }
        }

        List<Sprite> list = new List<Sprite>();

        // Усі кадри в одній картинці sheet.png (кадр 0 зліва вгорі, далі вправо й вниз): одна текстура замість десятків файлів.
        string sheetPath = Path.Combine(dir, "sheet.png");
        if (sheetCols > 0 && cellW > 0 && cellH > 0 && sheetCount > 0 && File.Exists(sheetPath))
        {
            Texture2D sheet = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (sheet.LoadImage(File.ReadAllBytes(sheetPath), true))
            {
                sheet.name = "ruin_sheet";
                sheet.filterMode = pixel ? FilterMode.Point : FilterMode.Bilinear;
                sheet.wrapMode = TextureWrapMode.Clamp;
                for (int i = 0; i < sheetCount; i++)
                {
                    int col = i % sheetCols;
                    int row = i / sheetCols;                              // рядки лічимо зверху вниз, а в Unity початок картинки знизу
                    Rect rect = new Rect(col * cellW, sheet.height - (row + 1) * cellH, cellW, cellH);
                    Sprite sp = Sprite.Create(sheet, rect, pivot, ppu, 0, SpriteMeshType.FullRect);
                    sp.name = "ruin_" + i;
                    list.Add(sp);
                }
                if (barTopPixels > 0f) barTopUnits = barTopPixels / ppu;
                return list.ToArray();
            }
            Destroy(sheet);
        }

        for (int i = 0; i < 256; i++)
        {
            string path = Path.Combine(dir, "frame_" + i + ".png");
            if (!File.Exists(path)) break;

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(File.ReadAllBytes(path), true))      // true: після завантаження на відеокарту копію в пам'яті не тримаємо
            {
                Debug.LogWarning("Tower: не вдалося прочитати " + path);
                Destroy(texture);
                break;
            }

            texture.name = "ruin_" + i;
            texture.filterMode = pixel ? FilterMode.Point : FilterMode.Bilinear;   // піксель-арт: чіткі пікселі; звичайний малюнок: м'яке згладжування
            texture.wrapMode = TextureWrapMode.Clamp;

            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                                          pivot, ppu, 0, SpriteMeshType.FullRect);
            sprite.name = "ruin_" + i;
            list.Add(sprite);
        }

        if (list.Count < collapseSteps + 3)
        {
            Debug.LogWarning("Tower: у папці " + dir + " замало кадрів руйнування (" + list.Count + "). Беру спрайти зі сцени.");
            foreach (Sprite s in list) { Texture2D t = s.texture; Destroy(s); Destroy(t); }
            return null;
        }

        if (barTopPixels > 0f) barTopUnits = barTopPixels / ppu;
        return list.ToArray();
    }
}
