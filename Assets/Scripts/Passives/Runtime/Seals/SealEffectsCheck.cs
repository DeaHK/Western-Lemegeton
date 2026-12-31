#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WesternLemegeton.Passives;
using WesternLemegeton.Stigmas;

namespace WesternLemegeton
{
    // Main 씬의 Play Mode에서 인장 효과를 실제 전투 함수로 확인합니다. 명령줄 검사도 같은 경로를 사용합니다.
    public sealed class SealEffectsCheck : MonoBehaviour
    {
        static bool Batch => Array.IndexOf(Environment.GetCommandLineArgs(), "-checkSeals") >= 0;

        [MenuItem("Western Lemegeton/Tests/Run Seal Effects (Play Mode)")]
        public static void Run()
        {
            if (!Application.isPlaying || !Dungeon.I)
                throw new InvalidOperationException("Main 씬에서 Play를 누른 뒤 실행하세요.");
            Dungeon.I.gameObject.AddComponent<SealEffectsCheck>();
        }
        public static void RunBatch()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            EditorApplication.EnterPlaymode();
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AttachBatch() { if (Batch && Dungeon.I) Run(); }

        Dungeon game;
        Player hero;
        SealEffects seals;
        StatModifierContainer stats;
        readonly List<Enemy> dummies = new List<Enemy>();
        readonly HashSet<string> tested = new HashSet<string>();
        int assertions, failures, errors;
        long attack = 100000;
        float started;
        bool done;

        void OnEnable() { started = Time.realtimeSinceStartup; Application.logMessageReceived += OnLog; }
        void OnDisable() => Application.logMessageReceived -= OnLog;
        void OnLog(string message, string trace, LogType type)
        {
            if (trace.Contains("UnityEditor.Search.SearchInit")) return;
            if (!message.StartsWith("SEAL_") && (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)) errors++;
        }
        void Update()
        {
            if (!done && Time.realtimeSinceStartup - started > 60) { Debug.LogError("SEAL_TIMEOUT"); Finish(1); }
        }
        void Finish(int code)
        {
            done = true;
            if (Batch) EditorApplication.Exit(code);
        }
        void Check(bool ok, string message)
        {
            assertions++;
            if (ok) Debug.Log("SEAL_OK: " + message);
            else { failures++; Debug.LogError("SEAL_FAIL: " + message); }
        }
        void Near(float actual, float expected, string message) =>
            Check(Mathf.Abs(actual - expected) <= Mathf.Max(.02f, Mathf.Abs(expected) * .001f), $"{message} (기대 {expected}, 실제 {actual})");

        #region 준비 도구

        PassiveSO Seal(string asset)
        {
            foreach (var seal in game.PassiveOffers.Seals) if (seal.name == asset) return seal;
            throw new InvalidOperationException("인장 에셋 없음: " + asset);
        }
        void Give(string asset, int count = 1)
        {
            tested.Add(asset);
            for (int i = 0; i < count; i++)
                if (!game.Passives.AcquirePassive(Seal(asset), PassiveAcquisitionSource.Debug).Success)
                    throw new InvalidOperationException("획득 실패: " + asset);
            seals.ResolveAcquired();
            seals.Refresh();
        }
        // 이전 검사의 상태를 모두 지우고 지정한 인장만 가진 상태로 만듭니다.
        void Only(string asset, int count = 1)
        {
            game.Passives.ResetRun();
            game.Wallet.Reset();
            hero.ResetAfterPractice();
            hero.transform.position = game.RoomCenter;
            game.Crow.ResetForRun();
            game.Crow.ResetAt(game.Pos);
            foreach (var e in dummies) if (e) { game.Enemies.Remove(e); e.gameObject.SetActive(false); Destroy(e.gameObject); }
            dummies.Clear();
            foreach (var bullet in FindObjectsByType<Bullet>(FindObjectsSortMode.None)) DestroyImmediate(bullet.gameObject);
            if (asset != null) Give(asset, count);
        }
        Enemy Dummy(Vector2 offset, float hp = 1000)
        {
            var e = Instantiate(game.Scene.EnemyPrefabs[0], (Vector3)(game.RoomCenter + offset), Quaternion.identity);
            e.Init(0, 0);
            e.enabled = false;
            e.MaxHp = hp; e.Hp = hp;
            dummies.Add(e);
            game.Enemies.Add(e);
            return e;
        }
        float Hit(Enemy e, float damage = 10, int stage = 0, bool skill = false, long id = 0)
        {
            float before = e.Hp;
            hero.Hit(e, damage, stage, id == 0 ? ++attack : id, skill);
            return before - e.Hp;
        }
        void Kill(Enemy e) => e.TakeStigmaDamage(e.Hp + 1, StigmaOwner.Player, false);
        void Vulnerable() => hero.AdvanceCombat(1.1f, Vector2.zero);
        float Attack => stats.Evaluate("ATK", 0);
        float Speed => stats.Evaluate(StigmaStats.PlayerSpeed, 1);
        float Move => stats.Evaluate("Move", 1);

        #endregion

        IEnumerator Start()
        {
            game = Dungeon.I;
            yield return null;
            game.OpenTrialGallery();
            yield return null;
            hero = game.Hero; seals = game.Seals; stats = game.PassiveStats;
            // 검사 도중 프레임이 흘러 결과가 바뀌지 않도록 한 프레임 안에서 직접 시간을 진행합니다.
            foreach (var section in new Action[] { Data, Flat, Conditions, Attacks, Kills, Defense, Dodges, Rooms, Ravens, Order, Consumables, Pages })
            {
                try { section(); }
                catch (Exception e) { failures++; Debug.LogError("SEAL_FAIL: " + section.Method.Name + " 중단 · " + e); }
                yield return null;
            }
            foreach (var seal in game.PassiveOffers.Seals) Check(tested.Contains(seal.name), "효과 검사 포함 " + seal.name);
            Only(null);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                hero.transform.position = game.RoomCenter + new Vector2(-12.3f, 4.6f);   // 설명이 가장 긴 "까마귀 운영"
                for (int i = 0; i < 3; i++) game.TurnSealPage(1);
                yield return new WaitForSeconds(1);
                yield return Capture("Seal-Page-Plate");
                game.TurnSealPage(1);
                hero.transform.position = game.RoomCenter + new Vector2(-11.4f, -5.9f);
                yield return new WaitForSeconds(1);
                yield return Capture("Seal-Page-Arrow");
            }
            Check(errors == 0, "콘솔 오류 없음 (" + errors + ")");
            Debug.Log($"SEAL_RESULT: {(failures == 0 ? "PASS" : "FAIL")} · 확인 {assertions} · 실패 {failures}");
            Finish(failures == 0 ? 0 : 1);
        }

        IEnumerator Capture(string name)
        {
            yield return null;   // 배치 모드에서는 WaitForEndOfFrame이 오지 않습니다.
            string folder = Environment.GetEnvironmentVariable("SEAL_CAPTURE");
            if (string.IsNullOrEmpty(folder)) yield break;
            var target = new RenderTexture(1920, 1080, 24);
            var canvases = new List<(Canvas canvas, RenderMode mode, Camera camera, float distance)>();
            foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    canvases.Add((canvas, canvas.renderMode, canvas.worldCamera, canvas.planeDistance));
                    canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = game.Cam; canvas.planeDistance = game.Cam.nearClipPlane + .1f;
                }
            game.Cam.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            game.Cam.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); image.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            RenderTexture.active = null; game.Cam.targetTexture = null;
            foreach (var c in canvases) { c.canvas.renderMode = c.mode; c.canvas.worldCamera = c.camera; c.canvas.planeDistance = c.distance; }
        }

        void Data()
        {
            var ids = new HashSet<int>(); var names = new HashSet<string>();
            int common = 0, rare = 0, legendary = 0;
            foreach (var seal in game.PassiveOffers.Seals)
            {
                Check(ids.Add(seal.PassiveID) && names.Add(seal.NameStringKey), "중복 없는 번호와 이름 " + seal.name);
                Check(game.Scene.UI.PassiveIcon(seal), "임시 아이콘 " + seal.name);
                if (seal.Rarity == PassiveRarity.Common) common++;
                else if (seal.Rarity == PassiveRarity.Rare) rare++;
                else if (seal.Rarity == PassiveRarity.Legendary) legendary++;
            }
            Check(common == 21 && rare == 37 && legendary == 1, $"일반 {common} · 레어 {rare} · 전설 {legendary}");
        }

        void Flat()
        {
            Only("Strength"); Near(Attack, 5, "공격력"); Give("Strength", 99); Near(Attack, 500, "공격력 100중첩");
            Near(Hit(Dummy(Vector2.right), 10), 510, "공격력이 실제 피해에 반영");
            Only(null); float hp = hero.Hp, max = hero.MaxHealth;
            Give("Life", 2); Near(hero.MaxHealth, max + 50, "최대 체력 2중첩"); Near(hero.Hp, hp, "현재 체력 유지");
            Only("Wander", 2); Near(Move, 1.1f, "이동 속도");
            Only("Precision", 2); Near(stats.Evaluate("CritDamage", 1.5f), 1.62f, "치명타 피해");
            Only("Fortune", 10); Near(Hit(Dummy(Vector2.right), 10), 15, "치명타 확률 100%");
            Only("QuickReload", 2); Near(stats.Evaluate("GunReload", 1), 1.1f, "장전 속도");
            Only("AttackSpeed", 2); Near(Speed, 1.1f, "공격 속도");
            Only("Armor", 2); Near(seals.DamageTakenScale, .9f, "방어력 2중첩은 10%"); Give("Heavy"); Near(seals.DamageTakenScale, .65f, "다른 방어력 인장과도 합산");
            Only("Armor", 25); Near(seals.DamageTakenScale, 0, "방어력 합계 100% 초과는 피해 0"); hero.Hp = 50; Vulnerable(); hero.Hurt(20); Near(hero.Hp, 50, "초과분이 회복으로 바뀌지 않음");
            Only("SkillCooldown", 3); Near(seals.SkillCooldownScale, .7f, "스킬 대기 3중첩은 30%");
            Only("DodgeCooldown"); hero.TryDodge(Vector2.up); Near(hero.DashCd, 2.375f, "회피 대기 감소");
            Only("RavenCooldown"); game.Crow.Command(); Near(game.Crow.Cooldown, 9.5f, "까마귀 소환 대기 감소");
            Only("SkillCooldown"); Near(seals.SkillCooldownScale, .9f, "스킬 대기 감소");
            Check(hero.TrySkill(0), "스킬 시작"); hero.AdvanceCombat(3, Vector2.zero); Near(hero.Skill2Cd, 7.2f, "스킬 실제 대기");
            Only("CopperGain", 2); Near(seals.Copper(50), 60, "동전 획득");
            Only("BlackBeak", 2); Near(stats.Evaluate("CrowATK", 10), 20, "까마귀 공격력");
            Only("FarSight", 2); Near(stats.Evaluate("CrowRange", 7), 11, "까마귀 범위");
            Only("LongCompanion", 2); game.Crow.Command(); Near(game.Crow.Active, 80, "까마귀 지속 시간");
            Only("DodgeDistance", 2); Near(seals.DodgeDistanceScale, 1.2f, "회피 거리");
            Only("SpeedCrit"); Near(Speed, 1.05f, "속증치확증 공속"); Near(stats.GetRawBonus("CritRate"), .1f, "속증치확증 치확");
            Only("Heavy"); Near(Move, .9f, "무거움 이속"); Near(seals.DamageTakenScale, .75f, "무거움 방어"); Near(seals.DodgeCooldownScale, .9f, "무거움 회피");
            Only("AllStats"); Near(Speed, 1.01f, "인장 1개 전체 능력치"); Give("Life", 4); Near(Speed, 1.05f, "인장 5개 전체 능력치");
            Only("Execute"); Near(hero.MaxHealth, max * .75f, "즉결 처형 최대 체력");
            foreach (var single in new[] { "EighthCrit", "Pierce", "Cycle", "Amplify", "Execute" })
            {
                Only(single);
                Check(!game.Passives.AcquirePassive(Seal(single), PassiveAcquisitionSource.Debug).Success, "중첩 불가 " + single);
            }
        }

        void Conditions()
        {
            Only("Wounded", 2); Near(Attack, 0, "아픔 평소"); hero.Hp = hero.MaxHealth * .5f; seals.Refresh(); Near(Attack, 30, "아픔 50%");
            Only("LastStand"); hero.Hp = hero.MaxHealth * .2f; seals.Refresh(); Near(Attack, 40, "발악 20%");
            Only("Survive"); hero.Hp = hero.MaxHealth * .2f; seals.Refresh(); Near(Speed, .9f, "살고싶음 공속"); Near(seals.DamageTakenScale, .7f, "살고싶음 방어");
            hero.Hp = hero.MaxHealth; seals.Refresh(); Near(seals.DamageTakenScale, 1, "살고싶음 해제");
            Only("Wealth"); game.Wallet.Add(1499); seals.Refresh(); Near(Attack, 6, "돈이 좋음"); game.Wallet.Spend(1000); seals.Refresh(); Near(Attack, 0, "돈을 쓰면 감소");
            Only("MoveToAttack"); Give("Wander", 3); Near(Attack, 14, "초과 이속 15% → 공격력 (7회)");
            Only("MoveToSpeed"); Give("Wander", 3); Near(Speed, 1, "이속 15%는 미발동"); Give("Wander"); Near(Speed, 1.1f, "이속 20% 발동");
            Only("SpeedToAttack"); Give("AttackSpeed", 2); Near(Attack, 10, "초과 공속 → 공격력");
            Only("SpeedToCrit"); Give("AttackSpeed", 5); Near(stats.GetRawBonus("CritRate"), .06f, "초과 공속 25% → 치확");
            Only("SpeedToDodge"); Give("AttackSpeed", 4); Near(seals.DodgeCooldownScale, .9f, "공속 20% → 회피 대기");
            Only("Amplify"); Give("Strength"); Near(Attack, 5, "강화 자신은 제외");
            Only("Strength", 2); Give("Amplify"); Near(Attack, 14, "강화 40%");
            Only("Bleed"); Give("Amplify"); var e = Dummy(Vector2.right); for (int i = 0; i < 300 && e.Hp > 0; i++) Hit(e, .001f); float before = e.Hp; seals.Advance(1); Near(before - e.Hp, 7, "강화는 출혈 피해만 40%");
        }

        void Attacks()
        {
            Only("Lifesteal"); var e = Dummy(Vector2.right); var f = Dummy(Vector2.left);
            hero.Hp = 10; Hit(e, 50, 3); Near(hero.Hp, 10, "4타 외 흡혈 없음");
            Hit(e, 50, 4, false, 7001); Hit(f, 50, 4, false, 7001); Near(hero.Hp, 15, "4타 첫 적중만 10% 회복");
            e.Hp = 5; Hit(e, 500, 4); Near(hero.Hp, 15.5f, "넘친 피해는 회복에서 제외");

            Only("EighthCrit"); e = Dummy(Vector2.right);
            int crits = 0, eighth = 0;
            for (int i = 1; i <= 16; i++) { long id = 8000 + i; seals.BasicSwing(id); if (Hit(e, 10, 0, false, id) > 14) { crits++; if (i % 8 == 0) eighth++; } }
            Check(crits == 2 && eighth == 2, "8타마다 치명타 " + crits);

            Only("Weakness"); e = Dummy(Vector2.right); Near(Hit(e), 10, "약자멸시 평소");
            e.Stigma.Debuff(.2f, 5, false); Near(Hit(e), 35, "약자멸시 둔화");
            Only("Giant"); e = Dummy(Vector2.right); Near(Hit(e, 100), 120, "비례댐 100%"); e.Hp = 550; Near(Hit(e, 100), 110, "비례댐 55%");
            Only("Bleed", 7); e = Dummy(Vector2.right); Hit(e, 10);
            float before = e.Hp; for (int i = 0; i < 50; i++) seals.Advance(.1f); Near(before - e.Hp, 15, "출혈 확률 105%도 한 번분");
            Only("Execute"); e = Dummy(Vector2.right); e.Hp = 111; Hit(e, 10); Check(!e.Dead, "10% 이상은 생존"); Hit(e, 5); Check(e.Dead, "10% 미만 즉시 처형");
            e = Dummy(Vector2.right); e.Kind = 3; e.Hp = 50; Hit(e, 5); Near(e.Hp, 45, "보스는 처형되지 않음");

            Only("Pierce"); Near(Speed, .9f, "관통 공속");
            Check(PierceHits() == 2, "관통은 뒤의 적도 맞힘"); Only(null); Check(PierceHits() == 1, "관통이 없으면 첫 적만");
        }
        int PierceHits()
        {
            var a = Dummy(new Vector2(2, 0)); var b = Dummy(new Vector2(4, 0));
            var bullet = Bullet.SpawnWorld(CombatBody.For(a).Center + Vector3.left * 2, Vector3.right * 21, 10, false, 1, 1, ++attack);
            for (int i = 0; i < 30 && (seals.Pierces || a.Hp >= 1000); i++) bullet.Advance(.02f);   // 관통이 없으면 첫 적중에서 사라집니다.
            DestroyImmediate(bullet.gameObject);
            Check(a.Hp >= 989 && b.Hp >= 989, $"탄환은 같은 적을 한 번만 맞힘 ({a.Hp}, {b.Hp})");
            return (a.Hp < 1000 ? 1 : 0) + (b.Hp < 1000 ? 1 : 0);
        }

        void Kills()
        {
            Only("KillReload"); Kill(Dummy(Vector2.right)); seals.Refresh(); Near(stats.Evaluate("GunReload", 1), 1.15f, "처치 장전"); seals.Advance(2.1f); Near(stats.Evaluate("GunReload", 1), 1, "2초 뒤 해제");
            Only("KillCooldown"); hero.Skill2Cd = 5; game.Crow.LinkCooldown = 5; Kill(Dummy(Vector2.right)); Near(hero.Skill2Cd, 4, "처치 쿨감"); Near(game.Crow.LinkCooldown, 4, "처치 연계 쿨감");
            Only("KillAmmo", 25); hero.Ammo = 2; Kill(Dummy(Vector2.right)); Near(hero.Ammo, 3, "처치 탄약");
            Only("KillHeal", 25); hero.Hp = 10; Kill(Dummy(Vector2.right * 5)); seals.Advance(.1f); Near(hero.Hp, 10, "떨어진 곳에서는 회복 안 함");
            hero.transform.position = game.RoomCenter + Vector2.right * 5; seals.Advance(.1f); Near(hero.Hp, 15, "아이템을 주우면 회복");
            Only("Reward"); int copper = seals.Copper(1000); Check(copper >= 1300 && copper <= 1500, "동전 1.3~1.5배 " + copper);
            Kill(Dummy(Vector2.right)); Check(game.Wallet.Copper >= 65 && game.Wallet.Copper <= 75, "실제 처치 동전 " + game.Wallet.Copper);
            Only("RavenTime"); game.Crow.Active = 50; Kill(Dummy(Vector2.right)); Near(game.Crow.Active, 54, "처치 까마귀 +4초"); game.Crow.Active = 98; Kill(Dummy(Vector2.right)); Near(game.Crow.Active, 100, "최대 100초");
            game.Crow.Active = 0; Kill(Dummy(Vector2.right)); Near(game.Crow.Active, 0, "소환 중이 아니면 미발동");
        }

        void Defense()
        {
            Only(null); hero.Hp = 50; Vulnerable(); hero.Hurt(20); Near(hero.Hp, 30, "인장 없는 기본 피해");
            Only("Armor"); hero.Hp = 50; Vulnerable(); hero.Hurt(20); Near(hero.Hp, 31, "방어력 실제 피해");
            Only("Thorns", 2); hero.Hp = 50; var near = Dummy(Vector2.right); var far = Dummy(Vector2.right * 6); Vulnerable(); hero.Hurt(20);
            Near(near.Hp, 980, "반사 2중첩"); Near(far.Hp, 1000, "먼 적은 반사 제외"); Near(hero.Hp, 50 - 20 * .9f, "반사 피해 방어력");
            Only("HurtHeal", 50); hero.Hp = 50; Vulnerable(); hero.Hurt(20); Near(hero.Hp, 40, "피격 회복");
            Only("Shield"); seals.EnterRoom(false, false, -1); hero.Hp = 50;
            for (int i = 0; i < 2; i++) { Vulnerable(); hero.Hurt(20); }
            Near(hero.Hp, 50, "보호막 2회"); Vulnerable(); hero.Hurt(20); Near(hero.Hp, 30, "보호막 소진");
            Only("Afterimage", 3); hero.Hp = 50; Vulnerable(); hero.Hurt(20); Near(hero.Hp, 50, "잔상 발동"); hero.HurtOverTime(5); Near(hero.Hp, 50, "잔상 중 지속 피해 무시");
            seals.Advance(2.1f); hero.AdvanceCombat(2.1f, Vector2.zero); hero.Hurt(20); Near(hero.Hp, 30, "잔상 재사용 대기 20초");
        }

        void Dodges()
        {
            Only("DodgeSpeed"); Check(hero.TryDodge(Vector2.up), "회피"); Near(Move, 1.1f, "회피 후 이속"); seals.Advance(2.1f); Near(Move, 1, "2초 뒤 해제");
            Only("DodgeDamage"); var e = Dummy(new Vector2(0, 1.5f)); hero.TryDodge(Vector2.up); for (int i = 0; i < 20; i++) hero.AdvanceCombat(.01f, Vector2.zero);
            Near(e.Hp, 980, "회피 피해는 한 번만");
            Only("Roll"); Give("Wander", 2); Check(hero.TryDodge(Vector2.up), "첫 회피"); seals.Refresh(); Near(Speed, 1.15f, "회피 대기 중 공속");
            hero.AdvanceCombat(.3f, Vector2.zero); Check(hero.TryDodge(Vector2.up), "추가 회피"); hero.AdvanceCombat(.3f, Vector2.zero); Check(!hero.TryDodge(Vector2.up), "추가 회피는 1회");
            hero.AdvanceCombat(3, Vector2.zero); seals.Advance(.01f); Check(hero.TryDodge(Vector2.up), "대기 후 재충전"); 
            Only(null); hero.TryDodge(Vector2.up); hero.AdvanceCombat(.3f, Vector2.zero); Check(!hero.TryDodge(Vector2.up), "인장이 없으면 추가 회피 없음");
        }

        void Rooms()
        {
            Only("StageRush"); seals.EnterRoom(false, false, 1); Near(Speed, 1, "일반 방에서는 미발동"); seals.EnterRoom(true, false, 1); Near(Speed, 1.2f, "입장 공속"); Near(Move, 1.15f, "입장 이속"); seals.Advance(10.1f); Near(Speed, 1, "10초 뒤 해제");
            Only(null); hero.Hp = 10; float max = hero.MaxHealth; Give("StageGuard"); Near(hero.Hp, 10 + max * .4f, "획득 시 40% 회복"); seals.EnterRoom(true, false, 1); Near(seals.DamageTakenScale, .9f, "입장 피해 감소");
            Only("Growth"); Near(hero.MaxHealth, max + 8, "체력 펌핑"); seals.RoomCleared(); seals.RoomCleared(); Near(hero.MaxHealth, max + 12, "방 정리 +2씩");
            Only("Rest"); hero.Hp = 10; seals.EnterRoom(false, true, 3); Near(hero.Hp, 30, "성흔 방 회복"); seals.EnterRoom(false, true, 3); Near(hero.Hp, 30, "같은 방 반복 회복 없음");
        }

        void Ravens()
        {
            Only("RavenRhythm"); for (int i = 0; i < 4; i++) seals.RavenHit(Dummy(new Vector2(i, 3))); seals.Refresh(); Near(Speed, 1.08f, "까마귀 4명 공속");
            seals.EnterRoom(false, false, 1); Near(Speed, 1.08f, "방 이동에는 유지"); seals.EnterRoom(true, false, 1); Near(Speed, 1, "스테이지 이동 시 초기화");
            Only("RavenFocus"); var e = Dummy(Vector2.right); Near(Hit(e), 10, "까마귀가 때리기 전"); seals.RavenHit(e); Near(Hit(e), 20, "다굴 추가 피해"); Near(Hit(e), 10, "적당 1회");
            Only("RavenApart"); game.Crow.Active = 60; game.Crow.transform.position = game.Pos + Vector2.right * 6; seals.Advance(.01f); Near(game.Crow.Active, 70, "멀어지면 +10초"); Near(Attack, 10, "멀어지면 공격력");
            game.Crow.transform.position = game.Pos; seals.Advance(.01f); Near(Attack, 0, "가까워지면 해제");
        }

        void Order()
        {
            Only("Rest"); Give("Cycle"); UnityEngine.Random.InitState(5); int twice = 0;
            for (int i = 0; i < 40; i++) { hero.Hp = 10; seals.Advance(30.1f); seals.EnterRoom(false, true, 100 + i); if (hero.Hp > 45) twice++; }
            Check(twice > 2 && twice < 25, "사이클 약 25% 재발동 " + twice + "/40");
            Only("Rest"); Give("Life"); Give("Cycle"); twice = 0;
            for (int i = 0; i < 40; i++) { hero.Hp = 10; seals.Advance(30.1f); seals.EnterRoom(false, true, 200 + i); if (hero.Hp > 45) twice++; }
            Check(twice == 0, "한 칸 건너면 사이클 미발동");
        }

        void Consumables()
        {
            Only("Reroll"); Give("Strength");
            Check(game.Passives.Count == 1 && !game.Passives.HasPassive(Seal("Strength").PassiveID) && !game.Passives.HasPassive(Seal("Reroll").PassiveID), "리롤은 새 인장을 바꾸고 소멸");
            Give("Life"); Check(game.Passives.HasPassive(Seal("Life").PassiveID), "두 번째 획득은 그대로");
            Only("Print"); var owned = new List<PassiveInstance>(); game.Passives.CopyActivePassives(owned);
            Check(owned.Count == 1 && owned[0].Data != Seal("Print") && owned[0].Rarity != PassiveRarity.Legendary, "프린트는 새 인장을 주고 소멸");
            Only(null); foreach (var seal in game.PassiveOffers.Seals) if (seal.name != "Print" && seal.name != "Reroll") Give(seal.name);
            int count = game.Passives.Count; Give("Print"); Check(game.Passives.Count == count, "모두 보유 중이면 프린트만 소멸");
            seals.Advance(.1f); Check(!float.IsNaN(Attack) && !float.IsInfinity(Attack) && hero.MaxHealth > 0, "전체 인장 동시 보유 안정");
            float first = Attack; for (int i = 0; i < 100; i++) seals.Advance(.01f); Near(Attack, first, "비례 인장이 서로를 끝없이 키우지 않음");
            game.Passives.ResetRun(); Check(Attack == 0 && Mathf.Approximately(Speed, 1) && Mathf.Approximately(seals.DamageTakenScale, 1), "런 초기화");
        }

        void Pages()
        {
            Only(null);
            var root = GameObject.Find("Training stations").transform;
            var seen = new HashSet<string>();
            for (int page = 0; page < game.SealPageCount; page++)
            {
                var plates = root.Find("Seal page");
                Check(plates.childCount <= 12, "한 페이지 12개 이하 " + plates.childCount);
                foreach (Transform plate in plates) seen.Add(plate.name);
                game.TurnSealPage(1);
            }
            Check(seen.Count == game.PassiveOffers.Seals.Count, $"모든 페이지의 인장 {seen.Count}개");
        }
    }
}
#endif
