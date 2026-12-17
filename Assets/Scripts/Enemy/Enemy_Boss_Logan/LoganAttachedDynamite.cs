using UnityEngine;
using WesternLemegeton.Stigmas;

namespace WesternLemegeton
{
    // Only the attached stick is a target. The volley owns its visual and fuse even after detachment.
    public sealed class LoganAttachedDynamite : Enemy
    {
        Player hunter;
        Vector2 lastDirection;
        public Vector2 DropPoint { get; private set; }
        long lastDaggerSkill = -1;

        public static LoganAttachedDynamite Create(Player hunter)
        {
            var go = new GameObject("Logan / Attached dynamite target");
            go.transform.SetParent(hunter.transform, false);
            var stick = go.AddComponent<LoganAttachedDynamite>();
            stick.hunter = hunter;
            stick.AuxiliaryTarget = true;
            stick.Hp = stick.MaxHp = 20;
            stick.lastDirection = hunter.LastMove;
            Dungeon.I.QueueEnemy(stick);
            return stick;
        }

        protected override void Update()
        {
            if (Dead || !hunter || !Dungeon.I || !Dungeon.I.Running) return;
            Vector2 direction = hunter.LastMove;
            if (direction.sqrMagnitude < .01f) return;
            if (Vector2.Dot(lastDirection.normalized, direction.normalized) < .99f) LoseHealth(3);
            lastDirection = direction;
        }

        public override bool HandlesDirectHit(StigmaOwner attacker, bool daggerSkill, long attackId)
        {
            if (attacker == StigmaOwner.Raven) LoseHealth(10);
            else if (daggerSkill && lastDaggerSkill != attackId)
            {
                lastDaggerSkill = attackId;
                LoseHealth(10);
            }
            return true;
        }

        void LoseHealth(int amount)
        {
            if (Dead) return;
            Hp = Mathf.Max(0, Hp - amount);
            if (Dead)
            {
                DropPoint = transform.position;
                gameObject.SetActive(false);
            }
        }

        // Fixed damage is handled above before passives, critical hits or environment damage.
        public override void TakeStigmaDamage(float damage, StigmaOwner source, bool slowed) { }
        public override void TakeEnvironmentDamage(float damage) { }
    }
}
