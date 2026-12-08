using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// Єдиний стилізований шрифт для всього тексту гри.
/// Файл шрифту (піксельний, з кирилицею) лежить у Assets/Resources/Fonts. Якщо там порожньо,
/// нічого не змінюється: гра лишається зі шрифтом, який був у сцені.
public class GameFont : MonoBehaviour
{
    const float SweepInterval = 0.25f;    // як часто шукаємо написи, що ще мають старий шрифт

    static TMP_FontAsset asset;
    static bool tried;
    float nextSweep;

    /// Стилізований шрифт TextMeshPro або null, якщо файлу шрифту немає.
    public static TMP_FontAsset Asset
    {
        get
        {
            Build();
            return asset;
        }
    }

    // Статичні дані можуть пережити вихід з Play: чистимо їх на старті.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        asset = null;
        tried = false;
    }

    // Після завантаження першої сцени створюємо невидимий об'єкт, який підміняє шрифт у всіх написах.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Asset == null) return;
        UiKit.Font = asset;
        GameObject go = new GameObject("GameFont");
        DontDestroyOnLoad(go);
        go.AddComponent<GameFont>();
    }

    static void Build()
    {
        if (tried) return;
        tried = true;

        Font[] fonts = Resources.LoadAll<Font>("Fonts");
        if (fonts == null || fonts.Length == 0) return;

        Font pick = fonts[0];
        for (int i = 0; i < fonts.Length; i++)
        {
            if (fonts[i] != null && fonts[i].name.ToLowerInvariant().Contains("regular"))
            {
                pick = fonts[i];
                break;
            }
        }

        TMP_FontAsset created = TMP_FontAsset.CreateFontAsset(pick);
        if (created == null) return;
        created.name = "GameFont SDF";

        // Символи, яких немає в стилізованому шрифті, добере стандартний шрифт TextMeshPro.
        TMP_FontAsset backup = TMP_Settings.defaultFontAsset;
        if (backup != null) created.fallbackFontAssetTable = new List<TMP_FontAsset> { backup };

        // Заздалегідь малюємо потрібні літери, щоб гра не смикалась, коли вони вперше з'являться.
        created.TryAddCharacters("АБВГҐДЕЄЖЗИІЇЙКЛМНОПРСТУФХЦЧШЩЬЮЯабвгґдеєжзиіїйклмнопрстуфхцчшщьюя" +
                                 "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:;!?+-/%()«»’'…");
        asset = created;
    }

    void Update()
    {
        if (asset == null) return;
        if (Time.unscaledTime < nextSweep) return;     // на паузі Time.timeScale = 0, тому беремо час, який від паузи не залежить
        nextSweep = Time.unscaledTime + SweepInterval;
        Apply();
    }

    static void Apply()
    {
        UiKit.Font = asset;
        TMP_Text[] all = FindObjectsByType<TMP_Text>();
        for (int i = 0; i < all.Length; i++)
        {
            TMP_Text t = all[i];
            if (t != null && t.font != asset) t.font = asset;
        }
    }
}
