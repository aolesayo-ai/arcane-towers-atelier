using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Жива атмосфера арени: птахи, метелики, листя й пелюстки, що падають, пилинки світла в променях,
/// блискотіння течії річки, квіти й гойдання дерев. Усе суто декоративне: без зіткнень, на геймплей не впливає.
///
/// Додавати на сцену нічого не треба: скрипт сам створюється, коли завантажується сцена MainArena
/// (RuntimeInitializeOnLoadMethod), тому працює й після рестарту матчу.
/// Картинки лежать у Assets/StreamingAssets/Ambient/ (якщо папки немає, нічого не відбувається).
/// Окремий ефект можна вимкнути, поставивши false у списку «вмикачі» нижче.
public class AmbientLife : MonoBehaviour
{
    // ===== вмикачі =====
    static readonly bool UseFoliage = true;       // гойдання листя дерев і живоплотів
    static readonly bool UseFlowers = true;       // квіти, що хитаються на вітрі
    static readonly bool UseRiver = true;         // блискотіння течії й листочки на воді
    static readonly bool UseButterflies = true;   // метелики над галявинами
    static readonly bool UseFallingLeaves = true; // листя й пелюстки, що падають
    static readonly bool UseMotes = true;         // пилинки світла в сонячних променях
    static readonly bool UseBirds = true;         // птахи, що пролітають небом

    const string SceneName = "MainArena";
    const string FolderName = "Ambient";

    // Порядок малювання (sortingOrder): фон має -10, юніти 500 і вище, спеціальні ефекти (PixelFx) 850.
    const int OrderRiver = -9;
    const int OrderFoliage = -8;
    const int OrderFlowers = -7;
    const int OrderRiverLeaf = -6;
    const int OrderButterfly = 820;
    const int OrderMote = 825;
    const int OrderLeaf = 830;
    const int OrderBird = 840;

    // Видима частина арени (світові координати).
    const float ViewLeft = -17.5f;
    const float ViewRight = 17.5f;
    const float SkyTop = 7.2f;
    const float GroundBottom = -6.4f;

    // ---------- запуск: сам створюється разом зі сценою ----------
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!hooked)
        {
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;   // рестарт матчу перезавантажує сцену: тоді створюємо знову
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
        if (FindAnyObjectByType<AmbientLife>() != null) return;
        new GameObject("AmbientLife").AddComponent<AmbientLife>();
    }

    // ---------- спільне ----------
    string dir;
    bool usePx;                                            // піксельні картинки (папка Ambient_px), коли стиль піксельний
    float clock;                                           // власний годинник (не зупиняється на паузі)
    Material sharedMaterial;                               // матеріал фону: щоб малюнки виглядали так само
    int sortingLayerId;
    readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

    void Start()
    {
        dir = Path.Combine(Application.streamingAssetsPath, FolderName);
        string pxDir = Path.Combine(Application.streamingAssetsPath, FolderName + "_px");
        usePx = ArtStyle.Pixel && Directory.Exists(pxDir);
        if (usePx) dir = pxDir;
        if (!Directory.Exists(dir))
        {
            Debug.LogWarning("AmbientLife: немає папки " + dir + ", атмосфера вимкнена.");
            enabled = false;
            return;
        }

        FindBackgroundSettings();

        if (UseFoliage) InitFoliage();
        if (UseFlowers) InitFlowers();
        if (UseRiver) InitRiver();
        if (UseButterflies) InitButterflies();
        if (UseFallingLeaves) InitLeaves();
        if (UseMotes) InitMotes();
        if (UseBirds) InitBirds();
    }

    void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        clock += dt;

        if (foliage.Count > 0) TickFoliage();
        if (flowers.Count > 0) TickFlowers();
        TickRiver(dt);
        TickButterflies(dt);
        TickLeaves(dt);
        TickMotes(dt);
        TickBirds(dt);
    }

    // Знаходить картинку фону (найнижчий порядок малювання й дуже широка), щоб узяти її матеріал.
    void FindBackgroundSettings()
    {
        SpriteRenderer[] all = FindObjectsByType<SpriteRenderer>();
        SpriteRenderer best = null;
        for (int i = 0; i < all.Length; i++)
        {
            SpriteRenderer sr = all[i];
            if (sr == null || sr.sprite == null) continue;
            if (sr.bounds.size.x < 20f) continue;
            if (best == null || sr.sortingOrder < best.sortingOrder) best = sr;
        }
        if (best != null)
        {
            sharedMaterial = best.sharedMaterial;
            sortingLayerId = best.sortingLayerID;
        }
    }

    Texture2D LoadTexture(string path)
    {
        if (!File.Exists(path)) return null;
        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(File.ReadAllBytes(path), true))   // true: копію в пам'яті не тримаємо
        {
            Destroy(tex);
            return null;
        }
        // Піксельні картинки малюємо чітко (Point); світлові ефекти (смужки на воді, сяйво) лишаються м'якими.
        tex.filterMode = usePx && !IsLightEffect(Path.GetFileName(path)) ? FilterMode.Point : FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        return tex;
    }

    static bool IsLightEffect(string file)
    {
        return file.StartsWith("streak_") || file.StartsWith("glow");
    }

    // Один файл = один спрайт (null, якщо файла немає: тоді відповідний ефект просто не вмикається).
    Sprite LoadSprite(string name, float ppu, Vector2 pivot)
    {
        Sprite s;
        if (sprites.TryGetValue(name, out s)) return s;

        s = null;
        Texture2D tex = LoadTexture(Path.Combine(dir, name + ".png"));
        if (tex != null && usePx && !IsLightEffect(name)) ppu = ArtStyle.PixelsPerUnit;   // піксельні малюнки вже зменшені до 27 пікселів на одиницю
        if (tex != null)
            s = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), pivot, ppu, 0, SpriteMeshType.FullRect);
        sprites[name] = s;
        return s;
    }

    Sprite[] LoadSet(string prefix, int count, float ppu, Vector2 pivot)
    {
        Sprite[] set = new Sprite[count];
        for (int i = 0; i < count; i++)
        {
            set[i] = LoadSprite(prefix + i, ppu, pivot);
            if (set[i] == null) return null;
        }
        return set;
    }

    SpriteRenderer MakeRenderer(string objectName, Sprite sprite, int order)
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingOrder = order;
        sr.sortingLayerID = sortingLayerId;
        if (sharedMaterial != null) sr.sharedMaterial = sharedMaterial;
        return sr;
    }

    static float Num(string s)
    {
        return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    static float Smooth(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    // =====================================================================================
    //  1. ГОЙДАННЯ ДЕРЕВ. У файлі foliage.png лежать шматочки самого фону (листя крон і живоплотів).
    //  Ми кладемо їх точно поверх такого ж місця фону й трошки зсуваємо хвилею вітру.
    //  Зсув дуже малий, тому під шматочком видно ту саму картинку, і кронa просто «дихає».
    //  Стовбури не рухаються: в атлас потрапило лише зелене листя.
    // =====================================================================================
    class Sway
    {
        public Transform t;
        public Vector2 home;
        public float phase;     // зсув хвилі за місцем: вітер біжить кроною
        public float amp;       // розмах (одиниць світу)
    }

    readonly List<Sway> foliage = new List<Sway>();

    void InitFoliage()
    {
        string txt = Path.Combine(dir, "foliage.txt");
        Texture2D tex = LoadTexture(Path.Combine(dir, "foliage.png"));
        if (tex == null || !File.Exists(txt)) return;

        float ppu = 100f;
        foreach (string line in File.ReadAllLines(txt))
        {
            string l = line.Trim();
            if (l.Length == 0 || l.StartsWith("#")) continue;
            if (l.StartsWith("ppu=")) { ppu = Num(l.Substring(4)); continue; }

            string[] p = l.Split(new char[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (p.Length < 6) continue;
            float x = Num(p[0]), yTop = Num(p[1]), w = Num(p[2]), h = Num(p[3]);
            float wx = Num(p[4]), wy = Num(p[5]);

            // У файлі рядки лічаться зверху вниз, а в Unity початок картинки знизу.
            Rect rect = new Rect(x, tex.height - yTop - h, w, h);
            Sprite sprite = Sprite.Create(tex, rect, Center, ppu, 0, SpriteMeshType.FullRect);
            SpriteRenderer sr = MakeRenderer("Foliage", sprite, OrderFoliage);
            sr.transform.position = new Vector3(wx, wy, 0f);

            Sway s = new Sway();
            s.t = sr.transform;
            s.home = new Vector2(wx, wy);
            s.phase = Mathf.PI * 2f * (0.28f * wx - 0.16f * wy);
            s.amp = wy > 1f ? 0.045f : 0.03f;               // верхівки дерев хитає сильніше, ніж нижні кущі
            foliage.Add(s);
        }
    }

    void TickFoliage()
    {
        float gust = 0.65f + 0.35f * Mathf.Sin(clock * 0.5f);   // вітер то сильніший, то слабший
        for (int i = 0; i < foliage.Count; i++)
        {
            Sway s = foliage[i];
            float a = clock * 1.7f + s.phase;
            float dx = s.amp * gust * Mathf.Sin(a);
            float dy = s.amp * gust * 0.35f * Mathf.Cos(a * 0.9f);
            s.t.position = new Vector3(s.home.x + dx, s.home.y + dy, 0f);
        }
    }

    // =====================================================================================
    //  2. КВІТИ. Кілька пучків квітів на галявинах; хитаються довкола кореня.
    // =====================================================================================
    class Flower
    {
        public Transform t;
        public float phase;
        public float amp;
    }

    readonly List<Flower> flowers = new List<Flower>();

    // x, y, номер малюнка (0..4)
    static readonly float[,] FlowerSpots =
    {
        { -6.9f, -3.2f, 0 }, { -7.5f, -4.8f, 3 }, { -5.6f, -3.4f, 1 }, { -4.6f, -4.9f, 2 }, { -3.4f, -3.1f, 4 },
        { -2.5f, -5.1f, 0 }, { -6.1f, -5.5f, 3 }, { -2.7f, -3.9f, 1 }, { -1.9f, -4.8f, 2 },
        { -6.2f,  0.4f, 4 }, { -5.2f, -0.5f, 0 }, { -3.1f,  0.8f, 3 }, { -4.2f,  0.5f, 1 }, { -2.4f, -0.6f, 2 },
        { -3.6f,  4.3f, 0 }, { -8.2f,  4.8f, 3 }, { -3.2f,  5.0f, 1 }, { -2.2f,  3.6f, 2 }, { -4.5f,  5.7f, 4 },
        { -1.8f,  5.4f, 4 }, { -3.4f,  2.9f, 3 }
    };

    void InitFlowers()
    {
        Sprite[] set = LoadSet("flower_", 5, 100f, new Vector2(0.5f, 0.05f));
        if (set == null) return;

        for (int i = 0; i < FlowerSpots.GetLength(0); i++)
        {
            int variant = Mathf.Clamp((int)FlowerSpots[i, 2], 0, set.Length - 1);
            SpriteRenderer sr = MakeRenderer("Flower", set[variant], OrderFlowers);
            float size = Random.Range(0.75f, 1.05f);
            sr.transform.position = new Vector3(FlowerSpots[i, 0], FlowerSpots[i, 1], 0f);
            sr.transform.localScale = new Vector3(size * (Random.value < 0.5f ? 1f : -1f), size, 1f);

            Flower f = new Flower();
            f.t = sr.transform;
            f.phase = Random.value * Mathf.PI * 2f;
            f.amp = Random.Range(3f, 5.5f);                  // градусів
            flowers.Add(f);
        }
    }

    void TickFlowers()
    {
        float gust = 0.7f + 0.3f * Mathf.Sin(clock * 0.5f + 1f);
        for (int i = 0; i < flowers.Count; i++)
        {
            Flower f = flowers[i];
            float angle = f.amp * gust * Mathf.Sin(clock * 1.9f + f.phase);
            f.t.rotation = Quaternion.Euler(0f, 0f, angle);
        }
    }

    // =====================================================================================
    //  3. РІЧКА. Течія намальована на фоні, тому зверху пускаємо світлі смужки, що пливуть униз
    //  уздовж русла, і кілька листочків. Русло задане таблицею: центр і півширина на кожні 0.5 одиниці.
    //  Під мостами смужки й листочки зникають (міст теж частина фону й має лишатися зверху).
    // =====================================================================================
    static readonly float[] RiverY =
        { 6.5f, 6.0f, 5.5f, 5.0f, 4.5f, 4.0f, 3.5f, 3.0f, 2.5f, 2.0f, 1.5f, 1.0f, 0.5f, 0.0f,
          -0.5f, -1.0f, -1.5f, -2.0f, -2.5f, -3.0f, -3.5f, -4.0f, -4.5f, -5.0f, -5.5f, -6.0f, -6.5f };
    static readonly float[] RiverX =
        { 0.36f, 0.28f, 0.27f, 0.30f, 0.35f, 0.42f, 0.52f, 0.59f, 0.56f, 0.49f, 0.41f, 0.31f, 0.16f, 0.02f,
          -0.03f, 0.01f, 0.08f, 0.10f, 0.09f, 0.07f, 0.02f, -0.06f, -0.11f, -0.08f, 0.03f, 0.23f, 0.49f };
    static readonly float[] RiverHalf =
        { 0.31f, 0.40f, 0.43f, 0.43f, 0.42f, 0.40f, 0.39f, 0.38f, 0.37f, 0.35f, 0.32f, 0.32f, 0.35f, 0.35f,
          0.34f, 0.35f, 0.35f, 0.34f, 0.33f, 0.33f, 0.38f, 0.50f, 0.59f, 0.62f, 0.61f, 0.61f, 0.70f };

    // Мости: проміжки по y, де води не видно.
    static readonly float[] BridgeLow = { 1.15f, -2.85f };
    static readonly float[] BridgeHigh = { 2.5f, -1.5f };

    // Табличне значення на висоті y (лінійна інтерполяція між рядками таблиці).
    static float RiverValue(float[] table, float y)
    {
        float f = Mathf.Clamp((6.5f - y) / 0.5f, 0f, table.Length - 1.001f);
        int i = (int)f;
        return Mathf.Lerp(table[i], table[i + 1], f - i);
    }

    // 1 = вода відкрита, 0 = під мостом (плавно зникаємо на підході).
    static float RiverVisibility(float y)
    {
        float v = 1f;
        for (int i = 0; i < BridgeLow.Length; i++)
        {
            float d = Mathf.Max(BridgeLow[i] - y, y - BridgeHigh[i]);   // відстань до моста: < 0 означає «над мостом»
            v = Mathf.Min(v, Smooth((d + 0.05f) / 0.35f));
        }
        return v;
    }

    class Flow
    {
        public SpriteRenderer sr;
        public float y;
        public float lane;         // -1..1: де впоперек русла
        public float speed;
        public float age;
        public float life;
        public float length;
        public float width;
        public float alpha;
        public bool isLeaf;
        public float spin;
        public float wobble;
    }

    readonly List<Flow> flows = new List<Flow>();
    Sprite[] streakSprites;
    Sprite[] riverLeafSprites;
    float streakTimer;
    float riverLeafTimer = 2f;

    void InitRiver()
    {
        streakSprites = LoadSet("streak_", 2, 100f, Center);
        riverLeafSprites = LoadSet("leaf_", 5, 100f, Center);
        // перший набір смужок одразу, щоб річка не була порожньою на старті
        if (streakSprites != null)
            for (int i = 0; i < 9; i++) SpawnStreak(Random.Range(-6f, 6f));
    }

    void SpawnStreak(float y)
    {
        Flow f = new Flow();
        f.sr = MakeRenderer("Streak", streakSprites[Random.Range(0, streakSprites.Length)], OrderRiver);
        f.y = y;
        f.lane = Random.Range(-0.8f, 0.8f);
        f.speed = Random.Range(0.7f, 1.3f);
        f.life = Random.Range(2.8f, 4.6f);
        f.length = Random.Range(0.35f, 0.8f);
        f.width = Random.Range(0.6f, 1.0f);
        f.alpha = Random.Range(0.35f, 0.65f);
        flows.Add(f);
    }

    void SpawnRiverLeaf()
    {
        Flow f = new Flow();
        f.sr = MakeRenderer("RiverLeaf", riverLeafSprites[Random.Range(0, riverLeafSprites.Length)], OrderRiverLeaf);
        f.isLeaf = true;
        f.y = 6.4f;
        f.lane = Random.Range(-0.6f, 0.6f);
        f.speed = Random.Range(0.35f, 0.55f);
        f.life = 40f;
        f.length = Random.Range(0.4f, 0.55f);
        f.width = 1f;
        f.alpha = 1f;
        f.spin = Random.Range(-25f, 25f);
        f.wobble = Random.value * Mathf.PI * 2f;
        flows.Add(f);
    }

    void TickRiver(float dt)
    {
        if (streakSprites != null)
        {
            streakTimer -= dt;
            if (streakTimer <= 0f && flows.Count < 40)
            {
                streakTimer = Random.Range(0.25f, 0.5f);
                SpawnStreak(Random.Range(-6f, 6.3f));
            }
        }

        if (riverLeafSprites != null)
        {
            riverLeafTimer -= dt;
            if (riverLeafTimer <= 0f)
            {
                riverLeafTimer = Random.Range(7f, 12f);
                SpawnRiverLeaf();
            }
        }

        for (int i = flows.Count - 1; i >= 0; i--)
        {
            Flow f = flows[i];
            f.age += dt;
            f.y -= f.speed * dt;
            if (f.sr == null || f.age >= f.life || f.y < -6.5f)
            {
                if (f.sr != null) Destroy(f.sr.gameObject);
                flows.RemoveAt(i);
                continue;
            }

            float x = RiverValue(RiverX, f.y) + f.lane * RiverValue(RiverHalf, f.y);
            float slope = (RiverValue(RiverX, f.y - 0.25f) - RiverValue(RiverX, f.y + 0.25f)) / -0.5f;   // dx/dy
            float visible = RiverVisibility(f.y);
            f.sr.transform.position = new Vector3(x, f.y, 0f);

            if (f.isLeaf)
            {
                // листочок лежить на воді: повільно крутиться й погойдується
                float angle = f.age * f.spin + Mathf.Sin(f.age * 1.3f + f.wobble) * 18f;
                f.sr.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                f.sr.transform.localScale = new Vector3(f.length, f.length, 1f);
                f.sr.color = new Color(1f, 1f, 1f, visible * Smooth(f.age / 1.5f));
            }
            else
            {
                // смужка тягнеться вздовж течії, з'являється й гасне
                float fade = Mathf.Min(Smooth(f.age / 0.6f), Smooth((f.life - f.age) / 0.9f));
                f.sr.transform.rotation = Quaternion.Euler(0f, 0f, -Mathf.Atan(slope) * Mathf.Rad2Deg);
                f.sr.transform.localScale = new Vector3(f.width, f.length / 1.1f, 1f);
                f.sr.color = new Color(1f, 1f, 1f, f.alpha * fade * visible);
            }
        }
    }

    // =====================================================================================
    //  4. МЕТЕЛИКИ. Кожен літає від місця до місця біля квітів, іноді сідає відпочити.
    // =====================================================================================
    class Butterfly
    {
        public SpriteRenderer sr;
        public Sprite[] frames;
        public Vector2 pos;
        public Vector2 target;
        public Vector2 home;
        public float speed;
        public float rest;           // скільки ще сидить (секунд); 0 = летить
        public int hopsLeft;         // скільки перельотів до зміни «домашньої» галявини
        public float phase;
        public float angle;
    }

    readonly List<Butterfly> butterflies = new List<Butterfly>();

    static readonly Vector2[] ButterflyHomes =
    {
        new Vector2(-13.0f, -2.8f), new Vector2(-12.0f, -4.8f), new Vector2(-7.0f, -4.7f), new Vector2(-4.4f, -5.0f),
        new Vector2(-5.5f, 0.3f), new Vector2(-4.0f, 4.6f), new Vector2(-7.5f, 5.0f), new Vector2(-2.6f, -3.3f)
    };

    static readonly int[] FlapOrder = { 0, 1, 2, 1 };

    void InitButterflies()
    {
        string[] colours = { "pink", "yellow", "blue", "pink", "yellow", "blue" };
        for (int i = 0; i < colours.Length; i++)
        {
            Sprite[] frames = LoadSet("bfly_" + colours[i] + "_", 3, 100f, Center);
            if (frames == null) return;

            Butterfly b = new Butterfly();
            b.frames = frames;
            b.sr = MakeRenderer("Butterfly", frames[0], OrderButterfly);
            b.home = ButterflyHomes[Random.Range(0, ButterflyHomes.Length)];
            b.pos = b.home + Random.insideUnitCircle * 1.2f;
            b.target = b.pos;
            b.speed = Random.Range(0.55f, 0.95f);
            b.phase = Random.value * 10f;
            b.hopsLeft = Random.Range(3, 6);
            float size = Random.Range(0.55f, 0.75f);
            b.sr.transform.localScale = new Vector3(size, size, 1f);
            butterflies.Add(b);
        }
    }

    void TickButterflies(float dt)
    {
        for (int i = 0; i < butterflies.Count; i++)
        {
            Butterfly b = butterflies[i];
            float t = clock + b.phase;
            float flapRate;

            if (b.rest > 0f)
            {
                b.rest -= dt;                                  // сидить і повільно складає крильця
                flapRate = 2.2f;
            }
            else
            {
                Vector2 to = b.target - b.pos;
                float dist = to.magnitude;
                if (dist < 0.15f)
                {
                    // дісталися: або присісти, або обрати нове місце
                    b.hopsLeft--;
                    if (b.hopsLeft <= 0)
                    {
                        b.home = ButterflyHomes[Random.Range(0, ButterflyHomes.Length)];
                        b.hopsLeft = Random.Range(3, 6);
                    }
                    b.target = b.home + Random.insideUnitCircle * 1.5f;
                    if (Random.value < 0.35f) b.rest = Random.Range(1.2f, 3f);
                }
                else
                {
                    Vector2 dir = to / dist;
                    b.pos += dir * b.speed * dt;
                    // плавно повертаємо тіло метелика в бік польоту
                    float want = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                    b.angle = Mathf.LerpAngle(b.angle, want, 3f * dt);
                }
                flapRate = 10f;
            }

            int frame = FlapOrder[(int)(t * flapRate) % FlapOrder.Length];
            b.sr.sprite = b.frames[frame];
            float bob = Mathf.Sin(t * 3.1f) * 0.05f;           // легке погойдування вгору-вниз
            b.sr.transform.position = new Vector3(b.pos.x, b.pos.y + bob, 0f);
            b.sr.transform.rotation = Quaternion.Euler(0f, 0f, b.angle);
        }
    }

    // =====================================================================================
    //  5. ЛИСТЯ Й ПЕЛЮСТКИ, що падають. Повільно кружляють униз і трохи зносяться вітром.
    // =====================================================================================
    class Leaf
    {
        public SpriteRenderer sr;
        public Vector2 pos;
        public float fall;
        public float drift;
        public float age;
        public float phase;
        public float spin;
        public float flutter;
        public float size;
    }

    readonly List<Leaf> leaves = new List<Leaf>();
    Sprite[] fallingSprites;
    float leafTimer = 1f;

    void InitLeaves()
    {
        List<Sprite> list = new List<Sprite>();
        for (int i = 0; i < 5; i++) { Sprite s = LoadSprite("leaf_" + i, 100f, Center); if (s != null) list.Add(s); }
        for (int i = 0; i < 2; i++) { Sprite s = LoadSprite("petal_" + i, 100f, Center); if (s != null) list.Add(s); }
        if (list.Count > 0) fallingSprites = list.ToArray();
    }

    void TickLeaves(float dt)
    {
        if (fallingSprites == null) return;

        leafTimer -= dt;
        if (leafTimer <= 0f && leaves.Count < 11)
        {
            leafTimer = Random.Range(1.6f, 3.2f);
            Leaf l = new Leaf();
            l.sr = MakeRenderer("FallingLeaf", fallingSprites[Random.Range(0, fallingSprites.Length)], OrderLeaf);
            l.pos = new Vector2(Random.Range(-15.5f, 1.5f), SkyTop);
            l.fall = Random.Range(0.45f, 0.8f);
            l.drift = Random.Range(0.15f, 0.45f);
            l.phase = Random.value * 10f;
            l.spin = Random.Range(-70f, 70f);
            l.flutter = Random.Range(1.4f, 2.6f);
            l.size = Random.Range(0.4f, 0.65f);
            leaves.Add(l);
        }

        for (int i = leaves.Count - 1; i >= 0; i--)
        {
            Leaf l = leaves[i];
            l.age += dt;
            if (l.sr == null || l.pos.y < GroundBottom)
            {
                if (l.sr != null) Destroy(l.sr.gameObject);
                leaves.RemoveAt(i);
                continue;
            }

            float t = l.age + l.phase;
            l.pos.y -= l.fall * dt;
            l.pos.x += (l.drift + 0.5f * Mathf.Sin(t * 0.7f)) * dt;      // вітер дме вправо, але з поривами

            // листок перевертається у повітрі: його ширина «дихає» від повної до майже нуля
            float flip = Mathf.Cos(t * l.flutter);
            l.sr.transform.position = new Vector3(l.pos.x, l.pos.y + Mathf.Sin(t * 2.1f) * 0.06f, 0f);
            l.sr.transform.rotation = Quaternion.Euler(0f, 0f, l.age * l.spin + Mathf.Sin(t * 1.4f) * 25f);
            l.sr.transform.localScale = new Vector3(l.size * (0.25f + 0.75f * Mathf.Abs(flip)), l.size, 1f);

            float a = Smooth(l.age / 0.8f) * Smooth((l.pos.y - GroundBottom) / 1.2f);   // з'являється й гасне біля землі
            l.sr.color = new Color(1f, 1f, 1f, a);
        }
    }

    // =====================================================================================
    //  6. ПИЛИНКИ СВІТЛА. Золотисті цяточки пливуть у сонячних променях угорі ліворуч і мерехтять.
    // =====================================================================================
    class Mote
    {
        public SpriteRenderer sr;
        public Vector2 pos;
        public Vector2 vel;
        public float phase;
        public float size;
    }

    readonly List<Mote> motes = new List<Mote>();

    // Де літають пилинки: x від..до, y від..до.
    static readonly Vector4 MoteArea = new Vector4(-11f, -1.6f, 2.8f, 6.3f);

    void InitMotes()
    {
        Sprite glow = LoadSprite("glow", 100f, Center);
        if (glow == null) return;
        for (int i = 0; i < 18; i++)
        {
            Mote m = new Mote();
            m.sr = MakeRenderer("Mote", glow, OrderMote);
            m.pos = new Vector2(Random.Range(MoteArea.x, MoteArea.y), Random.Range(MoteArea.z, MoteArea.w));
            m.vel = Random.insideUnitCircle * 0.15f;
            m.phase = Random.value * 10f;
            m.size = Random.Range(0.18f, 0.42f);
            motes.Add(m);
        }
    }

    void TickMotes(float dt)
    {
        for (int i = 0; i < motes.Count; i++)
        {
            Mote m = motes[i];
            m.vel += Random.insideUnitCircle * 0.25f * dt;                  // тихе блукання
            m.vel = Vector2.ClampMagnitude(m.vel, 0.25f);
            m.pos += m.vel * dt;
            if (m.pos.x < MoteArea.x || m.pos.x > MoteArea.y) m.vel.x = -m.vel.x;
            if (m.pos.y < MoteArea.z || m.pos.y > MoteArea.w) m.vel.y = -m.vel.y;
            m.pos.x = Mathf.Clamp(m.pos.x, MoteArea.x, MoteArea.y);
            m.pos.y = Mathf.Clamp(m.pos.y, MoteArea.z, MoteArea.w);

            float pulse = 0.5f + 0.5f * Mathf.Sin(clock * 0.9f + m.phase);   // 0..1: пилинка то яскравіша, то тьмяніша
            float s = m.size * (0.8f + 0.4f * pulse);
            m.sr.transform.position = new Vector3(m.pos.x, m.pos.y, 0f);
            m.sr.transform.localScale = new Vector3(s, s, 1f);
            m.sr.color = new Color(1f, 0.93f, 0.55f, 0.1f + 0.4f * pulse);
        }
    }

    // =====================================================================================
    //  7. ПТАХИ. Раз на 15-30 секунд над ареною пролітає птах або невелика зграйка.
    // =====================================================================================
    class Bird
    {
        public SpriteRenderer sr;
        public float dir;            // +1 летить вправо, -1 вліво
        public float x;
        public float y0;
        public float speed;
        public float phase;
        public float age;
    }

    readonly List<Bird> birds = new List<Bird>();
    Sprite[] birdFrames;
    float birdTimer = 4f;

    static readonly int[] WingOrder = { 0, 1, 2, 3, 2, 1 };

    void InitBirds()
    {
        birdFrames = LoadSet("bird_", 4, 120f, Center);
    }

    void TickBirds(float dt)
    {
        if (birdFrames == null) return;

        birdTimer -= dt;
        if (birdTimer <= 0f)
        {
            birdTimer = Random.Range(15f, 30f);
            float dir = Random.value < 0.5f ? 1f : -1f;
            float y = Random.Range(3.8f, 6.2f);
            float speed = Random.Range(2.4f, 3.4f);
            int count = Random.Range(1, 4);
            for (int i = 0; i < count; i++)
            {
                Bird b = new Bird();
                b.sr = MakeRenderer("Bird", birdFrames[0], OrderBird);
                b.dir = dir;
                b.x = (dir > 0f ? ViewLeft : ViewRight) - dir * i * 1.0f;      // кожен наступний трохи позаду
                b.y0 = y + Random.Range(-0.4f, 0.4f);
                b.speed = speed * Random.Range(0.95f, 1.05f);
                b.phase = Random.value * 5f;
                b.sr.transform.localScale = new Vector3(dir, 1f, 1f);          // мінус по x дзеркалить птаха
                birds.Add(b);
            }
        }

        for (int i = birds.Count - 1; i >= 0; i--)
        {
            Bird b = birds[i];
            b.age += dt;
            b.x += b.dir * b.speed * dt;
            if (b.sr == null || b.x < ViewLeft - 3f || b.x > ViewRight + 3f)
            {
                if (b.sr != null) Destroy(b.sr.gameObject);
                birds.RemoveAt(i);
                continue;
            }

            float t = b.age + b.phase;
            b.sr.sprite = birdFrames[WingOrder[(int)(t * 11f) % WingOrder.Length]];
            float y = b.y0 + Mathf.Sin(t * 2.2f) * 0.18f - b.age * 0.02f;     // хвилястий політ і повільне зниження
            b.sr.transform.position = new Vector3(b.x, y, 0f);
        }
    }
}
