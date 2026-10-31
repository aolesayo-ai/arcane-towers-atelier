using UnityEngine;

public class UnitRangedAttack : MonoBehaviour
{
    [Header("Дані Юніта (Картка)")]
    public UnitData unitData;

    [Header("Налаштування дальної атаки")]
    public float damage = 15f;
    public float attackRange = 3.5f;
    public float attackInterval = 1.5f;

    private float nextAttackTime = 0f;
    private Health currentTarget;
    private UnitMovement movement;

    void Start()
    {
        movement = GetComponent<UnitMovement>();

        if (unitData != null)
        {
            damage = unitData.damage;
            attackRange = unitData.attackRange;

            // Налаштування спрайта та фіксованого масштабу згідно з карткою
            SpriteRenderer sr = GetComponent<SpriteRenderer>();
            if (sr != null && unitData.icon != null)
            {
                sr.sprite = unitData.icon;
                sr.color = Color.white;
                transform.localScale = new Vector3(0.3f, 0.3f, 1f);
            }
        }
    }

    void Update()
    {
        FindTarget();

        if (currentTarget != null)
        {
            // Зупиняємо рух юніта під час атаки
            if (movement != null && movement.enabled)
                movement.enabled = false;

            if (Time.time >= nextAttackTime)
            {
                AttackTarget();
                nextAttackTime = Time.time + attackInterval;
            }
        }
        else
        {
            // Якщо цілі немає — продовжуємо рух по точках маршруту
            if (movement != null && !movement.enabled)
                movement.enabled = true;
        }
    }

    void FindTarget()
    {
        Collider2D[] hitColliders = Physics2D.OverlapCircleAll(transform.position, attackRange);

        Health closestTarget = null;
        float closestDistance = Mathf.Infinity;

        foreach (var col in hitColliders)
        {
            if (col.gameObject == gameObject) continue;

            Health health = col.GetComponent<Health>();
            if (health != null)
            {
                // 1. Виправлено: додано "Coco" і всюди стоїть col.gameObject.name для цілі
                bool isMyTeamAtelier = gameObject.name.Contains("Atelier") || gameObject.name.Contains("Agat") || gameObject.name.Contains("Riche") || gameObject.name.Contains("Tethya") || gameObject.name.Contains("Coco");
                bool isTargetTeamAtelier = col.gameObject.name.Contains("Atelier") || col.gameObject.name.Contains("Agat") || col.gameObject.name.Contains("Riche") || col.gameObject.name.Contains("Tethya") || col.gameObject.name.Contains("Coco");

                if (isMyTeamAtelier == isTargetTeamAtelier) continue; // Ігноруємо союзників

                // 2. Дотримання правил цілей (наприклад, для Агати, яка б'є ТІЛЬКИ вежі)
                // Зверни увагу: якщо у тебе в UnitData є інші типи цілей (GroundOnly), цей код ігнорує їх і перевіряє тільки будівлі!
                if (unitData != null && unitData.targetType == TargetType.BuildingsOnly)
                {
                    bool isTargetBuilding = col.gameObject.name.Contains("Tower") || col.gameObject.name.Contains("Main");
                    if (!isTargetBuilding)
                    {
                        continue; // Агата/Колос повністю ігнорує звичайних юнітів і шукає вежу!
                    }
                }

                float distance = Vector3.Distance(transform.position, col.transform.position);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestTarget = health;
                }
            }
        }

        currentTarget = closestTarget;
    }

    void AttackTarget()
    {
        if (currentTarget != null)
        {
            Debug.Log(gameObject.name + " атакує ціль: " + currentTarget.gameObject.name + " наносячи " + damage + " шкоди.");
            currentTarget.TakeDamage(damage);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}