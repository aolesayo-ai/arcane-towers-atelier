using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// Показує справжні вежі (піксель-арт) у вікні Scene замість білих квадратів-заглушок.
/// Запуск: меню Arcane → Show Tower Art In Scene (гра при цьому НЕ має бути запущена).
///
/// Що робить:
///   1) Для кожної звичайної вежі бере кадр 0 (ціла вежа) з Assets/StreamingAssets/<ім'я вежі>_px/sheet.png.
///      Розмір клітинки, ppu і центр (pivot) читає з info.txt тієї ж папки, тому вежа стоїть у сцені
///      так само, як у грі.
///   2) Зберігає кадр як спрайт у Assets/Art/TowerPreview/<ім'я вежі>.png (Point-фільтр, без стиснення).
///   3) Підставляє цей спрайт у SpriteRenderer вежі в сцені.
///
/// Під час гри нічого не змінюється: клас Tower усе одно вимикає цей SpriteRenderer і сам малює
/// кадри руйнування з StreamingAssets. Скасувати: Ctrl+Z одразу після запуску або «git restore» для сцени.
/// Головні споруди (isMainBuilding) цей скрипт не чіпає.
public static class TowerScenePreview
{
    const string OutAssetFolder = "Assets/Art/TowerPreview";

    // Те саме, але з меню компонента Tower в Inspector (три крапки ⋮ праворуч від «Tower (Script)»).
    [MenuItem("CONTEXT/Tower/Show Tower Art In Scene")]
    static void ShowTowerArtFromInspector(MenuCommand command)
    {
        ShowTowerArt();
    }

    [MenuItem("Arcane/Show Tower Art In Scene")]
    static void ShowTowerArt()
    {
        if (Application.isPlaying)
        {
            EditorUtility.DisplayDialog("Arcane", "Спершу зупини гру (кнопка Play), а потім запусти це знову.", "OK");
            return;
        }

        Tower[] towers = UnityEngine.Object.FindObjectsByType<Tower>();
        if (towers.Length == 0)
        {
            EditorUtility.DisplayDialog("Arcane", "У відкритій сцені немає веж. Відкрий сцену MainArena.", "OK");
            return;
        }

        int done = 0;
        string report = "";

        for (int i = 0; i < towers.Length; i++)
        {
            Tower tower = towers[i];
            string objName = tower.gameObject.name;

            SerializedObject so = new SerializedObject(tower);
            SerializedProperty mainProp = so.FindProperty("isMainBuilding");
            if (mainProp != null && mainProp.boolValue)
            {
                report += "- " + objName + ": головна споруда, пропущено\n";
                continue;
            }

            SpriteRenderer sr = null;
            SerializedProperty srProp = so.FindProperty("spriteRenderer");
            if (srProp != null) sr = srProp.objectReferenceValue as SpriteRenderer;
            if (sr == null) sr = tower.GetComponentInChildren<SpriteRenderer>();
            if (sr == null)
            {
                report += "- " + objName + ": немає SpriteRenderer\n";
                continue;
            }

            // Така сама папка, яку шукає сам клас Tower: ruinFramesFolder або ім'я об'єкта, і її _px-двійник.
            string folder = objName;
            SerializedProperty folderProp = so.FindProperty("ruinFramesFolder");
            if (folderProp != null && !string.IsNullOrEmpty(folderProp.stringValue)) folder = folderProp.stringValue;
            string streaming = Path.Combine(Application.dataPath, "StreamingAssets");
            if (!folder.EndsWith("_px") && Directory.Exists(Path.Combine(streaming, folder + "_px"))) folder = folder + "_px";

            string error;
            Sprite sprite = BuildSprite(Path.Combine(streaming, folder), objName, out error);
            if (sprite == null)
            {
                report += "- " + objName + ": " + error + "\n";
                continue;
            }

            Undo.RecordObject(sr, "Tower art in Scene");
            sr.sprite = sprite;
            EditorUtility.SetDirty(sr);
            EditorSceneManager.MarkSceneDirty(sr.gameObject.scene);
            report += "- " + objName + ": готово\n";
            done++;
        }

        AssetDatabase.SaveAssets();
        EditorUtility.DisplayDialog("Arcane",
            "Підставлено веж: " + done + " з " + towers.Length + ".\n\n" + report +
            "\nЗбережи сцену (Ctrl+S), щоб зміна лишилась.", "OK");
    }

    // Вирізає кадр 0 з sheet.png, зберігає як спрайт-асет і повертає його.
    static Sprite BuildSprite(string dir, string outName, out string error)
    {
        error = null;
        string sheetPath = Path.Combine(dir, "sheet.png");
        string infoPath = Path.Combine(dir, "info.txt");
        if (!File.Exists(sheetPath) || !File.Exists(infoPath))
        {
            error = "немає sheet.png або info.txt у " + dir;
            return null;
        }

        float ppu = 100f;
        Vector2 pivot = new Vector2(0.5f, 0.5f);
        int cellW = 0;
        int cellH = 0;

        string[] lines = File.ReadAllLines(infoPath);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line.Substring(0, eq).Trim();
            float value;
            if (!float.TryParse(line.Substring(eq + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;

            if (key == "ppu") ppu = Mathf.Max(1f, value);
            else if (key == "pivotx") pivot.x = value;
            else if (key == "pivoty") pivot.y = value;
            else if (key == "cellw") cellW = Mathf.RoundToInt(value);
            else if (key == "cellh") cellH = Mathf.RoundToInt(value);
        }

        if (cellW <= 0 || cellH <= 0)
        {
            error = "у info.txt немає cellw/cellh";
            return null;
        }

        Texture2D sheet = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!sheet.LoadImage(File.ReadAllBytes(sheetPath), false))
        {
            UnityEngine.Object.DestroyImmediate(sheet);
            error = "не вдалося прочитати sheet.png";
            return null;
        }
        if (sheet.width < cellW || sheet.height < cellH)
        {
            UnityEngine.Object.DestroyImmediate(sheet);
            error = "sheet.png менший за одну клітинку";
            return null;
        }

        // Кадр 0 лежить зліва вгорі; у Unity початок координат картинки знизу, тому y = висота - висота клітинки.
        Texture2D cell = new Texture2D(cellW, cellH, TextureFormat.RGBA32, false);
        cell.SetPixels(sheet.GetPixels(0, sheet.height - cellH, cellW, cellH));
        cell.Apply();
        byte[] png = cell.EncodeToPNG();
        UnityEngine.Object.DestroyImmediate(cell);
        UnityEngine.Object.DestroyImmediate(sheet);

        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Art/TowerPreview"));
        string assetPath = OutAssetFolder + "/" + outName + ".png";
        File.WriteAllBytes(Path.Combine(Application.dataPath, "Art/TowerPreview/" + outName + ".png"), png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null)
        {
            error = "Unity не імпортувала " + assetPath;
            return null;
        }

        importer.textureType = TextureImporterType.Sprite;
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMode = (int)SpriteImportMode.Single;
        settings.spriteAlignment = (int)SpriteAlignment.Custom;
        settings.spritePivot = pivot;
        settings.spritePixelsPerUnit = ppu;
        settings.filterMode = FilterMode.Point;
        settings.mipmapEnabled = false;
        settings.alphaIsTransparency = true;
        importer.SetTextureSettings(settings);
        importer.spritePivot = pivot;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        if (sprite == null) error = "не вдалося завантажити спрайт " + assetPath;
        return sprite;
    }
}
