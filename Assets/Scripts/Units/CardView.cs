using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

/// Одна карта в руці (кнопка внизу екрана): портрет, ім'я, вартість.
/// Про гру нічого не знає: лише показує дані, підсвічується й повідомляє про клік і перетягування.
/// Вигляд карти (піксельна рамка, табличка з іменем, самоцвіт ціни) вдягає CardSkin; без нього карта виглядає як раніше.
[RequireComponent(typeof(Button), typeof(CanvasGroup))]
public class CardView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    [Header("Що показувати (перетягни дочірні об'єкти карти)")]
    [SerializeField] Image portrait;
    [SerializeField] TMP_Text nameText;
    [SerializeField] TMP_Text costText;

    [Header("Кольори фону карти")]
    [SerializeField] Color normalColor = Color.white;
    [SerializeField] Color selectedColor = new Color(1f, 0.85f, 0.35f);

    Button button;
    Image background;
    CanvasGroup group;
    bool skinned;                  // піксельну рамку вже одягнено

    // Що робити при перетягуванні: це каже CardSystem.
    Action<PointerEventData> beginDragCallback;
    Action<PointerEventData> dragCallback;
    Action<PointerEventData> endDragCallback;

    /// Картинка, яка зараз на карті (з неї робимо «привида», що летить за курсором).
    public Sprite PortraitSprite { get { return portrait != null ? portrait.sprite : null; } }

    void Awake()
    {
        Cache();
    }

    // Знаходимо власні компоненти один раз (безпечно викликати скільки завгодно разів).
    void Cache()
    {
        if (button != null) return;
        button = GetComponent<Button>();
        background = GetComponent<Image>();
        group = GetComponent<CanvasGroup>();

        // Піксельна рамка замість білого прямокутника (якщо стиль увімкнено й картинка рамки є).
        skinned = CardSkin.Active;
        if (skinned) CardSkin.Apply(background, portrait, nameText, costText);
    }

    /// CardSystem каже, що робити при кліку та при перетягуванні цієї карти.
    public void Init(Action onClick, Action<PointerEventData> onBeginDrag = null,
                     Action<PointerEventData> onDrag = null, Action<PointerEventData> onEndDrag = null)
    {
        Cache();
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() =>
        {
            SoundFx.Play(SoundId.Select);          // дзвінкий «клац» при виборі карти
            onClick();
        });

        beginDragCallback = onBeginDrag;
        dragCallback = onDrag;
        endDragCallback = onEndDrag;
    }

    // Ці три методи Unity викликає сам, коли гравець тягне карту пальцем чи мишкою.
    public void OnBeginDrag(PointerEventData eventData) { if (beginDragCallback != null) beginDragCallback(eventData); }
    public void OnDrag(PointerEventData eventData) { if (dragCallback != null) dragCallback(eventData); }
    public void OnEndDrag(PointerEventData eventData) { if (endDragCallback != null) endDragCallback(eventData); }

    /// Показати карту. null = слот порожній, ховаємо його.
    public void Show(CardData card)
    {
        Cache();
        gameObject.SetActive(card != null);
        if (card == null) return;

        if (nameText != null) nameText.text = card.displayName;
        if (costText != null) costText.text = card.cost.ToString();

        if (portrait != null)
        {
            Sprite sprite = SpriteFor(card);
            portrait.sprite = sprite;
            portrait.enabled = sprite != null;
            portrait.preserveAspect = true;
            if (skinned) CardSkin.FitPortrait(portrait, sprite);      // цілий масштаб, ноги на траві
        }

        SetSelected(false);
        SetAffordable(true);
    }

    /// Підсвітити вибрану карту.
    public void SetSelected(bool selected)
    {
        Cache();
        if (background == null) return;

        if (skinned) background.color = selected ? CardSkin.SelectedTint : Color.white;
        else background.color = selected ? selectedColor : normalColor;
    }

    /// Затемнити карту, якщо на неї не вистачає чорнила.
    public void SetAffordable(bool affordable)
    {
        Cache();
        group.alpha = affordable ? 1f : 0.5f;
    }

    /// Картинка карти. Піксельний юніт показує свій кадр стояння (той самий, що на арені). Інакше береться
    /// власний портрет; якщо його немає, то в закляття намальований кодом значок, а в юніта спрайт з префаба.
    /// Це бере і сама карта, і підказка «Наступна» (MatchHud).
    public static Sprite SpriteFor(CardData card)
    {
        if (card == null) return null;

        UnitData unit = card as UnitData;
        if (unit != null)
        {
            Sprite pixel = CardSkin.PixelPortrait(unit);
            if (pixel != null) return pixel;
        }

        if (card.portrait != null) return card.portrait;

        SpellData spell = card as SpellData;
        if (spell != null) return PixelSprites.IconFor(spell);

        if (unit == null || unit.playerPrefab == null) return null;
        SpriteRenderer sr = unit.playerPrefab.GetComponentInChildren<SpriteRenderer>();
        return sr != null ? sr.sprite : null;
    }
}
