using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// Шкала HP: слухає Health.Changed і оновлює картинку, Slider та/або число.
/// Вішається на сам об'єкт шкали: HealthBarImage у юніта, Slider у Головної споруди.
/// Про юнітів і споруди нічого не знає, тому однаково працює для обох (розділ 6 плану).
public class HealthBar : MonoBehaviour
{
    [Header("Чиє HP (порожньо = шукаємо серед батьків)")]
    [SerializeField] Health health;

    [Header("Що оновлювати: те, що знайдеться на цьому об'єкті")]
    [SerializeField] Image image;
    [Tooltip("Спрайти від повного (0) до порожнього (останній). Порожньо = картинка просто заповнюється зліва направо")]
    [SerializeField] Sprite[] stageSprites;
    [SerializeField] Slider slider;
    [SerializeField] TMP_Text label;

    [Header("Малювання")]
    [Tooltip("Щоб шкала не ховалась за спрайтами юнітів і споруд")]
    [SerializeField] int canvasSortingOrder = 1000;

    void Awake()
    {
        if (health == null) health = GetComponentInParent<Health>();
        if (image == null) image = GetComponent<Image>();
        if (slider == null) slider = GetComponent<Slider>();
        if (label == null) label = GetComponentInChildren<TMP_Text>(true);

        if (slider != null) slider.interactable = false;   // шкалу не можна «перетягнути» мишкою

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas != null && canvas.isRootCanvas) canvas.sortingOrder = canvasSortingOrder;

        // Нові шкали (BattleBars) замінюють цю. Ховаємо стару одразу, ще до першого кадру,
        // щоб вона не блимала над юнітом, який щойно з'явився на полі.
        if (canvas != null && BattleBars.ReplacesOldBars) canvas.enabled = false;
    }

    void OnEnable()
    {
        if (health == null) return;
        health.Changed += OnChanged;
        // Якщо Health.Init уже відбувся, одразу малюємо поточний стан.
        if (health.MaxHp > 0f) OnChanged(health.CurrentHp, health.MaxHp);
    }

    void OnDisable()
    {
        if (health != null) health.Changed -= OnChanged;
    }

    void OnChanged(float current, float max)
    {
        float fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;

        if (image != null)
        {
            if (stageSprites != null && stageSprites.Length > 0)
            {
                // Та сама формула, що й для руйнування вежі: останній спрайт лише при 0 HP.
                int last = stageSprites.Length - 1;
                int stage = current <= 0f
                    ? last
                    : Mathf.Min(last - 1, Mathf.FloorToInt((1f - fraction) * last));
                image.sprite = stageSprites[Mathf.Clamp(stage, 0, last)];
            }
            else
            {
                image.type = Image.Type.Filled;
                image.fillMethod = Image.FillMethod.Horizontal;
                image.fillOrigin = 0;
                image.fillAmount = fraction;
            }
        }

        if (slider != null) slider.normalizedValue = fraction;
        if (label != null) label.text = Mathf.CeilToInt(current).ToString();
    }
}
