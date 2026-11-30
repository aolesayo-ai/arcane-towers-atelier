using UnityEngine;

/// Тільки бій: вибір цілі й атака (розділи 6 і 9 плану).
public class UnitCombat : MonoBehaviour
{
    const float ScanInterval = 0.2f;     // як часто юніт шукає ціль
    const float SwitchMargin = 0.5f;     // нова ціль має бути ближчою щонайменше на стільки
    const float LeashMultiplier = 1.5f;  // ціль втрачається за радіусом виявлення × 1.5
    const float HitTolerance = 0.3f;     // запас відстані в момент удару

    Unit owner;
    UnitData data;
    Team team;

    float scanTimer;
    float attackCooldown;
    bool hitPending;
    float hitTimer;
    ITargetable hitTarget;
    System.Func<ITargetable, bool> laneFilter;    // створюємо один раз, щоб не плодити сміття кожні 0.2 с

    public ITargetable Target { get; private set; }

    public void Init(Unit owner, UnitData data, Team team)
    {
        this.owner = owner;
        this.data = data;
        this.team = team;
        laneFilter = SameLane;

        Target = null;
        attackCooldown = 0f;
        hitPending = false;
        hitTarget = null;
        scanTimer = Random.Range(0f, ScanInterval);   // розкид, щоб юніти не рахували в один кадр
    }

    /// Чи ціль уже в радіусі атаки.
    public bool TargetInRange
    {
        get
        {
            return Target != null &&
                   UnitRegistry.EdgeDistance(owner.Position, Target) <= data.attackRange;
        }
    }

    /// Кожен кадр: таймер перезарядки й відкладений удар.
    public void Tick(float dt)
    {
        attackCooldown = Mathf.Max(0f, attackCooldown - dt);

        if (!hitPending) return;
        hitTimer -= dt;
        if (hitTimer <= 0f)
        {
            hitPending = false;
            ApplyHit();
        }
    }

    /// Раз на 0.2 с вибирає ціль. Стару ціль тримає, доки вона жива й не надто далеко.
    public void UpdateTarget(float dt)
    {
        if (Target != null && !StillValid(Target))
        {
            Target = null;
            scanTimer = 0f;       // ціль втрачено: шукаємо нову одразу
        }

        scanTimer -= dt;
        if (scanTimer > 0f) return;
        scanTimer = ScanInterval;

        Vector2 pos = owner.Position;
        ITargetable candidate = UnitRegistry.FindNearest(pos, team, data.canTarget, data.detectionRadius, laneFilter);

        if (Target == null)
        {
            Target = candidate;
            return;
        }
        if (candidate == null || candidate == Target) return;

        // Гістерезис: перемикаємось, лише якщо нова ціль помітно ближча (без смикання між двома ворогами).
        float current = UnitRegistry.EdgeDistance(pos, Target);
        float fresh = UnitRegistry.EdgeDistance(pos, candidate);
        if (fresh < current - SwitchMargin) Target = candidate;
    }

    // Правило мосту (як у Clash Royale): наземний юніт не лізе до ворожих юнітів іншої дороги,
    // бо туди йшлося б навпростець через річку. Споруди доступні з будь-якої дороги,
    // а літаючі юніти доріг не мають і б'ють будь-кого.
    bool SameLane(ITargetable t)
    {
        if (data.isFlying) return true;
        Unit other = t as Unit;
        return other == null || other.Lane == owner.Lane;
    }

    bool StillValid(ITargetable t)
    {
        if (t.IsDead) return false;
        return UnitRegistry.EdgeDistance(owner.Position, t) <= data.detectionRadius * LeashMultiplier;
    }

    /// Починає атаку, якщо перезарядка скінчилась. Шкода буде через hitDelay (ключовий кадр).
    public void TryStartAttack()
    {
        if (hitPending || attackCooldown > 0f || Target == null) return;

        hitPending = true;
        hitTarget = Target;
        hitTimer = data.hitDelay;
        attackCooldown = data.attackInterval;
        owner.OnAttackStarted();
    }

    /// Момент удару. Якщо ціль чи сам юніт померли або ціль втекла, удар пропадає (розділ 6).
    void ApplyHit()
    {
        ITargetable t = hitTarget;
        hitTarget = null;

        if (owner.IsDead || t == null || t.IsDead) return;
        if (UnitRegistry.EdgeDistance(owner.Position, t) > data.attackRange + HitTolerance) return;

        if (data.projectilePrefab != null)
        {
            Projectile p = Instantiate(data.projectilePrefab, owner.Position, Quaternion.identity);
            p.Init(t, data.damage, data.projectileSpeed);
        }
        else if (data.shootsBolt)
        {
            Projectile.Launch(owner.Position, t, data.damage, data.projectileSpeed,
                              data.boltColor, data.boltSize, data.boltHeight);
        }
        else
        {
            t.TakeDamage(data.damage);
        }
    }
}
