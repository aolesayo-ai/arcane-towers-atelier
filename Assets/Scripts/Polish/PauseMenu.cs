using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Пауза під час бою.
///   Esc (або P) або маленька кнопка «||» зліва від кнопки звуку: гра зупиняється, музика стишується.
///   У меню паузи три кнопки: «ГРАТИ» (продовжити), «ЩЕ РАЗ» (новий матч одразу в бій) і «МЕНЮ» (на стартовий екран).
///   Esc у меню паузи так само продовжує гру.
///
/// Як і решта «обгортки» гри (GameScreens, BattleBars), скрипт запускається сам, коли завантажується сцена MainArena,
/// і малює інтерфейс кодом тими самими піксельними картинками. У сцені нічого додавати не треба.
/// Вимкнути = ArtStyle.Pixel = false.
///
/// Пауза = Time.timeScale 0 (так само, як на стартовому екрані й екрані результату): юніти, вежі, чорнило й таймер матчу
/// зупиняються самі, бо рахуються через Time.deltaTime. Відкрити паузу можна лише поки йде бій: на стартовому екрані
/// (там timeScale вже 0), під час обвалу Головної споруди та на екрані результату вона не потрібна.
public class PauseMenu : MonoBehaviour
{
    const string SceneName = "MainArena";
    const float DuckedMusic = 0.35f;                       // у паузі музика тихіша

    /// Чи відкрито зараз меню паузи (щоб інші скрипти могли не реагувати на клавіші).
    public static bool IsPaused { get; private set; }

    static bool hooked;

    GameManager game;
    Canvas canvas;
    RectTransform root;            // PauseMenu_UI: кнопка паузи й (після першого відкриття) саме меню
    RectTransform buttonRt;        // кнопка «||»
    RectTransform overlay;         // затемнення + панель; null, доки меню жодного разу не відкривали
    float resumeScale = 1f;
    bool leaving;

    // ---------- Запуск ----------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        hooked = false;
        IsPaused = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!hooked)
        {
            hooked = true;
            SceneManager.sceneLoaded += OnSceneLoaded;        // «Ще раз» перезавантажує сцену
        }
        Create(SceneManager.GetActiveScene());
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Create(scene);
    }

    static void Create(Scene scene)
    {
        if (scene.name != SceneName || !ArtStyle.Pixel) return;
        if (FindAnyObjectByType<PauseMenu>() != null) return;
        if (!UiKit.HasAssets()) return;                       // немає піксельних картинок: пауза не потрібна, лишається старий інтерфейс
        new GameObject("PauseMenu").AddComponent<PauseMenu>();
    }

    void Start()
    {
        IsPaused = false;
        game = FindAnyObjectByType<GameManager>();
        canvas = UiKit.FindOverlayCanvas();
        if (game == null || canvas == null)
        {
            Debug.LogError("PauseMenu: не знайдено GameManager або головний Canvas (Screen Space - Overlay)");
            Destroy(gameObject);
            return;
        }

        root = UiKit.Rect("PauseMenu_UI", canvas.transform);
        UiKit.Stretch(root);
        BuildButton();
    }

    void OnDestroy()
    {
        // Якщо нас знищили, поки гра стояла на паузі (вихід з Play, перезавантаження), нічого не має лишитися завислим.
        if (IsPaused)
        {
            IsPaused = false;
            Time.timeScale = 1f;
            SoundFx.DuckMusic(1f);
        }
    }

    // ---------- Кожен кадр ----------

    void Update()
    {
        if (game == null || root == null) return;

        bool allowed = CanPause();
        if (buttonRt != null && buttonRt.gameObject.activeSelf != allowed) buttonRt.gameObject.SetActive(allowed);

        if (PausePressed()) Toggle();
    }

    // Паузу можна відкрити, лише поки йде бій. Якщо вона вже відкрита, дозволяємо й закрити.
    bool CanPause()
    {
        if (leaving || game == null || game.IsGameOver || game.IsEnding) return false;
        return IsPaused || Time.timeScale > 0f;
    }

    void Toggle()
    {
        if (!CanPause()) return;
        if (IsPaused) Resume();
        else Pause();
    }

    // ---------- Пауза / продовження ----------

    void Pause()
    {
        if (IsPaused || !CanPause()) return;
        EnsureOverlay();
        ClearSelection();

        IsPaused = true;
        resumeScale = Time.timeScale;
        Time.timeScale = 0f;

        overlay.gameObject.SetActive(true);
        root.SetAsLastSibling();                           // поверх карт, кнопки звуку й решти інтерфейсу

        SoundFx.DuckMusic(DuckedMusic);
        SoundFx.Play(SoundId.Whoosh, 0.7f);
    }

    void Resume()
    {
        if (!IsPaused) return;
        ClearSelection();

        IsPaused = false;
        Time.timeScale = resumeScale > 0f ? resumeScale : 1f;
        if (overlay != null) overlay.gameObject.SetActive(false);

        SoundFx.DuckMusic(1f);
        SoundFx.Play(SoundId.Click);
    }

    void OnAgain()
    {
        if (leaving) return;
        leaving = true;
        IsPaused = false;
        SoundFx.Play(SoundId.Click);
        SoundFx.DuckMusic(1f);
        game.Restart();                                    // сам знімає паузу й каже, що стартовий екран показувати не треба
    }

    void OnMenu()
    {
        if (leaving) return;
        leaving = true;
        IsPaused = false;
        SoundFx.Play(SoundId.Click);
        SoundFx.DuckMusic(1f);
        GameScreens.SkipStartOnce = false;                 // у меню: стартовий екран знову
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    // Після кліку кнопка лишається «вибраною», і Пробіл або Enter натиснули б її ще раз. Знімаємо вибір.
    static void ClearSelection()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // ---------- Клавіші ----------

#if ENABLE_INPUT_SYSTEM
    static bool PausePressed()
    {
        Keyboard kb = Keyboard.current;
        return kb != null && (kb[Key.Escape].wasPressedThisFrame || kb[Key.P].wasPressedThisFrame);
    }
#else
    static bool PausePressed()
    {
        return Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P);
    }
#endif

    // ---------- Інтерфейс ----------

    // Маленька кнопка «||» у правому верхньому куті, одразу зліва від кнопки звуку (вона стоїть у -44, -44).
    void BuildButton()
    {
        Sprite icon = UiKit.Load("icon_pause");
        if (icon == null) return;                          // немає іконки: лишається пауза по Esc

        Button button = UiKit.PictureButton(root, "PauseButton", icon, 3, Pause);
        buttonRt = (RectTransform)button.transform;
        buttonRt.anchorMin = new Vector2(1f, 1f);
        buttonRt.anchorMax = new Vector2(1f, 1f);
        buttonRt.pivot = new Vector2(0.5f, 0.5f);
        buttonRt.anchoredPosition = new Vector2(-104f, -44f);
    }

    // Меню будуємо при першому відкритті: до того шрифт для кирилиці вже точно виставлений GameScreens.
    void EnsureOverlay()
    {
        if (overlay != null) return;
        if (UiKit.Font == null) UiKit.Font = game.UiFont;

        overlay = UiKit.Rect("Overlay", root);
        UiKit.Stretch(overlay);

        // Затемнення на весь екран. Воно ловить клацання, тож карти під ним не реагують.
        Image dim = UiKit.Solid(overlay, "Dim", new Color(0.05f, 0.03f, 0.1f, 0.68f));
        UiKit.Stretch(dim.rectTransform);
        dim.raycastTarget = true;

        Image panel = UiKit.Frame(overlay, "Panel", UiKit.Load("panel", 6), 3, new Vector2(480f, 540f));
        panel.rectTransform.anchoredPosition = new Vector2(0f, 20f);

        TMP_Text title = UiKit.Label(overlay, "Title", "ПАУЗА", 64f, UiKit.Gold3, TextAlignmentOptions.Center, FontStyles.Bold);
        title.rectTransform.anchoredPosition = new Vector2(0f, 215f);

        Button resume = UiKit.PictureButton(overlay, "ContinueButton", UiKit.Load("btn_play"), 3, Resume);
        ((RectTransform)resume.transform).anchoredPosition = new Vector2(0f, 90f);
        Button again = UiKit.PictureButton(overlay, "AgainButton", UiKit.Load("btn_again"), 3, OnAgain);
        ((RectTransform)again.transform).anchoredPosition = new Vector2(0f, -30f);
        Button menu = UiKit.PictureButton(overlay, "MenuButton", UiKit.Load("btn_menu"), 3, OnMenu);
        ((RectTransform)menu.transform).anchoredPosition = new Vector2(0f, -150f);

        TMP_Text hint = UiKit.Label(overlay, "Hint", "Esc: продовжити", 28f, UiKit.Lav1, TextAlignmentOptions.Center, FontStyles.Normal);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -292f);

        overlay.gameObject.SetActive(false);
    }
}
