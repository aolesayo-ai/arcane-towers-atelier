using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// Одне закляття, що вже кинули: завдає шкоду чи лікує й малює піксельний ефект.
/// Створюється викликом SpellInstance.Cast(...), сам видаляється, коли ефект закінчився.
///   Damage: коло-попередження + вихор, потім удар, хвиля й бризки.
///   Heal:   чарівна печатка, що повільно обертається, іскри вгору й лікування кожні 0,5 с.
///
/// Чарівниці Ательє й Крислаті колдують по-різному (caster):
///   Ательє  : чисті кола й шестикутна зірка, кольори з ассета (блакитний удар, зелене лікування), квадратики й плюси.
///   Крислаті: шипасте кільце, око в перевернутій пентаграмі, гострі уламки, інші кольори
///             (малиновий удар, бузкове лікування). Око кліпає, печатка крутиться в протилежний бік.
public class SpellInstance : MonoBehaviour
{
    // Порядок малювання: вище, ніж юніти (вони мають 500 + ...).
    const int OrderFill = 900;
    const int OrderMain = 910;
    const int OrderBits = 920;

    const int VortexArms = 3;        // скільки «рукавів» у вихора
    const int VortexPerArm = 10;     // скільки квадратиків у кожному рукаві

    // Одна дрібна частинка (крапля чи іскра): летить, мало-помалу блякне й зникає.
    class Bit
    {
        public SpriteRenderer sr;
        public Vector2 velocity;
        public float gravity;
        public float age;
        public float life;
        public Color color;
        public float size;
    }

    // Кольори Крислатих (в ассеті SpellData лише кольори Ательє).
    static readonly Color BrimmedDamageMain = new Color(0.88f, 0.27f, 0.50f);
    static readonly Color BrimmedDamageAccent = new Color(0.98f, 0.74f, 0.90f);
    static readonly Color BrimmedHealMain = new Color(0.60f, 0.42f, 0.95f);
    static readonly Color BrimmedHealAccent = new Color(0.90f, 0.72f, 1f);

    SpellData data;
    Team caster;
    Vector2 center;
    bool dark;                       // кинули Крислаті: інший вигляд
    Color mainColor;
    Color accentColor;
    readonly List<Bit> bits = new List<Bit>();

    /// Кинути закляття в точку на арені.
    public static void Cast(SpellData data, Team caster, Vector2 center)
    {
        if (data == null) return;

        GameObject go = new GameObject("Spell_" + data.name);
        go.transform.position = new Vector3(center.x, center.y, 0f);
        go.AddComponent<SpellInstance>().Begin(data, caster, center);
    }

    void Begin(SpellData spell, Team casterTeam, Vector2 point)
    {
        data = spell;
        caster = casterTeam;
        center = point;

        dark = casterTeam == Team.Enemy;
        bool heal = spell.effect == SpellEffect.Heal;
        mainColor = dark ? (heal ? BrimmedHealMain : BrimmedDamageMain) : spell.mainColor;
        accentColor = dark ? (heal ? BrimmedHealAccent : BrimmedDamageAccent) : spell.accentColor;

        StartCoroutine(data.effect == SpellEffect.Heal ? RunHeal() : RunDamage());
    }

    // =====================================================================
    //  DAMAGE: Втручання Кіфрі
    // =====================================================================

    IEnumerator RunDamage()
    {
        float diameter = data.radius * 2f;
        float delay = Mathf.Max(0.1f, data.hitDelay);

        SpriteRenderer ring = PixelSprites.Spawn(transform, "Ring", dark ? PixelSprites.ThornRing() : PixelSprites.Ring(false), mainColor, diameter, OrderMain);
        SpriteRenderer fill = PixelSprites.Spawn(transform, "Fill", PixelSprites.Disc(), WithAlpha(mainColor, 0.12f), diameter, OrderFill);

        int count = VortexArms * VortexPerArm;
        SpriteRenderer[] vortex = new SpriteRenderer[count];
        for (int i = 0; i < count; i++)
            vortex[i] = PixelSprites.Spawn(transform, "Vortex", dark ? PixelSprites.Shard() : PixelSprites.Square(), mainColor, 0.2f, OrderBits);

        // Вихор крутиться й розростається, поки не мине hitDelay.
        float t = 0f;
        while (t < delay)
        {
            t += Time.deltaTime;
            UpdateVortex(vortex, Mathf.Clamp01(t / delay), t);
            ring.color = WithAlpha(mainColor, 0.6f + 0.3f * Mathf.Sin(t * 14f));
            yield return null;
        }

        ApplyDamage();

        for (int i = 0; i < count; i++) Destroy(vortex[i].gameObject);
        Destroy(fill.gameObject);

        yield return StartCoroutine(Splash(ring, diameter));
        Destroy(gameObject);
    }

    void ApplyDamage()
    {
        // Спершу збираємо цілі в окремий список: шкода може вбити ціль і змінити UnitRegistry.
        List<ITargetable> hit = new List<ITargetable>();
        IReadOnlyList<ITargetable> all = UnitRegistry.All;
        for (int i = 0; i < all.Count; i++)
        {
            ITargetable t = all[i];
            if (t == null || t.IsDead || t.Team == caster) continue;      // б'ємо лише ворога
            if (UnitRegistry.EdgeDistance(center, t) > data.radius) continue;
            hit.Add(t);
        }

        for (int i = 0; i < hit.Count; i++)
        {
            bool building = (hit[i].Kind & TargetMask.Building) != 0;
            float damage = building ? data.amount * data.buildingMultiplier : data.amount;
            hit[i].TakeDamage(damage);

            // Додатково: вихор сповільнює ворожі війська (споруди не рухаються, тому їх не стосується).
            Unit unit = hit[i] as Unit;
            if (unit != null && !unit.IsDead && data.slowMultiplier < 0.999f) unit.ApplySlow(data.slowMultiplier, data.slowDuration);
        }

        if (hit.Count > 0) CameraShake.Shake(0.18f, 0.3f);      // удар відчутно «б'є» по екрану
    }

    void UpdateVortex(SpriteRenderer[] vortex, float k, float time)
    {
        float grow = Mathf.SmoothStep(0.1f, 1f, Mathf.Clamp01(k * 2.2f));   // розростається за перші ~45% часу
        float appear = Mathf.Clamp01(k * 5f);                                 // плавна поява

        for (int i = 0; i < vortex.Length; i++)
        {
            int arm = i % VortexArms;
            float s = (float)(i / VortexArms + 1) / VortexPerArm;             // 0.1 ... 1: відстань уздовж рукава
            float angle = arm * Mathf.PI * 2f / VortexArms + s * 2.8f - time * 7f;
            float radius = s * data.radius * 0.95f * grow;

            SpriteRenderer sr = vortex[i];
            sr.transform.localPosition = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;

            float size = Mathf.Lerp(0.3f, 0.12f, s);                          // ближче до центру крупніші
            if (dark)
            {
                size *= 1.6f;                                                  // уламки тонкі: робимо їх більшими
                sr.transform.rotation = Quaternion.Euler(0f, 0f, angle * Mathf.Rad2Deg + 90f);   // вздовж руху по спіралі
            }
            sr.transform.localScale = new Vector3(size, size, 1f);

            Color c = Color.Lerp(accentColor, mainColor, s);
            c.a = appear;
            sr.color = c;
        }
    }

    // Удар: хвиля розходиться кільцем, а бризки розлітаються в боки.
    IEnumerator Splash(SpriteRenderer wave, float diameter)
    {
        for (int i = 0; i < 18; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            Vector2 velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(2.5f, 6f) + Vector2.up * 2f;
            Vector2 start = center + Random.insideUnitCircle * data.radius * 0.5f;
            Color color = i % 3 == 0 ? accentColor : mainColor;
            AddBit(start, dark ? PixelSprites.Shard() : PixelSprites.Square(), color, Random.Range(0.14f, 0.24f) * (dark ? 1.5f : 1f), velocity, -12f, Random.Range(0.45f, 0.8f));
        }

        const float life = 0.45f;
        float t = 0f;
        while (t < life || bits.Count > 0)
        {
            float dt = Time.deltaTime;
            t += dt;
            UpdateBits(dt);

            float k = Mathf.Clamp01(t / life);
            float size = Mathf.Lerp(diameter * 0.35f, diameter * 1.15f, 1f - (1f - k) * (1f - k));
            wave.transform.localScale = new Vector3(size, size, 1f);
            wave.color = WithAlpha(accentColor, 1f - k);
            yield return null;
        }
    }

    // =====================================================================
    //  HEAL: Лікувальна печатка
    // =====================================================================

    IEnumerator RunHeal()
    {
        float diameter = data.radius * 2f;
        float duration = Mathf.Max(0.5f, data.healDuration);
        const float tickTime = 0.5f;
        int ticks = Mathf.Max(1, Mathf.RoundToInt(duration / tickTime));
        float perTick = data.amount / ticks;

        SpriteRenderer fill = PixelSprites.Spawn(transform, "Fill", PixelSprites.Disc(), WithAlpha(mainColor, 0.15f), diameter, OrderFill);
        SpriteRenderer seal = PixelSprites.Spawn(transform, "Seal", dark ? PixelSprites.EyeSeal() : PixelSprites.Seal(), mainColor, diameter, OrderMain);

        // Крислаті: у центрі печатки око, яке стежить і кліпає.
        SpriteRenderer eye = null;
        float eyeSize = diameter * 0.3f;
        if (dark) eye = PixelSprites.Spawn(transform, "Eye", PixelSprites.Eye(), accentColor, eyeSize, OrderMain + 1);

        float total = duration + 0.5f;     // + пів секунди на згасання
        float t = 0f;
        float nextTick = 0.3f;             // перше лікування, коли печатка вже з'явилась
        float sparkTimer = 0f;
        float pulse = 0f;
        int done = 0;

        while (t < total)
        {
            float dt = Time.deltaTime;
            t += dt;

            float appear = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.3f));
            float fade = Mathf.Clamp01((total - t) / 0.5f);
            pulse = Mathf.Max(0f, pulse - dt * 4f);

            float size = diameter * appear * (1f + 0.06f * pulse);
            seal.transform.localScale = new Vector3(size, size, 1f);
            seal.transform.rotation = Quaternion.Euler(0f, 0f, dark ? t * 22f : -t * 30f);     // Крислаті крутяться в інший бік
            seal.color = WithAlpha(mainColor, fade);
            if (eye != null)
            {
                float blink = Mathf.Repeat(t, 2.4f) < 0.12f ? 0.15f : 1f;                      // раз на 2,4 с кліпає
                float eyeScale = eyeSize * appear * (1f + 0.06f * pulse);
                eye.transform.localScale = new Vector3(eyeScale, eyeScale * blink, 1f);
                eye.color = WithAlpha(accentColor, fade);
            }
            fill.transform.localScale = new Vector3(size, size, 1f);
            fill.color = WithAlpha(mainColor, 0.15f * fade);

            // Іскорки піднімаються з кола вгору.
            sparkTimer -= dt;
            if (sparkTimer <= 0f && fade > 0.2f)
            {
                sparkTimer = 0.08f;
                Vector2 p = center + Random.insideUnitCircle * data.radius * 0.9f;
                AddBit(p, dark ? PixelSprites.Shard() : PixelSprites.Spark(), accentColor, 0.28f, new Vector2(0f, Random.Range(0.8f, 1.6f)), 0f, 0.8f);
            }

            // Лікування порціями кожні 0,5 с.
            if (done < ticks && t >= nextTick)
            {
                HealTick(perTick);
                done++;
                nextTick += tickTime;
                pulse = 1f;
            }

            UpdateBits(dt);
            yield return null;
        }

        Destroy(seal.gameObject);
        Destroy(fill.gameObject);
        if (eye != null) Destroy(eye.gameObject);

        while (bits.Count > 0)
        {
            UpdateBits(Time.deltaTime);
            yield return null;
        }
        Destroy(gameObject);
    }

    void HealTick(float amount)
    {
        List<Unit> healed = new List<Unit>();
        IReadOnlyList<ITargetable> all = UnitRegistry.All;
        for (int i = 0; i < all.Count; i++)
        {
            Unit u = all[i] as Unit;                                       // лікуємо лише юнітів, не вежі
            if (u == null || u.IsDead || u.Team != caster) continue;       // і лише своїх
            if (UnitRegistry.EdgeDistance(center, u) > data.radius) continue;
            healed.Add(u);
        }

        for (int i = 0; i < healed.Count; i++)
        {
            healed[i].Heal(amount);
            Vector2 p = healed[i].Position + new Vector2(Random.Range(-0.3f, 0.3f), 0.4f);
            AddBit(p, dark ? PixelSprites.Shard() : PixelSprites.Spark(), accentColor, 0.3f, new Vector2(0f, 1.4f), 0f, 0.6f);
        }
    }

    // =====================================================================
    //  Дрібні частинки
    // =====================================================================

    void AddBit(Vector2 position, Sprite sprite, Color color, float size, Vector2 velocity, float gravity, float life)
    {
        SpriteRenderer sr = PixelSprites.Spawn(transform, "Bit", sprite, color, size, OrderBits);
        sr.transform.position = new Vector3(position.x, position.y, 0f);
        if (dark) sr.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 180f));     // уламки лежать як упали

        Bit b = new Bit();
        b.sr = sr;
        b.velocity = velocity;
        b.gravity = gravity;
        b.life = life;
        b.color = color;
        b.size = size;
        bits.Add(b);
    }

    void UpdateBits(float dt)
    {
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            Bit b = bits[i];
            b.age += dt;

            if (b.sr == null || b.age >= b.life)
            {
                if (b.sr != null) Destroy(b.sr.gameObject);
                bits.RemoveAt(i);
                continue;
            }

            float k = b.age / b.life;
            b.velocity.y += b.gravity * dt;
            b.sr.transform.position += new Vector3(b.velocity.x, b.velocity.y, 0f) * dt;

            float size = b.size * (1f - 0.5f * k);
            b.sr.transform.localScale = new Vector3(size, size, 1f);

            Color c = b.color;
            c.a = 1f - k * k;
            b.sr.color = c;
        }
    }

    static Color WithAlpha(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }
}
