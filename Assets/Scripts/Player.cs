using UnityEngine;
using WesternLemegeton.Passives;
using WesternLemegeton.Stigmas;

namespace WesternLemegeton
{
    public enum DebugInvincibilityMode { Off, Full, HealthOnly }
    public class Player : MonoBehaviour
    {
        public CowboyRope Tether { get; set; }
        #region Fields and state by responsibility

        // Health / Damage / Invulnerability
        public const float MaxHp = 100;
        public float Hp = 100;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 일반 피격 무적과 별도로 유지하는 디버그 설정입니다. 새 게임에서는 해제합니다.
        DebugInvincibilityMode debugInvincibility;
        public DebugInvincibilityMode DebugInvincibility
        {
            get => debugInvincibility;
            set
            {
                debugInvincibility = value;
                if (value != DebugInvincibilityMode.Full) return;
                // 완전 무적으로 전환하면 이미 걸린 이동 제한도 해제합니다.
                hitStun = chargeStun = 0;
                bullCarrier = null;
                ClearKnockback();
                if (Tether) Tether.Release();
            }
        }
#else
        public DebugInvincibilityMode DebugInvincibility => DebugInvincibilityMode.Off;
#endif
        public bool DebugInvincible => DebugInvincibility == DebugInvincibilityMode.Full;
        public bool DebugHealthProtected => DebugInvincibility != DebugInvincibilityMode.Off;
        public bool TrainingDamageProtection { get; internal set; }
        public readonly BonusHealth BonusHp = new BonusHealth();
        public float MaxHealth => Dungeon.I && Dungeon.I.PassiveStats ? Mathf.Max(1, Dungeon.I.PassiveStats.Evaluate(WesternPassiveStatKeys.MaxHealth, MaxHp)) : MaxHp;
        float hitStun;
        float chargeStun;
        float knockbackElapsed, knockbackDuration, knockbackDistance, knockbackArcHeight;
        Vector2 knockbackDirection;
        public float KnockbackHeight { get; private set; }
        public bool KnockedBack => knockbackDuration > 0 || ThrownToWall;
        public bool ThrownToWall { get; private set; }
        float throwSpeed, landingStun, grabHold;
        public void ThrowToWall(Vector2 direction, float speed, float stunOnLanding, float holdSeconds)
        {
            if (DebugInvincible || ThrownToWall) return;
            ApplyChargeKnockback(direction, 0);
            if (Tether) Tether.Release();
            ThrownToWall = true;
            throwSpeed = Mathf.Max(.1f, speed);
            grabHold = Mathf.Max(0, holdSeconds);
            landingStun = Mathf.Max(0, stunOnLanding);
        }

        void AdvanceWallThrow(float dt)
        {
            float held = Mathf.Min(dt, grabHold);
            grabHold -= held;
            dt -= held;
            if (dt <= 0) return;
            float travel = throwSpeed * dt;
            int steps = Mathf.Max(1, Mathf.CeilToInt(travel / .1f));
            for (int i = 0; i < steps; i++)
            {
                Vector2 from = transform.position;
                Vector2 next = from + knockbackDirection * (travel / steps);
                Vector2 allowed = Rules.ResolveObstacles(from, next, .38f);
                if ((next - allowed).sqrMagnitude > .000001f)
                {
                    ClearKnockback();
                    chargeStun = Mathf.Max(chargeStun, landingStun);
                    return;
                }
                transform.position = next;
            }
            knockbackElapsed += dt;
            SetKnockbackHeight(Mathf.Min(1, knockbackElapsed * 8) * .7f);
        }
        public void BindForTrial(float seconds)
        {
            if (DebugInvincible || Hp <= 0) return;
            ClearKnockback();
            dashTime = buffer = 0;
            FinishSkill();
            CancelBasic();
            chargeStun = Mathf.Max(chargeStun, seconds);
        }

        internal void TrialLift(float height)
        {
            if (!DebugInvincible) SetKnockbackHeight(height);
        }

        internal void ReleaseTrialBind()
        {
            chargeStun = 0;
            SetKnockbackHeight(0);
        }
        HauntedBullAttack bullCarrier;
        public bool IsCarriedBy(HauntedBullAttack carrier) => bullCarrier == carrier && Hp > 0;
        public bool Stunned => hitStun > 0 || chargeStun > 0 || bullCarrier || KnockedBack;
        // 피해를 주기 전에 검사합니다. 방금 준 피해의 피격 무적으로 제어가 취소되면 안 됩니다.
        public bool CanReceiveCrowdControl(int crowdControl)
            => crowdControl > 0 && !DebugInvincible && Hp > 0 && Dungeon.I &&
                Dungeon.I.Running && !Dungeon.I.IsTown && (crowdControl >= 2 || invulnerable <= 0);

        public bool TryReceiveChargeHit(float damage)
            => TryReceiveChargeHit(damage, 1, out _);
        public bool TryReceiveChargeHit(float damage, int crowdControl, out bool applyControl)
        {
            applyControl = false;
            if (DebugInvincible || bullCarrier || ThrownToWall || !Dungeon.I || !Dungeon.I.Running || Dungeon.I.IsTown || Hp <= 0) return false;
            applyControl = CanReceiveCrowdControl(crowdControl);
            if (invulnerable > 0 && !applyControl) return false;
            Hurt(damage, crowdControl);
            applyControl &= Hp > 0;
            return Hp > 0;
        }
        public void BeginBullCarry(HauntedBullAttack carrier)
        {
            if (DebugInvincible) return;
            ClearKnockback();
            bullCarrier = carrier;
            dashTime = 0; buffer = 0;
            FinishSkill(); CancelBasic();
            if (Tether) Tether.Release();
        }
        public void EndBullCarry(HauntedBullAttack carrier, float stunSeconds)
        {
            if (bullCarrier != carrier) return;
            bullCarrier = null;
            chargeStun = Mathf.Max(chargeStun, stunSeconds);
        }
        public void ApplyChargeKnockback(Vector2 direction, float distance, float duration = .3f, float arcHeight = .45f)
        {
            if (DebugInvincible) return;
            ClearKnockback();
            knockbackDirection = direction.normalized;
            knockbackDistance = Mathf.Max(0, distance);
            knockbackDuration = Mathf.Max(.01f, duration);
            knockbackArcHeight = Mathf.Max(0, arcHeight);
            dashTime = 0; buffer = 0;
            FinishSkill(); CancelBasic();
        }
        public bool TryApplyImpactControl(Vector2 direction, float distance, float stunSeconds, int crowdControl = 1)
        {
            if (!CanReceiveCrowdControl(crowdControl) || bullCarrier || ThrownToWall) return false;
            ApplyChargeKnockback(direction, distance);
            chargeStun = Mathf.Max(chargeStun, Mathf.Max(0, stunSeconds));
            return true;
        }
        void TickChargeKnockback(float dt)
        {
            if (ThrownToWall) { AdvanceWallThrow(dt); return; }
            float before = knockbackElapsed / knockbackDuration;
            knockbackElapsed = Mathf.Min(knockbackDuration, knockbackElapsed + Mathf.Max(0, dt));
            float t = knockbackElapsed / knockbackDuration;
            float distance = knockbackDistance * (t - before);
            int steps = Mathf.Max(1, Mathf.CeilToInt(distance / .1f));
            for (int i = 0; i < steps; i++)
                transform.position = Rules.ResolveObstacles(transform.position,
                    (Vector2)transform.position + knockbackDirection * (distance / steps), .38f);
            // 지면 이동과 표시 높이를 분리하여 그림자는 바닥에 유지합니다.
            SetKnockbackHeight(4 * knockbackArcHeight * t * (1 - t));
            if (t >= 1) ClearKnockback();
        }
        void SetKnockbackHeight(float height)
        {
            Vector3 delta = Vector3.up * (height - KnockbackHeight);
            if (art)
            {
                var card = art.GetComponent<PaperCard>();
                if (card) card.RenderOffset += delta;
            }
            var presentation = GetComponent<ActorPresentation>();
            if (presentation) presentation.VisualOffset += delta;
            KnockbackHeight = height;
        }
        void ClearKnockback()
        {
            SetKnockbackHeight(0);
            ThrownToWall = false;
            knockbackElapsed = knockbackDuration = 0;
        }
        void OnDisable() => ClearKnockback();
        float invulnerable;
        public bool Invulnerable => DebugInvincible || invulnerable > 0;
        public int DamageEvents { get; private set; }

        // Weapon / Ammo / Reload
        public int Weapon, Ammo = 6;
        public enum Firearm { Revolver, Shotgun, Rifle }
        public Firearm Gun { get; private set; }
        public static readonly string[] GunNames = { "리볼버", "소드오프 산탄총", "레버 액션 소총" };
        public string WeaponLabel => Weapon == 0 ? "단검" : GunNames[(int)Gun];

        public void SelectPracticeGun(Firearm gun)
        {
            if (SkillBusy || Stunned) return;
            CancelBasic();
            Weapon = Weapon == 1 && Gun == gun ? 0 : 1;
            Gun = gun;
            Combo = 0;
        }
        public float TagCd, Reload;
        [Min(.01f)] public float BaseReloadSeconds = 2;
        bool reloadUsesAttackSpeed, reloadResetsDodge;
        int reloadEffectRevision;
        bool ReloadBonusValid => reloadUsesAttackSpeed && Dungeon.I && Dungeon.I.Stigmas &&
            Dungeon.I.Stigmas.Combat != null && Dungeon.I.Stigmas.Combat.EffectRevision == reloadEffectRevision;
        public float ReloadSpeed => (Dungeon.I && Dungeon.I.PassiveStats ? Dungeon.I.PassiveStats.Evaluate("GunReload", 1) : 1) *
            (ReloadBonusValid ? StigmaWeaponEffects.ReloadRate(Dungeon.I.PassiveStats.Evaluate(StigmaStats.PlayerSpeed, 1)) : 1);
        public float ReloadRemaining => Mathf.Max(0, Reload) / ReloadSpeed;

        // Skills (dashHits tracks Slash hits, not the dodge action)
        readonly float[,] cds = new float[2, 2];
        int skill, skillWeapon, skillSlot, ticks;
        float elapsed;
        float skillCooldownMultiplier = 1;
        Vector2 skillDirection;
        readonly System.Collections.Generic.HashSet<Enemy> dashHits = new System.Collections.Generic.HashSet<Enemy>();
        public float Skill2Cd { get => cds[Weapon, 0]; set => cds[Weapon, 0] = value; }
        public float Skill3Cd { get => cds[Weapon, 1]; set => cds[Weapon, 1] = value; }
        public bool ActionLocked => skill == 2;
        public bool SkillBusy => skill != 0;
        public int ActiveSkill => skill;
        public float SkillElapsed => elapsed;

        // Basic Attack (actionId is also used by skills)
        float attackCd, buffer, basicTime = 10, basicDuration;
        int basicWeapon, basicStage, basicCost;
        long actionId, basicId;
        Vector2 basicDirection;
        bool basicPending;
        public int BasicStage => basicStage;
        public bool BasicBusy => basicTime < basicDuration;

        //aim
        Vector2 aimDirection = Vector2.right;
        Vector3 worldAim, basicWorldAim, skillWorldAim;
        bool hasWorldAim;

        // Combo / Raven follow-up deduplication
        public int Combo, HitCombo;
        float comboTime, hitTime;
        long lastComboAttack = -1;
        readonly ComboTracker tracker = new ComboTracker();

        // Movement
        public Vector2 Facing = Vector2.right, LastMove = Vector2.right;
        public readonly HunterLocomotion Locomotion = new HunterLocomotion();

        // Dash
        public float DashCd;
        float dashTime;
        Vector2 dashDirection;
        public bool Dodging => dashTime > 0;

        // Animation / Presentation requests
        [SerializeField] SpriteRenderer art;
        public SpriteRenderer Presentation => art;
        public long PresentationSequence { get; private set; }
        public int MotionRow { get; private set; }
        public int MotionFrame { get; private set; }
        public MotionPhase Phase { get; private set; }
        public Vector2 MotionDirection => skill != 0 ? skillDirection : basicTime < basicDuration ? basicDirection : Facing;

        #endregion

        #region Input

        private void Update()
        {
            var g = Dungeon.I;
            if (!g.Running) return;
            float dt = Time.deltaTime;
            TickTimers(dt);

            if (Stunned) { AdvanceActions(dt, Vector2.zero); return; }

            Vector2 move = new Vector2(
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0)).normalized;
            if (move.sqrMagnitude > 0) LastMove = move;
            worldAim = ProjectileSpace.Aim(g, Input.mousePosition);
            hasWorldAim = true;
            // 근접 이동은 지면 기준을 유지하고, 사격의 몸 방향은 3D 조준 방향을 지면에 투영합니다.
            Vector2 aim = Weapon == 1 ? ProjectileSpace.Ground(worldAim - CombatBody.For(this).Muzzle) :
                PaperWorld.Mouse(g.Cam, Input.mousePosition) - (Vector2)transform.position;
            if (aim.sqrMagnitude > .1f) aimDirection = aim.normalized;
            Facing = Weapon == 0 ? LastMove : aim.sqrMagnitude > .1f ? aim.normalized : Facing;

            if (ActionLocked)
            {
                AdvanceActions(dt, Vector2.zero);
                return;
            }

            HandleActionInput(g, move);
            if (!g.Running) return;
            AdvanceActions(dt, move);
        }

        private void HandleActionInput(Dungeon g, Vector2 move)
        {
            if (Input.GetKeyDown(KeyCode.F) && g.TryInteractTownNpc()) return;
            if (Input.GetKeyDown(KeyCode.Space)) TryDodge(move);
            if (Input.GetKeyDown(KeyCode.Q)) TryTag();
            HandleRavenInput(g);
            if (Input.GetKeyDown(KeyCode.E)) TrySkill(0);
            if (Input.GetKeyDown(KeyCode.R)) TrySkill(1);
            if (Input.GetMouseButtonDown(0) && (!UnityEngine.EventSystems.EventSystem.current || !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())) buffer = .18f;
            if (buffer > 0 && TryAttack()) buffer = 0;
        }

        #endregion

        #region Movement

        private void AdvanceActions(float dt, Vector2 move)
        {
            if (KnockedBack) { TickChargeKnockback(dt); Locomotion.Reset(LastMove); Animate(Vector2.zero); return; }
            if (Stunned) { Locomotion.Reset(LastMove); Animate(Vector2.zero); return; }
            move = Vector2.ClampMagnitude(move, 1);
            Vector2 before = transform.position;
            // Capture before ticking actions: locomotion suppression uses the entry state.
            bool performingAction = skill != 0 || basicTime < basicDuration || dashTime > 0;
            TickSkill(dt);
            TickBasic(dt);
            TickMovement(dt, move);
            Locomotion.Advance((Vector2)transform.position - before, dt, performingAction);
            Animate(move);
        }

        private void TickMovement(float dt, Vector2 move)
        {
            if (DebugInvincible && Tether) Tether.Release();
            if (Tether && Tether.IsBound) { dashTime = 0; Tether.Pull(dt); return; }
            if (dashTime > 0)
            {
                TickDash(dt);
            }
            else if (!ActionLocked && !(skill == 1 && elapsed < HunterMotion.SlashEnd))
            {
                float baseSpeed = skill == 4 ? 3.1f : 5.6f;
                float speed = Dungeon.I.PassiveStats.Evaluate(WesternPassiveStatKeys.MoveSpeed, baseSpeed);
                float minimum = baseSpeed * (1 - (Dungeon.I.Stigmas ? Dungeon.I.Stigmas.Database.Rules.MaximumSlowFraction : .5f));
                var judge=Dungeon.I.Judicator;
                float groundSpeed=Mathf.Max(minimum,speed)*(judge && judge.InQuake(transform.position) ? .50f : 1);
                transform.position = Rules.ResolveObstacles(transform.position, (Vector2)transform.position + move * groundSpeed * dt, .38f);
            }
        }

        #endregion

        #region Dash

        public bool TryDodge(Vector2 direction)
        {
            if (Tether && Tether.IsBound) return false;
            if (!Dungeon.I.Running || Stunned || ActionLocked || direction.sqrMagnitude == 0) return false;
            bool extraDodge = DashCd > 0;
            if (extraDodge && (dashTime > 0 || !Dungeon.I.Seals.TryUseExtraDodge())) return false;
            FinishSkill();
            CancelBasic();
            PresentationSequence++;
            dashDirection = direction.normalized;
            dashTime = .19f;
            // 추가 회피는 돌고 있던 재사용 대기를 다시 늘리지 않습니다.
            if (!extraDodge) DashCd = Mathf.Max(0, Dungeon.I.PassiveStats.Evaluate(StigmaStats.DashCooldown, 2.5f)) * Dungeon.I.Seals.DodgeCooldownScale;
            invulnerable = 2;
            buffer = 0;
            Dungeon.I.Seals.Dodged();
            Ink.Burst(transform.position, Ink.Cyan);
            return true;
        }

        private void TickDash(float dt)
        {
            float travel = Mathf.Min(dashTime, dt) * 15 * Dungeon.I.Seals.DodgeDistanceScale;
            dashTime = Mathf.Max(0, dashTime - dt);
            int steps = Mathf.Max(1, Mathf.CeilToInt(travel / .25f));
            for (int n = 0; n < steps; n++)
            {
                transform.position = Rules.ResolveDash(transform.position, (Vector2)transform.position + dashDirection * travel / steps, .38f);
                Dungeon.I.Seals.DodgeThrough(transform.position);
            }
            if (dashTime <= 0) transform.position = Rules.OutsideCover(transform.position, .38f);
        }

        #endregion

        #region Health / Damage / Invulnerability

        private float EvaluateOutgoingDamage(Enemy target, float baseDamage, float extraCritChance, bool guaranteedCritical)
        {
            var stats = Dungeon.I.PassiveStats;
            float damage = stats.Evaluate(WesternPassiveStatKeys.PlayerAttack, baseDamage + Dungeon.I.Seals.TargetAttack(target));
            float chance = stats.GetRawBonus(WesternPassiveStatKeys.CriticalRate) + extraCritChance;
            if (guaranteedCritical || (chance > 0 && UnityEngine.Random.value < chance))
                damage *= stats.Evaluate(WesternPassiveStatKeys.CriticalDamage, 1.5f);
            return Dungeon.I.Seals.TargetDamage(target, damage);
        }

        public void Hit(Enemy e, float damage, int stage = 0, long attack = 0, bool isSkill = false, float extraCritChance = 0)
        {
            if (!Dungeon.I.Running || !e || e.Dead) return;
            if (e.HandlesDirectHit(StigmaOwner.Player, isSkill && Weapon == 0, attack)) return;
            if (e is PaladinEncounter judge && judge.HitTrueBody()) return;
            var g = Dungeon.I;
            bool chain = stage > 0 && tracker.Hit(e.GetInstanceID(), stage, attack, g.RunTime);
            // Mark before damage; offer links and combo follow-ups after damage.
            g.Crow.Mark(e);
            float healthBefore = e.Hp;
            g.Stigmas.Combat.Hit(e, StigmaOwner.Player, isSkill ? StigmaAttackKind.Skill : StigmaAttackKind.Basic,
                EvaluateOutgoingDamage(e, damage, extraCritChance, g.Seals.GuaranteesCritical(attack, isSkill)));
            g.Seals.PlayerHit(e, healthBefore - e.Hp, stage, attack, isSkill);
            DamageEvents++;
            HitCombo++;
            hitTime = 3;
            ResolveRavenFollowups(g, e, stage, attack, isSkill, chain);
        }

        public void Hurt(float damage, int crowdControl = 1)
            => ApplyIncomingDamage(damage, true, crowdControl);

        // 지속 피해는 일반 피격 무적을 만들거나 사용하지 않습니다. 보호막은 그대로 적용합니다.
        public void HurtOverTime(float damage, int crowdControl = 1)
            => ApplyIncomingDamage(damage, false, crowdControl);

        private void ApplyIncomingDamage(float damage, bool useHitInvulnerability, int crowdControl)
        {
            if (DebugInvincible || !Dungeon.I || !Dungeon.I.Running || Dungeon.I.IsTown || Hp <= 0) return;
            bool applyControl = CanReceiveCrowdControl(crowdControl);
            bool applyDamage = invulnerable <= 0 || (!useHitInvulnerability && crowdControl < 2);
            if (!applyDamage && !applyControl) return;
            var seals = Dungeon.I.Seals;
            bool protectedHealth = DebugHealthProtected || TrainingDamageProtection;
            if (applyDamage && !protectedHealth)
            {
                if (seals.IgnoresDamage) return;
                // 보호막·잔상은 한 번의 공격을 막습니다. 매초 들어오는 지속 피해에는 소모하지 않습니다.
                if (useHitInvulnerability && seals.TryBlock(out float safeSeconds))
                {
                    invulnerable = Mathf.Max(invulnerable, safeSeconds);
                    return;
                }
            }
            // 체력 보호 모드에서도 이후 피격 연출·경직·일반 피격 무적은 그대로 실행합니다.
            if (applyDamage && !protectedHealth)
                Hp = Mathf.Max(0, Hp - BonusHp.Absorb(damage * seals.DamageTakenScale));
            if (Dungeon.I.Stigmas)
            {
                if (applyControl) hitStun = Mathf.Max(hitStun, Dungeon.I.PassiveStats.Evaluate(StigmaStats.HitStun, Dungeon.I.Stigmas.Database.Rules.BaseHitStunSeconds));
                Dungeon.I.Stigmas.Combat?.SyncShieldBuff();
            }
            if (useHitInvulnerability && applyDamage) invulnerable = 1;
            if (useHitInvulnerability && applyDamage && Hp > 0) seals.Hurt();
            Ink.Burst(transform.position, Ink.Red, 12);
            Dungeon.I.Sound();
            if (Hp <= 0) Dungeon.I.BeginDeath();
        }

        #endregion

        #region Basic Attack

        public bool TryAttack()
        {
            var g = Dungeon.I;
            if (!g.Running || g.IsTown || Stunned || SkillBusy || dashTime > 0 || attackCd > 0) return false;
            int cost = Gun == Firearm.Revolver ? Rules.AmmoCost(Combo) : 1;
            if (Weapon == 1 && Ammo < cost)
            {
                if (Reload <= 0) BeginReload();
                return false;
            }
            basicStage = Combo + 1;
            actionId++;
            basicId = actionId;
            basicWeapon = Weapon;
            basicCost = cost;
            basicDirection = aimDirection;
            basicWorldAim = hasWorldAim ? worldAim : CombatBody.For(this).Muzzle + ProjectileSpace.Direction(basicDirection) * 20;
            basicDuration = attackCd = (Weapon == 0 ? .25f : .3f) / Mathf.Max(.1f, g.PassiveStats.Evaluate(StigmaStats.PlayerSpeed, 1));
            comboTime = Weapon == 0 ? 1.2f : 4;
            basicTime = 0;
            basicPending = true;
            Combo = (Combo + 1) % 4;
            PresentationSequence++;
            return true;
        }

        private void TickBasic(float dt)
        {
            basicTime += dt;
            if (!basicPending || basicTime < basicDuration * .26f) return;
            basicPending = false;
            Dungeon.I.Seals.BasicSwing(basicId);
            bool finisher = basicStage == 4;
            var g = Dungeon.I;
            if (basicWeapon == 0)
            {
                ApplyMeleeBasic(g, finisher);
            }
            else
            {
                FireBasicShots(finisher);
            }
            g.Sound(basicWeapon == 1);
        }

        private void ApplyMeleeBasic(Dungeon g, bool finisher)
        {
            foreach (var e in g.Enemies)
                if (e && !e.Dead && Rules.InCone(transform.position, basicDirection, e.transform.position, 2.25f, -.1f))
                    Hit(e, finisher ? 30 : 17, basicStage, basicId);
            SkillEffects.Slash(transform.position, basicDirection, 2.0f);
        }

        private void CancelBasic()
        {
            basicPending = false;
            basicTime = 10;
        }

        #endregion

        #region Weapon / Ammo / Reload

        public bool TryTag()
        {
            if (!Dungeon.I.Running || Stunned || ActionLocked || TagCd > 0) return false;
            FinishSkill();
            CancelBasic();
            Weapon = 1 - Weapon;
            TagCd = .5f;
            Combo = 0;
            attackCd = 0;
            Ink.Ring(transform.position, 1, Ink.Gold);
            return true;
        }

        private void FireBasicShots(bool finisher)
        {
            Ammo -= basicCost;
            if (Ammo <= 3 && Reload <= 0) BeginReload();
            if (Gun == Firearm.Rifle)
            {
                Vector3 muzzle = CombatBody.For(this).Muzzle;
                Vector3 aim = (basicWorldAim - muzzle).normalized;
                var ray = new Ray(muzzle, aim);
                float range = ProjectileSpace.WallDistance(ray, 9f, .05f);
                const float damage = 20f;
                foreach (var enemy in Dungeon.I.Enemies.ToArray())
                    if (enemy && !enemy.Dead && CombatBody.For(enemy).Cast(ray, range, .05f, out _))
                        Hit(enemy, damage, basicStage, basicId, extraCritChance: .10f);
                SkillEffects.WorldShot(muzzle, muzzle + aim * range);
            }
            else
            {
                bool shotgun = Gun == Firearm.Shotgun;
                int rounds = shotgun ? 5 : basicCost;
                for (int i = 0; i < rounds; i++)
                {
                    float angle = (i - (rounds - 1) * .5f) * 7;
                    Bullet.SpawnAimed(this, basicWorldAim, 21, angle, shotgun ? 26f / 5 : finisher ? 24 : 20,
                        false, (shotgun ? 4f : 6.5f) / 21f, basicStage, basicId);
                }
            }
            Vector3 origin = CombatBody.For(this).Muzzle;
            Vector3 direction = (basicWorldAim-origin).normalized;
            float flashLength = ProjectileSpace.WallDistance(new Ray(origin, direction), .45f, .05f);
            SkillEffects.WorldShot(origin, origin + direction * flashLength);
        }

        void BeginReload(bool useAttackSpeed = false, bool resetDodge = false, int effectRevision = 0)
        {
            Reload = Mathf.Max(.01f, BaseReloadSeconds);
            reloadUsesAttackSpeed = useAttackSpeed;
            reloadResetsDodge = resetDodge;
            reloadEffectRevision = effectRevision;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void SetAmmoForDebug(int value)
        {
            Ammo = Mathf.Clamp(value, 0, 6);
            Reload = 0;
            reloadUsesAttackSpeed = reloadResetsDodge = false;
        }
#endif

        private void TickReload(float dt)
        {
            if (Reload > 0)
            {
                Reload = Mathf.Max(0, Reload - dt * ReloadSpeed);
                if (Reload <= 0)
                {
                    Ammo = 6;
                    if (ReloadBonusValid && reloadResetsDodge) DashCd = 0;
                    reloadUsesAttackSpeed = reloadResetsDodge = false;
                }
            }
        }

        #endregion

        #region Skills

        public bool TrySkill(int slot)
        {
            if (!Dungeon.I.Running || Dungeon.I.IsTown || Stunned || SkillBusy || basicPending || slot < 0 || slot > 1 || cds[Weapon, slot] > 0) return false;
            CancelBasic();
            skillWeapon = Weapon;
            skillSlot = slot;
            skillCooldownMultiplier = 1;
            elapsed = 0;
            ticks = 0;
            actionId++;
            buffer = 0;
            skillDirection = (Weapon == 1 ? Facing : LastMove).normalized;
            if (skillDirection.sqrMagnitude < .1f) skillDirection = Vector2.right;
            skillWorldAim = hasWorldAim ? worldAim : CombatBody.For(this).Muzzle + ProjectileSpace.Direction(skillDirection) * 20;
            dashTime = 0;
            skill = Weapon == 0 ? slot + 1 : slot + 3;
            PresentationSequence++;
            if (skill == 1)
            {
                dashHits.Clear();
                invulnerable = .35f;
            }
            if (skill == 2) invulnerable = 2;
            return true;
        }

        private void TickSkill(float dt)
        {
            if (skill == 0) return;
            float previous = elapsed;
            elapsed += dt;
            // Keep independent checks: a completed skill can clear skill within its tick.
            if (skill == 1)
            {
                TickSlash(previous);
            }
            if (skill == 2)
            {
                TickSlam();
            }
            if (skill == 3)
            {
                TickShot();
            }
            if (skill == 4)
            {
                TickBarrage();
            }
        }

        private void TickSlash(float previous)
        {
            if (ticks == 0 && elapsed >= HunterMotion.SlashStart)
            {
                ticks++;
                SkillEffects.Slash(transform.position, skillDirection, 1.65f);
            }
            float active = Mathf.Max(0, Mathf.Min(elapsed, HunterMotion.SlashEnd) - Mathf.Max(previous, HunterMotion.SlashStart));
            if (active > 0)
            {
                float distance = 15 * active;
                int steps = Mathf.Max(1, Mathf.CeilToInt(distance / .20f));
                for (int n = 0; n < steps; n++)
                {
                    transform.position = Rules.ResolveDash(transform.position, (Vector2)transform.position + skillDirection * distance / steps, .38f);
                    foreach (var e in Dungeon.I.Enemies)
                        if (e && !e.Dead && !dashHits.Contains(e) && Vector2.Distance(e.transform.position, transform.position) < 1.6f)
                        {
                            dashHits.Add(e);
                            Hit(e, 36, 0, actionId, true);
                        }
                }
            }
            if (previous < HunterMotion.SlashEnd && elapsed >= HunterMotion.SlashEnd) transform.position = Rules.OutsideCover(transform.position, .38f);
            if (elapsed >= HunterMotion.SlashDuration) FinishSkill();
        }

        private void TickSlam()
        {
            if (ticks == 0 && elapsed >= HunterMotion.SlamHit)
            {
                ticks++;
                Area(2.3f, 20);
                SkillEffects.Impact(transform.position, 2.3f, Ink.Cyan);
            }
            if (ticks == 1 && elapsed >= HunterMotion.SlamEcho)
            {
                ticks++;
                Area(3.2f, 34);
                SkillEffects.Impact(transform.position, 3.2f, Ink.Gold);
            }
            if (elapsed >= HunterMotion.SlamDuration) FinishSkill();
        }

        private void TickShot()
        {
            if (ticks == 0 && elapsed >= HunterMotion.ShotHit)
            {
                ticks++;
                var stigma = Dungeon.I.Stigmas;
                // Snapshot the ammunition before any hit/kill callbacks or consumption.
                var profile = StigmaWeaponEffects.Resolve(stigma.Loadout, Ammo, 4);
                skillCooldownMultiplier = profile.CooldownMultiplier;
                int revision = stigma.Combat.EffectRevision;
                if (profile.ForcesReload)
                {
                    Ammo = 0;
                    BeginReload(true, profile.ResetDodgeOnReload, revision);
                }
                Vector3 origin = CombatBody.For(this).Muzzle;
                Vector3 direction = (skillWorldAim-origin).normalized;
                if (direction.sqrMagnitude < .0001f) direction = ProjectileSpace.Direction(skillDirection);
                var ray = new Ray(origin, direction);
                float range = ProjectileSpace.WallDistance(ray, profile.Range, .05f);
                // 관통 사격은 몸통 영역을 검사하되 벽 뒤의 대상에는 피해를 주지 않습니다.
                foreach (var e in Dungeon.I.Enemies.ToArray())
                    if (e && !e.Dead)
                    {
                        if (e.gameObject.activeInHierarchy && CombatBody.For(e).Cast(ray, range, .15f, out float distance) && distance < range)
                        {
                            SkillEffects.WorldImpact(ray.GetPoint(distance), Ink.Gold);
                            Hit(e, 42 * profile.DamageMultiplier, 0, actionId, true);
                        }
                    }
                SkillEffects.WorldShot(origin, ray.GetPoint(range));
                Dungeon.I.Sound(true);
            }
            if (elapsed >= HunterMotion.ShotDuration) FinishSkill();
        }

        private void TickBarrage()
        {
            while (ticks < 5 && elapsed >= (ticks + 1) * HunterMotion.BarrageInterval)
            {
                ticks++;
                Area(5, 11);
                SkillEffects.Impact(transform.position, 5, Ink.Gold);
                Dungeon.I.Sound(true);
            }
            if (elapsed >= HunterMotion.BarrageDuration) FinishSkill();
        }

        private void FinishSkill()
        {
            if (skill != 0) cds[skillWeapon, skillSlot] = 8 * skillCooldownMultiplier * Dungeon.I.Seals.SkillCooldownScale;
            skill = 0;
            skillCooldownMultiplier = 1;
        }

        #endregion

        #region Combo

        private void ClearExpiredCombos()
        {
            if (comboTime <= 0) Combo = 0;
            if (hitTime <= 0) HitCombo = 0;
        }

        #endregion

        #region Raven integration

        private void HandleRavenInput(Dungeon g)
        {
            if (Input.GetKeyDown(KeyCode.LeftShift)) g.Crow.Command();
            if ((!g.InPractice || Vector2.Distance(g.Pos, g.PracticeExit) >= 2f) && Input.GetKeyDown(KeyCode.F)) g.Crow.TryLink();
        }

        private void ResolveRavenFollowups(Dungeon g, Enemy e, int stage, long attack, bool isSkill, bool chain)
        {
            if (isSkill || stage == 4) g.Crow.OfferLink(e, attack);
            if (chain && lastComboAttack != attack)
            {
                lastComboAttack = attack;
                g.Crow.ComboFollowup(e);
            }
        }

        #endregion

        #region Animation / Presentation requests

        private void Animate(Vector2 move)
        {
            MotionRow = Weapon == 0 ? 0 : 2;
            MotionFrame = 0;
            Phase = MotionPhase.Idle;
            float lift = 0, lean = 0;
            if (skill != 0)
            {
                MotionRow = skill - 1;
                MotionFrame = HunterMotion.Frame(skill, elapsed);
                Phase = HunterMotion.Phase(skill, elapsed);
                lift = HunterMotion.Lift(skill, elapsed);
            }
            else if (basicTime < basicDuration)
            {
                MotionRow = basicWeapon == 0 ? 0 : 2;
                float t = basicTime / basicDuration;
                MotionFrame = t < .07f ? 0 : t < .26f ? 1 : t < .44f ? 2 : t < .61f ? 3 : t < .79f ? 4 : 5;
                Phase = MotionFrame == 0 ? MotionPhase.Idle : MotionFrame == 1 ? MotionPhase.Anticipation : MotionFrame == 2 ? MotionPhase.Action : MotionFrame < 5 ? MotionPhase.Hit : MotionPhase.Recovery;
            }
            else if (dashTime > 0)
            {
                MotionRow = 0;
                MotionFrame = 2;
                lean = -10;
            }
            if (Phase == MotionPhase.Hit && skill == 3) lean = 4;
            bool travelPose = skill == 0 && basicTime >= basicDuration && dashTime <= 0;
            if (travelPose)
            {
                MotionRow = Locomotion.Row;
                MotionFrame = Locomotion.Frame;
                HunterLocomotionAtlas.Pose(art, MotionRow, MotionFrame);
                art.flipX = Locomotion.Mirror;
            }
            else
            {
                HunterAtlas.Pose(art, MotionRow, MotionFrame);
                art.flipX = MotionDirection.x < -.05f;
            }
            art.transform.localRotation = Quaternion.Euler(0, 0, lean * (art.flipX ? -1 : 1));
            art.transform.localPosition = new Vector2(0, -.35f + lift);
            art.color = new Color(1, 1, 1, invulnerable > 0 && Dungeon.I && !Dungeon.I.IsTown ? .7f + .3f * Mathf.Abs(Mathf.Sin(Time.time * 18)) : 1);
        }

        #endregion

        #region Reset / Safe Entry

        private void Awake()
        {
            if (!art) art = CombatArt.Actor(transform, "Hunter", 1.9f);
            Animate(Vector2.zero);
        }

        public void ResetAfterPractice()
        {
            int selected = Weapon;
            var gun = Gun;
            bool protection = TrainingDamageProtection;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var debugMode = DebugInvincibility;
#endif
            ResetForRun();
            TrainingDamageProtection = protection;
            Hp = MaxHealth;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DebugInvincibility = debugMode;
#endif
            Weapon = selected;
            Gun = gun;
        }

        public void ResetForRun()
        {
            TrainingDamageProtection = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DebugInvincibility = DebugInvincibilityMode.Off;
#endif
            Hp = MaxHp;
            BonusHp.Clear(); hitStun = 0;
            Gun = Firearm.Revolver;
            Weapon = Combo = HitCombo = DamageEvents = 0;
            Ammo = 6;
            DashCd = TagCd = Reload = attackCd = comboTime = invulnerable = elapsed = buffer = hitTime = 0;
            reloadUsesAttackSpeed = reloadResetsDodge = false;
            System.Array.Clear(cds, 0, cds.Length);
            LastMove = Facing = Vector2.right;
            hasWorldAim = false;
            actionId = basicId = 0;
            lastComboAttack = -1;
            dashHits.Clear();
            SafeEntry();
        }

        public void SafeEntry()
        {
            ClearKnockback();
            bullCarrier = null; chargeStun = 0;
            hitStun = 0;
            invulnerable = 1;
            dashTime = 0;
            skill = 0;
            attackCd = buffer = 0;
            basicPending = false;
            basicTime = 10;
            tracker.Clear();
            Locomotion.Reset(LastMove);
            Animate(Vector2.zero);
        }

        #endregion

        #region Utility / Query / Shared timing

        public float Cooldown(int weapon, int slot) => cds[weapon, slot];

        internal void ReduceSkillCooldowns(float seconds)
        {
            for (int w = 0; w < 2; w++)
                for (int s = 0; s < 2; s++) cds[w, s] = Mathf.Max(0, cds[w, s] - seconds);
        }

        // Shared deterministic stepping also lets the executable checks verify real collision timing.
        internal void AdvanceCombat(float dt, Vector2 move)
        {
            if (!Dungeon.I.Running) return;
            TickTimers(dt);
            AdvanceActions(dt, move);
        }

        private void TickTimers(float dt)
        {
            // 기절/끌려가는 동안 재사용 대기는 정지하고 제어 효과의 시간만 감소합니다.
            if (Stunned)
            {
                hitStun = Mathf.Max(0, hitStun - dt);
                chargeStun = Mathf.Max(0, chargeStun - dt);
                invulnerable = Mathf.Max(0, invulnerable - dt);
                return;
            }
            hitStun = Mathf.Max(0, hitStun - dt);
            DashCd = Mathf.Max(0, DashCd - dt);
            TagCd = Mathf.Max(0, TagCd - dt);
            for (int w = 0; w < 2; w++)
                for (int s = 0; s < 2; s++)
                    cds[w, s] = Mathf.Max(0, cds[w, s] - dt);
            invulnerable -= dt;
            attackCd -= dt;
            comboTime -= dt;
            buffer -= dt;
            hitTime -= dt;
            ClearExpiredCombos();
            TickReload(dt);
        }

        private void Area(float radius, float damage)
        {
            foreach (var e in Dungeon.I.Enemies)
                if (e && !e.Dead && Vector2.Distance(transform.position, e.transform.position) < radius)
                    Hit(e, damage, 0, actionId, true);
        }

        #endregion
    }
}
