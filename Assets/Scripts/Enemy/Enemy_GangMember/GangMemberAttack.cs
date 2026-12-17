using UnityEngine;

namespace WesternLemegeton
{
    public sealed class GangMemberAttack : EnemyAttackModule
    {
        [Min(.1f)] public float Range = 8;
        [Min(0)] public float Windup = .5f;
        [Min(.05f)] public float BurstSeconds = 1;
        [Min(.05f)] public float ShotInterval = .2f;
        [Range(0, 180)] public float SpreadDegrees = 30;
        [Min(0)] public float Cooldown = 1.5f;
        [Min(.1f)] public float Speed = 6.5f;
        [Min(0)] public float Damage = 13;

        enum State { Moving, Aiming, Firing }
        State state;
        Enemy owner;
        float timer, elapsed, nextShot;
        Vector3 aim;
        const float BulletLife = 3;
        public override bool Telegraphing => state == State.Aiming;
        public override float AttackPower => Damage;
        public override float AttackRange => Range;

        public override void Initialize(Enemy enemy)
        {
            owner = enemy;
            Cancel();
        }

        public override bool Tick(Dungeon game, float multiplier, float dt)
        {
            if (!game.Hero || game.Hero.Hp <= 0) { Cancel(); return false; }
            if (state == State.Moving)
            {
                timer -= dt;
                if (timer > 0 || Vector2.Distance(transform.position, game.Pos) > Range) return false;
                aim = CombatBody.For(game.Hero).Center;
                state = State.Aiming;
                timer = Windup;
            }
            else if (state == State.Aiming)
            {
                timer -= dt;
                if (timer <= 0)
                {
                    state = State.Firing;
                    elapsed = nextShot = 0;
                }
            }
            else elapsed += dt;

            if (state == State.Firing)
            {
                // 조준점은 고정하고 각 탄환의 방향만 전체 탄퍼짐 각도의 절반씩 흔든다.
                while (nextShot <= elapsed && nextShot < BurstSeconds - .0001f)
                {
                    float angle = Random.Range(-SpreadDegrees * .5f, SpreadDegrees * .5f);
                    Bullet.SpawnAimed(owner, aim, Speed, angle, Damage, true, BulletLife, crowdControl: CrowdControl);
                    nextShot += Mathf.Max(.05f, ShotInterval);
                }
                if (elapsed >= BurstSeconds) Cancel();
            }
            return true;
        }

        public override void Cancel()
        {
            state = State.Moving;
            timer = Cooldown;
        }
        void OnDisable() => Cancel();
    }
}
