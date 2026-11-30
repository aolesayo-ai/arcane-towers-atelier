using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// ТИМЧАСОВО, лише щоб перевірити бій. Потім його замінять CardSystem і AIController.
///   1-4: вибрати свого юніта зі списку      Q / A: випустити його на верхню / нижню дорогу
///   5-8: вибрати ворожого юніта зі списку   E / D: випустити його на верхню / нижню дорогу
/// Працює і з новим Input System, і зі старим Input Manager.
public class DebugSpawnInput : MonoBehaviour
{
    [SerializeField] UnitSpawner spawner;

    [Tooltip("Твої юніти: клавіші 1-4 вибирають, Q / A випускають")]
    [SerializeField] UnitData[] playerUnits;

    [Tooltip("Ворожі юніти: клавіші 5-8 вибирають, E / D випускають")]
    [SerializeField] UnitData[] enemyUnits;

    int playerIndex;
    int enemyIndex;

#if ENABLE_INPUT_SYSTEM
    static readonly Key[] DigitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
    static readonly Key[] SpawnKeys = { Key.Q, Key.A, Key.E, Key.D };
#else
    static readonly KeyCode[] DigitKeys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8 };
    static readonly KeyCode[] SpawnKeys = { KeyCode.Q, KeyCode.A, KeyCode.E, KeyCode.D };
#endif

    void Update()
    {
        // Вибір юніта: цифри 1-4 для гравця, 5-8 для ворога.
        for (int i = 0; i < 4; i++)
        {
            if (Pressed(DigitKeys[i]) && i < Length(playerUnits)) playerIndex = i;
            if (Pressed(DigitKeys[i + 4]) && i < Length(enemyUnits)) enemyIndex = i;
        }

        // Поява: Q / A гравець (верхня / нижня дорога), E / D ворог.
        if (Pressed(SpawnKeys[0])) Spawn(Pick(playerUnits, playerIndex), Team.Player, 0);
        if (Pressed(SpawnKeys[1])) Spawn(Pick(playerUnits, playerIndex), Team.Player, 1);
        if (Pressed(SpawnKeys[2])) Spawn(Pick(enemyUnits, enemyIndex), Team.Enemy, 0);
        if (Pressed(SpawnKeys[3])) Spawn(Pick(enemyUnits, enemyIndex), Team.Enemy, 1);
    }

#if ENABLE_INPUT_SYSTEM
    static bool Pressed(Key key)
    {
        Keyboard kb = Keyboard.current;
        return kb != null && kb[key].wasPressedThisFrame;
    }
#else
    static bool Pressed(KeyCode key)
    {
        return Input.GetKeyDown(key);
    }
#endif

    static int Length(UnitData[] list) { return list == null ? 0 : list.Length; }

    static UnitData Pick(UnitData[] list, int index)
    {
        return index >= 0 && index < Length(list) ? list[index] : null;
    }

    void Spawn(UnitData data, Team team, int lane)
    {
        if (spawner == null || data == null)
        {
            Debug.LogWarning("DebugSpawnInput: не задано Spawner або список юнітів порожній");
            return;
        }
        spawner.SpawnAtLaneStart(data, team, lane);
    }

    // Невеликий підпис у кутку Game view: який юніт зараз вибрано. Показується разом із таблицею налагодження (F3).
    void OnGUI()
    {
        if (!MatchHud.DebugVisible) return;

        UnitData p = Pick(playerUnits, playerIndex);
        UnitData e = Pick(enemyUnits, enemyIndex);
        string text = "[1-4] Q/A: " + (p != null ? p.name : "-") + "     [5-8] E/D: " + (e != null ? e.name : "-");
        GUI.Box(new Rect(10, 10, 560, 26), text);
    }
}
