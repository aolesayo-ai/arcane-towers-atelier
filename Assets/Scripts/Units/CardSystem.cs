using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Колода, рука з карт і розіграш карти (розділ 7 плану).
///   Карта-юніт: перетягни на верхню чи нижню половину арени й відпусти (або клікни карту, потім зону дороги).
///               Юніт з'являється на початку вибраної дороги.
///   Карта-закляття: перетягни в будь-яке місце арени. Під курсором видно коло дії, відпустиш і закляття вдарить.
/// Платимо чорнилом. Зіграна карта йде в кінець черги, а в слот приходить наступна.
public class CardSystem : MonoBehaviour
{
    [Header("Зв'язки")]
    [SerializeField] EnergySystem energy;
    [SerializeField] UnitSpawner spawner;

    [Header("Колода: перші карти йдуть у руку, решта чекає в черзі")]
    [SerializeField] CardData[] deck;
    [Tooltip("Перемішувати колоду на початку кожного матчу (Fisher–Yates). Вимкнеш: рука береться по порядку з колоди")]
    [SerializeField] bool shuffleDeck = true;

    [Header("Рука: кнопки-карти внизу екрана")]
    [SerializeField] CardView[] slots;

    [Header("Вибір дороги: зони з'являються, коли вибрано карту-юніта (0 = верхня, 1 = нижня)")]
    [SerializeField] Button[] laneZones;

    [Header("Підсвітка зон")]
    [Tooltip("Колір зони, поки карта вибрана")]
    [SerializeField] Color zoneColor = new Color(1f, 1f, 1f, 0.12f);
    [Tooltip("Колір зони, над якою зараз карта (її відпустиш сюди)")]
    [SerializeField] Color zoneHoverColor = new Color(1f, 0.85f, 0.35f, 0.4f);

    [Header("Картинка, що летить за курсором під час перетягування юніта")]
    [SerializeField] Vector2 ghostSize = new Vector2(170f, 170f);
    [SerializeField, Range(0f, 1f)] float ghostAlpha = 0.85f;

    readonly Queue<CardData> queue = new Queue<CardData>();   // карти, що чекають своєї черги
    CardData[] hand;                                           // що зараз у руці
    Image[] zoneImages;                                        // картинки зон, щоб міняти їм колір
    RectTransform handRect;                                    // панель з картами (нижче її верху арени вже немає)
    int selected = -1;                                         // індекс вибраного слота, -1 = нічого
    int dragIndex = -1;                                        // слот, який зараз тягнуть, -1 = ніхто
    RectTransform ghost;                                       // «привид» картки-юніта під курсором
    SpellPreview spellPreview;                                 // коло дії закляття під курсором

    /// Яка карта прийде в руку наступною (її показує підказка «Наступна»). null, якщо черга порожня.
    public CardData NextCard { get { return queue.Count > 0 ? queue.Peek() : null; } }

    /// Вибрано карту-юніта (тягнуть її або вона вибрана кліком): зараз гравець обирає дорогу. Це читає LaneGuide.
    public bool ChoosingLane
    {
        get { return selected >= 0 && hand != null && hand[selected] != null && !(hand[selected] is SpellData); }
    }

    /// Над якою дорогою зараз курсор (0 = верхня, 1 = нижня), або -1, якщо ні над якою.
    public int HoveredLane { get; private set; }

    /// Картинка вибраної карти: LaneGuide показує нею, де з'явиться юніт.
    public Sprite SelectedPortrait
    {
        get { return selected >= 0 && slots != null ? slots[selected].PortraitSprite : null; }
    }

    /// Скільки чорнила коштує вибрана карта (0, якщо нічого не вибрано).
    public int SelectedCost
    {
        get { return selected >= 0 && hand != null && hand[selected] != null ? hand[selected].cost : 0; }
    }

    /// Спрацьовує, коли гравець випустив юніта. Параметр: номер дороги.
    public event System.Action<int> UnitPlayed;

    void Start()
    {
        if (energy == null || spawner == null || deck == null || deck.Length == 0 || slots == null || slots.Length == 0)
        {
            Debug.LogError("CardSystem: заповни Energy, Spawner, Deck і Slots в Inspector");
            enabled = false;
            return;
        }

        handRect = slots[0].transform.parent as RectTransform;
        HoveredLane = -1;

        // Колоду перемішуємо (Fisher–Yates) на копії, щоб не міняти порядок в Inspector.
        CardData[] order = (CardData[])deck.Clone();
        if (shuffleDeck)
        {
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                CardData swap = order[i];
                order[i] = order[j];
                order[j] = swap;
            }
        }

        // Перші карти колоди беремо в руку, решта стає в чергу.
        hand = new CardData[slots.Length];
        for (int i = 0; i < order.Length; i++)
        {
            if (i < hand.Length) hand[i] = order[i];
            else queue.Enqueue(order[i]);
        }

        for (int i = 0; i < slots.Length; i++)
        {
            int index = i;                                 // копія змінної для лямбди
            slots[i].Init(
                () => OnCardClicked(index),
                e => OnBeginDrag(index, e),
                e => OnDrag(index, e),
                e => OnEndDrag(index, e));
            slots[i].Show(hand[i]);
        }

        int zoneCount = laneZones != null ? laneZones.Length : 0;
        zoneImages = new Image[zoneCount];
        for (int i = 0; i < zoneCount; i++)
        {
            if (laneZones[i] == null) continue;
            int lane = i;
            zoneImages[i] = laneZones[i].GetComponent<Image>();
            laneZones[i].onClick.AddListener(() => OnLaneClicked(lane));
        }

        Deselect();
    }

    void Update()
    {
        // Карти, на які не вистачає чорнила, стають напівпрозорими.
        int ink = energy.GetCurrentInkInt();
        for (int i = 0; i < slots.Length; i++)
        {
            if (hand[i] != null) slots[i].SetAffordable(ink >= hand[i].cost);
        }

        // Гра закінчилась посеред перетягування: прибираємо все зайве.
        if (Time.timeScale <= 0f && (dragIndex >= 0 || selected >= 0)) Deselect();

        // Карту вибрано кліком (її не тягнуть): дорогу під курсором теж видно, щоб було зрозуміло, куди клікнеш.
        if (selected >= 0 && dragIndex < 0 && ChoosingLane) HighlightZones(LaneAt(PointerPosition()));
    }

    // Де зараз курсор на екрані (з новим Input System або зі старим Input Manager).
    static Vector2 PointerPosition()
    {
#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        return mouse != null ? mouse.position.ReadValue() : new Vector2(-1f, -1f);
#else
        return Input.mousePosition;
#endif
    }

    // ---------- Клік по карті, потім клік по зоні (лише для юнітів) ----------

    void OnCardClicked(int index)
    {
        if (dragIndex >= 0) return;                        // клік, що прийшов разом із перетягуванням, ігноруємо
        if (Time.timeScale <= 0f) return;                  // гра закінчилась
        if (hand[index] == null) return;
        if (hand[index] is SpellData) return;              // закляття кидаємо лише перетягуванням

        if (selected == index)                             // повторний клік скасовує вибір
        {
            Deselect();
            return;
        }

        if (energy.GetCurrentInkInt() < hand[index].cost) return;   // чорнила замало

        Select(index);
    }

    void OnLaneClicked(int lane)
    {
        if (Time.timeScale <= 0f || selected < 0) return;

        CardData card = hand[selected];
        if (card == null || !energy.TrySpendInk(card.cost))
        {
            Deselect();
            return;
        }

        Play(card, lane);
        Cycle(selected);
        Deselect();
    }

    // ---------- Перетягування карти на арену ----------

    void OnBeginDrag(int index, PointerEventData e)
    {
        if (Time.timeScale <= 0f || hand[index] == null) return;
        if (energy.GetCurrentInkInt() < hand[index].cost) return;   // чорнила замало: тягнути нема що

        dragIndex = index;
        Select(index);                                     // підсвітила карту (для юніта ще й показала зони)

        SpellData spell = hand[index] as SpellData;
        if (spell != null) CreateSpellPreview(spell);
        else CreateGhost(index);

        UpdateDrag(e.position);
    }

    void OnDrag(int index, PointerEventData e)
    {
        if (dragIndex != index) return;
        UpdateDrag(e.position);
    }

    void OnEndDrag(int index, PointerEventData e)
    {
        if (dragIndex != index) return;

        // Закляття: відпустили над ареною (не над рукою) = кидаємо в цю точку.
        SpellData spell = hand[index] as SpellData;
        if (spell != null)
        {
            Vector2 world;
            bool ok = IsOverArena(e.position) && ScreenToWorld(e.position, out world);
            dragIndex = -1;
            DestroySpellPreview();

            if (ok)
            {
                ScreenToWorld(e.position, out world);
                PlaySpell(spell, world);
            }
            else
            {
                Deselect();                                // відпустили над рукою: скасувати
            }
            return;
        }

        // Юніт: дивимось, над якою зоною відпустили.
        int lane = LaneAt(e.position);                     // -1 = ні над якою
        dragIndex = -1;
        DestroyGhost();

        if (lane >= 0) OnLaneClicked(lane);                // зіграти на цій дорозі
        else Deselect();                                   // відпустили деінде: скасувати
    }

    // Привид (юніт) чи коло (закляття) іде за курсором.
    void UpdateDrag(Vector2 screenPos)
    {
        SpellData spell = selected >= 0 ? hand[selected] as SpellData : null;
        if (spell != null)
        {
            Vector2 world;
            if (spellPreview != null && ScreenToWorld(screenPos, out world)) spellPreview.MoveTo(world);
            return;
        }

        if (ghost != null) ghost.position = new Vector3(screenPos.x, screenPos.y, 0f);
        HighlightZones(LaneAt(screenPos));
    }

    // Яка зона зараз під курсором (0, 1 ...), або -1.
    int LaneAt(Vector2 screenPos)
    {
        if (laneZones == null) return -1;
        for (int i = 0; i < laneZones.Length; i++)
        {
            if (laneZones[i] == null) continue;
            RectTransform rt = (RectTransform)laneZones[i].transform;
            // null замість камери, бо наш Canvas у режимі Screen Space - Overlay
            if (RectTransformUtility.RectangleContainsScreenPoint(rt, screenPos, null)) return i;
        }
        return -1;
    }

    // Курсор вище за панель з картами = над ареною.
    bool IsOverArena(Vector2 screenPos)
    {
        if (handRect == null) return true;
        Vector3[] corners = new Vector3[4];
        handRect.GetWorldCorners(corners);                 // для Overlay це екранні пікселі; [1] = лівий верхній кут
        return screenPos.y > corners[1].y;
    }

    // Точка на екрані → точка на арені (світові координати).
    bool ScreenToWorld(Vector2 screenPos, out Vector2 world)
    {
        world = Vector2.zero;
        Camera cam = Camera.main;
        if (cam == null) return false;

        Vector3 p = cam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, Mathf.Abs(cam.transform.position.z)));
        world = new Vector2(p.x, p.y);
        return true;
    }

    void CreateGhost(int index)
    {
        DestroyGhost();

        Sprite sprite = slots[index].PortraitSprite;
        Canvas canvas = slots[index].GetComponentInParent<Canvas>();
        if (sprite == null || canvas == null) return;

        GameObject go = new GameObject("DragGhost", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvas.rootCanvas.transform, false);

        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.raycastTarget = false;                         // щоб привид не заважав натискам
        img.color = new Color(1f, 1f, 1f, ghostAlpha);

        ghost = (RectTransform)go.transform;
        ghost.sizeDelta = ghostSize;
    }

    void DestroyGhost()
    {
        if (ghost != null) Destroy(ghost.gameObject);
        ghost = null;
    }

    void CreateSpellPreview(SpellData spell)
    {
        DestroySpellPreview();
        spellPreview = SpellPreview.Create(spell);
    }

    void DestroySpellPreview()
    {
        if (spellPreview != null) Destroy(spellPreview.gameObject);
        spellPreview = null;
    }

    // ---------- Розіграш і зміна карт ----------

    void Play(CardData card, int lane)
    {
        UnitData unit = card as UnitData;
        if (unit == null) return;
        spawner.SpawnAtLaneStart(unit, Team.Player, lane);
        if (UnitPlayed != null) UnitPlayed(lane);
    }

    void PlaySpell(SpellData spell, Vector2 world)
    {
        if (Time.timeScale <= 0f || selected < 0) return;

        CardData card = hand[selected];
        if (card == null || !energy.TrySpendInk(card.cost))
        {
            Deselect();
            return;
        }

        SoundFx.Play(SoundId.Spell);
        SpellInstance.Cast(spell, Team.Player, world);
        Cycle(selected);
        Deselect();
    }

    // Зіграна карта йде в кінець черги, у слот приходить перша з черги.
    // Якщо в колоді рівно стільки карт, скільки слотів, та сама карта одразу повертається.
    void Cycle(int slot)
    {
        queue.Enqueue(hand[slot]);
        hand[slot] = queue.Dequeue();
        slots[slot].Show(hand[slot]);
    }

    // ---------- Вибір карти та зони ----------

    void Select(int index)
    {
        selected = index;
        for (int i = 0; i < slots.Length; i++) slots[i].SetSelected(i == index);

        if (hand[index] is SpellData)
        {
            SetLaneZonesActive(false);                     // для закляття зони доріг не потрібні
        }
        else
        {
            HighlightZones(-1);
            SetLaneZonesActive(true);
        }
    }

    void Deselect()
    {
        selected = -1;
        dragIndex = -1;
        HoveredLane = -1;
        DestroyGhost();
        DestroySpellPreview();
        for (int i = 0; i < slots.Length; i++) slots[i].SetSelected(false);
        SetLaneZonesActive(false);
    }

    void HighlightZones(int hovered)
    {
        HoveredLane = hovered;
        if (zoneImages == null) return;
        for (int i = 0; i < zoneImages.Length; i++)
        {
            if (zoneImages[i] == null) continue;
            Color color = i == hovered ? zoneHoverColor : zoneColor;
            if (LaneGuide.Replaces) color.a = 0f;     // дорогу показує LaneGuide, а сама зона лишається лише областю для відпускання
            zoneImages[i].color = color;
        }
    }

    void SetLaneZonesActive(bool active)
    {
        if (laneZones == null) return;
        for (int i = 0; i < laneZones.Length; i++)
        {
            if (laneZones[i] != null) laneZones[i].gameObject.SetActive(active);
        }
    }
}
