using UnityEngine;

/// Усі звуки гри, які можна зіграти по імені: SoundFx.Play(SoundId.Hit).
public enum SoundId
{
    Click,          // кнопка
    Select,         // вибрана карта
    Star,           // зірка на екрані перемоги
    Whoosh,         // поява панелі
    Spawn,          // з'явився наш юніт
    SpawnEnemy,     // з'явився ворожий юніт
    Hit,            // удар по юніту
    TowerHit,       // удар по вежі
    Death,          // юніт загинув
    TowerBreak,     // бічна вежа впала
    TowerCollapse,  // Головна споруда обвалилась
    Spell,          // закляття
    Heal,           // лікування
    Shoot,          // постріл чарівною кулею
    Victory,        // фанфари перемоги
    Defeat,         // мелодія поразки
    Draw            // мелодія нічиєї
}

/// Звук гри: короткі ефекти й фонова музика. Усі звуки лежать у Assets/Resources/Audio (WAV, зроблені програмою)
/// і завантажуються через Resources.Load. Ніякого AudioSource у сцені створювати не треба: «хазяїн звуку»
/// (прихований об'єкт SoundFx) створюється сам і живе між перезавантаженнями сцени.
///
/// Користуватись просто:
///   SoundFx.Play(SoundId.Click);                    ефект
///   SoundFx.PlayVaried(SoundId.Hit, 0.7f);          ефект зі злегка зміненою висотою (щоб удари не звучали однаково)
///   SoundFx.PlayMusic("music_battle");              музика (плавно змінює попередню)
///   SoundFx.Muted = true;                           вимкнути все (запам'ятовується між запусками гри)
public static class SoundFx
{
    const int Voices = 10;                       // скільки ефектів можуть звучати одночасно
    const string MuteKey = "arcane_muted";

    // Назва файлу, гучність і найменший проміжок між повторами для кожного звуку (щоб 20 ударів за кадр не зливались у гул).
    static readonly string[] files =
    {
        "click", "select", "star", "whoosh", "spawn", "spawn_enemy", "hit", "tower_hit", "death",
        "tower_break", "tower_collapse", "spell", "heal", "shoot", "victory", "defeat", "draw"
    };
    static readonly float[] volumes =
    {
        0.6f, 0.6f, 0.7f, 0.5f, 0.55f, 0.6f, 0.5f, 0.8f, 0.6f,
        0.85f, 1.0f, 0.75f, 0.45f, 0.4f, 0.9f, 0.8f, 0.8f
    };
    static readonly float[] minGaps =
    {
        0.03f, 0.05f, 0f, 0.1f, 0.08f, 0.08f, 0.05f, 0.1f, 0.08f,
        0.3f, 0.5f, 0.1f, 0.12f, 0.06f, 0f, 0f, 0f
    };

    /// Загальна гучність ефектів і музики (0..1).
    public static float SfxVolume = 0.9f;
    public static float MusicVolume = 0.5f;

    static AudioClip[] clips;
    static float[] lastPlayed;
    static AudioSource[] voices;
    static SoundHost host;
    static int nextVoice;
    static bool muted;
    static bool mutedLoaded;

    // Статичні дані можуть пережити вихід з Play: чистимо їх на старті.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        clips = null;
        lastPlayed = null;
        voices = null;
        host = null;
        nextVoice = 0;
        mutedLoaded = false;
    }

    /// Звук вимкнено? Вибір гравця зберігається в PlayerPrefs.
    public static bool Muted
    {
        get
        {
            if (!mutedLoaded)
            {
                muted = PlayerPrefs.GetInt(MuteKey, 0) == 1;
                mutedLoaded = true;
            }
            return muted;
        }
        set
        {
            muted = value;
            mutedLoaded = true;
            PlayerPrefs.SetInt(MuteKey, value ? 1 : 0);
        }
    }

    // ---------- Ефекти ----------

    public static void Play(SoundId id, float volume = 1f, float pitch = 1f)
    {
        if (Muted) return;
        if (!EnsureHost()) return;

        int index = (int)id;
        AudioClip clip = ClipFor(index);
        if (clip == null) return;

        float now = Time.unscaledTime;
        if (now - lastPlayed[index] < minGaps[index]) return;
        lastPlayed[index] = now;

        AudioSource source = voices[nextVoice];
        nextVoice = (nextVoice + 1) % Voices;          // найстаріший звук замінюється новим
        source.clip = clip;
        source.pitch = pitch;
        source.volume = Mathf.Clamp01(volumes[index] * volume * SfxVolume);
        source.Play();
    }

    /// Те саме, але висота трохи «гуляє»: повторні звуки не звучать однаково.
    public static void PlayVaried(SoundId id, float volume = 1f, float spread = 0.08f)
    {
        Play(id, volume, 1f + Random.Range(-spread, spread));
    }

    // ---------- Музика ----------

    /// Увімкнути доріжку з Assets/Resources/Audio (наприклад "music_menu", "music_battle"). Стара плавно затихає,
    /// нова плавно наростає. Якщо ця доріжка вже грає, нічого не міняється, лише гучність повертається до звичайної.
    public static void PlayMusic(string name)
    {
        if (!EnsureHost()) return;

        AudioClip clip = Resources.Load<AudioClip>("Audio/" + name);
        if (clip == null)
        {
            Debug.LogWarning("SoundFx: немає музики Audio/" + name + " (папка Assets/Resources/Audio)");
            return;
        }
        host.SetMusic(clip, MusicVolume);
    }

    /// Приглушити музику (на екрані результату: щоб було чути фанфари). factor 0..1 від звичайної гучності.
    public static void DuckMusic(float factor)
    {
        if (host != null) host.SetTarget(MusicVolume * Mathf.Clamp01(factor));
    }

    // ---------- Усередині ----------

    static AudioClip ClipFor(int index)
    {
        if (clips[index] == null)
        {
            clips[index] = Resources.Load<AudioClip>("Audio/" + files[index]);
            if (clips[index] == null) Debug.LogWarning("SoundFx: немає звуку Audio/" + files[index] + " (папка Assets/Resources/Audio)");
        }
        return clips[index];
    }

    // Створює прихований об'єкт зі звуковими «голосами», якщо його ще немає. false = не вийшло.
    static bool EnsureHost()
    {
        if (host != null) return true;

        GameObject go = new GameObject("SoundFx");
        Object.DontDestroyOnLoad(go);
        host = go.AddComponent<SoundHost>();

        voices = new AudioSource[Voices];
        for (int i = 0; i < Voices; i++)
        {
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;                   // 2D-звук: однаково чутно з будь-якого місця
            voices[i] = source;
        }

        AudioSource music = go.AddComponent<AudioSource>();
        music.playOnAwake = false;
        music.spatialBlend = 0f;
        music.loop = true;
        music.volume = 0f;
        host.Init(music);

        clips = new AudioClip[files.Length];
        lastPlayed = new float[files.Length];
        for (int i = 0; i < lastPlayed.Length; i++) lastPlayed[i] = -10f;
        return true;
    }

    /// Прихований компонент: плавно змінює гучність і доріжку музики. Рахує справжній час, тож працює й на паузі.
    class SoundHost : MonoBehaviour
    {
        AudioSource music;
        AudioClip pending;
        float target;

        public void Init(AudioSource source)
        {
            music = source;
        }

        public void SetMusic(AudioClip clip, float volume)
        {
            target = volume;
            if (music.clip != clip) pending = clip;
            else pending = null;
        }

        public void SetTarget(float volume)
        {
            target = volume;
        }

        void Update()
        {
            if (music == null) return;
            float dt = Time.unscaledDeltaTime;

            if (pending != null)
            {
                // Стара доріжка затихає, і лише тоді вмикається нова.
                music.volume = Mathf.MoveTowards(music.volume, 0f, dt * 2f);
                if (music.volume <= 0.001f)
                {
                    music.clip = pending;
                    pending = null;
                    if (!Muted) music.Play();
                }
                return;
            }

            float goal = Muted ? 0f : target;
            music.volume = Mathf.MoveTowards(music.volume, goal, dt * 0.8f);

            // Звук було вимкнено, а потім увімкнено: доріжка мусить знову грати.
            if (!Muted && music.clip != null && !music.isPlaying) music.Play();
            if (Muted && music.isPlaying && music.volume <= 0.001f) music.Pause();
        }
    }
}
