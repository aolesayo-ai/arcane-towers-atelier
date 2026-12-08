using System.Collections.Generic;
using UnityEngine;

public enum UnitState { Spawning, Moving, Chasing, Attacking, Dead }

/// Один боєць на полі. Лише координує: рух робить UnitMovement,
/// пошук цілей і атаку UnitCombat, HP веде Health.
[RequireComponent(typeof(Health), typeof(UnitMovement), typeof(UnitCombat))]
public class Unit : MonoBehaviour, ITargetable
{
    [SerializeField] SpriteRenderer spriteRenderer;
    [SerializeField] Animator animator;        // необов'язково: без нього гра теж працює
    [SerializeField] float spawnDelay = 0.5f;  // «малювання печатки»: юніт ще не діє й недосяжний
    [SerializeField] float corpseTime = 1.2f;  // скільки грає анімація смерті

    Health health;
    UnitMovement movement;
    UnitCombat combat;
    UnitAnimator visual;       // анімація спрайта кодом (створюється в Setup)
    float spawnTimer;
    float facing = 1f;

    public UnitData Data { get; private set; }
    public UnitState State { get; private set; }
    public int Lane { get; private set; }         // на якій дорозі випущено (0 = верхня, 1 = нижня)
    public int Serial { get; private set; }       // порядковий номер юніта: за ним Separation розводить тих, що стоять в одній точці

    static int serialCounter;

    // ---- ITargetable ----
    public Team Team { get; private set; }
    public TargetMask Kind
    {
        get { return Data != null && Data.isFlying ? TargetMask.AirUnit : TargetMask.GroundUnit; }
    }
    public Vector2 Position { get { return transform.position; } }
    public float Radius { get { return Data != null ? Data.bodyRadius : 0.4f; } }
    public float CurrentHp { get { return health.CurrentHp; } }
    public bool IsDead { get { return State == UnitState.Dead; } }

    public void TakeDamage(float amount) { health.TakeDamage(amount); }
    public void Heal(float amount) { health.Heal(amount); }
    public void ApplySlow(float multiplier, float duration) { movement.ApplySlow(multiplier, duration); }
    public Health Health { get { return health; } }
    public float Facing { get { return facing; } }      // +1 дивиться праворуч, -1 ліворуч

    void Awake()
    {
        health = GetComponent<Health>();
        movement = GetComponent<UnitMovement>();
        combat = GetComponent<UnitCombat>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    /// Викликає UnitSpawner одразу після створення префаба.
    public void Setup(UnitData data, Team team, Vector2[] path, Vector2 finalPoint, int lane)
    {
        Data = data;
        Team = team;
        Lane = lane;
        Serial = serialCounter++;
        facing = team.Direction();

        health.Init(data.maxHp);
        health.Died += OnDied;
        movement.Init(team, data.moveSpeed, path, finalPoint);
        combat.Init(this, data, team);

        State = UnitState.Spawning;
        spawnTimer = spawnDelay;

        // Оживляємо спрайт кодом (дихання, політ, замах, удар, смерть). Якщо в префаба є власний Animator, нічого не чіпаємо.
        // UnitAnimator переносить спрайт на дочірній об'єкт і повертає його SpriteRenderer: далі керуємо саме ним.
        if (animator == null)
        {
            visual = gameObject.AddComponent<UnitAnimator>();
            spriteRenderer = visual.Init(this, spriteRenderer, data);
        }

        ApplyFacing();
    }

    void Update()
    {
        if (Data == null) return;
        float dt = Time.deltaTime;

        switch (State)
        {
            case UnitState.Spawning:
                spawnTimer -= dt;
                if (spawnTimer <= 0f)
                {
                    UnitRegistry.Register(this);   // з цього моменту юніта можна атакувати
                    State = UnitState.Moving;
                }
                break;

            case UnitState.Dead:
                break;

            default:
                Think(dt);
                break;
        }
    }

    void Think(float dt)
    {
        combat.Tick(dt);
        combat.UpdateTarget(dt);

        ITargetable target = combat.Target;

        if (target == null)
        {
            // Цілі немає: йдемо дорогою до ворожої вежі, а потім до Головної споруди.
            if (State != UnitState.Moving)
            {
                State = UnitState.Moving;
                movement.RejoinPath();
            }
            facing = Team.Direction();
            movement.MoveAlongPath(dt);
        }
        else if (!combat.TargetInRange)
        {
            State = UnitState.Chasing;
            FaceTowards(target.Position);
            movement.MoveToward(target.Position, dt);
        }
        else
        {
            State = UnitState.Attacking;
            FaceTowards(target.Position);
            combat.TryStartAttack();
        }

        // Не накладаємось на сусідів: юніти, що йдуть, відсуваються від інших. Ціль, до якої йдемо, не чіпаємо.
        if (State == UnitState.Moving || State == UnitState.Chasing) Separation.Apply(this, dt, target);

        ApplyFacing();
        if (animator != null) animator.SetBool("Walking", State == UnitState.Moving || State == UnitState.Chasing);
    }

    void LateUpdate()
    {
        // Порядок малювання: що нижче на екрані, то ближче до глядача (розділ 2 плану).
        // 500 + ...: юніти завжди над фоном арени (його Order in Layer менший).
        if (spriteRenderer != null) spriteRenderer.sortingOrder = 500 + Mathf.RoundToInt(-transform.position.y * 10f);
    }

    /// Невеликий зсув від розштовхування (Separation). Мета юніта від цього не змінюється: далі він іде туди ж.
    public void Nudge(Vector2 delta)
    {
        transform.position += new Vector3(delta.x, delta.y, 0f);
    }

    /// Викликає UnitCombat у момент початку атаки: анімація й звук.
    public void OnAttackStarted()
    {
        if (animator != null) animator.SetTrigger("Attack");
        if (visual != null) visual.PlayAttack();
        if (Data.attackSfx != null) AudioSource.PlayClipAtPoint(Data.attackSfx, transform.position);
    }

    void FaceTowards(Vector2 point)
    {
        float dx = point.x - transform.position.x;
        if (Mathf.Abs(dx) > 0.05f) facing = Mathf.Sign(dx);
    }

    // Спрайти вважаємо намальованими обличчям праворуч.
    void ApplyFacing()
    {
        if (spriteRenderer != null) spriteRenderer.flipX = facing < 0f;
    }

    void OnDied()
    {
        State = UnitState.Dead;
        UnitRegistry.Unregister(this);
        if (Data != null && Data.explodesOnDeath) Explode();
        if (animator != null) animator.SetTrigger("Die");

        // Труп ні на що не впливає: вимикаємо колайдери й прибираємо після анімації.
        foreach (Collider2D c in GetComponentsInChildren<Collider2D>()) c.enabled = false;
        Destroy(gameObject, corpseTime);
    }

    // Вибух при смерті (Агата): шкода всім ворогам у радіусі, спалах і невеликий струс камери.
    void Explode()
    {
        Vector2 center = transform.position;

        // Спершу збираємо цілі окремо: шкода може вбити ціль і змінити UnitRegistry.
        List<ITargetable> hit = new List<ITargetable>();
        IReadOnlyList<ITargetable> all = UnitRegistry.All;
        for (int i = 0; i < all.Count; i++)
        {
            ITargetable t = all[i];
            if (t == null || t.IsDead || t.Team == Team) continue;
            if (UnitRegistry.EdgeDistance(center, t) > Data.deathBlastRadius) continue;
            hit.Add(t);
        }

        for (int i = 0; i < hit.Count; i++) hit[i].TakeDamage(Data.deathBlastDamage);

        Color color = Team == Team.Player ? new Color(1f, 0.55f, 0.15f) : new Color(0.7f, 0.3f, 0.95f);
        DeathBlast.Spawn(center, Data.deathBlastRadius, color);
        SoundFx.Play(SoundId.Spell, 0.9f, 0.7f);
        CameraShake.Shake(0.1f, 0.25f);
    }

    void OnDestroy()
    {
        UnitRegistry.Unregister(this);
    }
}