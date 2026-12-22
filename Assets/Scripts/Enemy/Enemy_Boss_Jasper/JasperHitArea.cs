using UnityEngine;
using System;
using System.Collections.Generic;

namespace WesternLemegeton
{
    internal static class JasperHitArea
    {
        // 기둥과 발사자는 보호한다. 깃털의 보조 피격체는 탄환끼리 충돌하지 않도록 제외한다.
        internal static bool CanHit(Enemy target, Enemy source)
            => target && target != source && !target.Dead && target.gameObject.activeInHierarchy &&
                !(target is JasperPillar) && !(target is JasperFeatherTarget);

        internal static List<Enemy> Targets(Dungeon game, Enemy source)
        {
            var result = new List<Enemy>();
            foreach (var target in game.Enemies)
                if (CanHit(target, source)) result.Add(target);
            return result;
        }

        // 처치 시 원본 적 목록이 바뀔 수 있으므로 복사본에 피해를 적용한다.
        internal static void DamageEnemies(Dungeon game, Enemy source, float damage,
            Func<Vector2, bool> contains, HashSet<Enemy> struck = null)
        {
            foreach (var target in Targets(game, source))
            {
                if (!contains(target.transform.position) || (struck != null && !struck.Add(target))) continue;
                target.TakeEnvironmentDamage(damage);
            }
        }

        internal static void SweepLane(Vector2 center, Vector2 half, float targetY, float width, bool fromLeft,
            out Vector2 start, out Vector2 end)
        {
            float row = Mathf.Clamp(targetY, center.y - half.y + width*.5f, center.y + half.y - width*.5f);
            float side = fromLeft ? -half.x : half.x;
            start = new Vector2(center.x + side,row);
            end = new Vector2(center.x - side,row);
        }

        // 예고에 쓴 시작점, 단위 방향, 길이, 폭으로 같은 직선 범위의 피격을 계산한다.
        internal static bool Strip(Vector2 target, Vector2 start, Vector2 direction, float length, float width)
        {
            Vector2 offset = target - start;
            float along = Vector2.Dot(offset, direction);
            float across = Vector2.Dot(offset, Vector2.Perpendicular(direction));
            return along >= 0 && along <= length && Mathf.Abs(across) <= width * .5f;
        }

        // 각 시점의 빔 방향을 X축으로 삼아 상대 위치를 구하면 정지한 대상도 회전에 맞을 수 있다.
        internal static bool BeamContact(Vector2 from, Vector2 to, Vector2 fromDirection, Vector2 toDirection,
            float reach, float width, out float time, out float along)
        {
            Vector3 a = new Vector3(Vector2.Dot(from,fromDirection),Vector2.Dot(from,Vector2.Perpendicular(fromDirection)),0);
            Vector3 b = new Vector3(Vector2.Dot(to,toDirection),Vector2.Dot(to,Vector2.Perpendicular(toDirection)),0);
            Vector3 delta = b-a;
            float length = delta.magnitude;
            bool hit = ProjectileSpace.RayBox(new Ray(a,delta.normalized),new Vector3(0,-width*.5f,-1),
                new Vector3(reach,width*.5f,1),length,out float travel);
            time = length > .000001f ? travel/length : 0;
            along = Mathf.Lerp(a.x,b.x,time);
            return hit;
        }

        // 두 프레임 사이에 헌터와 충격파가 서로 지나쳐도 한 번은 맞는다.
        internal static bool CrossedWave(float previousDistance, float previousRadius, float distance, float radius)
        {
            float before = previousDistance - previousRadius;
            float after = distance - radius;
            return Mathf.Min(before, after) <= .17f && Mathf.Max(before, after) >= -.17f;
        }
    }
}
