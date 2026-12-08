using System.Collections.Generic;
using UnityEngine;

/// Як кодом «домальовується» хода юніта поверх піксельних кадрів із PNG.
///   None  — нічого не додається, граються кадри з папки (так ходять Коко й Тетья);
///   Legs  — з одного кадру будується цикл кроків: ноги по черзі розходяться, а стопа, що йде вперед, піднімається;
///   Float — юніт без ніг (плащ, щупальця): нижня частина тіла хвилями майорить, як тканина на вітрі;
///   Robe  — чаклун у довгій мантії: чобіт крокує під мантією, руки гойдаються, краї плаща майорять, тіло ширяє;
///   Tentacles — кальмар-око: щупальця «перебирають» у різні боки, голова стоїть (грає і в русі, і на місці).
public enum WalkStyle { None, Legs, Float, Robe, Tentacles }

/// Будує нові кадри ходи з готових PNG. Усе робиться цілими пікселями, без нахилів і розтягування,
/// тому піксельна чіткість не псується. Набір кадрів будується один раз і спільний для всіх юнітів цього типу.
public static class WalkFrames
{
    const int LegsCount = 8;           // кадрів у циклі кроків (два кроки)
    const int FloatCount = 12;         // кадрів в одній хвилі плаща
    const int RobeCount = 12;          // кадрів в одному циклі мантії (два кроки)
    const int TentacleCount = 12;      // кадрів в одному циклі щупалець
    const byte Solid = 128;            // піксель з такою альфою й вище це тіло; прозоріше це тінь під ногами (її не чіпаємо)

    static readonly Dictionary<string, Sprite[]> cache = new Dictionary<string, Sprite[]>();
    static readonly Dictionary<string, FrameSet> outlineCache = new Dictionary<string, FrameSet>();

    // Статичні дані можуть пережити вихід з Play (якщо вимкнено перезавантаження домену): чистимо їх на старті.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        cache.Clear();
        outlineCache.Clear();
    }

    /// Повертає копію набору, де кадри ходи (move) замінені на нові. Решта кадрів (спокій, атака, удар, смерть) ті самі.
    /// key: рядок, що однозначно визначає набір (папка + розмір), щоб кеш не плутав юнітів.
    public static FrameSet Apply(FrameSet source, string key, WalkStyle style, float legHeight)
    {
        if (style == WalkStyle.None || source == null) return source;

        Sprite[] baseFrames = source.move.Length > 0 ? source.move : source.idle;
        if (baseFrames.Length == 0 || baseFrames[0] == null) return source;

        string fullKey = key + "@" + style + "@" + legHeight.ToString("F2");
        Sprite[] walk;
        if (!cache.TryGetValue(fullKey, out walk) || walk.Length == 0 || walk[0] == null)
        {
            if (style == WalkStyle.Legs) walk = BuildLegs(baseFrames[0], legHeight);
            else if (style == WalkStyle.Robe) walk = BuildRobe(baseFrames[0]);
            else if (style == WalkStyle.Tentacles) walk = BuildTentacles(baseFrames[0]);
            else walk = BuildFloat(baseFrames);
            cache[fullKey] = walk;
        }
        if (walk.Length == 0) return source;             // не вийшло (нечитабельна текстура): лишаємо кадри як були

        FrameSet result = new FrameSet();
        result.idle = style == WalkStyle.Tentacles ? walk : source.idle;     // щупальця ворушаться й коли юніт висить на місці
        result.attack = source.attack;
        result.hit = source.hit;
        result.death = source.death;
        result.move = walk;
        return result;
    }

    // ---------------------------------------------------------------- ноги

    static Sprite[] BuildLegs(Sprite source, float legFraction)
    {
        Texture2D tex = source.texture;
        if (tex == null || !tex.isReadable) return new Sprite[0];

        int w = tex.width;
        int h = tex.height;
        Color32[] src = tex.GetPixels32();

        // Де закінчується тіло (тінь під ногами не рахуємо).
        int minY = h;
        int maxY = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (src[y * w + x].a < Solid) continue;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxY < 0) return new Sprite[0];

        // Смуга ніг: нижня частина тіла. Лише вона міняється, решта кадру лишається як намальована.
        int bodyH = maxY - minY + 1;
        int bandTop = Mathf.Min(maxY, minY + Mathf.Max(4, Mathf.RoundToInt(bodyH * Mathf.Clamp(legFraction, 0.1f, 0.6f))) - 1);
        int bandH = bandTop - minY + 1;

        int x0 = w;
        int x1 = -1;
        for (int y = minY; y <= bandTop; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (src[y * w + x].a < Solid) continue;
                if (x < x0) x0 = x;
                if (x > x1) x1 = x;
            }
        }
        if (x1 <= x0) return new Sprite[0];

        // Межа між лівою й правою ногою: колонка в середині смуги, де внизу найменше «тіла» (між чобітьми).
        int centre = (x0 + x1) / 2;
        int split = centre;
        int bestCount = int.MaxValue;
        int footRows = Mathf.Max(2, bandH / 2);
        int scanFrom = x0 + (int)((x1 - x0) * 0.3f);
        int scanTo = x0 + (int)((x1 - x0) * 0.7f);
        for (int x = scanFrom; x <= scanTo; x++)
        {
            int count = 0;
            for (int y = minY; y < minY + footRows; y++)
            {
                if (src[y * w + x].a >= Solid) count++;
            }
            if (count < bestCount || (count == bestCount && Mathf.Abs(x - centre) < Mathf.Abs(split - centre)))
            {
                bestCount = count;
                split = x;
            }
        }

        int stride = Mathf.Max(2, Mathf.RoundToInt((x1 - x0) * 0.07f));    // на скільки пікселів розходяться стопи
        int liftMax = Mathf.Max(2, Mathf.RoundToInt(bandH * 0.12f));       // на скільки піднімається стопа в кроці

        Sprite[] result = new Sprite[LegsCount];
        for (int i = 0; i < LegsCount; i++)
        {
            float phase = 2f * Mathf.PI * i / LegsCount;
            Color32[] dst = (Color32[])src.Clone();

            // Прибираємо ноги з їхніх місць (тінь лишається) і малюємо заново, уже зі зсувом.
            for (int y = minY; y <= bandTop; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (dst[y * w + x].a >= Solid) dst[y * w + x] = new Color32(0, 0, 0, 0);
                }
            }

            for (int leg = 0; leg < 2; leg++)
            {
                int sign = leg == 0 ? 1 : -1;
                int dx = Mathf.RoundToInt(stride * Mathf.Sin(phase)) * sign;                       // нога йде вперед-назад
                int lift = Mathf.RoundToInt(liftMax * Mathf.Max(0f, Mathf.Cos(phase) * sign));     // і по черзі відривається від землі

                for (int y = minY; y <= bandTop; y++)
                {
                    int ny = y + lift;
                    if (ny > bandTop) continue;                                                    // верх ноги не заходить на тулуб
                    float swing = (bandTop - y) / (float)Mathf.Max(1, bandH - 1);                  // біля стегна 0, біля стопи 1
                    int shift = Mathf.RoundToInt(dx * swing);

                    for (int x = 0; x < w; x++)
                    {
                        Color32 c = src[y * w + x];
                        if (c.a < Solid) continue;
                        if ((x < split) != (leg == 0)) continue;
                        int nx = x + shift;
                        if (nx < 0 || nx >= w) continue;
                        dst[ny * w + nx] = c;
                    }
                }
            }

            FillGaps(dst, w, minY, bandTop);
            result[i] = MakeSprite(dst, w, h, source, "walk_" + i);
        }
        return result;
    }

    // Після зсуву між половинками ноги може лишитись щілина шириною 1-2 пікселі: затуляємо її сусіднім кольором.
    static void FillGaps(Color32[] px, int w, int minY, int maxY)
    {
        for (int y = minY; y <= maxY; y++)
        {
            int row = y * w;
            for (int x = 1; x < w - 2; x++)
            {
                if (px[row + x].a >= Solid) continue;
                if (px[row + x - 1].a < Solid) continue;

                if (px[row + x + 1].a >= Solid)
                {
                    px[row + x] = px[row + x - 1];
                }
                else if (px[row + x + 2].a >= Solid)
                {
                    px[row + x] = px[row + x - 1];
                    px[row + x + 1] = px[row + x - 1];
                    x++;
                }
            }
        }
    }

    // ---------------------------------------------------------------- плащ і щупальця

    static Sprite[] BuildFloat(Sprite[] baseFrames)
    {
        List<Sprite> result = new List<Sprite>();

        for (int i = 0; i < FloatCount; i++)
        {
            Sprite source = baseFrames[i % baseFrames.Length];
            if (source == null) return new Sprite[0];
            Texture2D tex = source.texture;
            if (tex == null || !tex.isReadable) return new Sprite[0];

            int w = tex.width;
            int h = tex.height;
            Color32[] src = tex.GetPixels32();

            int minY = h;
            int maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (src[y * w + x].a < Solid) continue;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxY < 0) return new Sprite[0];

            int bodyH = maxY - minY + 1;
            float amplitude = Mathf.Max(2f, bodyH * 0.04f);                // скільки пікселів гойдається самий низ
            float phase = 2f * Mathf.PI * i / FloatCount;
            Color32[] dst = (Color32[])src.Clone();

            for (int y = minY; y <= maxY; y++)
            {
                // Чим нижче рядок, тим сильніше він зсувається; хвиля біжить по тілу знизу вгору.
                float t = 1f - (y - minY) / (float)bodyH;                  // 1 унизу, 0 угорі
                const float still = 0.15f;                                 // верхні 15% тіла (голова, капелюх) стоять
                if (t <= still) continue;
                float amp = amplitude * Mathf.Pow((t - still) / (1f - still), 1.5f);
                int shift = Mathf.RoundToInt(amp * Mathf.Sin(phase - 0.25f * (y - minY)));
                if (shift == 0) continue;

                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (src[row + x].a >= Solid) dst[row + x] = new Color32(0, 0, 0, 0);
                }
                for (int x = 0; x < w; x++)
                {
                    Color32 c = src[row + x];
                    if (c.a < Solid) continue;
                    int nx = x + shift;
                    if (nx < 0 || nx >= w) continue;
                    dst[row + nx] = c;
                }
            }

            result.Add(MakeSprite(dst, w, h, source, "walk_" + i));
        }

        return result.ToArray();
    }

    // ---------------------------------------------------------------- мантія (Танк)

    static Sprite[] BuildRobe(Sprite source)
    {
        Texture2D tex = source.texture;
        if (tex == null || !tex.isReadable) return new Sprite[0];

        int w = tex.width;
        int h = tex.height;
        Color32[] src = tex.GetPixels32();

        int minY = h;
        int maxY = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (src[y * w + x].a < Solid) continue;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxY < 0) return new Sprite[0];
        int bodyH = maxY - minY + 1;

        // Колонка, де стоїть чобіт: середина нижніх 10% тіла.
        int footRows = Mathf.Max(3, bodyH / 10);
        long sum = 0;
        int count = 0;
        for (int y = minY; y < minY + footRows && y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (src[y * w + x].a < Solid) continue;
                sum += x;
                count++;
            }
        }
        if (count == 0) return new Sprite[0];
        int cx = (int)(sum / count);

        const int protect = 5;                                // пів-ширини чобота: цю колонку плащ не гойдає
        float sway = bodyH * 0.03f;                           // скільки пікселів гойдаються краї плаща
        float armSwing = bodyH * 0.03f;                       // скільки пікселів піднімаються й опускаються руки
        float stepSwing = bodyH * 0.03f;                      // наскільки чобіт іде вперед-назад
        float stepLift = bodyH * 0.02f;                       // і піднімається

        Sprite[] result = new Sprite[RobeCount];
        for (int i = 0; i < RobeCount; i++)
        {
            float phase = 2f * Mathf.PI * i / RobeCount;

            // Спочатку лишаємо тільки тінь, а тіло збираємо заново: кожен піксель бере колір із місця, звідки він «приїхав».
            Color32[] dst = new Color32[src.Length];
            for (int p = 0; p < src.Length; p++) dst[p] = src[p].a >= Solid ? new Color32(0, 0, 0, 0) : src[p];

            for (int y = 0; y < h; y++)
            {
                float ry = (y - minY) / (float)bodyH;                      // 0 унизу, 1 угорі

                for (int x = 0; x < w; x++)
                {
                    float dx = 0f;
                    float dy = 0f;

                    // Краї плаща внизу майорять; середина (де чобіт) стоїть.
                    if (ry >= 0f && ry < 0.55f)
                    {
                        float t = 1f - ry / 0.55f;
                        float free = 1f;
                        if (ry < 0.25f) free = Mathf.Clamp01((Mathf.Abs(x - cx) - protect) / 6f);
                        dx = sway * Mathf.Pow(t, 1.5f) * Mathf.Sin(phase - 0.25f * (y - minY)) * free;
                    }

                    // Чобіт іде вперед-назад під мантією й піднімається, коли ноги міняються.
                    if (ry >= 0f && ry < 0.16f && Mathf.Abs(x - cx) <= protect + 4)
                    {
                        float k = 1f - ry / 0.16f;
                        dx = stepSwing * Mathf.Sin(phase) * k;
                        dy = stepLift * Mathf.Max(0f, Mathf.Cos(phase)) * k;
                    }

                    // Руки: ліва й права ходять у протифазі, ближче до долоні рух більший.
                    float side = x - cx;
                    if (Mathf.Abs(side) > 12f)
                    {
                        float lo = side < 0f ? 0.36f : 0.48f;
                        float hi = side < 0f ? 0.60f : 0.74f;
                        if (ry > lo && ry < hi)
                        {
                            float reach = Mathf.Clamp01((Mathf.Abs(side) - 12f) / 18f);
                            float window = Mathf.Sin((ry - lo) / (hi - lo) * Mathf.PI);
                            window *= window;
                            float direction = side < 0f ? 1f : -1f;
                            dy = armSwing * Mathf.Sin(phase) * direction * reach * window;
                        }
                    }

                    int sx = x - Mathf.RoundToInt(dx);
                    int sy = y - Mathf.RoundToInt(dy);
                    if (sx < 0 || sx >= w || sy < 0 || sy >= h) continue;

                    Color32 c = src[sy * w + sx];
                    if (c.a >= Solid) dst[y * w + x] = c;
                }
            }

            result[i] = MakeSprite(dst, w, h, source, "walk_" + i);
        }
        return result;
    }

    // ---------------------------------------------------------------- щупальця (Дрон)

    static Sprite[] BuildTentacles(Sprite source)
    {
        Texture2D tex = source.texture;
        if (tex == null || !tex.isReadable) return new Sprite[0];

        int w = tex.width;
        int h = tex.height;
        Color32[] src = tex.GetPixels32();

        int minY = h;
        int maxY = -1;
        int minX = w;
        int maxX = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (src[y * w + x].a < Solid) continue;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
            }
        }
        if (maxY < 0) return new Sprite[0];
        int bodyH = maxY - minY + 1;

        // Центр ока: посередині по ширині й трохи нижче середини капелюха. Щупальця ростуть від нього.
        float cx = (minX + maxX) * 0.5f;
        float cy = maxY - bodyH * 0.47f;
        float innerR = bodyH * 0.15f;                         // усередині цього кола (око й капелюх) усе стоїть
        float outerR = bodyH * 0.44f;                         // на цій відстані рух найсильніший (кінчики щупалець)
        float hatLow = bodyH * 0.12f;                         // вище цієї риси (капелюх) рух згасає
        float hatSpan = bodyH * 0.18f;
        const float turn = 0.17f;                             // наскільки (радіан) відхиляються кінчики

        Sprite[] result = new Sprite[TentacleCount];
        for (int i = 0; i < TentacleCount; i++)
        {
            float phase = 2f * Mathf.PI * i / TentacleCount;

            // Лишаємо тільки тінь і збираємо тіло заново: кожен піксель бере колір із місця, звідки щупальце «приїхало».
            Color32[] dst = new Color32[src.Length];
            for (int p = 0; p < src.Length; p++) dst[p] = src[p].a >= Solid ? new Color32(0, 0, 0, 0) : src[p];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    float weight = Smooth((r - innerR) / Mathf.Max(1f, outerR - innerR)) * (1f - Smooth((dy + hatLow) / hatSpan));
                    int sx = x;
                    int sy = y;
                    if (weight > 0f)
                    {
                        // Кожне щупальце повертається на свій кут: у сусідніх фаза різна, тому вони «перебирають» по черзі.
                        float angle = turn * weight * Mathf.Sin(phase + 3f * Mathf.Atan2(dy, dx));
                        float cos = Mathf.Cos(-angle);
                        float sin = Mathf.Sin(-angle);
                        sx = Mathf.RoundToInt(cx + dx * cos - dy * sin);
                        sy = Mathf.RoundToInt(cy + dx * sin + dy * cos);
                    }

                    if (sx < 0 || sx >= w || sy < 0 || sy >= h) continue;
                    Color32 c = src[sy * w + sx];
                    if (c.a >= Solid) dst[y * w + x] = c;
                }
            }

            result[i] = MakeSprite(dst, w, h, source, "walk_" + i);
        }
        return result;
    }

    static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // ---------------------------------------------------------------- контур

    /// Копія набору, де навколо кадрів (крім смерті, що розсипається на піксельний пил) намальовано тонкий контур.
    /// Так темний юніт (Маг) не зливається з тлом.
    public static FrameSet AddOutline(FrameSet source, string key, Color color)
    {
        if (source == null || !source.HasAny || color.a <= 0.01f) return source;

        string fullKey = key + "@outline@" + color;
        FrameSet cached;
        if (outlineCache.TryGetValue(fullKey, out cached) && cached.First != null) return cached;

        Color32 outline = color;
        FrameSet result = new FrameSet();
        result.idle = Outline(source.idle, outline);
        result.move = Outline(source.move, outline);
        result.attack = Outline(source.attack, outline);
        result.hit = Outline(source.hit, outline);
        result.death = source.death;

        outlineCache[fullKey] = result;
        return result;
    }

    static Sprite[] Outline(Sprite[] frames, Color32 outline)
    {
        Sprite[] result = new Sprite[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            Sprite sprite = frames[i];
            Texture2D tex = sprite != null ? sprite.texture : null;
            if (tex == null || !tex.isReadable)
            {
                result[i] = sprite;
                continue;
            }

            int w = tex.width;
            int h = tex.height;
            Color32[] src = tex.GetPixels32();
            Color32[] dst = (Color32[])src.Clone();

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int index = y * w + x;
                    if (src[index].a >= Solid) continue;

                    bool nearBody = (x > 0 && src[index - 1].a >= Solid) ||
                                    (x < w - 1 && src[index + 1].a >= Solid) ||
                                    (y > 0 && src[index - w].a >= Solid) ||
                                    (y < h - 1 && src[index + w].a >= Solid);
                    if (nearBody) dst[index] = outline;
                }
            }

            result[i] = MakeSprite(dst, w, h, sprite, sprite.name);
        }
        return result;
    }

    // ---------------------------------------------------------------- спільне

    // Новий спрайт того самого розміру, з тим самим центром і масштабом, що й у кадру-зразка.
    static Sprite MakeSprite(Color32[] pixels, int w, int h, Sprite like, string name)
    {
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        tex.name = name;
        tex.filterMode = FilterMode.Point;                 // чіткі пікселі без розмиття
        tex.wrapMode = TextureWrapMode.Clamp;

        Vector2 pivot = new Vector2(like.pivot.x / Mathf.Max(1f, like.rect.width), like.pivot.y / Mathf.Max(1f, like.rect.height));
        Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), pivot, like.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        sprite.name = name;
        return sprite;
    }
}
