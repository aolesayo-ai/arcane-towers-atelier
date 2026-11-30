using System.Collections.Generic;
using UnityEngine;

/// Розштовхування юнітів: щоб вони не накладалися один на одного в одну купу, а розходилися
/// й обходили один одного (як у Clash Royale).
///
/// Правила прості:
///   1. Розсовуються лише юніти, що рухаються (йдуть дорогою або женуться за ціллю).
///      Той, хто зупинився й б'ється, стоїть на місці: його обходять.
///   2. Наземні юніти розсовуються з наземними, літаючі з літаючими (в повітрі своя «смуга»).
///   3. Ціль, за якою юніт женеться, не розсовуємо: інакше він не міг би підійти для удару.
///   4. Якщо йдуть обидва, зсув ділиться між ними: важчий (більше HP) поступається менше.
///   5. За кадр зсув обмежений, тож юніти відходять плавно, а не стрибають.
public static class Separation
{
    const float Closeness = 0.85f;      // впритул = 85% суми радіусів (трохи накладатися дозволено, виглядає природно)
    const float MaxPushSpeed = 2.5f;    // найшвидше розсовування, одиниць світу за секунду

    public static void Apply(Unit self, float dt, ITargetable ignore)
    {
        IReadOnlyList<ITargetable> all = UnitRegistry.All;
        Vector2 myPos = self.Position;
        bool flying = self.Data.isFlying;
        Vector2 push = Vector2.zero;

        for (int i = 0; i < all.Count; i++)
        {
            Unit other = all[i] as Unit;
            if (other == null || other == self || other.IsDead) continue;
            ITargetable asTarget = other;
            if (asTarget == ignore) continue;
            if (other.Data.isFlying != flying) continue;

            Vector2 away = myPos - other.Position;
            float minDistance = (self.Radius + other.Radius) * Closeness;
            float distance = away.magnitude;
            if (distance >= minDistance) continue;

            // Куди відсуватися. Якщо стоять рівно в одній точці, розводимо вгору/вниз за порядковим номером.
            Vector2 direction;
            if (distance > 0.001f) direction = away / distance;
            else direction = self.Serial < other.Serial ? Vector2.up : Vector2.down;

            // Скільки із зайвого перекриття прибирає саме цей юніт.
            float share = 1f;                                   // сусід стоїть і б'ється: відсуваємось цілком
            if (other.State == UnitState.Moving || other.State == UnitState.Chasing)
            {
                float mine = Mass(self);
                float theirs = Mass(other);
                share = theirs / (mine + theirs);               // сусід теж іде: ділимо, важчий поступається менше
            }

            push += direction * ((minDistance - distance) * share);
        }

        float length = push.magnitude;
        if (length < 0.0001f) return;

        float limit = MaxPushSpeed * dt;
        if (length > limit) push *= limit / length;
        self.Nudge(push);
    }

    // «Вага» юніта: корінь із HP, щоб великий юніт відчутно, але не абсурдно переважав дрібного.
    static float Mass(Unit unit)
    {
        return Mathf.Sqrt(Mathf.Max(1f, unit.Data.maxHp));
    }
}
