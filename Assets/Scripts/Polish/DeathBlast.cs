using UnityEngine;

/// Спалах вибуху (Агата, коли гине): коло, що швидко росте до радіуса вибуху й тане, і яскраве ядро всередині.
/// Нічого в сцені не потрібно: об'єкт створює Unit.Explode через DeathBlast.Spawn(...) і сам зникає.
public class DeathBlast : MonoBehaviour
{
    const float Life = 0.45f;          // скільки секунд триває спалах
    const float Squash = 0.7f;         // арена видна під кутом, тому коло трохи приплюснуте

    static Sprite disc;

    SpriteRenderer ring;
    SpriteRenderer core;
    Color ringColor;
    float radius;
    float age;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        disc = null;
    }

    /// center: де вибух, radius: радіус вибуху (світові одиниці), color: колір кола.
    public static void Spawn(Vector2 center, float radius, Color color)
    {
        GameObject go = new GameObject("DeathBlast");
        go.transform.position = new Vector3(center.x, center.y, 0f);
        DeathBlast blast = go.AddComponent<DeathBlast>();
        blast.Begin(radius, color);
    }

    void Begin(float blastRadius, Color color)
    {
        radius = Mathf.Max(0.3f, blastRadius);
        ringColor = color;
        ring = MakeLayer("Ring", 800);
        core = MakeLayer("Core", 801);
        Apply(0f);
    }

    SpriteRenderer MakeLayer(string layerName, int order)
    {
        GameObject go = new GameObject(layerName);
        go.transform.SetParent(transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Disc();
        sr.sortingOrder = order;
        return sr;
    }

    void Update()
    {
        age += Time.deltaTime;
        float k = age / Life;
        if (k >= 1f)
        {
            Destroy(gameObject);
            return;
        }
        Apply(k);
    }

    // k: 0 = початок спалаху, 1 = кінець.
    void Apply(float k)
    {
        float ease = 1f - (1f - k) * (1f - k);                 // швидко росте, потім сповільнюється

        float ringSize = radius * 2f * ease;
        ring.transform.localScale = new Vector3(ringSize, ringSize * Squash, 1f);
        ring.color = new Color(ringColor.r, ringColor.g, ringColor.b, 0.6f * (1f - k));

        float coreSize = radius * 1.2f * (0.3f + 0.7f * ease);
        core.transform.localScale = new Vector3(coreSize, coreSize * Squash, 1f);
        core.color = new Color(1f, 0.95f, 0.7f, 0.9f * (1f - k) * (1f - k));
    }

    // Біла м'яка пляма діаметром 1 світова одиниця; колір і розмір ставимо вже на SpriteRenderer.
    static Sprite Disc()
    {
        if (disc != null) return disc;

        const int size = 48;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;                      // чіткі пікселі, як у всій грі
        tex.wrapMode = TextureWrapMode.Clamp;

        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = d >= 1f ? 0f : Mathf.Clamp01((1f - d) * 3f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();

        disc = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size, 0, SpriteMeshType.FullRect);
        disc.name = "death_blast_disc";
        return disc;
    }
}
