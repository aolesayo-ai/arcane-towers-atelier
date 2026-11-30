using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// Піксельний «одяг» для карт у руці (його викликає CardView): дерев'яна рамка з золотою лінією, вікно з нічним небом і травою,
/// табличка з іменем, золотий самоцвіт для ціни. Героїня стоїть у вікні на траві, а капелюх виступає за рамку.
///
/// Малюнок рамки: Assets/StreamingAssets/UI/card_frame.png (100x115 пікселів малюнка = 200x230 пікселів Canvas,
/// тобто рівно розмір карти в сцені). Портрет юніта: його власний кадр idle_0.png з папки героїні,
/// тому на карті вона точно така ж, як на арені. Вимкнути = ArtStyle.Pixel = false (карти стануть як були).
public static class CardSkin
{
    /// Пікселів Canvas на піксель малюнка (ціле число: пікселі лишаються квадратними).
    public const int Scale = 2;

    /// Піднесення портрета над нижнім краєм карти: ноги стоять посеред смуги трави у вікні.
    const float FeetY = 54f;
    /// Центр вікна по висоті (для маленьких значків заклять).
    const float WindowCenterY = 135f;

    /// Кольорове підсвічування вибраної карти (множиться на колір рамки).
    public static readonly Color SelectedTint = new Color(1f, 0.93f, 0.62f, 1f);

    static readonly Dictionary<string, Sprite> idleCache = new Dictionary<string, Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        idleCache.Clear();
    }

    /// Чи діє піксельний вигляд карт (є стиль і є малюнок рамки).
    public static bool Active
    {
        get { return ArtStyle.Pixel && UiKit.Load("card_frame") != null; }
    }

    /// Одягає карту: ставить рамку замість білого прямокутника й розкладає дітей (ціна, портрет, ім'я) по місцях.
    public static void Apply(Image background, Image portrait, TMP_Text nameText, TMP_Text costText)
    {
        if (!Active) return;

        Sprite frame = UiKit.Load("card_frame");
        if (background != null)
        {
            background.sprite = frame;
            background.type = Image.Type.Simple;
            background.preserveAspect = false;
            background.color = Color.white;
        }

        if (portrait != null)
        {
            portrait.raycastTarget = false;                       // клацання ловить сама карта
            portrait.transform.SetSiblingIndex(0);                // під ціною й іменем
        }

        if (nameText != null)
        {
            // Табличка з іменем: від 12 до 48 пікселів над нижнім краєм, по 16 пікселів з боків.
            RectTransform rt = nameText.rectTransform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(16f, 12f);
            rt.offsetMax = new Vector2(-16f, 48f);

            nameText.enableAutoSizing = true;                     // довге ім'я саме стає дрібнішим
            nameText.fontSizeMin = 14f;
            nameText.fontSizeMax = 26f;
            nameText.fontStyle = FontStyles.Bold;
            nameText.alignment = TextAlignmentOptions.Center;
            nameText.color = UiKit.Cream;
            nameText.raycastTarget = false;
            nameText.transform.SetAsLastSibling();
        }

        if (costText != null)
        {
            // Самоцвіт намальований у куті рамки (центр 34, 34 від верхнього лівого кута): кладемо цифру точно на нього.
            RectTransform rt = costText.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(56f, 56f);
            rt.anchoredPosition = new Vector2(34f, -34f);

            costText.enableAutoSizing = false;
            costText.fontSize = 36f;
            costText.fontStyle = FontStyles.Bold;
            costText.alignment = TextAlignmentOptions.Center;
            costText.color = UiKit.Cream;
            costText.outlineWidth = 0.3f;                         // темний контур, щоб цифра читалась на лавандовому самоцвіті
            costText.outlineColor = UiKit.Ink;
            costText.raycastTarget = false;
            costText.transform.SetAsLastSibling();
        }
    }

    /// Ставить портрет у вікно: героїня стоїть на траві (нижній край = ноги), цілий масштаб, пікселі чіткі.
    /// Маленькі значки (закляття) стоять посеред вікна й трохи більші.
    public static void FitPortrait(Image portrait, Sprite sprite)
    {
        if (portrait == null || sprite == null || !Active) return;

        portrait.preserveAspect = false;
        RectTransform rt = portrait.rectTransform;
        float maxSide = Mathf.Max(sprite.rect.width, sprite.rect.height);

        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        if (maxSide <= 48f)
        {
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sprite.rect.size * (Scale + 1);
            rt.anchoredPosition = new Vector2(0f, WindowCenterY);
        }
        else
        {
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = sprite.rect.size * Scale;
            rt.anchoredPosition = new Vector2(0f, FeetY);
        }
    }

    /// Піксельний портрет юніта = перший кадр його стояння (idle_0.png у папці героїні). null, якщо такого файлу немає.
    public static Sprite PixelPortrait(UnitData unit)
    {
        if (!ArtStyle.Pixel || unit == null || string.IsNullOrEmpty(unit.framesFolder)) return null;

        Sprite cached;
        if (idleCache.TryGetValue(unit.framesFolder, out cached) && cached != null) return cached;

        string dir = Path.Combine(Application.streamingAssetsPath, unit.framesFolder);
        string path = Path.Combine(dir, "idle_0.png");
        if (!File.Exists(path)) path = Path.Combine(dir, "move_0.png");
        if (!File.Exists(path)) return null;

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!tex.LoadImage(File.ReadAllBytes(path), false))
        {
            Object.Destroy(tex);
            return null;
        }
        tex.name = unit.framesFolder + "_portrait";
        tex.filterMode = FilterMode.Point;
        tex.wrapMode = TextureWrapMode.Clamp;

        Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0f), 100f, 0,
                                      SpriteMeshType.FullRect);
        sprite.name = tex.name;
        idleCache[unit.framesFolder] = sprite;
        return sprite;
    }
}
