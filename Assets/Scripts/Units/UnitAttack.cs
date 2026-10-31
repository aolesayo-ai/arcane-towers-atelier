using UnityEngine;

public class UnitAttack : MonoBehaviour
{
    public float damage = 15f;          // Урон за один удар
    public float attackInterval = 1.5f; // Пауза між ударами
    private float nextAttackTime = 0f;

    private Health targetHealth;
    private UnitMovement movement;

    void Start()
    {
        movement = GetComponent<UnitMovement>();
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        Health health = collision.GetComponent<Health>();
        if (health != null)
        {
            targetHealth = health;
            if (movement != null) movement.enabled = false; // Зупиняємо рух біля вежі
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (collision.GetComponent<Health>() == targetHealth)
        {
            targetHealth = null;
            if (movement != null) movement.enabled = true; // Якщо вежа знищена — йдемо далі
        }
    }

    void Update()
    {
        if (targetHealth != null && Time.time >= nextAttackTime)
        {
            targetHealth.TakeDamage(damage);
            nextAttackTime = Time.time + attackInterval;
        }
    }
}