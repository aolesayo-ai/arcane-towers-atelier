using System.Collections.Generic;
using UnityEngine;

/// Малює прості піксельні картинки кодом (кільце, круг, іскра, печатка, значки карт),
/// щоб ефекти заклять працювали без жодних файлів. Пізніше їх можна замінити власним артом.
public static class PixelSprites
{
    static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
    static readonly Color32 White = new Color32(255, 255, 255, 255);

    // ---------- Готові спрайти (білі: колір задається через SpriteRenderer.color) ----------

    /// Квадрат 1x1: з нього роблять краплі й частинки.
    public static Sprite Square()
    {
        return Build("square", 1, (px, n) => { px[0] = White; });
    }

    /// М'яка хмаринка: біла пляма, що плавно прозоріє до країв (пил і дим при руйнуванні споруд).
    public static Sprite Puff()
    {
        return Build("puff", 48, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            float r = n * 0.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / r;     // 0 у центрі, 1 на краю
                    if (d >= 1f) continue;
                    float a = 1f - d;
                    a = a * a * (3f - 2f * a);                                             // плавний спад
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
        });
    }

    /// Кільце. dashed = пунктирне (для підказки під курсором).
    public static Sprite Ring(bool dashed)
    {
        return Build(dashed ? "ring_dashed" : "ring", 96, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            float outer = n * 0.5f - 0.5f;
            const float thick = 3f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    if (d > outer || d <= outer - thick) continue;
                    if (dashed)
                    {
                        float a = Mathf.Atan2(y - c, x - c) + Mathf.PI;               // 0..2π
                        if (Mathf.FloorToInt(a / (Mathf.PI * 2f) * 28f) % 2 != 0) continue;
                    }
                    px[y * n + x] = White;
                }
            }
        });
    }

    /// Суцільний круг (для напівпрозорої заливки зони).
    public static Sprite Disc()
    {
        return Build("disc", 64, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            float r = n * 0.5f - 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if ((x - c) * (x - c) + (y - c) * (y - c) <= r * r) px[y * n + x] = White;
        });
    }

    /// Маленька іскорка-плюс.
    public static Sprite Spark()
    {
        return Build("spark", 7, (px, n) =>
        {
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (x == 3 || y == 3) px[y * n + x] = White;
        });
    }

    /// Кругла «куля» з півпрозорим краєм: основа чарівного снаряда.
    public static Sprite Orb()
    {
        return Build("orb", 16, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            float r = n * 0.5f - 0.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    if (d > r) continue;
                    px[y * n + x] = d > r - 1.5f ? new Color32(255, 255, 255, 170) : White;
                }
            }
        });
    }

    /// Чарівна печатка: два кільця, шестикутна зірка, рунічні рисочки.
    public static Sprite Seal()
    {
        return Build("seal", 128, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            Circle(px, n, c, c, 62f, 3f, White);       // зовнішнє кільце
            Circle(px, n, c, c, 50f, 2f, White);       // внутрішнє кільце
            Circle(px, n, c, c, 9f, 2f, White);        // центр

            for (int i = 0; i < 24; i++)               // рисочки між кільцями
            {
                float a = i * Mathf.PI * 2f / 24f;
                Vector2 inner = new Vector2(c + Mathf.Cos(a) * 52f, c + Mathf.Sin(a) * 52f);
                Vector2 outer = new Vector2(c + Mathf.Cos(a) * 60f, c + Mathf.Sin(a) * 60f);
                Line(px, n, inner, outer, 1, White);
            }

            Hexagram(px, n, c, 46f, 2, White);         // зірка з двох трикутників
        });
    }

    // ---------- Печатки Крислатих: гострі, «заборонені» (інші, ніж чисті кола Ательє) ----------

    /// Кільце з шипами назовні: зона удару Крислатих (замість гладкого кільця Ательє).
    public static Sprite ThornRing()
    {
        return Build("ring_thorn", 96, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            const float baseR = 42f;        // тіло кільця
            const float tipR = 47.5f;       // кінчики шипів (це й є справжній радіус зони)
            const float thick = 3f;
            const int thorns = 14;
            float step = Mathf.PI * 2f / thorns;

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d <= baseR && d > baseR - thick) { px[y * n + x] = White; continue; }
                    if (d <= baseR || d > tipR) continue;

                    float a = Mathf.Atan2(dy, dx);
                    if (a < 0f) a += Mathf.PI * 2f;
                    float local = Mathf.Repeat(a + step * 0.5f, step) - step * 0.5f;      // кут до найближчого шипа
                    float halfWidth = 3.4f * (tipR - d) / (tipR - baseR);                  // шип звужується до кінчика
                    if (Mathf.Abs(local) * d <= halfWidth) px[y * n + x] = White;
                }
            }
        });
    }

    /// Печатка Крислатих: зубчасте кільце, перевернута пентаграма й вузлові крапки. Око в центрі малює Eye().
    public static Sprite EyeSeal()
    {
        return Build("seal_brimmed", 128, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            Circle(px, n, c, c, 56f, 3f, White);       // зовнішнє кільце
            Circle(px, n, c, c, 44f, 2f, White);       // внутрішнє кільце

            // Зуби назовні по зовнішньому кільцю.
            const int teeth = 10;
            float step = Mathf.PI * 2f / teeth;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d <= 56f || d > 63f) continue;
                    float a = Mathf.Atan2(dy, dx);
                    if (a < 0f) a += Mathf.PI * 2f;
                    float local = Mathf.Repeat(a + step * 0.5f, step) - step * 0.5f;
                    if (Mathf.Abs(local) * d <= 3.6f * (63f - d) / 7f) px[y * n + x] = White;
                }
            }

            // Перевернута пентаграма: кінчик униз, лінії через одну вершину.
            Vector2[] v = new Vector2[5];
            for (int i = 0; i < 5; i++)
            {
                float a = (270f + i * 72f) * Mathf.Deg2Rad;
                v[i] = new Vector2(c + Mathf.Cos(a) * 41f, c + Mathf.Sin(a) * 41f);
                Dot(px, n, Mathf.RoundToInt(c + Mathf.Cos(a) * 50f), Mathf.RoundToInt(c + Mathf.Sin(a) * 50f), 4, White);
            }
            for (int i = 0; i < 5; i++) Line(px, n, v[i], v[(i + 2) % 5], 2, White);
        });
    }

    /// Око (мигдалина зі зіницею): живе в центрі печатки Крислатих і кліпає.
    public static Sprite Eye()
    {
        return Build("eye", 32, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float ady = Mathf.Abs(dy);
                    float pr = Mathf.Sqrt(dx * dx + dy * dy);

                    float t = 1f - (dx / 15f) * (dx / 15f);
                    if (t >= 0f)
                    {
                        float hh = 8f * Mathf.Pow(t, 0.9f);                          // піввисота мигдалини в цій точці
                        if (Mathf.Abs(ady - hh) <= 1.1f) px[y * n + x] = White;      // контур
                        if (pr > 4.6f && pr <= 6f && ady < hh - 1f) px[y * n + x] = White;   // райдужка
                    }
                    if (pr <= 3.5f) px[y * n + x] = White;                           // зіниця
                }
            }
        });
    }

    /// Гострий уламок-ромб (витягнутий уздовж X): краплі, вихор і іскри Крислатих замість квадратиків і плюсів.
    public static Sprite Shard()
    {
        return Build("shard", 16, (px, n) =>
        {
            float c = (n - 1) * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (Mathf.Abs(x - c) / 7.5f + Mathf.Abs(y - c) / 2.8f <= 1f) px[y * n + x] = White;
        });
    }

    // ---------- Значки для карт закляттів (кольорові, 32x32) ----------

    /// Значок, якщо в закляття не задано власного портрета.
    public static Sprite IconFor(SpellData spell)
    {
        return spell.effect == SpellEffect.Damage ? DropIcon() : SealIcon();
    }

    static Sprite DropIcon()
    {
        return Build("icon_drop", 32, (px, n) =>
        {
            Color32 fill = new Color32(70, 170, 255, 255);
            Color32 edge = new Color32(25, 80, 160, 255);
            Color32 mid = new Color32(130, 205, 255, 255);
            Color32 light = new Color32(230, 246, 255, 255);

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (!InDrop(x, y)) continue;
                    bool border = !InDrop(x - 1, y) || !InDrop(x + 1, y) || !InDrop(x, y - 1) || !InDrop(x, y + 1);
                    px[y * n + x] = border ? edge : fill;
                }
            }

            // Маленький вихор усередині краплі й відблиск.
            for (int deg = 200; deg <= 340; deg += 8)
            {
                float a = deg * Mathf.Deg2Rad;
                Dot(px, n, Mathf.RoundToInt(15.5f + Mathf.Cos(a) * 5f), Mathf.RoundToInt(12.5f + Mathf.Sin(a) * 5f), 1, mid);
            }
            Dot(px, n, 11, 16, 2, light);
            Dot(px, n, 11, 19, 1, light);
        });
    }

    static bool InDrop(int x, int y)
    {
        float dx = x - 15.5f;
        float dy = y - 12.5f;
        if (dx * dx + dy * dy <= 9.5f * 9.5f) return true;            // круглий низ
        if (y > 12.5f && y <= 29.5f)                                  // загострений верх
        {
            float w = 9.5f * (29.5f - y) / 17f;
            return Mathf.Abs(dx) <= w;
        }
        return false;
    }

    static Sprite SealIcon()
    {
        return Build("icon_seal", 32, (px, n) =>
        {
            Color32 ring = new Color32(92, 224, 138, 255);
            Color32 star = new Color32(255, 230, 138, 255);
            Circle(px, n, 15.5f, 15.5f, 15f, 2f, ring);
            Circle(px, n, 15.5f, 15.5f, 11.5f, 1f, ring);
            Hexagram(px, n, 15.5f, 9.5f, 1, star);
            Dot(px, n, 15, 15, 2, star);
        });
    }

    // ---------- Допоміжне: створення спрайта й малювання по пікселях ----------

    /// Створює дочірній об'єкт зі спрайтом (розмір = ширина в одиницях світу).
    public static SpriteRenderer Spawn(Transform parent, string name, Sprite sprite, Color color, float size, int order)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localScale = new Vector3(size, size, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = order;
        return sr;
    }

    static Sprite Build(string key, int size, System.Action<Color32[], int> draw)
    {
        Sprite sprite;
        if (cache.TryGetValue(key, out sprite) && sprite != null) return sprite;

        Color32[] px = new Color32[size * size];
        draw(px, size);

        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.name = key;
        tex.filterMode = FilterMode.Point;        // чіткі пікселі без розмиття
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();

        // 1 одиниця світу = ширина картинки: потім розмір задаємо через localScale.
        sprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
        sprite.name = key;
        cache[key] = sprite;
        return sprite;
    }

    static void Circle(Color32[] px, int n, float cx, float cy, float radius, float thick, Color32 color)
    {
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (d <= radius && d > radius - thick) px[y * n + x] = color;
            }
        }
    }

    static void Hexagram(Color32[] px, int n, float c, float radius, int thick, Color32 color)
    {
        for (int tri = 0; tri < 2; tri++)
        {
            Vector2[] v = new Vector2[3];
            for (int i = 0; i < 3; i++)
            {
                float a = (90f + tri * 180f + i * 120f) * Mathf.Deg2Rad;
                v[i] = new Vector2(c + Mathf.Cos(a) * radius, c + Mathf.Sin(a) * radius);
            }
            for (int i = 0; i < 3; i++) Line(px, n, v[i], v[(i + 1) % 3], thick, color);
        }
    }

    // Пряма лінія по пікселях (алгоритм Брезенгема).
    static void Line(Color32[] px, int n, Vector2 a, Vector2 b, int thick, Color32 color)
    {
        int x0 = Mathf.RoundToInt(a.x), y0 = Mathf.RoundToInt(a.y);
        int x1 = Mathf.RoundToInt(b.x), y1 = Mathf.RoundToInt(b.y);
        int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;

        while (true)
        {
            Dot(px, n, x0, y0, thick, color);
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    // Квадратик thick x thick навколо точки.
    static void Dot(Color32[] px, int n, int cx, int cy, int thick, Color32 color)
    {
        int o = thick / 2;
        for (int j = 0; j < thick; j++)
        {
            for (int i = 0; i < thick; i++)
            {
                int x = cx - o + i;
                int y = cy - o + j;
                if (x >= 0 && y >= 0 && x < n && y < n) px[y * n + x] = color;
            }
        }
    }
}
