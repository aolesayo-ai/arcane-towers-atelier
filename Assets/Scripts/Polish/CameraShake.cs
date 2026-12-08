using UnityEngine;

/// Короткий струс камери: удар закляття Кіфрі, вибух Агати.
/// Нічого додавати в сцену не треба: компонент сам чіпляється до Main Camera при першому виклику
/// CameraShake.Shake(сила, секунди). Інтерфейс (Canvas) не трясеться, тремтить лише арена.
public class CameraShake : MonoBehaviour
{
    float strength;
    float duration;
    float age;
    Vector3 basePosition;
    bool active;

    /// strength: наскільки відхиляється камера (одиниці світу, ~0.1 ледь помітно, ~0.3 сильно),
    /// duration: скільки секунд триває струс (він поступово згасає).
    public static void Shake(float strength, float duration)
    {
        Camera cam = Camera.main;
        if (cam == null || strength <= 0f || duration <= 0f) return;

        CameraShake shake = cam.GetComponent<CameraShake>();
        if (shake == null) shake = cam.gameObject.AddComponent<CameraShake>();
        shake.Begin(strength, duration);
    }

    void Begin(float newStrength, float newDuration)
    {
        if (!active)
        {
            basePosition = transform.position;     // спокійне положення камери, до якого повернемось
            active = true;
        }

        // Якщо вже трясе, лишаємо сильніший із двох струсів.
        strength = Mathf.Max(newStrength, CurrentAmplitude());
        duration = newDuration;
        age = 0f;
    }

    float CurrentAmplitude()
    {
        return duration > 0f ? strength * Mathf.Clamp01(1f - age / duration) : 0f;
    }

    void LateUpdate()
    {
        if (!active) return;

        age += Time.unscaledDeltaTime;
        float amplitude = CurrentAmplitude();
        if (amplitude <= 0.0001f)
        {
            transform.position = basePosition;
            active = false;
            return;
        }

        Vector2 random = Random.insideUnitCircle * amplitude;
        transform.position = basePosition + new Vector3(random.x, random.y, 0f);
    }

    void OnDisable()
    {
        if (active) transform.position = basePosition;
        active = false;
    }
}
