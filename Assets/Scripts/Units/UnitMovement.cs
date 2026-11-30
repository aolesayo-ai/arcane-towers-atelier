using UnityEngine;

/// Тільки рух: дорога по waypoint-ах, погоня за ціллю, сповільнення.
public class UnitMovement : MonoBehaviour
{
    Vector2[] path = new Vector2[0];
    Vector2 finalPoint;       // Головна споруда ворога: туди йдемо, коли waypoint-и скінчилися
    int index;
    float direction = 1f;     // +1 гравець, -1 ворог
    float baseSpeed;

    float slowMultiplier = 1f;
    float slowTimer;

    public float Speed
    {
        get { return baseSpeed * (slowTimer > 0f ? slowMultiplier : 1f); }
    }

    public void Init(Team team, float speed, Vector2[] path, Vector2 finalPoint)
    {
        this.direction = team.Direction();
        this.baseSpeed = speed;
        this.path = path != null ? path : new Vector2[0];
        this.finalPoint = finalPoint;
        this.index = 0;
        this.slowTimer = 0f;
    }

    /// Сповільнення не складається: повторне накладання лише оновлює таймер.
    public void ApplySlow(float multiplier, float duration)
    {
        slowMultiplier = multiplier;
        slowTimer = duration;
    }

    void Update()
    {
        if (slowTimer > 0f) slowTimer -= Time.deltaTime;
    }

    /// Крок дорогою до наступного waypoint-а, а коли вони скінчилися, до Головної споруди.
    public void MoveAlongPath(float dt)
    {
        bool onPath = index < path.Length;
        Vector2 goal = onPath ? path[index] : finalPoint;

        MoveToward(goal, dt);

        if (onPath && Vector2.Distance(transform.position, goal) < 0.15f) index++;
    }

    /// Крок до довільної точки (погоня за ціллю).
    public void MoveToward(Vector2 point, float dt)
    {
        transform.position = Vector2.MoveTowards(transform.position, point, Speed * dt);
    }

    /// Після бою: повертаємося до найближчого waypoint-а ПОПЕРЕДУ, а не на початок дороги.
    public void RejoinPath()
    {
        float x = transform.position.x;
        for (int i = index; i < path.Length; i++)
        {
            if ((path[i].x - x) * direction >= 0f)
            {
                index = i;
                return;
            }
        }
        index = path.Length;   // усі точки вже позаду: йдемо до Головної споруди
    }
}
