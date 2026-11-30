using UnityEngine;

/// Одна дорога: точки маршруту для обох сторін і вежі на ній.
[System.Serializable]
public class LaneConfig
{
    public string name = "Верхня";
    [Tooltip("Точки дороги гравця. Порядок у списку не важливий: скрипт сам розставить їх зліва направо")]
    public Transform[] playerPath;
    [Tooltip("Точки дороги ворога. Порядок у списку не важливий: скрипт сам розставить їх справа наліво")]
    public Transform[] enemyPath;
    public Transform playerTower;
    public Transform enemyTower;
}

/// Створює юнітів і дає їм маршрут. Його викликатимуть CardSystem (гравець) і AIController (ворог).
public class UnitSpawner : MonoBehaviour
{
    [SerializeField] LaneConfig[] lanes;      // 0 = верхня, 1 = нижня
    [SerializeField] Transform playerMain;    // Головне Ательє
    [SerializeField] Transform enemyMain;     // Джерело Забороненої Магії

    public int LaneCount { get { return lanes.Length; } }

    // Скільки юнітів випущено кожною стороною (для налагодження балансу).
    public int PlayerSpawned { get; private set; }
    public int EnemySpawned { get; private set; }

    /// Точки дороги в порядку руху (для підсвітки дороги, коли гравець вибирає, куди випустити юніта).
    public Vector2[] GetLanePath(int laneIndex, Team team)
    {
        if (lanes == null || laneIndex < 0 || laneIndex >= lanes.Length) return new Vector2[0];
        Transform[] pts = team == Team.Player ? lanes[laneIndex].playerPath : lanes[laneIndex].enemyPath;
        if (pts == null) return new Vector2[0];
        return BuildPath(pts, team);
    }

    /// Назва дороги з Inspector (для підпису над кружком появи).
    public string GetLaneName(int laneIndex)
    {
        if (lanes == null || laneIndex < 0 || laneIndex >= lanes.Length) return "";
        string laneName = lanes[laneIndex].name;
        return string.IsNullOrEmpty(laneName) ? (laneIndex == 0 ? "Верхня" : "Нижня") : laneName;
    }

    /// Тимчасово для тестів: поява в першій точці дороги.
    public Unit SpawnAtLaneStart(UnitData data, Team team, int laneIndex)
    {
        LaneConfig lane = lanes[laneIndex];
        Transform[] pts = team == Team.Player ? lane.playerPath : lane.enemyPath;
        return Spawn(data, team, laneIndex, BuildPath(pts, team)[0]);
    }

    public Unit Spawn(UnitData data, Team team, int laneIndex, Vector2 position)
    {
        LaneConfig lane = lanes[laneIndex];
        GameObject prefab = team == Team.Player ? data.playerPrefab : data.enemyPrefab;
        if (prefab == null)
        {
            Debug.LogError("У " + data.name + " не задано префаб для сторони " + team);
            return null;
        }

        Transform enemyTower = team == Team.Player ? lane.enemyTower : lane.playerTower;
        Transform enemyMainTf = team == Team.Player ? enemyMain : playerMain;

        Vector2[] path;
        if (data.isFlying)
        {
            // Повітряні юніти не йдуть по waypoint-ах: летять по прямій до вежі своєї дороги.
            path = new Vector2[] { enemyTower.position };
        }
        else
        {
            Transform[] pts = team == Team.Player ? lane.playerPath : lane.enemyPath;
            path = BuildPath(pts, team);
        }

        GameObject go = Instantiate(prefab, position, Quaternion.identity);
        Unit unit = go.GetComponent<Unit>();
        unit.Setup(data, team, path, enemyMainTf.position, laneIndex);

        if (team == Team.Player) PlayerSpawned++;
        else EnemySpawned++;
        return unit;
    }

    /// Точки дороги в порядку руху: гравець іде зліва направо, ворог справа наліво.
    static Vector2[] BuildPath(Transform[] pts, Team team)
    {
        Vector2[] path = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++) path[i] = pts[i].position;

        float dir = team.Direction();
        System.Array.Sort(path, (a, b) => (a.x * dir).CompareTo(b.x * dir));
        return path;
    }
}