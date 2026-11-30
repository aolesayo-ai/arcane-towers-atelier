using System.Collections.Generic;
using UnityEngine;

/// Дрібні ефекти, намальовані кодом: іскри влучання, слід за снарядом, а ще пил і уламки руйнування споруд.
/// Сам створюється при першому використанні, на сцену додавати нічого не треба.
/// Усі частинки лежать в одному списку й оновлюються тут (а не окремим скриптом на кожній іскрі).
public class PixelFx : MonoBehaviour
{
    const int Order = 850;     // вище за юнітів (вони мають 500 + ...), нижче за закляття (900 + ...)

    class Bit
    {
        public SpriteRenderer sr;
        public Vector2 velocity;
        public float age;
        public float life;
        public float size;
        public float endScale;        // у скільки разів частинка змінює розмір до кінця життя (1 = не змінює)
        public float gravity;         // прискорення вниз (для уламків)
        public float drag;            // гальмування (для пилу)
        public bool unscaled;         // жити за справжнім часом (щоб ефект доіграв, коли гра стала на паузу)
        public Color color;
    }

    static PixelFx instance;
    readonly List<Bit> bits = new List<Bit>();

    // Якщо сцену перезавантажили, старий об'єкт зник (instance == null): створюємо новий.
    static PixelFx Instance
    {
        get
        {
            if (instance == null) instance = new GameObject("PixelFx").AddComponent<PixelFx>();
            return instance;
        }
    }

    /// Іскри розлітаються на всі боки: влучання, зникнення снаряда.
    public static void Burst(Vector2 position, Color color, int count = 8, float speed = 3f,
                             float size = 0.14f, float life = 0.35f)
    {
        PixelFx fx = Instance;
        color.a = 1f;                                                   // як і раніше: починає з повної яскравості
        for (int i = 0; i < count; i++)
        {
            float angle = Random.value * Mathf.PI * 2f;
            Vector2 velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed * Random.Range(0.4f, 1f);
            fx.Add(PixelSprites.Square(), position, color, size * Random.Range(0.7f, 1.2f), life * Random.Range(0.7f, 1f),
                   velocity, 0.4f, 0f, 0f, false);
        }
    }

    /// Одна нерухома плямка, що згасає: слід за снарядом.
    public static void Puff(Vector2 position, Color color, float size, float life)
    {
        color.a = 1f;
        Instance.Add(PixelSprites.Square(), position, color, size, life, Vector2.zero, 0.4f, 0f, 0f, false);
    }

    /// Хмаринка пилу чи диму: м'яка, росте, повільно здіймається й тане.
    public static void Dust(Vector2 position, Color color, float size, float life, Vector2 velocity, bool unscaled)
    {
        Instance.Add(PixelSprites.Puff(), position, color, size, life, velocity, 1.9f, 0f, 1.6f, unscaled);
    }

    /// Уламок: квадратик, який вилітає й падає вниз.
    public static void Debris(Vector2 position, Color color, float size, float life, Vector2 velocity, bool unscaled)
    {
        Instance.Add(PixelSprites.Square(), position, color, size, life, velocity, 0.8f, 14f, 0f, unscaled);
    }

    void Add(Sprite sprite, Vector2 position, Color color, float size, float life, Vector2 velocity,
             float endScale, float gravity, float drag, bool unscaled)
    {
        SpriteRenderer sr = PixelSprites.Spawn(transform, "Bit", sprite, color, size, Order);
        sr.transform.position = new Vector3(position.x, position.y, 0f);

        Bit b = new Bit();
        b.sr = sr;
        b.velocity = velocity;
        b.life = life;
        b.size = size;
        b.endScale = endScale;
        b.gravity = gravity;
        b.drag = drag;
        b.unscaled = unscaled;
        b.color = color;
        bits.Add(b);
    }

    void Update()
    {
        float scaledDt = Time.deltaTime;
        float realDt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

        for (int i = bits.Count - 1; i >= 0; i--)
        {
            Bit b = bits[i];
            float dt = b.unscaled ? realDt : scaledDt;
            b.age += dt;

            if (b.sr == null || b.age >= b.life)
            {
                if (b.sr != null) Destroy(b.sr.gameObject);
                bits.RemoveAt(i);
                continue;
            }

            float k = b.age / b.life;                                   // 0 = щойно з'явилась, 1 = зникла

            b.velocity.y -= b.gravity * dt;
            if (b.drag > 0f) b.velocity *= Mathf.Max(0f, 1f - b.drag * dt);
            b.sr.transform.position += new Vector3(b.velocity.x, b.velocity.y, 0f) * dt;

            float s = b.size * Mathf.Lerp(1f, b.endScale, k);           // росте або дрібнішає
            b.sr.transform.localScale = new Vector3(s, s, 1f);

            Color c = b.color;
            c.a = b.color.a * (1f - k * k);                             // згасає
            b.sr.color = c;
        }
    }
}
