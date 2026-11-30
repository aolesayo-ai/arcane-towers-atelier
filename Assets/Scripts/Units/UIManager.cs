using UnityEngine;
using TMPro; // Для тексту
using UnityEngine.UI; // Для смужки

public class UIManager : MonoBehaviour
{
    [SerializeField] EnergySystem energySystem;
    [SerializeField] TextMeshProUGUI inkText; // Текст із цифрою чорнила
    [SerializeField] Image inkBar; // Смужка чорнила (якщо вона в тебе є)

    // Лише для читання: MatchHud малює власну шкалу чорнила й ховає ці старі елементи.
    public TextMeshProUGUI InkText { get { return inkText; } }
    public Image InkBar { get { return inkBar; } }

    void Update()
    {
        if (energySystem == null) return;

        // Оновлюємо цифру на екрані
        if (inkText != null)
        {
            inkText.text = energySystem.GetCurrentInkInt().ToString();
        }

        // Оновлюємо візуальне заповнення смужки (від 0 до 1)
        if (inkBar != null)
        {
            inkBar.fillAmount = energySystem.currentInk / energySystem.maxInk;
        }
    }
}
