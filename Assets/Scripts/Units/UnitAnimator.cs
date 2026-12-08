using UnityEngine;

/// Оживляє спрайт юніта кодом, без жодного кадру анімації:
///   * дихання: стоячий юніт ледь помітно витягується й стискається, літаючий ще й плавно ширяє вгору-вниз;
///   * рух: літаючий нахиляється вперед і ширяє хвилями, наземний підстрибує в такт крокам;
///   * атака: замах назад, потім ривок уперед (ближній бій) або віддача (стрілець) і спалах там, де вилітає чарівна куля;
///   * удар по юніту: коротке червоне миготіння й тремтіння, лікування: зелений відблиск;
///   * поява: юніт «вискакує» з невеликим перельотом; смерть: літаючий падає й крутиться, наземний розпливається.
///
/// Цей скрипт додає сам Unit (у Setup), у префабах нічого чіпати не треба. Щоб рух юніта по арені
/// й анімація спрайта не заважали одне одному, скрипт створює дочірній об'єкт «Visual» і переносить на нього спрайт.
/// Якщо в префаба є власний Animator, цей скрипт не вмикається.
///
/// Сила всіх рухів: поле Animation Strength в UnitData (0 = нерухомо, 1 = звичайно, 2 = дуже жваво).
public class UnitAnimator : MonoBehaviour
{
    // Усі відстані тут у частках висоти спрайта (0.1 = десята частина), тож однаково працює для великих і малих юнітів.
    const float HoverAmp = 0.035f;       // політ: на скільки ширяє вгору-вниз
    const float HoverHz = 0.55f;         // ...і як повільно (кількість хвиль за секунду)
    const float StepAmp = 0.025f;        // наземний біг: висота підстрибування
    const float BreathAmp = 0.022f;      // дихання: на скільки витягується спрайт
    const float LeanDeg = 7f;            // нахил уперед під час руху (градуси)
    const float WindupAmp = 0.035f;      // замах: відхід назад перед ударом
    const float LungeAmp = 0.10f;        // ближній бій: ривок уперед
    const float RecoilAmp = 0.045f;      // стрілець: віддача назад
    const float AttackRecover = 0.25f;   // скільки триває рух після самого удару (секунд)
    const float AttackPose = 0.15f;      // за скільки секунд до удару вмикається кадр замаху (піксельні кадри)
    const float AppearTime = 0.4f;       // поява (секунд)
    const float DeathTime = 1.0f;        // смерть (секунд); менше за Corpse Time у Unit, бо потім об'єкт зникає
    const float HitFlashTime = 0.12f;
    const float HealFlashTime = 0.3f;

    static readonly Color HitTint = new Color(1f, 0.45f, 0.45f, 1f);
    static readonly Color HealTint = new Color(0.6f, 1f, 0.7f, 1f);

    Unit unit;
    UnitData data;
    Health health;
    Transform visual;
    SpriteRenderer sr;
    Color baseColor;
    FrameSet frames;       // піксельні кадри з PNG (null = малюємо звичайний спрайт з префаба)
    float frameClock;      // скільки кадрів уже програно в циклі idle/move
    int lastFrameIndex = -1;   // який кадр ходи був минулого разу (щоб помітити крок)

    float spriteH;        // висота спрайта (одиниці спрайта: так само рахується локальне зміщення)
    float bottom;          // нижній край спрайта: щоб при стисканні «ноги» лишались на місці
    float phase;           // у кожного юніта свій зсув, щоб усі не дихали синхронно
    float age;
    float moveBlend;       // 0 = стоїть, 1 = іде (плавно перемикається)
    float lean;            // поточний нахил уперед (згладжений)

    float attackT = -1f;   // скільки секунд триває атака (-1 = не атакує)
    float hitTime;
    bool released;         // чи вже був «момент удару» цієї атаки
    bool ranged;

    float flashT;
    float flashLen = HitFlashTime;
    Color flashColor;

    bool dying;
    float deathT;

    /// Створює дочірній об'єкт «Visual» зі спрайтом юніта й повертає його SpriteRenderer:
    /// далі Unit керує саме ним (повертає і напрямок, і порядок малювання).
    /// Якщо оживляти нічого, повертає той самий original, і скрипт вимикається.
    public SpriteRenderer Init(Unit owner, SpriteRenderer original, UnitData unitData)
    {
        unit = owner;
        data = unitData;

        if (original == null || original.sprite == null || data.animationStrength <= 0f)
        {
            enabled = false;
            return original;
        }

        GameObject go = new GameObject("Visual");
        visual = go.transform;
        visual.SetParent(transform, false);

        sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = original.sprite;
        sr.color = original.color;
        sr.flipX = original.flipX;
        sr.flipY = original.flipY;
        sr.sharedMaterial = original.sharedMaterial;
        sr.sortingLayerID = original.sortingLayerID;
        sr.sortingOrder = original.sortingOrder;
        sr.maskInteraction = original.maskInteraction;
        original.enabled = false;                       // старий спрайт на корені більше не малюємо

        // Піксельні кадри (якщо в UnitData задано папку): мають такий самий розмір, як звичайний спрайт.
        if (!string.IsNullOrEmpty(data.framesFolder))
        {
            float scale = Mathf.Max(0.01f, data.framesScale);
            float height = original.sprite.bounds.size.y * scale;
            // Якщо задано Frames Pixels Per Unit, розмір рахуємо у світових одиницях (з урахуванням масштабу юніта):
            // тоді юніти з однаковим числом будуть однакові на екрані, хоч би які були їхні старі картинки.
            float ppu = 0f;
            if (data.framesPixelsPerUnit > 0f)
                ppu = data.framesPixelsPerUnit * Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.y)) / scale;
            FrameSet set = FrameLibrary.Get(data.framesFolder, height, ppu);
            if (set.HasAny)
            {
                // Кроки ногами чи хвилі плаща, добудовані кодом поверх кадрів з PNG, і світлий контур (див. WalkFrames).
                string setKey = data.framesFolder + "@" + height.ToString("F3") + "@" + ppu.ToString("F3");
                if (data.walkStyle != WalkStyle.None)
                {
                    set = WalkFrames.Apply(set, setKey, data.walkStyle, data.walkLegHeight);
                }
                if (data.outlineColor.a > 0.01f)
                {
                    set = WalkFrames.AddOutline(set, setKey + "@" + data.walkStyle, data.outlineColor);
                }
                frames = set;
                sr.sprite = set.First;
            }
        }

        baseColor = sr.color;
        Bounds bounds = sr.sprite.bounds;
        spriteH = bounds.size.y;
        bottom = bounds.min.y;
        phase = Random.Range(0f, 6.28f);

        health = owner.Health;
        health.Damaged += OnDamaged;
        health.Healed += OnHealed;

        // Кільце команди й (за потреби) тінь на землі під юнітом.
        gameObject.AddComponent<UnitGround>().Init(owner, data, sr);

        return sr;
    }

    void OnDestroy()
    {
        if (health == null) return;
        health.Damaged -= OnDamaged;
        health.Healed -= OnHealed;
    }

    /// Unit кличе це на початку кожної атаки (разом зі звуком).
    public void PlayAttack()
    {
        if (sr == null) return;
        attackT = 0f;
        released = false;
        hitTime = Mathf.Max(0.05f, data.hitDelay);
        ranged = data.attackRange >= 2.5f;
    }

    void OnDamaged(float amount)
    {
        flashColor = HitTint;
        flashLen = HitFlashTime;
        flashT = flashLen;
    }

    void OnHealed(float amount)
    {
        if (flashT > 0f) return;                         // миготіння від удару важливіше за відблиск лікування
        flashColor = HealTint;
        flashLen = HealFlashTime;
        flashT = flashLen;
    }

    void Update()
    {
        if (sr == null) return;

        float dt = Time.deltaTime;
        age += dt;

        if (unit.IsDead)
        {
            UpdateDeath(dt);
            return;
        }

        float f = unit.Facing;                           // +1 дивиться праворуч, -1 ліворуч
        float time = Time.time + phase;
        float flying = data.isFlying ? 1f : 0f;

        // Миготіння від удару чи лікування.
        Color color = baseColor;
        float flashK = 0f;
        if (flashT > 0f)
        {
            flashT -= dt;
            flashK = Mathf.Clamp01(flashT / flashLen);
            color = Color.Lerp(baseColor, flashColor, flashK);
        }
        color.a = baseColor.a * Mathf.Clamp01(age / 0.15f);   // плавна поява
        sr.color = color;

        // Плавний перехід «стоїть <-> іде» (приблизно за 0.2 с), щоб рухи не перемикались різко.
        bool moving = unit.State == UnitState.Moving || unit.State == UnitState.Chasing;
        moveBlend = Mathf.MoveTowards(moveBlend, moving ? 1f : 0f, dt * 5f);
        float idle = 1f - moveBlend;

        if (frames != null) UpdateFrame(moving, dt);
        // У намальованої ходьби підстрибування вже є в самих кадрах, тож кодом його не додаємо.
        float hopK = (frames != null && frames.move.Length > 0) ? 0f : 1f;

        // ----- Дихання й політ на місці -----
        float breath = Mathf.Sin(time * Mathf.PI * 2f * HoverHz);
        float offY = idle * flying * HoverAmp * breath;      // літаючий ширяє вгору-вниз...
        float dSy = idle * BreathAmp * breath;               // ...а тіло одночасно ледь витягується (вдих)
        float dSx = -idle * BreathAmp * 0.5f * breath;
        float sway = idle * 1.4f * Mathf.Sin(time * Mathf.PI * 2f * 0.37f);   // дуже повільне похитування

        // ----- Рух -----
        float leanTarget = 0f;
        if (moveBlend > 0.001f)
        {
            if (flying > 0f)
            {
                offY += moveBlend * HoverAmp * 1.3f * Mathf.Sin(time * Mathf.PI * 2f * HoverHz * 1.8f);
                leanTarget = LeanDeg;                                         // летить, нахилившись уперед
            }
            else
            {
                float stepRate = 0.8f + 0.35f * data.moveSpeed;               // скільки кроків за секунду
                float stride = Mathf.Sin(time * Mathf.PI * stepRate);
                float hop = Mathf.Abs(stride);
                offY += moveBlend * StepAmp * hop * hopK;
                dSy += moveBlend * 0.03f * (hop - 0.5f);                      // у стрибку витягується, при приземленні стискається
                dSx -= moveBlend * 0.015f * (hop - 0.5f);
                sway += moveBlend * 2.5f * stride;
                leanTarget = LeanDeg * 0.45f;
            }
        }
        lean = Mathf.Lerp(lean, leanTarget, 1f - Mathf.Exp(-8f * dt));

        // ----- Атака -----
        float forward = 0f;                                  // зсув уздовж погляду (частка висоти)
        float attackLean = 0f;                               // додатковий нахил (градуси, + уперед)
        if (attackT >= 0f)
        {
            attackT += dt;
            float windup = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(attackT / hitTime));
            float afterHit = attackT - hitTime;
            float release = Mathf.Clamp01(afterHit / 0.08f);                  // замах швидко відпускається
            float pull = windup * (1f - release);
            float punch = afterHit > 0f ? Mathf.Sin(Mathf.Clamp01(afterHit / AttackRecover) * Mathf.PI) : 0f;

            forward = -WindupAmp * pull + (ranged ? -RecoilAmp : LungeAmp) * punch;
            attackLean = -4f * pull + (ranged ? 6f : 9f) * punch;             // назад у замаху, уперед у ударі
            dSx += 0.06f * punch;
            dSy -= 0.04f * punch;

            if (!released && attackT >= hitTime)
            {
                released = true;
                CastFlash();
            }
            if (afterHit >= AttackRecover) attackT = -1f;
        }

        // ----- Тремтіння від удару -----
        float shake = flashColor == HitTint ? flashK * 0.02f * Mathf.Sin(age * 90f) : 0f;

        // ----- Крок ногами: тіло на 1 піксель підстрибує, крім моменту, коли стопа торкається землі;
        //       мантія ширяє: тіло двічі за цикл плавно піднімається й опускається -----
        float pixelBob = 0f;
        if (frames != null && moveBlend > 0.5f && frames.move.Length > 0 &&
            (data.walkStyle == WalkStyle.Legs || data.walkStyle == WalkStyle.Robe))
        {
            int stepIndex = (int)frameClock % frames.move.Length;
            float stepPhase = 2f * Mathf.PI * stepIndex / frames.move.Length;
            float pixel = 1f / Mathf.Max(1f, sr.sprite.pixelsPerUnit);
            if (data.walkStyle == WalkStyle.Legs)
            {
                if (Mathf.Abs(Mathf.Cos(stepPhase)) >= 0.7f) pixelBob = pixel;
            }
            else
            {
                pixelBob = Mathf.Round(1.2f * Mathf.Cos(2f * stepPhase)) * pixel;
            }
        }

        // ----- Збираємо все разом -----
        float k = data.animationStrength;
        float pop = Pop(age / AppearTime);                   // поява з невеликим перельотом
        // Піксельні кадри не нахиляємо й не стискаємо: при повороті й нецілому масштабі пікселі стають нерівними.
        // Їхній рух (дихання, нахил, жест) уже намальований у кадрах, а код лише ширяє й робить ривок.
        float shapeK = frames != null ? 0f : 1f;
        float scaleX = (1f + dSx * k * shapeK) * pop;
        float scaleY = (1f + dSy * k * shapeK) * pop;
        float angle = ((-lean - attackLean) * f + sway) * shapeK;   // нахил уперед = за годинниковою стрілкою, коли дивиться праворуч

        float x = (forward * f + shake) * k * spriteH;
        float y = offY * k * spriteH + bottom * (1f - scaleY) + pixelBob;   // другий доданок тримає «ноги» на місці

        visual.localPosition = new Vector3(x, y, 0f);
        visual.localScale = new Vector3(scaleX, scaleY, 1f);
        visual.localRotation = Quaternion.Euler(0f, 0f, angle * k);
    }

    // Вибирає піксельний кадр за станом юніта: удар, атака, потім цикл ходьби чи спокою.
    void UpdateFrame(bool moving, float dt)
    {
        Sprite next = null;
        bool hurt = flashT > 0f && flashColor == HitTint;
        float poseStart = hitTime - AttackPose;

        if (hurt && frames.hit.Length > 0)
        {
            next = frames.hit[0];
        }
        else if (attackT >= 0f && frames.attack.Length > 0 && attackT >= poseStart)
        {
            // Останній кадр атаки це сам удар: він вмикається точно в момент удару й тримається до кінця руху.
            // Кадри перед ним (замах) розтягуються на AttackPose секунд до удару.
            int last = frames.attack.Length - 1;
            int index = last;
            if (last > 0 && attackT < hitTime)
            {
                float windup = Mathf.Clamp01((attackT - poseStart) / AttackPose);
                index = Mathf.Min(last - 1, (int)(windup * last));
            }
            next = frames.attack[index];
        }
        else
        {
            bool walk = moving && frames.move.Length > 0;
            Sprite[] loop = walk ? frames.move : frames.idle;
            if (loop.Length == 0) loop = frames.move.Length > 0 ? frames.move : frames.attack;
            if (loop.Length > 0)
            {
                // Спокій (дихання) може йти повільніше за ходьбу.
                float fps = data.framesPerSecond;
                if (!walk && loop == frames.idle && data.idleFramesPerSecond > 0f) fps = data.idleFramesPerSecond;
                frameClock += dt * Mathf.Max(0.1f, fps);
                int index = (int)frameClock % loop.Length;
                next = loop[index];
                if (walk && data.walkStyle == WalkStyle.Legs && index != lastFrameIndex) FootStep(index, loop.Length);
                lastFrameIndex = walk ? index : -1;
            }
        }

        if (next != null && sr.sprite != next) sr.sprite = next;
    }

    // Хмаринка пилу з-під ноги в ті два кадри циклу, коли стопа торкається землі.
    void FootStep(int index, int count)
    {
        if (count < 4 || moveBlend < 0.5f) return;
        if (index % (count / 2) != count / 4) return;

        float f = unit.Facing;
        float footY = unit.Position.y + bottom * Mathf.Abs(transform.lossyScale.y) + 0.2f;
        Vector2 foot = new Vector2(unit.Position.x - f * 0.25f, footY);
        PixelFx.Dust(foot, new Color(0.85f, 0.8f, 0.7f, 0.4f), 0.18f, 0.35f, new Vector2(-f * 0.3f, 0.25f), false);
    }

    // Смерть: літаючий падає й крутиться, наземний просідає й розпливається; обидва згасають.
    void UpdateDeath(float dt)
    {
        if (!dying)
        {
            dying = true;
            deathT = 0f;
            Color burst = data.shootsBolt ? data.boltColor : new Color(1f, 0.95f, 0.8f);
            PixelFx.Burst(visual.position, burst, 10, 3.5f, 0.16f, 0.5f);
        }

        deathT += dt;
        float t = Mathf.Clamp01(deathT / DeathTime);
        float f = unit.Facing;

        // Якщо є намальовані кадри смерті, програємо їх і лише згасаємо; інакше смерть малює код.
        bool drawnDeath = frames != null && frames.death.Length > 0;
        if (drawnDeath)
        {
            int last = frames.death.Length - 1;
            sr.sprite = frames.death[Mathf.Min(last, (int)(t * frames.death.Length))];
        }

        float scaleX;
        float scaleY;
        float y;
        float angle;

        if (drawnDeath)
        {
            y = 0f;
            angle = 0f;
            scaleX = 1f;
            scaleY = 1f;
        }
        else if (data.isFlying)
        {
            y = -0.9f * t * t * spriteH;                                       // падає дедалі швидше
            angle = -f * 160f * Mathf.SmoothStep(0f, 1f, t);                   // і крутиться
            scaleX = 1f - 0.2f * t;
            scaleY = scaleX;
        }
        else
        {
            scaleY = Mathf.Lerp(1f, 0.12f, Mathf.SmoothStep(0f, 1f, t));       // просідає
            scaleX = Mathf.Lerp(1f, 1.2f, t);                                  // і розпливається вшир
            y = bottom * (1f - scaleY);
            angle = 0f;
        }

        visual.localPosition = new Vector3(0f, y, 0f);
        visual.localScale = new Vector3(scaleX, scaleY, 1f);
        visual.localRotation = Quaternion.Euler(0f, 0f, angle);

        Color c = baseColor;
        c.a = baseColor.a * (1f - Mathf.SmoothStep(0.4f, 1f, t));
        sr.color = c;
    }

    // Спалах у момент удару: у стрільця там, звідки вилітає куля, у бійця перед ним.
    void CastFlash()
    {
        float f = unit.Facing;
        if (data.shootsBolt)
        {
            Vector2 hand = unit.Position + new Vector2(f * 0.4f, data.boltHeight);
            PixelFx.Burst(hand, data.boltColor, 7, 3f, 0.13f, 0.3f);
            PixelFx.Puff(hand, Color.white, 0.4f, 0.14f);
        }
        else
        {
            Vector2 front = unit.Position + new Vector2(f * 0.6f, 0.4f);
            PixelFx.Burst(front, Color.white, 4, 2.5f, 0.12f, 0.2f);
        }
    }

    // 0..1 -> 0..1 із невеликим перельотом (більше 1 і назад): «вискакує».
    static float Pop(float x)
    {
        x = Mathf.Clamp01(x);
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float t = x - 1f;
        return 1f + c3 * t * t * t + c1 * t * t;
    }
}
