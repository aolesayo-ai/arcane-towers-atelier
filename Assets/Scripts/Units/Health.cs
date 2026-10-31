using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class Health : MonoBehaviour
{
    [Header("Дані Юніта (Картка)")]
    public UnitData unitData;

    [Header("Налаштування здоров'я")]
    public float maxHealth = 100f;
    public float currentHealth;

    [Header("Тип об'єкта")]
    public bool destroyOnDeath = false;

    [Header("UI Шкала здоров'я (Картинки)")]
    public Image healthBarImage;
    public Sprite[] uiHealthSprites;
    public TextMeshProUGUI healthText;

    [Header("Візуал руйнування (Для Веж)")]
    public SpriteRenderer buildingRenderer;
    public Sprite[] destructionSprites;

    private bool isDead = false;

    void Start()
    {
        if (unitData != null)
        {
            maxHealth = unitData.maxHealth;
        }

        currentHealth = maxHealth;

        if (buildingRenderer == null)
        {
            buildingRenderer = GetComponent<SpriteRenderer>();
        }

        UpdateHealthUI();
        UpdateDestructionVisual();
    }

    public void TakeDamage(float amount)
    {
        if (isDead) return;

        currentHealth -= amount;
        currentHealth = Mathf.Clamp(currentHealth, 0, maxHealth);

        UpdateHealthUI();
        UpdateDestructionVisual();

        if (currentHealth <= 0)
        {
            Die();
        }
    }

    void UpdateHealthUI()
    {
        if (healthText != null)
        {
            healthText.text = $"{Mathf.Ceil(currentHealth)} / {Mathf.Ceil(maxHealth)}";
        }

        if (healthBarImage != null && uiHealthSprites != null && uiHealthSprites.Length > 0)
        {
            float hpPercent = currentHealth / maxHealth;

            int spriteIndex = Mathf.FloorToInt((1f - hpPercent) * (uiHealthSprites.Length - 1));
            spriteIndex = Mathf.Clamp(spriteIndex, 0, uiHealthSprites.Length - 1);

            healthBarImage.sprite = uiHealthSprites[spriteIndex];
        }
    }

    void UpdateDestructionVisual()
    {
        if (buildingRenderer == null || destructionSprites == null || destructionSprites.Length == 0) return;

        float hpPercent = currentHealth / maxHealth;
        int spriteIndex = 0;

        if (destructionSprites.Length >= 8)
        {
            if (hpPercent > 0.875f) spriteIndex = 0;
            else if (hpPercent > 0.75f) spriteIndex = 1;
            else if (hpPercent > 0.625f) spriteIndex = 2;
            else if (hpPercent > 0.5f) spriteIndex = 3;
            else if (hpPercent > 0.375f) spriteIndex = 4;
            else if (hpPercent > 0.25f) spriteIndex = 5;
            else if (hpPercent > 0.125f) spriteIndex = 6;
            else spriteIndex = 7;
        }

        buildingRenderer.sprite = destructionSprites[spriteIndex];
    }

    void Die()
    {
        isDead = true;

        if (destroyOnDeath)
        {
            Destroy(gameObject);
        }
        else
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col != null) col.enabled = false;

            if (healthBarImage != null) healthBarImage.transform.parent.gameObject.SetActive(false);
        }
    }
}