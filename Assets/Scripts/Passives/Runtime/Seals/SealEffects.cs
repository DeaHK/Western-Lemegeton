using System;
using System.Collections.Generic;
using UnityEngine;
using WesternLemegeton.Passives;
using WesternLemegeton.Stigmas;

namespace WesternLemegeton
{
    // 보유한 인장의 효과를 실행합니다. 보유 목록과 중첩 수는 PassiveManager가, 수치는 각 인장 에셋이 가집니다.
    // 전투 코드는 "맞혔다 / 처치했다 / 회피했다" 같은 사건만 이곳에 알려 줍니다.
    [DisallowMultipleComponent]
    public sealed class SealEffects : MonoBehaviour
    {
        sealed class Bleeding { public Enemy Enemy; public int Ticks; public float NextTick, Damage; }
        sealed class HealDrop { public SpriteRenderer Shape; public Vector2 Point; public float Amount; }

        const string ModifierPrefix = "seal/";
        Dungeon game;
        PassiveManager passives;
        readonly List<PassiveInstance> owned = new List<PassiveInstance>();
        readonly Dictionary<string, PassiveInstance> byKey = new Dictionary<string, PassiveInstance>();

        // 계산한 능력치 합계와 이미 적용한 값. 바뀐 항목만 다시 등록합니다.
        readonly Dictionary<(string stat, PassiveValueType type), float> totals = new Dictionary<(string, PassiveValueType), float>();
        readonly Dictionary<(string stat, PassiveValueType type), float> applied = new Dictionary<(string, PassiveValueType), float>();
        readonly List<(string stat, PassiveValueType type)> staleKeys = new List<(string, PassiveValueType)>();
        readonly Dictionary<string, float> reductions = new Dictionary<string, float>();

        readonly Dictionary<string, float> buffs = new Dictionary<string, float>();
        readonly List<string> buffKeys = new List<string>();
        readonly List<Bleeding> bleeding = new List<Bleeding>();
        readonly List<HealDrop> drops = new List<HealDrop>();
        readonly HashSet<int> ravenStageHits = new HashSet<int>(), ravenTagged = new HashSet<int>(), focusUsed = new HashSet<int>();
        readonly HashSet<int> dodgeHits = new HashSet<int>();
        readonly HashSet<int> restedRooms = new HashSet<int>();

        readonly Queue<(PassiveAcquireResult result, bool rerollable)> acquired = new Queue<(PassiveAcquireResult, bool)>();

        float growth, ignoreDamage, afterimageCooldown, cycleCooldown;
        int basicSwings, extraDodgesUsed, shieldHits, rerolls;
        long guaranteedCritAttack = -1, lifestealAttack = -1;
        bool ravenApartGranted, replacing;

        public int ShieldHits => shieldHits;
        public bool IgnoresDamage => ignoreDamage > 0;
        public bool Pierces => Has(SealKeys.Pierce);
        public float DamageTakenScale => Scale(SealStats.DamageTaken);
        public float DodgeCooldownScale => Scale(SealStats.DodgeCooldown);
        public float SkillCooldownScale => Scale(SealStats.SkillCooldown);
        public float RavenCooldownScale => Scale(SealStats.RavenCooldown);
        public float DodgeDistanceScale => Mathf.Max(.1f, game.PassiveStats.Evaluate(SealStats.DodgeDistance, 1));

        #region 연결과 초기화

        internal void Initialize(Dungeon dungeon)
        {
            game = dungeon;
            passives = dungeon.Passives;
            passives.PassiveAcquired += OnAcquired;
            passives.PassiveAdded += OnInventoryChanged;
            passives.PassiveRemoved += OnInventoryChanged;
            passives.PassiveChanged += OnInventoryChanged;
            passives.PassivesReset += ResetRun;
        }

        void OnDestroy()
        {
            if (!passives) return;
            passives.PassiveAcquired -= OnAcquired;
            passives.PassiveAdded -= OnInventoryChanged;
            passives.PassiveRemoved -= OnInventoryChanged;
            passives.PassiveChanged -= OnInventoryChanged;
            passives.PassivesReset -= ResetRun;
        }

        void OnInventoryChanged(PassiveInstance changed) => Refresh();

        void ResetRun()
        {
            growth = ignoreDamage = afterimageCooldown = cycleCooldown = 0;
            basicSwings = extraDodgesUsed = shieldHits = rerolls = 0;
            guaranteedCritAttack = lifestealAttack = -1;
            ravenApartGranted = replacing = false;
            acquired.Clear();
            buffs.Clear();
            ravenStageHits.Clear();
            restedRooms.Clear();
            ClearRoom();
            Refresh();
        }

        void ClearRoom()
        {
            bleeding.Clear();
            ravenTagged.Clear();
            focusUsed.Clear();
            dodgeHits.Clear();
            foreach (var drop in drops) if (drop.Shape) Destroy(drop.Shape.gameObject);
            drops.Clear();
        }

        #endregion

        #region 보유 인장 조회

        bool Has(string key) => byKey.ContainsKey(key);
        int Stack(string key) => byKey.TryGetValue(key, out var item) ? item.Stack : 0;

        // '강화'는 가장 왼쪽(먼저 얻은) 인장의 수치만 키웁니다.
        float Amplification(PassiveInstance item)
        {
            if (owned.Count == 0 || owned[0] != item || !byKey.TryGetValue(SealKeys.Amplify, out var amplify) || amplify == item) return 1;
            foreach (var p in amplify.Data.SealParameters) if (p.Key == "percent") return 1 + p.Value / 100f;
            return 1;
        }

        float P(string key, string parameter)
        {
            if (!byKey.TryGetValue(key, out var item)) return 0;
            foreach (var p in item.Data.SealParameters)
                if (p.Key == parameter)
                    return p.Value * (p.Stacks ? item.Stack : 1) * (p.Amplified ? Amplification(item) : 1);
            Debug.LogError($"인장 '{item.Data.name}'에 '{parameter}' 수치가 없습니다.", item.Data);
            return 0;
        }

        // 중첩한 확률은 그대로 더합니다. 100%를 넘겨도 한 번만 발동합니다.
        bool Chance(string key) => Has(key) && UnityEngine.Random.value * 100 < P(key, "chance");

        #endregion

        #region 능력치 계산

        void Add(string stat, PassiveValueType type, float value)
        {
            if (value == 0) return;
            totals.TryGetValue((stat, type), out float old);
            totals[(stat, type)] = old + value;
        }

        void Reduce(string stat, float percent, int times = 1)
        {
            reductions.TryGetValue(stat, out float old);
            reductions[stat] = old + percent * times;
        }

        // 감소율은 기획대로 모두 더합니다. (5% 2개 = 10%) 100%를 넘어도 음수가 되지 않게 0에서 멈춥니다.
        float Scale(string stat) => reductions.TryGetValue(stat, out float percent) ? Mathf.Max(0, 1 - percent / 100f) : 1;

        void Apply()
        {
            foreach (var pair in totals)
            {
                if (applied.TryGetValue(pair.Key, out float old) && Mathf.Approximately(old, pair.Value)) continue;
                game.PassiveStats.SetModifier(ModifierPrefix + pair.Key.stat + "/" + pair.Key.type, pair.Key.stat, pair.Value, pair.Key.type);
                applied[pair.Key] = pair.Value;
            }
        }

        void RemoveStale()
        {
            staleKeys.Clear();
            foreach (var key in applied.Keys) if (!totals.ContainsKey(key)) staleKeys.Add(key);
            foreach (var key in staleKeys)
            {
                game.PassiveStats.RemoveModifier(ModifierPrefix + key.stat + "/" + key.type);
                applied.Remove(key);
            }
        }

        // 기본값보다 몇 % 높은지. 비례 인장의 기준입니다.
        float Excess(string stat) => Mathf.Max(0, (game.PassiveStats.Evaluate(stat, 100) - 100));
        static int Steps(float value, float size) => size <= 0 ? 0 : Mathf.FloorToInt(value / size + .001f);

        internal void Refresh()
        {
            if (!game || !game.Hero) return;
            passives.CopyActivePassives(owned);
            byKey.Clear();
            int sealCount = 0;
            foreach (var item in owned)
            {
                if (SealKeys.IsSeal(item.ScriptName)) byKey[item.ScriptName] = item;
                sealCount += item.Stack;
            }
            totals.Clear();
            reductions.Clear();

            // 1) 조건 없이 적용되는 능력치
            foreach (var item in owned)
            {
                float amplification = Amplification(item);
                // 단일 능력치 인장의 기본값은 PassiveManager가 적용하므로 '강화'로 늘어난 몫만 더합니다. 확률은 강화하지 않습니다.
                if (item.Category == PassiveCategory.Flat && amplification > 1 && item.StatType != WesternPassiveStatKeys.CriticalRate)
                    Add(item.StatType, item.ValueType, item.Value * (amplification - 1));
                foreach (var m in item.Data.SealModifiers)
                {
                    float value = m.Value * (m.Stat == WesternPassiveStatKeys.CriticalRate ? 1 : amplification);
                    if (m.Type == SealModifierType.Reduce) Reduce(m.Stat, value, item.Stack);
                    else Add(m.Stat, m.Type == SealModifierType.Percent ? PassiveValueType.Percent : PassiveValueType.Raw, value * item.Stack);
                }
            }
            if (Has(SealKeys.Growth)) Add(WesternPassiveStatKeys.MaxHealth, PassiveValueType.Raw, growth);
            if (Has(SealKeys.AllStats))
            {
                float each = P(SealKeys.AllStats, "percent") * sealCount;
                foreach (var stat in new[] { WesternPassiveStatKeys.PlayerAttack, WesternPassiveStatKeys.MaxHealth, WesternPassiveStatKeys.MoveSpeed,
                    StigmaStats.PlayerSpeed, SealStats.Reload, WesternPassiveStatKeys.CriticalDamage, WesternPassiveStatKeys.RavenAttack })
                    Add(stat, PassiveValueType.Percent, each);
            }
            if (Has(SealKeys.Wealth))
                Add(WesternPassiveStatKeys.PlayerAttack, PassiveValueType.Raw,
                    Steps(game.Wallet.Copper, P(SealKeys.Wealth, "copper")) * P(SealKeys.Wealth, "attack"));
            if (Has(SealKeys.RavenRhythm))
                Add(StigmaStats.PlayerSpeed, PassiveValueType.Percent,
                    Steps(ravenStageHits.Count, P(SealKeys.RavenRhythm, "enemies")) * P(SealKeys.RavenRhythm, "percent"));
            if (Has(SealKeys.RavenApart) && RavenIsApart())
                Add(WesternPassiveStatKeys.PlayerAttack, PassiveValueType.Raw, P(SealKeys.RavenApart, "attack"));

            // 2) 지속 시간이 있는 효과
            if (BuffActive(SealKeys.StageRush))
            {
                Add(StigmaStats.PlayerSpeed, PassiveValueType.Percent, P(SealKeys.StageRush, "attack_speed"));
                Add(WesternPassiveStatKeys.MoveSpeed, PassiveValueType.Percent, P(SealKeys.StageRush, "move"));
            }
            if (BuffActive(SealKeys.StageGuard)) Reduce(SealStats.DamageTaken, P(SealKeys.StageGuard, "reduce"), Stack(SealKeys.StageGuard));
            if (BuffActive(SealKeys.KillReload)) Add(SealStats.Reload, PassiveValueType.Percent, P(SealKeys.KillReload, "percent"));
            if (BuffActive(SealKeys.DodgeSpeed)) Add(WesternPassiveStatKeys.MoveSpeed, PassiveValueType.Percent, P(SealKeys.DodgeSpeed, "percent"));

            // 3) 이동 속도 → 공격 속도 → 공격력 순서로 확정해 서로를 끝없이 키우지 않게 합니다.
            RemoveStale();
            Apply();
            float health = game.Hero.Hp / game.Hero.MaxHealth * 100;
            if (Has(SealKeys.Wounded) && health <= P(SealKeys.Wounded, "health"))
                Add(WesternPassiveStatKeys.PlayerAttack, PassiveValueType.Raw, P(SealKeys.Wounded, "attack"));
            if (Has(SealKeys.LastStand) && health <= P(SealKeys.LastStand, "health"))
                Add(WesternPassiveStatKeys.PlayerAttack, PassiveValueType.Raw, P(SealKeys.LastStand, "attack"));
            if (Has(SealKeys.Survive) && health <= P(SealKeys.Survive, "health"))
            {
                Add(StigmaStats.PlayerSpeed, PassiveValueType.Percent, -P(SealKeys.Survive, "slow"));
                Reduce(SealStats.DamageTaken, P(SealKeys.Survive, "reduce"), Stack(SealKeys.Survive));
            }
            float move = Excess(WesternPassiveStatKeys.MoveSpeed);
            if (Has(SealKeys.MoveToAttack))
                Add(WesternPassiveStatKeys.PlayerAttack, PassiveValueType.Raw, Steps(move, P(SealKeys.MoveToAttack, "per")) * P(SealKeys.MoveToAttack, "attack"));
            if (Has(SealKeys.MoveToSpeed) && move + .001f >= P(SealKeys.MoveToSpeed, "threshold"))
                Add(StigmaStats.PlayerSpeed, PassiveValueType.Percent, P(SealKeys.MoveToSpeed, "percent"));
            if (Has(SealKeys.Roll) && game.Hero.DashCd > 0)
                Add(StigmaStats.PlayerSpeed, PassiveValueType.Percent, Steps(move, P(SealKeys.Roll, "per")) * P(SealKeys.Roll, "percent"));
            Apply();
            float speed = Excess(StigmaStats.PlayerSpeed);
            if (Has(SealKeys.SpeedToAttack))
                Add(WesternPassiveStatKeys.PlayerAttack, PassiveValueType.Raw, Steps(speed, P(SealKeys.SpeedToAttack, "per")) * P(SealKeys.SpeedToAttack, "attack"));
            if (Has(SealKeys.SpeedToCrit))
                Add(WesternPassiveStatKeys.CriticalRate, PassiveValueType.Raw, Steps(speed, P(SealKeys.SpeedToCrit, "per")) * P(SealKeys.SpeedToCrit, "percent") / 100f);
            if (Has(SealKeys.SpeedToDodge) && speed + .001f >= P(SealKeys.SpeedToDodge, "threshold"))
                Reduce(SealStats.DodgeCooldown, P(SealKeys.SpeedToDodge, "reduce"), Stack(SealKeys.SpeedToDodge));
            Apply();
            RemoveStale();
            game.Hero.Hp = Mathf.Min(game.Hero.Hp, game.Hero.MaxHealth);
        }

        #endregion

        #region 발동과 지속 시간

        bool BuffActive(string key) => Has(key) && buffs.TryGetValue(key, out float remaining) && remaining > 0;

        void StartBuff(string key, bool again)
        {
            float seconds = P(key, "seconds");
            buffs.TryGetValue(key, out float remaining);
            buffs[key] = again ? remaining + seconds : Mathf.Max(remaining, seconds);
        }

        // 발동형 인장은 모두 여기를 거칩니다. 바로 옆 칸의 '사이클'이 확률로 한 번 더 발동시킵니다.
        void Trigger(string key, Action<bool> effect)
        {
            effect(false);
            if (cycleCooldown > 0 || !byKey.TryGetValue(SealKeys.Cycle, out var cycle) || !byKey.TryGetValue(key, out var item)) return;
            if (Mathf.Abs(owned.IndexOf(cycle) - owned.IndexOf(item)) != 1 || UnityEngine.Random.value * 100 >= P(SealKeys.Cycle, "chance")) return;
            cycleCooldown = P(SealKeys.Cycle, "cooldown");
            effect(true);
        }

        void Heal(float amount)
        {
            if (amount <= 0 || game.Hero.Hp <= 0) return;
            game.Hero.Hp = Mathf.Min(game.Hero.MaxHealth, game.Hero.Hp + amount);
        }

        // 공격력·치명타의 영향을 받지 않는 고정 피해입니다. 보스의 무적 규칙은 각 보스의 피격 함수가 그대로 적용합니다.
        void FixedDamage(Enemy enemy, float damage)
        {
            if (!Alive(enemy) || damage <= 0) return;
            enemy.TakeStigmaDamage(damage, StigmaOwner.Player, Slowed(enemy));
            Execute(enemy, StigmaOwner.Player);
        }

        static bool Alive(Enemy enemy) => enemy && !enemy.Dead && enemy.gameObject.activeInHierarchy;
        bool Slowed(Enemy enemy) => enemy.Stigma.Slow(game.Stigmas.Database.Rules.MaximumSlowFraction) > 0;
        bool RavenIsApart() => game.Crow.Active > 0 && Vector2.Distance(game.Crow.transform.position, game.Pos) >= P(SealKeys.RavenApart, "distance");

        void Update()
        {
            if (!game || !game.Hero) return;
            ResolveAcquired();
            if (!game.Running) return;
            Advance(Time.deltaTime);
        }

        internal void Advance(float dt)
        {
            ignoreDamage = Mathf.Max(0, ignoreDamage - dt);
            afterimageCooldown = Mathf.Max(0, afterimageCooldown - dt);
            cycleCooldown = Mathf.Max(0, cycleCooldown - dt);
            buffKeys.Clear();
            buffKeys.AddRange(buffs.Keys);
            foreach (var key in buffKeys)
            {
                buffs[key] -= dt;
                if (buffs[key] <= 0) buffs.Remove(key);
            }
            if (game.Hero.DashCd <= 0) extraDodgesUsed = 0;
            if (game.Crow.Active <= 0) ravenApartGranted = false;
            else if (Has(SealKeys.RavenApart) && !ravenApartGranted && RavenIsApart())
            {
                ravenApartGranted = true;   // 한 번 소환할 때 한 번만 연장합니다.
                game.Crow.Active += P(SealKeys.RavenApart, "seconds");
            }
            TickBleeding(dt);
            TickDrops();
            Refresh();
        }

        void TickBleeding(float dt)
        {
            for (int i = bleeding.Count - 1; i >= 0; i--)
            {
                var bleed = bleeding[i];
                if (!Alive(bleed.Enemy)) { bleeding.RemoveAt(i); continue; }
                bleed.NextTick -= dt;
                // 1초마다 한 번씩, 3초면 정확히 3번 피해를 줍니다.
                while (bleed.NextTick <= 0 && bleed.Ticks > 0 && Alive(bleed.Enemy))
                {
                    bleed.NextTick += 1;
                    bleed.Ticks--;
                    FixedDamage(bleed.Enemy, bleed.Damage);
                }
                if (bleed.Ticks <= 0) bleeding.Remove(bleed);
            }
        }

        void TickDrops()
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                if (Vector2.Distance(drops[i].Point, game.Pos) > 1.1f || game.Hero.Hp >= game.Hero.MaxHealth) continue;
                Heal(drops[i].Amount);
                Ink.Burst(drops[i].Point, Ink.Gold, 6);
                if (drops[i].Shape) Destroy(drops[i].Shape.gameObject);
                drops.RemoveAt(i);
            }
        }

        #endregion

        #region 방과 스테이지

        internal void EnterRoom(bool stageEntered, bool sigilRoom, int roomKey)
        {
            ClearRoom();
            shieldHits = Mathf.RoundToInt(P(SealKeys.Shield, "hits"));
            if (stageEntered)
            {
                ravenStageHits.Clear();
                restedRooms.Clear();
                if (Has(SealKeys.StageRush)) Trigger(SealKeys.StageRush, again => StartBuff(SealKeys.StageRush, again));
                if (Has(SealKeys.StageGuard)) Trigger(SealKeys.StageGuard, again => StartBuff(SealKeys.StageGuard, again));
            }
            // 같은 성흔 방을 드나들며 계속 회복하지 않도록 방마다 한 번만 적용합니다.
            if (sigilRoom && restedRooms.Add(roomKey) && Has(SealKeys.Rest)) Trigger(SealKeys.Rest, _ => Heal(P(SealKeys.Rest, "heal")));
            Refresh();
        }

        internal void RoomCleared()
        {
            if (Has(SealKeys.Growth)) growth += P(SealKeys.Growth, "room_health");
            Refresh();
        }

        #endregion

        #region 플레이어 공격

        internal void BasicSwing(long attackId)
        {
            if (!Has(SealKeys.EighthCrit)) { basicSwings = 0; return; }
            if (++basicSwings < Mathf.RoundToInt(P(SealKeys.EighthCrit, "attacks"))) return;
            basicSwings = 0;
            guaranteedCritAttack = attackId;
        }

        internal bool GuaranteesCritical(long attackId, bool isSkill) =>
            !isSkill && attackId == guaranteedCritAttack && Has(SealKeys.EighthCrit);

        // 공격력에 더해지는 대상별 추가치입니다.
        internal float TargetAttack(Enemy enemy) => Has(SealKeys.Weakness) &&
            (Slowed(enemy) || enemy.Stigma.Vulnerable || bleeding.Exists(b => b.Enemy == enemy)) ? P(SealKeys.Weakness, "attack") : 0;

        // 모든 계산이 끝난 피해에 적용하는 대상별 보정입니다.
        internal float TargetDamage(Enemy enemy, float damage)
        {
            if (Has(SealKeys.Giant) && enemy.MaxHp > 0)
                damage *= 1 + Steps(enemy.Hp / enemy.MaxHp * 100, P(SealKeys.Giant, "per")) * P(SealKeys.Giant, "percent") / 100f;
            int id = enemy.GetInstanceID();
            if (Has(SealKeys.RavenFocus) && ravenTagged.Contains(id) && focusUsed.Add(id))
                Trigger(SealKeys.RavenFocus, _ => damage += P(SealKeys.RavenFocus, "damage"));
            return damage;
        }

        internal void PlayerHit(Enemy enemy, float healthLost, int stage, long attackId, bool isSkill)
        {
            if (!isSkill && stage == 4 && healthLost > 0 && lifestealAttack != attackId && Has(SealKeys.Lifesteal))
            {
                lifestealAttack = attackId;
                Trigger(SealKeys.Lifesteal, _ => Heal(healthLost * P(SealKeys.Lifesteal, "percent") / 100f));
            }
            if (!isSkill && Alive(enemy) && !enemy.AuxiliaryTarget && Chance(SealKeys.Bleed))
                Trigger(SealKeys.Bleed, again => StartBleeding(enemy, again));
            Execute(enemy, StigmaOwner.Player);
        }

        void StartBleeding(Enemy enemy, bool again)
        {
            int seconds = Mathf.RoundToInt(P(SealKeys.Bleed, "seconds"));
            float damage = P(SealKeys.Bleed, "damage");
            var bleed = bleeding.Find(b => b.Enemy == enemy);
            if (bleed == null) bleeding.Add(bleed = new Bleeding { Enemy = enemy, NextTick = 1 });
            bleed.Ticks = again ? bleed.Ticks + seconds : Mathf.Max(bleed.Ticks, seconds);
            bleed.Damage = Mathf.Max(bleed.Damage, damage);
        }

        void Execute(Enemy enemy, StigmaOwner owner)
        {
            // Kind 3은 보스입니다. 보스는 처형하지 않습니다.
            if (!Has(SealKeys.Execute) || enemy.Kind == 3 || !Alive(enemy) || enemy.AuxiliaryTarget || enemy.MaxHp <= 0 ||
                enemy.Hp / enemy.MaxHp * 100 >= P(SealKeys.Execute, "health")) return;
            Ink.Burst(enemy.transform.position, Ink.Red, 10);
            enemy.TakeStigmaDamage(enemy.Hp + 1, owner, Slowed(enemy));
        }

        #endregion

        #region 까마귀 공격과 처치

        internal void RavenHit(Enemy enemy)
        {
            if (!enemy) return;
            if (!enemy.AuxiliaryTarget)
            {
                ravenStageHits.Add(enemy.GetInstanceID());
                ravenTagged.Add(enemy.GetInstanceID());
            }
            Execute(enemy, StigmaOwner.Raven);
        }

        internal void Killed(Enemy enemy)
        {
            Vector2 point = enemy.transform.position;
            if (Has(SealKeys.RavenTime) && game.Crow.Active > 0)
                Trigger(SealKeys.RavenTime, _ =>
                    // 이미 최대치보다 길게 소환한 까마귀의 시간을 줄이지는 않습니다.
                    game.Crow.Active = Mathf.Max(game.Crow.Active, Mathf.Min(P(SealKeys.RavenTime, "maximum"), game.Crow.Active + P(SealKeys.RavenTime, "seconds"))));
            if (Has(SealKeys.KillReload)) Trigger(SealKeys.KillReload, again => StartBuff(SealKeys.KillReload, again));
            if (Has(SealKeys.KillCooldown))
                Trigger(SealKeys.KillCooldown, _ =>
                {
                    float seconds = P(SealKeys.KillCooldown, "seconds");
                    game.Hero.ReduceSkillCooldowns(seconds);
                    game.Crow.LinkCooldown = Mathf.Max(0, game.Crow.LinkCooldown - seconds);
                });
            if (Chance(SealKeys.KillAmmo)) Trigger(SealKeys.KillAmmo, _ => game.Hero.Ammo = Mathf.Min(6, game.Hero.Ammo + Mathf.RoundToInt(P(SealKeys.KillAmmo, "ammo"))));
            if (Chance(SealKeys.KillHeal)) Trigger(SealKeys.KillHeal, _ => DropHeal(point, P(SealKeys.KillHeal, "heal")));
        }

        void DropHeal(Vector2 point, float amount) => drops.Add(new HealDrop
        {
            Point = point, Amount = amount,
            Shape = Ink.Shape("Seal heal drop", null, point, Vector2.one * .55f, new Color(.45f, .9f, .45f), -60, true)
        });

        internal int Copper(int amount)
        {
            float value = game.PassiveStats.Evaluate(SealStats.CopperGain, amount);
            float bonus = 0;
            for (int i = Stack(SealKeys.Reward); i > 0; i--)
                bonus += UnityEngine.Random.Range(P(SealKeys.Reward, "minimum"), P(SealKeys.Reward, "maximum")) / 100f;
            return Mathf.RoundToInt(value * (1 + bonus));
        }

        #endregion

        #region 피격과 회피

        // 피해가 확정되기 전에 부릅니다. true면 그 피해와 경직을 모두 막습니다.
        internal bool TryBlock(out float invulnerableSeconds)
        {
            invulnerableSeconds = 0;
            if (shieldHits > 0)
            {
                shieldHits--;
                invulnerableSeconds = 1;
                Ink.Ring(game.Pos, 1.1f, Ink.Cyan);
                return true;
            }
            if (!Has(SealKeys.Afterimage) || afterimageCooldown > 0 || UnityEngine.Random.value * 100 >= P(SealKeys.Afterimage, "chance")) return false;
            afterimageCooldown = P(SealKeys.Afterimage, "cooldown");
            invulnerableSeconds = ignoreDamage = P(SealKeys.Afterimage, "seconds");
            Ink.Ring(game.Pos, 1.3f, Ink.Gold);
            return true;
        }

        internal void Hurt()
        {
            if (Has(SealKeys.Thorns))
                Trigger(SealKeys.Thorns, _ =>
                {
                    float radius = P(SealKeys.Thorns, "radius"), damage = P(SealKeys.Thorns, "damage");
                    foreach (var enemy in game.Enemies.ToArray())
                        if (Alive(enemy) && Vector2.Distance(enemy.transform.position, game.Pos) <= radius) FixedDamage(enemy, damage);
                    Ink.Ring(game.Pos, radius, Ink.Red, .25f);
                });
            if (Chance(SealKeys.HurtHeal)) Trigger(SealKeys.HurtHeal, _ => Heal(P(SealKeys.HurtHeal, "heal")));
            Refresh();
        }

        // 회피 재사용 대기 중에 쓸 수 있는 추가 회피입니다. 대기가 끝나면 다시 채워집니다.
        internal bool TryUseExtraDodge()
        {
            if (extraDodgesUsed >= Mathf.RoundToInt(P(SealKeys.Roll, "dodges"))) return false;
            extraDodgesUsed++;
            return true;
        }

        internal void Dodged()
        {
            dodgeHits.Clear();
            if (Has(SealKeys.DodgeSpeed)) Trigger(SealKeys.DodgeSpeed, again => StartBuff(SealKeys.DodgeSpeed, again));
            Refresh();
        }

        internal void DodgeThrough(Vector2 point)
        {
            if (!Has(SealKeys.DodgeDamage)) return;
            float radius = P(SealKeys.DodgeDamage, "radius"), damage = P(SealKeys.DodgeDamage, "damage");
            foreach (var enemy in game.Enemies.ToArray())
                if (Alive(enemy) && Vector2.Distance(enemy.transform.position, point) <= radius && dodgeHits.Add(enemy.GetInstanceID()))
                    FixedDamage(enemy, damage);
        }

        #endregion

        #region 획득할 때 발동하는 인장

        // 획득 알림을 모두 보낸 뒤 다음 프레임에 처리합니다. 처리 도중 인장이 바뀌어도 알림 순서가 뒤집히지 않습니다.
        void OnAcquired(PassiveAcquireResult result)
        {
            if (result.Success) acquired.Enqueue((result, !replacing));
        }

        internal void ResolveAcquired()
        {
            // 처리하면서 새로 얻은 인장도 같은 줄에 서므로 줄이 빌 때까지 반복합니다.
            while (acquired.Count > 0)
            {
                var (result, rerollable) = acquired.Dequeue();
                var data = result.Instance.Data;
                if (!passives.HasPassive(data.PassiveID)) continue;
                if (data.ScriptName == SealKeys.Reroll) { rerolls++; continue; }
                if (data.ScriptName == SealKeys.Print) { UsePrint(data, result.Source); continue; }
                if (rerollable && rerolls > 0 && IsSealDefinition(data) && UseReroll(data, result.Source)) continue;
                if (data.ScriptName == SealKeys.StageGuard)
                    Trigger(SealKeys.StageGuard, _ => Heal(game.Hero.MaxHealth * P(SealKeys.StageGuard, "heal_percent") / 100f));
            }
        }

        // 같은 등급의 다른 인장으로 한 번 바꾸고 리롤 1개를 소모합니다.
        bool UseReroll(PassiveSO data, PassiveAcquisitionSource source)
        {
            if (!byKey.TryGetValue(SealKeys.Reroll, out var reroll)) { rerolls = 0; return false; }
            var pick = Pick(other => other != data && other.Rarity == data.Rarity);
            if (!pick) return false;
            rerolls--;
            passives.RemovePassiveStack(data.PassiveID);
            passives.RemovePassiveStack(reroll.PassiveID);
            replacing = true;   // 바뀐 인장이 다음 리롤까지 연달아 쓰지 않게 합니다.
            try { passives.AcquirePassive(pick, source); }
            finally { replacing = false; }
            game.Tell($"리롤 · {ShortName(data)} → {ShortName(pick)}");
            return true;
        }

        void UsePrint(PassiveSO data, PassiveAcquisitionSource source)
        {
            passives.RemovePassiveStack(data.PassiveID);
            var pick = Pick(other => !passives.HasPassive(other.PassiveID) &&
                (other.Rarity == PassiveRarity.Common || other.Rarity == PassiveRarity.Rare));
            if (pick) passives.AcquirePassive(pick, source);
            game.Tell(pick ? $"프린트 · {ShortName(pick)} 획득" : "프린트 · 새로 얻을 수 있는 인장이 없습니다");
        }

        bool IsSealDefinition(PassiveSO data)
        {
            foreach (var seal in game.PassiveOffers.Seals) if (seal == data) return true;
            return false;
        }

        PassiveSO Pick(Predicate<PassiveSO> allowed)
        {
            PassiveSO pick = null;
            int count = 0;
            foreach (var seal in game.PassiveOffers.Seals)
                if (seal && seal.ScriptName != SealKeys.Print && seal.ScriptName != SealKeys.Reroll &&
                    passives.CanAcquire(seal) && allowed(seal) && UnityEngine.Random.Range(0, ++count) == 0) pick = seal;
            return pick;
        }

        internal static string ShortName(PassiveSO seal) => seal.NameStringKey.Replace("인장 · ", "");

        #endregion
    }
}
