using UnityEngine;

public class UnitMovement : MonoBehaviour
{
    public float speed = 2f;

    [Header("Назва дороги (TopLane або BottomLane)")]
    public string laneName = "TopLane";

    public Transform waypointsParent;

    private Transform[] waypoints;
    private int currentWaypointIndex = 0;

    void Start()
    {
        // Оскільки префаби втрачають зв'язок зі сценою, шукаємо об'єкт дороги за текстом
        if (waypointsParent == null && !string.IsNullOrEmpty(laneName))
        {
            GameObject lane = GameObject.Find(laneName);
            if (lane != null)
            {
                waypointsParent = lane.transform;
            }
        }

        if (waypointsParent != null)
        {
            waypoints = new Transform[waypointsParent.childCount];
            for (int i = 0; i < waypointsParent.childCount; i++)
            {
                waypoints[i] = waypointsParent.GetChild(i);
            }
        }
    }

    void Update()
    {
        if (waypoints == null || waypoints.Length == 0) return;

        if (currentWaypointIndex < waypoints.Length)
        {
            Transform targetWaypoint = waypoints[currentWaypointIndex];
            transform.position = Vector3.MoveTowards(transform.position, targetWaypoint.position, speed * Time.deltaTime);

            if (Vector3.Distance(transform.position, targetWaypoint.position) < 0.1f)
            {
                currentWaypointIndex++;
            }
        }
    }
}