using UnityEngine;

namespace WesternLemegeton
{
    public sealed class LoganMovement : EnemyMovementModule
    {
        [Min(0)] public float Speed = 2.2f;
        [Min(.1f)] public float OrbitRadius = 4;
        [Min(.01f)] public float BodyRadius = .5f;
        int orbitSign = 1;

        public override void Tick(Enemy owner, Dungeon game, Vector2 hunter, float speedMultiplier, float dt)
        {
            float step = Mathf.Max(0, Speed * speedMultiplier * dt);
            if (step == 0 || TrySideDetour(owner, game, hunter, BodyRadius, step)) return;
            Vector2 position = transform.position;
            Vector2 outward = position - hunter;
            float distance = outward.magnitude;
            if (distance <= .0001f) outward = Vector2.right;
            else outward /= distance;

            var logan = Attack as LoganBossAttack;
            Vector2 next;
            if (logan && logan.ApproachHunter)
                next = Vector2.MoveTowards(position, hunter, Mathf.Min(step, Mathf.Max(0, distance - BodyRadius)));
            else if (Mathf.Abs(distance - OrbitRadius) > step)
                next = Vector2.MoveTowards(position, hunter + outward * OrbitRadius, step);
            else
            {
                float radians = orbitSign * step / Mathf.Max(.1f, OrbitRadius);
                Vector2 tangent = new Vector2(-outward.y, outward.x);
                next = hunter + OrbitRadius * (outward * Mathf.Cos(radians) + tangent * Mathf.Sin(radians));
                if ((Rules.ResolveObstacles(position, next, BodyRadius) - next).sqrMagnitude > .000001f)
                    orbitSign = -orbitSign;
            }
            transform.position = Rules.ResolveObstacles(position, next, BodyRadius);
        }
    }
}
