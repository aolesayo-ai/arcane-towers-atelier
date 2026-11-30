using UnityEngine;

/// Коло під курсором, поки гравець тягне карту закляття: показує, куди воно вдарить.
/// Створюється з CardSystem і зникає, коли карту відпущено.
public class SpellPreview : MonoBehaviour
{
    SpriteRenderer ring;

    public static SpellPreview Create(SpellData spell)
    {
        GameObject go = new GameObject("SpellPreview");
        SpellPreview preview = go.AddComponent<SpellPreview>();
        preview.Build(spell);
        return preview;
    }

    void Build(SpellData spell)
    {
        float diameter = spell.radius * 2f;
        Color fillColor = spell.mainColor;
        fillColor.a = 0.18f;

        PixelSprites.Spawn(transform, "Fill", PixelSprites.Disc(), fillColor, diameter, 905);
        ring = PixelSprites.Spawn(transform, "Ring", PixelSprites.Ring(true), spell.mainColor, diameter, 910);
    }

    /// Перемістити коло в точку світу.
    public void MoveTo(Vector2 worldPoint)
    {
        transform.position = new Vector3(worldPoint.x, worldPoint.y, 0f);
    }

    void Update()
    {
        // Пунктирне кільце повільно обертається (unscaled: працює навіть на паузі).
        if (ring != null) ring.transform.Rotate(0f, 0f, -25f * Time.unscaledDeltaTime);
    }
}
