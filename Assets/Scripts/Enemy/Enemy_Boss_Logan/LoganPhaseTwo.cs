using UnityEngine;
using UnityEngine.Serialization;

namespace WesternLemegeton
{
    public sealed partial class LoganBossAttack
    {
        [System.Serializable]
        public sealed class ShotgunSettings
        {
            [Tooltip("샷건 조준 중 2페이즈 이동 속도에 곱하는 배율")]
            [Range(0, 1)] public float AimMoveMultiplier = .5f;
            [Range(0, 2)] public int CrowdControl = 1;
            [Tooltip("샷건 발사 순간의 근접 채찍 제어 강도")]
            [FormerlySerializedAs("SwingCrowdControl")]
            [Range(0, 2)] public int WhipCrowdControl = 2;
            [Min(0)] public float RecoverySeconds = .5f;
            [Min(0)] public float TriggerRange = 8;
            [Min(0)] public float AimSeconds = 1;
            [Min(0)] public float Damage = 10;
            [FormerlySerializedAs("SwingAngle")]
            [Range(0,360)] public float WhipArcAngle = 100;
            [FormerlySerializedAs("SwingRange")]
            [Min(0)] public float WhipReach = 3;
            [Tooltip("근접 채찍의 부채꼴 표시 시간")]
            [FormerlySerializedAs("SwingRangeDisplaySeconds")]
            [Min(0)] public float WhipDisplaySeconds = .5f;
            [Min(1)] public int PelletCount = 7;
            [Range(0,180)] public float SpreadAngle = 20;
            [Min(.01f)] public float BulletDistance = 8;
            [Min(.01f)] public float BulletSpeed = 12;
        }
        [System.Serializable]
        public sealed class WhipSettings
        {
            [Range(0, 2)] public int CrowdControl = 1;
            [Min(0)] public float RecoverySeconds = .5f;
            [Min(0)] public float WindupSeconds = 1;
            [Min(0)] public float Damage = 20;
            [Min(.01f)] public float HitInterval = .5f;
            [Min(.01f)] public float Duration = 3;
            [Tooltip("감속률. -0.5는 속도 1.5배, 0.5는 속도 0.5배입니다.")]
            [Range(-3,1)] public float SlowFraction = -.5f;
            [Min(0)] public float AttackRadius = 4.5f;
            [Min(0)] public float Cooldown = 8;
        }
        [System.Serializable]
        public sealed class DynamiteSettings
        {
            [Range(0, 2)] public int CrowdControl = 1;
            [Min(0)] public float RecoverySeconds = .5f;
            [Min(0)] public float TriggerRange = 14;
            [Min(0)] public float WindupSeconds = 1;
            [Min(0)] public float Damage = 90;
            [Min(0)] public int AdditionalCount = 2;
            [Min(0)] public float ScatterRadius = 2;
            [Min(0)] public float FuseSeconds = 3;
            [Min(.01f)] public float FlightSpeed = 8;
            [Min(0)] public float ArcHeight = 2;
            [Min(.01f)] public float ExplosionRadius = 2;
            [Min(0)] public float Cooldown = 10;
        }
        public bool EnableShotgun = true, EnableWhip = true, EnableDynamite = true;
        [Tooltip("2페이즈 기본 이동 배율. 채찍 사용 중에는 채찍 배율과 곱해집니다.")]
        [Min(0)] public float PhaseTwoMoveMultiplier = 1.2f;
        public ShotgunSettings Shotgun = new ShotgunSettings();
        public WhipSettings Whip = new WhipSettings();
        public DynamiteSettings Dynamite = new DynamiteSettings();
        float whipCooldown, dynamiteCooldown;
        Vector2 swingDirection;
        [Header("Whip grab")]
        [Tooltip("음수는 헌터를 로건 쪽으로 끌어당깁니다.")]
        public float WhipKnockback = -3f;
        [Min(.01f)] public float GrabRange = 1f;
        [Min(.1f)] public float ThrowSpeed = 14f;
        float grabRemaining;
        Player hookedHunter;
        Vector2 lastWhipDirection = Vector2.right;
        public bool ApproachHunter => ActivePattern == Pattern.Whip || ActivePattern == Pattern.Shotgun ||
            (ActivePattern == Pattern.None && Phase == 2 && EnableWhip && whipCooldown <= 0 && skillRemaining <= 0);

        void HitWhip(Dungeon game, int control)
        {
            var hunter = game.Hero;
            if (hunter.ThrownToWall) return;
            Vector2 offset = game.Pos - (Vector2)transform.position;
            float distance = WhipKnockback < 0 ? Mathf.Min(offset.magnitude, -WhipKnockback) : WhipKnockback;
            Vector2 direction = WhipKnockback < 0 ? -offset : offset;
            if (!hunter.TryApplyImpactControl(direction, distance, 0, control)) return;
            if (offset.sqrMagnitude > .0001f) lastWhipDirection = offset.normalized;
            hookedHunter = hunter;
            grabRemaining = .5f;
            TickWhipGrab(game, 0);
        }
        void TickWhipGrab(Dungeon game, float dt)
        {
            if (grabRemaining <= 0) return;
            grabRemaining -= dt;
            if (grabRemaining < 0 || !hookedHunter || hookedHunter != game.Hero || hookedHunter.DebugInvincible ||
                hookedHunter.Hp <= 0 || hookedHunter.ThrownToWall) return;
            Vector2 away = game.Pos - (Vector2)transform.position;
            if (away.magnitude > GrabRange) return;
            grabRemaining = 0;
            const float gripSeconds = .12f;
            Ink.Line(transform.position, game.Pos, Ink.Gold, .12f, gripSeconds);
            LoganDynamiteVolley.Attach(hookedHunter, Dynamite);
            hookedHunter.ThrowToWall(away.sqrMagnitude > .0001f ? away.normalized : lastWhipDirection, ThrowSpeed, .5f, gripSeconds);
        }
        public float WhipCooldownRemaining => whipCooldown;
        public float DynamiteCooldownRemaining => dynamiteCooldown;
        public float SkillMovementMultiplier => (Phase==2 ? Mathf.Max(0,PhaseTwoMoveMultiplier) : 1) *
            (ActivePattern == Pattern.Shotgun && Action == ActionState.Aim ? Mathf.Clamp01(Shotgun.AimMoveMultiplier) :
             ActivePattern == Pattern.Whip && Action == ActionState.Active ? Mathf.Max(0,1-Whip.SlowFraction) : 1);

        bool WhipReady(Dungeon game) => skillRemaining <= 0 && EnableWhip && whipCooldown <= 0 && Vector2.Distance(transform.position,game.Pos) <= WhipRange;
        bool CanThrowAt(Vector2 target)
        {
            float distance = Vector2.Distance(transform.position, target);
            // 채찍을 사용 중이지 않고 헌터가 채찍 시작 범위 밖이면, 준비된 채찍이 투척을 막지 않습니다.
            bool outsideIdleWhip = ActivePattern != Pattern.Whip && distance > WhipRange;
            return outsideIdleWhip || !EnableWhip || whipCooldown >= 1 || distance > Dynamite.ExplosionRadius;
        }
        bool DynamiteReady(Dungeon game) => skillRemaining <= 0 && EnableDynamite && dynamiteCooldown <= 0 &&
            Vector2.Distance(transform.position,game.Pos) <= Dynamite.TriggerRange && CanThrowAt(game.Pos);
        Pattern ReadySkill(Dungeon game) => WhipReady(game) ? Pattern.Whip : DynamiteReady(game) ? Pattern.Dynamite : Pattern.None;
        bool EnabledPhaseTwo(Pattern p) => p == Pattern.Shotgun ? EnableShotgun : p == Pattern.Whip ? EnableWhip : p == Pattern.Dynamite && EnableDynamite;

        public bool SignalShotgun() => RequestPhaseTwo(Pattern.Shotgun);
        public bool SignalWhip() => RequestPhaseTwo(Pattern.Whip);
        public bool SignalDynamite() => RequestPhaseTwo(Pattern.Dynamite);
        bool RequestPhaseTwo(Pattern pattern)
        {
            var game = Dungeon.I;
            if (!game || !game.Running || !owner || owner.Dead || Phase != 2 || transitioning || !EnabledPhaseTwo(pattern)) return false;
            if (dodging) return false;
            Pattern skill = ReadySkill(game);
            if (pattern != Pattern.Shotgun && skill != pattern) return false;
            if (pattern == Pattern.Shotgun && (basicRemaining > 0 || skill != Pattern.None || Vector2.Distance(transform.position,game.Pos) > Shotgun.TriggerRange)) return false;
            if (ActivePattern != Pattern.None)
            {
                if (pattern == Pattern.Shotgun || ActivePattern != Pattern.Shotgun ||
                    Action != ActionState.Aim) return false;
                // 조준 시간과 경고를 먼저 정리하여 취소된 평타가 뒤늦게 발사되지 않게 합니다.
                CancelAttack();
            }
            ActivePattern = pattern; elapsed = nextShot = 0;
            owner.SetMeleeWarning(false,0);
            if (pattern != Pattern.Shotgun) { Action = ActionState.Windup; return true; }
            Action = ActionState.Aim;
            return true;
        }
        // 고정된 휘두르기 방향과 판정 반경으로 부채꼴의 양 끝과 바깥 호를 표시합니다.
        void ShowShotgunWhipRange()
        {
            float life = Mathf.Max(0, Shotgun.WhipDisplaySeconds);
            float radius = Mathf.Max(0, Shotgun.WhipReach);
            if (life <= 0 || radius <= 0) return;
            Vector2 center = transform.position;
            float halfAngle = Mathf.Clamp(Shotgun.WhipArcAngle, 0, 360) * .5f;
            Vector2 previous = center + (Vector2)(Quaternion.Euler(0, 0, -halfAngle) * swingDirection) * radius;
            Ink.Line(center, previous, Ink.Gold, .06f, life);
            int segments = Mathf.Max(1, Mathf.CeilToInt(halfAngle * 2 / 5));
            for (int i = 1; i <= segments; i++)
            {
                float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments);
                Vector2 next = center + (Vector2)(Quaternion.Euler(0, 0, angle) * swingDirection) * radius;
                Ink.Line(previous, next, Ink.Gold, .06f, life);
                previous = next;
            }
            Ink.Line(center, previous, Ink.Gold, .06f, life);
        }
        bool TickPhaseTwo(Dungeon game, float dt)
        {
            if (ActivePattern != Pattern.None && !EnabledPhaseTwo(ActivePattern)) CancelAttack();
            if (ActivePattern == Pattern.Shotgun && Action == ActionState.Aim)
            {
                var ready = ReadySkill(game);
                if (ready != Pattern.None && RequestPhaseTwo(ready)) return true;
            }
            if (ActivePattern == Pattern.None)
            {
                var next=ReadySkill(game);
                RequestPhaseTwo(next == Pattern.None ? Pattern.Shotgun : next);
                return ActivePattern != Pattern.None && ActivePattern != Pattern.Shotgun;
            }
            if (ActivePattern == Pattern.Shotgun)
            {
                LockedAim=CombatBody.For(game.Hero).Center;
                elapsed+=dt;
                if(elapsed>=Shotgun.AimSeconds)
                {
                    // 이미 시작한 샷건은 조준과 발사를 마친 뒤 다음 패턴을 선택합니다.
                    int count=Mathf.Max(1,Shotgun.PelletCount);
                    for(int i=0;i<count;i++)
                    {
                        float angle=count==1?0:Mathf.Lerp(-Shotgun.SpreadAngle*.5f,Shotgun.SpreadAngle*.5f,i/(float)(count-1));
                        float speed=Mathf.Max(.01f,Shotgun.BulletSpeed);
                        FireGunBullet(LockedAim,speed,angle,Shotgun.Damage,Mathf.Max(.01f,Shotgun.BulletDistance)/speed,Shotgun.CrowdControl);
                    }
                    Vector2 delta = game.Pos - (Vector2)transform.position;
                    if (delta.magnitude <= Shotgun.WhipReach)
                    {
                        swingDirection = ProjectileSpace.Ground(GunDirection(CombatBody.For(owner).Muzzle, LockedAim));
                        ShowShotgunWhipRange();
                        if (Vector2.Angle(swingDirection, delta) <= Shotgun.WhipArcAngle * .5f)
                            HitWhip(game, Shotgun.WhipCrowdControl);
                    }
                    BeginRecovery();
                }
                return false;
            }
            if (ActivePattern == Pattern.Whip)
            {
                // The warning is a child of the scaled prefab; the gameplay radius is in world units.
                var warning = owner.AuthoredWarning;
                float parentScale = warning && warning.transform.parent ? Mathf.Abs(warning.transform.parent.lossyScale.x) : 1;
                owner.SetMeleeWarning(true, Whip.AttackRadius / Mathf.Max(.001f, parentScale));
                if(Action==ActionState.Windup)
                {
                    elapsed+=dt;
                    if(elapsed<Whip.WindupSeconds) return true;
                    Action=ActionState.Active; elapsed=nextShot=0;
                }
                else elapsed+=dt;
                while(nextShot<Mathf.Max(.01f,Whip.Duration) && nextShot<=elapsed)
                {
                    if (Vector2.Distance(transform.position, game.Pos) <= Whip.AttackRadius)
                    {
                        HitWhip(game, Whip.CrowdControl);
                        game.Hero.HurtOverTime(Whip.Damage, Whip.CrowdControl);
                    }
                    Ink.Ring(transform.position,Whip.AttackRadius,Ink.Red,.15f);
                    nextShot+=Mathf.Max(.01f,Whip.HitInterval);
                }
                if(elapsed>=Whip.Duration) { BeginRecovery(); return true; }
                // false를 반환하면 공통 Brain이 감속률을 반영한 속도로 추적 이동을 실행합니다.
                return false;
            }
            elapsed+=dt;
            if(elapsed>=Dynamite.WindupSeconds)
            {
                Vector2 target=game.Pos;
                if(CanThrowAt(target)) LoganDynamiteVolley.Spawn(transform.position,target,Dynamite);
                BeginRecovery();
            }
            return true;
        }
    }
}
