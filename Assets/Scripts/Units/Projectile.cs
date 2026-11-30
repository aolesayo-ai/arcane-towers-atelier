using UnityEngine;

/// Снаряд летить за ціллю й завдає шкоду при влученні.
/// Якщо ціль померла в польоті, снаряд зникає (розділ 6 плану).
///
/// Два способи отримати снаряд:
///   1. Префаб з цим скриптом (UnitData.projectilePrefab): свій арт.
///   2. Projectile.Launch(...): чарівна куля, намальована кодом, зі слідом і іскрами при влученні.
public class Projectile : MonoBehaviour
{
    ITargetable target;
    float damage;
    float speed = 9f;

    // Лише для кулі, створеної через Launch. Снаряд із префаба цього не використовує.
    bool procedural;
    Color color;
    float size;
    float aimHeight;        // на скільки вище за «точку» цілі влучаємо (щоб куля летіла в груди, а не в ноги)
    float trailTimer;

    public void Init(ITargetable target, float damage, float speed)
    {
        this.target = target;
        this.damage = damage;
        this.speed = speed;
    }

    /// Випускає чарівну кулю з точки from. height = висота вильоту й влучання над точкою юніта.
    public static Projectile Launch(Vector2 from, ITargetable target, float damage, float speed,
                                    Color color, float size, float height)
    {
        GameObject go = new GameObject("Bolt");
        go.transform.position = new Vector3(from.x, from.y + height, 0f);

        // Куля = кольорове коло й менше біле «ядро» всередині.
        PixelSprites.Spawn(go.transform, "Orb", PixelSprites.Orb(), color, size, 800);
        PixelSprites.Spawn(go.transform, "Core", PixelSprites.Orb(), Color.white, size * 0.5f, 801);

        Projectile p = go.AddComponent<Projectile>();
        p.Init(target, damage, speed);
        p.procedural = true;
        p.color = color;
        p.size = size;
        p.aimHeight = height;
        SoundFx.PlayVaried(SoundId.Shoot, 0.8f, 0.1f);
        return p;
    }

    void Update()
    {
        if (target == null || target.IsDead)
        {
            // Ціль померла в польоті: куля розсипається дрібними іскрами.
            if (procedural) PixelFx.Burst(transform.position, color, 4, 2f, size * 0.4f, 0.25f);
            Destroy(gameObject);
            return;
        }

        Vector2 pos = transform.position;
        Vector2 aim = target.Position + Vector2.up * aimHeight;
        Vector2 toTarget = aim - pos;
        float step = speed * Time.deltaTime;

        if (toTarget.magnitude <= step + target.Radius * 0.5f)
        {
            target.TakeDamage(damage);
            if (procedural) PixelFx.Burst(pos, color, 9, 3.5f, size * 0.45f, 0.4f);
            Destroy(gameObject);
            return;
        }

        if (procedural)
        {
            // Слід: кожні 0.03 с лишаємо позаду плямку, яка згасає.
            trailTimer -= Time.deltaTime;
            if (trailTimer <= 0f)
            {
                trailTimer = 0.03f;
                PixelFx.Puff(pos, color, size * 0.7f, 0.25f);
            }
        }

        transform.position = pos + toTarget.normalized * step;
        transform.right = toTarget;   // повертаємо спрайт у бік польоту
    }
}
