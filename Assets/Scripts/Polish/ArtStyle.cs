using System.IO;
using UnityEngine;

/// Перемикач стилю арту.
///   Pixel = true  : гра шукає піксельні малюнки (папки з закінченням _px у Assets/StreamingAssets).
///   Pixel = false : усе працює зі старими малюнками (папки AtelierRuin, LairRuin ...).
/// Старі папки не видалені, тому повернутися назад можна однією зміною: false замість true.
public static class ArtStyle
{
    public static bool Pixel = true;

    /// Піксельна копія папки, якщо вона існує. Інакше повертає назву як є.
    ///   "AtelierRuin" -> "AtelierRuin_px"      "LairRuin" -> "LairHouse_px" (новий темний будинок Крислатих)
    public static string Folder(string name)
    {
        if (!Pixel || string.IsNullOrEmpty(name) || name.EndsWith("_px")) return name;

        string twin = name == "LairRuin" ? "LairHouse_px" : name + "_px";
        return Directory.Exists(Path.Combine(Application.streamingAssetsPath, twin)) ? twin : name;
    }

    /// Піксель-арт у цій грі: 27 пікселів малюнка на 1 одиницю світу (як у героїнь).
    public const float PixelsPerUnit = 27f;
}
