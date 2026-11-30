using UnityEngine;

public class EnergySystem : MonoBehaviour
{
    public float currentInk = 5f;
    public float maxInk = 10f;

    // За замовчуванням: 1 одиниця чорнила за 2 секунди
    public float regenRate = 0.5f;

    /// Скільки чорнила пропало даремно: шкала вже була повна, а воно ще лилося (для налагодження балансу).
    public float WastedInk { get; private set; }

    GameManager game;

    void Start()
    {
        game = FindAnyObjectByType<GameManager>();
    }

    void Update()
    {
        // В останню хвилину матчу чорнило відновлюється швидше (GameManager.InkMultiplier, зараз ×2).
        float speed = game != null ? game.InkMultiplier : 1f;
        float total = currentInk + regenRate * speed * Time.deltaTime;
        if (total > maxInk)
        {
            WastedInk += total - maxInk;     // зайве не зберігається
            total = maxInk;
        }
        currentInk = total;
    }

    // Викликається при спробі зіграти карту
    public bool TrySpendInk(int amount)
    {
        if (Mathf.FloorToInt(currentInk) >= amount)
        {
            currentInk -= amount;
            return true;
        }
        return false;
    }

    // Для виведення цілого значення на екран
    public int GetCurrentInkInt()
    {
        return Mathf.FloorToInt(currentInk);
    }
}