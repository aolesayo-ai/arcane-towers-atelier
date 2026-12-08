using System.Collections.Generic;
using UnityEngine;

/// Те, що стоїть на землі під юнітом:
///   * кільце команди (бірюзове в твоїх, рожево-червоне у ворожих): одразу видно, чий це юніт;
///   * м'яка тінь, якщо в намальованих кадрах її нема (Річе, Маг, Дрон). Літаючі юніти отримують тінь трохи нижче за себе.
/// Скрипт додає сам UnitAnimator, у префабах нічого чіпати не треба. Кільце й тінь це окремі об'єкти:
/// вони йдуть за юнітом і зникають разом із ним.
public class UnitGround : MonoBehaviour
{
    static readonly Color PlayerColor = new Color(0.45f, 1f, 0.9f, 1f);
    static readonly Color EnemyColor = new Color(1f, 0.42f, 0.62f, 1f);

    const float RingAlpha = 0.6f;        // яскравість кільця
    const float ShadowAlpha = 0.4f;      // яскравість тіні
    const float FlyGap = 0.55f;          // на скільки нижче за літаючого юніта лежить його тінь і кільце
    const int TexW = 64;
    const int TexH = 28;

    // Результат огляду кадру: де в нього «ноги» і чи є намальована тінь.
    class Probe
    {
        public float footLocal;
        public bool hasShadow;
    }

    static readonly Dictionary<Texture2D, Probe> probes = new Dictionary<Texture2D, Probe>();
    static Sprite ringSprite;
    static Sprite shadowSprite;

    // Статичні дані можуть пережити вихід з Play (якщо вимкнено перезавантаження домену): чистимо їх на старті.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        probes.Clear();
        ringSprite = null;
        shadowSprite = null;
    }

    Unit unit;
    bool flying;
    float foot;                 // де в світі «ноги» відносно центра юніта (по висоті)
    float age;
    float deadTime;
    Color ringTint;
    SpriteRenderer ring;
    SpriteRenderer shadow;

    /// body: SpriteRenderer зі спрайтом юніта (за ним міряємо, де ноги).
    public void Init(Unit owner, UnitData data, SpriteRenderer body)
    {
        unit = owner;
        flying = data.isFlying;

        Probe probe = Measure(body.sprite);
        foot = probe.footLocal * Mathf.Abs(owner.transform.lossyScale.y);

        float width = Mathf.Clamp(data.bodyRadius * 3.6f, 1.1f, 2f);
        ringTint = owner.Team == Team.Player ? PlayerColor : EnemyColor;

        ring = Make("TeamRing", RingSprite(), width, body.sortingLayerID);
        if (!probe.hasShadow) shadow = Make("GroundShadow", ShadowSprite(), width * 1.25f, body.sortingLayerID);

        Place();
    }

    void LateUpdate()
    {
        if (unit == null) return;
        Place();
    }

    void OnDestroy()
    {
        if (ring != null) Destroy(ring.gameObject);
        if (shadow != null) Destroy(shadow.gameObject);
    }

    void Place()
    {
        float dt = Time.deltaTime;
        age += dt;
        if (unit.IsDead) deadTime += dt;

        // Плавно з'являється разом із юнітом і так само згасає, коли він гине.
        float k = Mathf.Clamp01(age / 0.3f) * (1f - Mathf.Clamp01(deadTime / 0.4f));

        Vector3 pos = unit.transform.position;
        float y = pos.y + foot - (flying ? FlyGap : 0f);
        int order = 500 + Mathf.RoundToInt(-pos.y * 10f);             // так само, як порядок малювання самого юніта

        if (ring != null)
        {
            ring.transform.position = new Vector3(pos.x, y, 0f);
            ring.sortingOrder = order - 2;
            Color c = ringTint;
            c.a = RingAlpha * k;
            ring.color = c;
        }

        if (shadow != null)
        {
            shadow.transform.position = new Vector3(pos.x, y, 0f);
            shadow.sortingOrder = order - 3;
            shadow.color = new Color(0f, 0f, 0f, ShadowAlpha * k);
        }
    }

    static SpriteRenderer Make(string objectName, Sprite sprite, float width, int sortingLayerId)
    {
        GameObject go = new GameObject(objectName);
        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sprite = sprite;
        r.sortingLayerID = sortingLayerId;
        go.transform.localScale = new Vector3(width, width, 1f);       // спрайт шириною в 1 одиницю
        return r;
    }

    // ---------------------------------------------------------------- огляд кадру

    static Probe Measure(Sprite s)
    {
        Texture2D tex = s != null ? s.texture : null;

        Probe probe;
        if (tex != null && probes.TryGetValue(tex, out probe)) return probe;

        probe = new Probe();
        probe.footLocal = s != null ? s.bounds.min.y + 0.2f : 0f;      // запасний варіант: низ спрайта
        probe.hasShadow = true;                                        // не знаємо, тож власну тінь не малюємо

        if (tex != null && tex.isReadable && s.rect.x < 0.5f && s.rect.y < 0.5f)
        {
            int w = tex.width;
            int h = tex.height;
            Color32[] px = tex.GetPixels32();

            int minY = h;
            int shadowPixels = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    byte a = px[y * w + x].a;
                    if (a >= 128)
                    {
                        if (y < minY) minY = y;
                    }
                    else if (a > 0)
                    {
                        shadowPixels++;
                    }
                }
            }

            if (minY < h)
            {
                probe.footLocal = (minY - s.pivot.y) / Mathf.Max(1f, s.pixelsPerUnit);   // нижній край тіла
                probe.hasShadow = shadowPixels >= 40;                                    // є намальована тінь під ногами
            }
        }

        if (tex != null) probes[tex] = probe;
        return probe;
    }

    // ---------------------------------------------------------------- картинки кільця й тіні

    // Кільце: чіткий контур і ледь помітна заливка всередині.
    static Sprite RingSprite()
    {
        if (ringSprite != null) return ringSprite;

        Color32[] px = new Color32[TexW * TexH];
        for (int y = 0; y < TexH; y++)
        {
            for (int x = 0; x < TexW; x++)
            {
                float d = EllipseDistance(x, y);
                byte alpha = 0;
                if (d <= 1f) alpha = d >= 0.84f ? (byte)255 : (byte)56;
                px[y * TexW + x] = new Color32(255, 255, 255, alpha);
            }
        }
        ringSprite = MakeSprite(px, FilterMode.Point, "TeamRing");
        return ringSprite;
    }

    // Тінь: м'яка пляма, найтемніша посередині.
    static Sprite ShadowSprite()
    {
        if (shadowSprite != null) return shadowSprite;

        Color32[] px = new Color32[TexW * TexH];
        for (int y = 0; y < TexH; y++)
        {
            for (int x = 0; x < TexW; x++)
            {
                float t = Mathf.Clamp01(1f - EllipseDistance(x, y));
                t = t * t * (3f - 2f * t);
                px[y * TexW + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(t * 255f));
            }
        }
        shadowSprite = MakeSprite(px, FilterMode.Bilinear, "GroundShadow");
        return shadowSprite;
    }

    // 0 у центрі еліпса, 1 на його краю.
    static float EllipseDistance(int x, int y)
    {
        float nx = (x + 0.5f - TexW * 0.5f) / (TexW * 0.5f);
        float ny = (y + 0.5f - TexH * 0.5f) / (TexH * 0.5f);
        return Mathf.Sqrt(nx * nx + ny * ny);
    }

    static Sprite MakeSprite(Color32[] pixels, FilterMode filter, string spriteName)
    {
        Texture2D tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false);
        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        tex.filterMode = filter;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.name = spriteName;

        Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, TexW, TexH), new Vector2(0.5f, 0.5f), TexW, 0, SpriteMeshType.FullRect);
        sprite.name = spriteName;
        return sprite;
    }
}
