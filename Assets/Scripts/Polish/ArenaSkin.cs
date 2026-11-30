using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Підміняє малюнок фону арени на піксельний: Assets/StreamingAssets/Style/arena_px.png.
/// Нового нічого на сцену додавати не треба: скрипт спрацьовує сам, коли завантажується сцена MainArena
/// (і знову після рестарту матчу). Старий фон лишається в проєкті; вимкнути підміну = ArtStyle.Pixel = false.
///
/// Новий малюнок вищий за старий: внизу до нього дорисований «стіл Ательє», яким закрито колишню чорну смужку
/// під картами. Розмір арени у світі не змінюється, тому будівлі й дорожки стоять там само.
public static class ArenaSkin
{
    const string SceneName = "MainArena";
    const string FolderName = "Style";

    static bool hooked;
    static Sprite cached;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        hooked = false;
        cached = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!hooked)
        {
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;       // рестарт матчу перезавантажує сцену
        }
        Apply(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Apply(scene);
    }

    static void Apply(Scene scene)
    {
        if (scene.name != SceneName || !ArtStyle.Pixel) return;

        SpriteRenderer bg = FindBackground();
        if (bg == null) return;

        Sprite sprite = GetSprite(bg.sprite);
        if (sprite == null) return;

        bg.sprite = sprite;
    }

    // Фон: найширша картинка сцени з найнижчим порядком малювання.
    static SpriteRenderer FindBackground()
    {
        SpriteRenderer[] all = Object.FindObjectsByType<SpriteRenderer>();
        SpriteRenderer best = null;
        for (int i = 0; i < all.Length; i++)
        {
            SpriteRenderer sr = all[i];
            if (sr == null || sr.sprite == null) continue;
            if (sr.bounds.size.x < 25f) continue;
            if (best == null || sr.sortingOrder < best.sortingOrder) best = sr;
        }
        return best;
    }

    // Піксельний спрайт: ширина у світі така сама, як у старого фону; виступ униз (стіл) потрапляє під видиму область.
    static Sprite GetSprite(Sprite old)
    {
        if (cached != null) return cached;

        string dir = Path.Combine(Application.streamingAssetsPath, FolderName);
        string png = Path.Combine(dir, "arena_px.png");
        if (!File.Exists(png)) return null;

        float pivotY = 0.5f;
        string info = Path.Combine(dir, "arena_px.txt");
        if (File.Exists(info))
        {
            foreach (string line in File.ReadAllLines(info))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                float value;
                if (!float.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;
                if (line.Substring(0, eq).Trim() == "pivoty") pivotY = value;
            }
        }

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(File.ReadAllBytes(png), false))
        {
            Debug.LogWarning("ArenaSkin: не вдалося прочитати " + png);
            Object.Destroy(tex);
            return null;
        }
        tex.name = "arena_px";
        tex.filterMode = FilterMode.Point;                 // чіткі пікселі
        tex.wrapMode = TextureWrapMode.Clamp;

        // Скільки пікселів на одиницю: така, щоб новий малюнок був рівно такої ж ширини, як старий.
        float oldWidth = Mathf.Max(0.01f, old.bounds.size.x);
        float ppu = tex.width / oldWidth;

        cached = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, pivotY), ppu, 0,
                               SpriteMeshType.FullRect);
        cached.name = "arena_px";
        return cached;
    }
}
