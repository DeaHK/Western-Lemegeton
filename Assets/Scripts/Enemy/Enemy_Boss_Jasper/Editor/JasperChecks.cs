using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace WesternLemegeton.EditorTools
{
    public static class JasperChecks
    {
        [MenuItem("Western Lemegeton/Tests/Check Jasper Encounter")]
        public static void Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Stop Play before running this check.");
            var previous = SceneManager.GetActiveScene();
            var previousGame = Dungeon.I;
            var obstacles = Dungeon.Obstacles;
            var origin = Rules.RoomOrigin;
            var random = UnityEngine.Random.state;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var game = new GameObject("Jasper check").AddComponent<Dungeon>();
                Dungeon.I = game;
                Rules.RoomOrigin = new Vector2(-240,-180);
                Dungeon.Obstacles = Array.Empty<Rect>();
                game.State = RunState.Combat;
                game.Cam = new GameObject("Jasper test camera").AddComponent<Camera>();
                PaperWorld.Configure(game.Cam);
                game.Cam.transform.position = PaperWorld.CameraPosition(Rules.RoomOrigin);
                game.Hero = Object.Instantiate(AssetDatabase.LoadAssetAtPath<Player>("Assets/Editable/Actors/Hunter.prefab"));
                game.Hero.DebugInvincibility = DebugInvincibilityMode.Full;
                game.Hero.transform.position = Rules.RoomOrigin;
                CheckFriendlyFire(game);
                CheckVisionPulse(game);
                var boss = Object.Instantiate(AssetDatabase.LoadAssetAtPath<JasperEnemy>("Assets/Editable/Actors/Jasper.prefab"));
                game.Enemies.Add(boss);
                boss.Init(3,0);
                var attack = boss.GetComponent<JasperPhaseOne>();
                var pillars = Object.FindObjectsByType<JasperPillar>(FindObjectsSortMode.None)
                    .Where(p => p.gameObject.scene == scene).OrderBy(p => p.transform.position.x).ToArray();
                var blind = boss.GetComponent<JasperBlind>();
                Require(boss.GetComponent<JasperView>() && blind && attack.GangMemberPrefab.GetComponent<GangMemberAttack>(), "Prefab wiring");
                CheckIdlePrefab(boss);
                Require(JasperAnimation.IdleClipFor(attack) == JasperAnimation.NormalIdle, "Normal idle before the first summon");
                Require(pillars.Length == 4 && Mathf.Approximately(pillars[1].transform.position.x-pillars[0].transform.position.x,
                    pillars[3].transform.position.x-pillars[2].transform.position.x), "Four equally spaced pillars");
                var arena = pillars[0].transform.root;
                var apparition = arena.Find("Andras apparition");
                Require(apparition && apparition.gameObject.activeInHierarchy && !apparition.GetComponentInChildren<Enemy>(),
                    "Andras is a visible, untargetable companion at spawn");
                Vector3 perch = boss.transform.position;
                Vector3 companionHome = apparition.position;
                Require(companionHome.x > perch.x && Mathf.Approximately(companionHome.y, perch.y),
                    "Andras waits beside Jasper on the platform");
                var body = CombatBody.For(pillars[0]);
                Vector3 muzzle = CombatBody.For(game.Hero).Muzzle;
                Require(body.Cast(new Ray(muzzle,body.Center-muzzle),100,.05f,out _),"Hunter can hit pillar");
                boss.TakeEnvironmentDamage(900);
                Require(!boss.Dead && boss.Hp == boss.MaxHp && boss.transform.position.y > Rules.RoomOrigin.y+Rules.RoomHalfSize.y,"Protected perch");
                void Advance(int ticks)
                {
                    for (int i=0; i<ticks; i++)
                    {
                        attack.Tick(game,1,.05f);
                        bool perched = attack.Phase == JasperPhase.Perched;
                        Require(apparition.gameObject.activeInHierarchy == perched, "Andras stays in phase one only");
                        if (perched)
                        {
                            Require(boss.transform.position == perch, "Only Andras moves during the first sweep");
                            if (!arena.Find("Pattern/Andras sweep"))
                                Require(apparition.position == companionHome, "Companion stays at home between sweeps");
                        }
                    }
                }
                float savedInterval = attack.GrenadeShotInterval;
                attack.GrenadeShotInterval = .5f;
                Advance(Mathf.CeilToInt(attack.PatternRest/.05f)+2);
                Require(attack.Motion == JasperMotionState.Attack && JasperAnimation.IdleClipFor(attack) == null,
                    "Grenade attack uses the original sprite");
                Require(!GameObject.Find("Grenade scatter circle") && !GameObject.Find("Grenade crosshair X") &&
                    !GameObject.Find("Grenade crosshair Y"),"Grenade targeting reticle stays hidden");
                game.Hero.transform.position += Vector3.left*2;
                for (int i=0;i<12 && !GameObject.Find("Heavy shell");i++) Advance(1);
                var firstShell = GameObject.Find("Heavy shell");
                Require(firstShell,"Grenade salvo");
                var firstTarget = firstShell.transform.parent.Find("Blast warning");
                Require(firstTarget && firstTarget.gameObject.activeInHierarchy,"Individual grenade landing warning remains visible");
                Vector2 fixedTarget = firstTarget.position;
                Require(Vector2.Distance(game.Pos,fixedTarget)<=attack.GrenadeScatter+.001f,"Blast within scatter radius at fire time");
                var platform = firstShell.transform.parent.parent;
                int ShellCount() => platform.Cast<Transform>().Count(child => child.name=="Jasper grenade");
                game.Hero.transform.position += Vector3.right*2;
                Advance(9);
                Require(ShellCount()==1,"No second grenade before the configured interval");
                Advance(2);
                Require(ShellCount()==2,"Second grenade fires after the configured interval");
                attack.GrenadeShotInterval = savedInterval;
                CheckCrowdedSalvo(game, attack, platform, Advance);
                bool checkedWallLane = false;
                bool checkedFeatherPaths = false;
                Vector3[] warnedDirections = null;
                Vector3 warnedOrigin = default;
                int frontPillarOrder = pillars.SelectMany(p=>p.GetComponentsInChildren<SpriteRenderer>()).Max(r=>r.sortingOrder)*10;
                Bullet[] SceneFeathers() => Object.FindObjectsByType<Bullet>(FindObjectsSortMode.None)
                    .Where(b=>b.gameObject.scene==scene && b.GetComponent<SpriteRenderer>().sprite.name=="Jasper feather").ToArray();
                GameObject wallLane = null;
                float lockedY = 0;
                bool crossedLeft = false, crossedRight = false, returned = false;
                for (int i=0;i<310;i++)
                {
                    Advance(1);
                    Require(Vector2.Distance(firstTarget.position,fixedTarget)<.001f,"Launched grenade keeps its target");
                    if (warnedDirections==null && GameObject.Find("Feather trajectory") is GameObject guide && guide.GetComponent<LineRenderer>().enabled)
                    {
                        var guides = Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None)
                            .Where(l=>l.name=="Feather trajectory" && l.enabled && l.gameObject.scene==scene).ToArray();
                        float featherHeight = CombatBody.For(game.Hero).Center.y;
                        Require(guides.Length==3 && guides.All(l=>Vector3.Distance(l.GetPosition(1),l.GetPosition(0))>.1f &&
                            Mathf.Approximately(l.GetPosition(0).y,featherHeight) && Mathf.Approximately(l.GetPosition(1).y,featherHeight) &&
                            l.sortingOrder>frontPillarOrder),"Three level feather guides above the pillars");
                        warnedDirections = guides.Select(l=>(l.GetPosition(1)-l.GetPosition(0)).normalized).ToArray();
                        warnedOrigin = guides[0].GetPosition(0);
                    }
                    if (warnedDirections!=null && !checkedFeatherPaths)
                    {
                        var shots = SceneFeathers();
                        if (shots.Length>0)
                        {
                            Require(shots.Length==3 && warnedDirections.All(dir=>shots.Any(b=>Vector3.Dot(b.WorldVelocity.normalized,dir)>.9999f)) &&
                                shots.All(b=>b.WorldPosition==warnedOrigin && Mathf.Abs(b.WorldVelocity.y)<.0001f &&
                                    b.GetComponent<SpriteRenderer>().sortingOrder*10>frontPillarOrder),"First volley follows the displayed horizontal lanes");
                            checkedFeatherPaths = true;
                        }
                    }
                    if (wallLane)
                    {
                        Require(Mathf.Approximately(lockedY,wallLane.transform.position.y),"Row locked while hunter moves");
                        if (apparition.position != companionHome)
                        {
                            Require(Mathf.Approximately(apparition.position.y, lockedY), "Andras follows the locked row");
                            float x = apparition.position.x - Rules.RoomOrigin.x;
                            crossedLeft |= x < -Rules.RoomHalfSize.x * .8f;
                            crossedRight |= x > Rules.RoomHalfSize.x * .8f;
                        }
                    }
                    else if (crossedLeft && crossedRight && apparition.position == companionHome) returned = true;
                    if (!checkedWallLane && GameObject.Find("Andras sweep") is GameObject lane)
                    {
                        Require(apparition.position == companionHome, "Andras rises above its perch before entering from the side");
                        wallLane=lane;
                        CheckHorizontalWarning(lane,2.6f);
                        lockedY = lane.transform.position.y;
                        game.Hero.transform.position += Vector3.up*2;
                        checkedWallLane = true;
                    }
                }
                Require(checkedWallLane && checkedFeatherPaths && returned,
                    "Phase-one feathers, horizontal sweep and return to the original perch");
                var summoned = Object.FindObjectsByType<GangMemberAttack>(FindObjectsSortMode.None).Count(e=>e.gameObject.scene==scene);
                Require(summoned>=3 && summoned<=5,"Sequential gang wave");
                var bandit = Object.FindObjectsByType<GangMemberAttack>(FindObjectsSortMode.None).First(e=>e.gameObject.scene==scene);
                bandit.transform.position = game.Pos+Vector2.right*4;
                int shotCount = Object.FindObjectsByType<Bullet>(FindObjectsSortMode.None).Length;
                for(int i=0;i<64;i++)
                {
                    bandit.Tick(game,1,.05f);
                    Require(!bandit.transform.Find("Gang firing cone"),"Gang fires without a range indicator");
                }
                Require(Object.FindObjectsByType<Bullet>(FindObjectsSortMode.None).Length == shotCount+5,"Gang burst fires five shots");
                CheckGangIdle(game, attack, scene);
                pillars[0].TakeEnvironmentDamage(1);
                Require(pillars[0].Hp==attack.PillarHealth-1,"Partial pillar damage");
                for (int i=0;i<2;i++) pillars[i].TakeEnvironmentDamage(999);
                Advance(1);
                Require(attack.BrokenPillars==2 && attack.Phase==JasperPhase.Perched,"Two pillars keep phase one");
                pillars[2].TakeEnvironmentDamage(999);
                Advance(1);
                Require(attack.Phase==JasperPhase.Descending,"Third pillar triggers descent");
                Require(attack.Motion == JasperMotionState.Descend && JasperAnimation.IdleClipFor(attack) == null,
                    "No phase-one Spine while descending");
                Advance(25);
                Require(attack.Phase==JasperPhase.Ground && !boss.GetComponent<CombatBody>().BeyondNorthWall,"Landed in arena");
                Require(JasperAnimation.IdleClipFor(attack) == null, "No phase-one Spine on the ground");
                boss.Hp = 400;
                Advance(1);
                Require(GameObject.Find("True groggy halo"),"Real groggy at 400");
                boss.Hp = 200;
                Advance(65);
                Require(GameObject.Find("True groggy halo") && !GameObject.Find("False groggy eye"),"Real groggy lasts four seconds");
                for (int i=0;i<24 && !GameObject.Find("False groggy eye");i++) Advance(1);
                Require(GameObject.Find("False groggy eye"),"Fake groggy waits its turn");
                Advance(36);
                Require(GameObject.Find("False groggy eye"),"Fake groggy lasts two seconds");
                for (int i=0;i<20 && !GameObject.Find("Tail sweep sector");i++) Advance(1);
                Require(GameObject.Find("Tail sweep sector") || GameObject.Find("Sweeping tail"),"Fake groggy ambush uses tail");
                CheckRangedBurst(game, boss, attack, arena, SceneFeathers);
                bool feather=false, sweep=false, laser=false, stomp=false, magic=false;
                bool brightnessRestored = false;
                bool sawNarrowOpening = false;
                Shader brightnessShader = Resources.Load<Shader>("BossVision/ViewportBrightness");
                Require(brightnessShader && !ShaderUtil.ShaderHasError(brightnessShader), "Shared vision shader loads");
                var earlierFeathers = SceneFeathers();
                int laserTicks = 0;
                bool laserWarning = false;
                int stomps=0;
                GameObject lastStomp=null;
                for (int i=0;i<1200;i++)
                {
                    Advance(1);
                    if (!feather)
                    {
                        var fastShots = SceneFeathers().Except(earlierFeathers).ToArray();
                        if (fastShots.Length>0)
                        {
                            float height = CombatBody.For(game.Hero).Center.y;
                            Require(fastShots.All(b=>Mathf.Approximately(b.WorldPosition.y,height) && Mathf.Abs(b.WorldVelocity.y)<.0001f &&
                                b.GetComponent<SpriteRenderer>().sortingOrder*10>frontPillarOrder),"Second-phase feathers also fly level in the foreground");
                            feather = true;
                        }
                    }
                    if (!sweep && boss.ExcludeFromRavenTarget)
                    {
                        CheckBodySweep(game, boss, attack, arena, Advance);
                        sweep = true;
                    }
                    var beam = arena.Find("Pattern/Diagonal laser");
                    if (beam && !laser)
                    {
                        Require((Vector2)boss.transform.position == Rules.RoomOrigin, "Jasper stays at the room center");
                        bool firing = beam.GetComponent<LineRenderer>().enabled;
                        if (!firing)
                        {
                            Require(laserTicks == 0, "Only warn before firing");
                            laserWarning = true;
                        }
                        else Require(laserWarning, "Show northward warning before firing");
                        float progress = Mathf.Clamp01(laserTicks * .05f / attack.LaserSweepTime);
                        CheckLaserFan(beam.parent, attack, firing, progress);
                        if (firing) laserTicks++;
                    }
                    else if (!beam && !laser && laserTicks > 0)
                    {
                        float elapsed = (laserTicks - 1) * .05f;
                        float duration = attack.LaserSweepTime + attack.LaserHoldTime;
                        Require(elapsed >= duration - .001f && elapsed <= duration + .051f, "Sweep and hold duration");
                        laser = true;
                    }
                    var landing = GameObject.Find("Stomp landing");
                    if (landing && landing!=lastStomp) { stomps++; lastStomp=landing; }
                    stomp |= GameObject.Find("Landing shockwave");
                    var vision = GameObject.Find("Boss vision overlay");
                    if (vision)
                    {
                        var image = vision.GetComponentInChildren<UnityEngine.UI.RawImage>();
                        Require(image && image.material.shader == brightnessShader && !image.raycastTarget, "Viewport brightness material");
                        float radius = image.material.GetFloat("_ClearRadius");
                        Require(Mathf.Approximately(image.material.GetFloat("_OverallBrightness"), blind.PatternBrightness) &&
                            Mathf.Approximately(image.material.GetFloat("_EdgeBrightness"), blind.MinimumBrightness),
                            "Overall dimming stays active at every iris radius");
                        sawNarrowOpening |= radius < .27f;
                        magic |= sawNarrowOpening && radius > .45f;
                    }
                    else
                    {
                        if (magic) brightnessRestored = true;
                        sawNarrowOpening = false;
                    }
                    if (stomps>=3 && stomp && brightnessRestored && laser && sweep && feather) break;
                }
                Require(sweep && laser && stomp && brightnessRestored && feather && stomps==3,"Ground rotation, three landings and iris closing, reopening and clearing");
                boss.gameObject.SetActive(false);
                attack.Cancel();
                Require(!GameObject.Find("Jasper arena") && !GameObject.Find("Boss vision overlay") && !Object.FindObjectsByType<GangMemberAttack>(FindObjectsSortMode.None)
                    .Any(e=>e.gameObject.scene==scene),"Encounter cleanup");
                Debug.Log("JASPER_ENCOUNTER_CHECKS_PASSED");
            }
            finally
            {
                Dungeon.I = previousGame; Rules.RoomOrigin = origin; Dungeon.Obstacles = obstacles;
                UnityEngine.Random.state = random;
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
            }
        }

        static void CheckCrowdedSalvo(Dungeon game, JasperPhaseOne attack, Transform platform, Action<int> advance)
        {
            var savedPosition = game.Hero.transform.position;
            float scatter = attack.GrenadeScatter;
            // 앞의 두 발 다음에 헌터를 구석으로 이동한다. 작은 산포 원 안에는 한 발만 놓을 수 있다.
            var corner = Rules.RoomOrigin + Rules.RoomHalfSize - Vector2.one * .4f;
            game.Hero.transform.position = corner;
            attack.GrenadeScatter = .1f;
            // 두 번째 발 직후 이미 예약된 0.5초와 나머지 각 발의 간격만큼 진행한다.
            advance(11 + (attack.GrenadeCount - 3) * Mathf.CeilToInt(attack.GrenadeShotInterval / .05f));
            var points = platform.Cast<Transform>().Where(child => child.name == "Jasper grenade")
                .Select(child => (Vector2)child.Find("Blast warning").position).ToArray();
            Require(points.Length == attack.GrenadeCount, "Crowding never delays or drops a grenade");
            Require(points.Skip(2).Any(p => Vector2.Distance(p,corner) > attack.GrenadeScatter),
                "Crowded shots use open space outside the scatter circle");
            float minimum = attack.GrenadeRadius * 2 * (1 - attack.GrenadeMaxOverlapPercent / 100);
            for (int i = 0; i < points.Length; i++)
            {
                Require(Vector2.Distance(points[i], Rules.ClampToRoom(points[i], .35f)) < .001f, "Grenade inside room");
                for (int j = 0; j < i; j++)
                    Require(Vector2.Distance(points[i],points[j]) >= minimum - .001f, "Grenade overlap limit");
            }
            attack.GrenadeScatter = scatter;
            game.Hero.transform.position = savedPosition;
        }

        static void CheckBodySweep(Dungeon game, JasperEnemy boss, JasperPhaseOne attack, Transform arena, Action<int> advance)
        {
            var home = boss.transform.position;
            var card = boss.AuthoredSprite.GetComponent<PaperCard>();
            var body = CombatBody.For(boss);
            var savedPosition = game.Hero.transform.position;
            Require(card.RenderOffset.y > 0 && !arena.Find("Pattern/Jasper sweep"), "Takeoff precedes the warning");
            game.Hero.transform.position = Rules.RoomOrigin + Vector2.down * 2;
            for (int i = 0; i < 30 && !arena.Find("Pattern/Jasper sweep"); i++) advance(1);
            var lane = arena.Find("Pattern/Jasper sweep");
            Require(lane && Mathf.Approximately(lane.position.y, game.Pos.y), "Lock the row after takeoff");
            CheckHorizontalWarning(lane.gameObject, 4.8f);
            Require(game.Cam.WorldToViewportPoint(body.Center).y > 1 && boss.transform.position == home,
                "Jasper has left the top of the screen before the warning");
            game.Hero.transform.position = savedPosition;
            bool left = false, right = false, descending = false;
            for (int i = 0; i < 120 && attack.Telegraphing; i++)
            {
                advance(1);
                if (!attack.Telegraphing) break;
                if (boss.ExcludeFromRavenTarget)
                {
                    if (left && right && boss.transform.position == home && card.RenderOffset.y > 0) descending = true;
                    continue;
                }
                Require(Mathf.Approximately(boss.transform.position.y, lane.position.y), "Body follows locked lane");
                float x = boss.transform.position.x - Rules.RoomOrigin.x;
                left |= x < -Rules.RoomHalfSize.x * .8f;
                right |= x > Rules.RoomHalfSize.x * .8f;
            }
            Require(left && right && descending && !attack.Telegraphing && boss.transform.position == home &&
                card.RenderOffset == Vector3.zero && !boss.ExcludeFromRavenTarget && !lane,
                "Jasper crosses the arena and lands at the original position");
        }

        static void CheckIdlePrefab(JasperEnemy boss)
        {
            var display = boss.GetComponent<JasperAnimation>();
            Require(display && display.enabled, "Jasper animation component");
#if WNN_SPINE
            var reference = new SerializedObject(display).FindProperty("idleSkeleton");
            var idle = reference.objectReferenceValue as Spine.Unity.SkeletonAnimation;
            var card = boss.AuthoredSprite.GetComponent<PaperCard>();
            Require(idle && idle.transform.parent == card.Visible.transform, "Idle follows the displayed body");
            var data = idle.GetComponent<Spine.Unity.SkeletonRenderer>().SkeletonDataAsset.GetSkeletonData(false);
            Require(data.FindAnimation(JasperAnimation.NormalIdle) != null &&
                data.FindAnimation(JasperAnimation.GangIdle) != null, "Both Jasper idle animations exist");
#endif
        }

        static void CheckGangIdle(Dungeon game, JasperPhaseOne attack, Scene scene)
        {
            // 임시 검사 씬에서만 소환을 멈추고, 공격 전후 살아 있는 갱단원의 수를 바꾼다.
            var prefab = attack.GangMemberPrefab;
            attack.GangMemberPrefab = null;
            var members = Object.FindObjectsByType<GangMemberAttack>(FindObjectsSortMode.None)
                .Where(m => m.gameObject.scene == scene).Select(m => m.GetComponent<Enemy>()).ToArray();
            void WaitForAttack(bool attacking)
            {
                for (int i = 0; i < 300 && attack.Telegraphing != attacking; i++)
                    attack.Tick(game, 1f, .05f);
                Require(attack.Telegraphing == attacking, "Reached requested attack state");
            }
            WaitForAttack(false);
            Require(JasperAnimation.IdleClipFor(attack) == JasperAnimation.GangIdle, "Gang idle after summoning");
            WaitForAttack(true);
            Require(JasperAnimation.IdleClipFor(attack) == null, "Attacks hide Spine even with a living gang");
            for (int i = 1; i < members.Length; i++) members[i].Hp = 0;
            WaitForAttack(false);
            Require(JasperAnimation.IdleClipFor(attack) == JasperAnimation.GangIdle, "One survivor restores gang idle");
            members[0].Hp = 0;
            Require(JasperAnimation.IdleClipFor(attack) == JasperAnimation.NormalIdle, "Last death restores normal idle");
            attack.GangMemberPrefab = prefab;
        }

        static void Require(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException("Jasper check failed: "+message);
        }

        static void CheckVisionPulse(Dungeon game)
        {
            var manager = VisionManager.ForCamera(game.Cam);
            manager.ShowPulsingIris(game.Hero, 0f, .5f, .67f, .8f);
            var canvas = GameObject.Find("Boss vision overlay");
            var material = canvas.GetComponentInChildren<UnityEngine.UI.RawImage>().material;
            float openRadius = material.GetFloat("_ClearRadius");
            float RadiusAt(float elapsed)
            {
                manager.ShowPulsingIris(game.Hero, elapsed, .5f, .67f, .8f);
                Require(Mathf.Approximately(material.GetFloat("_OverallBrightness"), .67f), "Constant overall brightness");
                return material.GetFloat("_ClearRadius");
            }
            float halfway = RadiusAt(.25f);
            Require(halfway < openRadius && halfway > .24f && Mathf.Approximately(RadiusAt(.5f), .24f) &&
                Mathf.Approximately(RadiusAt(.75f), halfway) && Mathf.Approximately(RadiusAt(1f), openRadius) &&
                Mathf.Approximately(RadiusAt(1.5f), .24f), "Half-second alternating iris");
            manager.ShowPulsingIris(game, 0f, .5f, .75f, .9f);
            manager.Release(game.Hero);
            Require(canvas.activeSelf && Mathf.Approximately(material.GetFloat("_OverallBrightness"), .75f),
                "Releasing the previous owner preserves the current pattern");
            manager.Release(game);
            Require(!canvas.activeSelf, "Finishing the pattern restores the view");
        }

        // 일반 탄환은 기존 판정을 유지하고, 제스퍼 공격만 자신·기둥을 건너뛰는지 검사한다.
        static void CheckFriendlyFire(Dungeon game)
        {
            var savedEnemies = game.Enemies.ToArray();
            var savedObstacles = Dungeon.Obstacles;
            var heroBody = CombatBody.For(game.Hero);
            var savedAnchor = heroBody.BodyAnchor;
            var savedSize = heroBody.BodySize;
            var root = new GameObject("Friendly fire checks");
            try
            {
                game.Enemies.Clear();
                Enemy AddTarget(string name, float x, bool pillar = false)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(root.transform);
                    go.transform.position = Rules.RoomOrigin + Vector2.right*x;
                    Enemy target = pillar ? go.AddComponent<JasperPillar>() : go.AddComponent<Enemy>();
                    target.Hp = target.MaxHp = 1000;
                    var anchor = new GameObject("Body").transform;
                    anchor.SetParent(go.transform);
                    anchor.position = PaperWorld.Point(go.transform.position,1);
                    var body = CombatBody.For(target);
                    body.BodyAnchor = anchor;
                    body.BodySize = Vector3.one*.5f;
                    game.Enemies.Add(target);
                    return target;
                }
                var source = AddTarget("Jasper source",0);
                var pillar = AddTarget("Protected pillar",1,true);
                var enemy = AddTarget("Gang target",3);
                var second = AddTarget("Second target",4);
                var heroAnchor = new GameObject("Hunter body").transform;
                heroAnchor.SetParent(root.transform);
                heroAnchor.position = PaperWorld.Point(Rules.RoomOrigin+Vector2.right*5,1);
                heroBody.BodyAnchor = heroAnchor;
                heroBody.BodySize = Vector3.one*.5f;
                var helper = typeof(JasperPhaseOne).Assembly.GetType("WesternLemegeton.JasperHitArea");
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
                var canHit = (Func<Enemy,Enemy,bool>)Delegate.CreateDelegate(typeof(Func<Enemy,Enemy,bool>),helper.GetMethod("CanHit",flags));
                Func<Enemy,bool> filter = target => canHit(target,source);
                Vector3 from = PaperWorld.Point(Rules.RoomOrigin,1), to = from+Vector3.right*8;
                Require(ProjectileSpace.Sweep(game,from,to,true,.1f,out _,out var victim,out bool hunter,enemyFilter:filter) &&
                    victim==enemy && !hunter,"Feather skips source and pillar and hits nearer enemy");
                Require(ProjectileSpace.Sweep(game,from,to,true,.1f,out _,out victim,out hunter) &&
                    hunter && !victim,"Ordinary hostile bullets still ignore enemies");
                enemy.gameObject.SetActive(false); second.gameObject.SetActive(false);
                Require(ProjectileSpace.Sweep(game,from,to,true,.1f,out _,out victim,out hunter,enemyFilter:filter) &&
                    hunter && !victim,"Feather can still hit hunter past protected objects");
                enemy.gameObject.SetActive(true); second.gameObject.SetActive(true);
                Dungeon.Obstacles = new[] {new Rect(Rules.RoomOrigin.x+2,Rules.RoomOrigin.y-1,.3f,2)};
                Require(ProjectileSpace.Sweep(game,from,to,true,.1f,out _,out victim,out hunter,enemyFilter:filter) &&
                    !hunter && !victim,"Walls block friendly fire before targets");
                var struck = new System.Collections.Generic.HashSet<Enemy>();
                var damage = helper.GetMethod("DamageEnemies",flags);
                Func<Vector2,bool> all = _ => true;
                damage.Invoke(null,new object[] {game,source,10f,all,struck});
                damage.Invoke(null,new object[] {game,source,10f,all,struck});
                Require(source.Hp==1000 && pillar.Hp==1000 && enemy.Hp==990 && second.Hp==990,
                    "Area hits each enemy once while protecting source and pillars");
            }
            finally
            {
                heroBody.BodyAnchor = savedAnchor; heroBody.BodySize = savedSize;
                game.Enemies.Clear(); game.Enemies.AddRange(savedEnemies);
                Dungeon.Obstacles = savedObstacles;
                Object.DestroyImmediate(root);
            }
        }

        static void CheckRangedBurst(Dungeon game, JasperEnemy boss, JasperPhaseOne attack, Transform arena,
            Func<Bullet[]> sceneFeathers)
        {
            var saved = game.Hero.transform.position;
            int savedCount = attack.RangedFeatherCount;
            float savedInterval = attack.RangedFeatherInterval;
            // 검사 인스턴스에서만 기본값과 다른 4발, 0.02초 간격을 사용한다.
            attack.RangedFeatherCount = 4;
            attack.RangedFeatherInterval = .02f;
            var earlier = sceneFeathers();
            Bullet[] Burst() => sceneFeathers().Except(earlier).ToArray();
            // 공격 사이에 접근하지 못하도록 이동 배율을 0으로 두고 먼 쪽 벽에 헌터를 둔다.
            float side = boss.transform.position.x > Rules.RoomOrigin.x ? -1 : 1;
            game.Hero.transform.position = Rules.RoomOrigin + Vector2.right * (side * (Rules.RoomHalfSize.x - 1));
            for (int i = 0; i < 120 && !arena.Find("Pattern/Feather burst aim"); i++) attack.Tick(game, 0, .05f);
            var sight = arena.Find("Pattern/Feather burst aim");
            var first = Burst();
            Require(sight && first.Length == 1, "First ranged feather fires immediately");
            Vector3 heading = first[0].WorldVelocity;
            game.Hero.transform.position += Vector3.up * 2;
            attack.Tick(game, 0, .05f);
            var shots = Burst();
            Require(shots.Length == 3 && sight.position == CombatBody.For(game.Hero).Center,
                "Two additional shots in 50 ms at the configured 20 ms interval");
            Require(first[0].WorldVelocity == heading && shots.Any(b => Vector3.Angle(b.WorldVelocity,heading) > 1),
                "New feathers adjust aim while earlier feathers keep their heading");
            attack.Tick(game, 0, .01f);
            shots = Burst();
            Require(shots.Length == attack.RangedFeatherCount && !sight && shots.All(b => b.HomingDegreesPerSecond == 0 &&
                Mathf.Abs(b.WorldVelocity.y) < .0001f), "Configured non-homing burst finishes at 60 ms");
            attack.RangedFeatherCount = savedCount;
            attack.RangedFeatherInterval = savedInterval;
            game.Hero.transform.position = saved;
        }

        static void CheckLaserFan(Transform pattern, JasperPhaseOne attack, bool firing, float progress)
        {
            var lines = pattern.GetComponentsInChildren<LineRenderer>();
            var beams = lines.Where(l => l.name == "Diagonal laser").OrderBy(l => l.GetPosition(0).x).ToArray();
            var warnings = lines.Where(l => l.name == "Laser warning").OrderBy(l => l.GetPosition(0).x).ToArray();
            Require(beams.Length == attack.LaserCount && warnings.Length == beams.Length, "Configured laser and warning count");
            // 왼쪽 끝부터 간격을 더하며 실제 예고선의 각도를 확인한다.
            float span = (beams.Length - 1) * attack.LaserAngleStep;
            if (beams.Length % 2 == 0) span += attack.LaserCenterGap - attack.LaserAngleStep;
            float scale = span > 178f ? 178f / span : 1f;
            float expected = -span * .5f;
            for (int i = 0; i < beams.Length; i++)
            {
                var start = beams[i].GetPosition(0);
                var floor = warnings[i].GetPosition(0);
                var end = warnings[i].GetPosition(1);
                var delta = end - floor;
                float degrees = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                Require(warnings[i].enabled && beams[i].enabled == firing, "Warning before simultaneous fire");
                Require(Mathf.Approximately(beams[i].startWidth, attack.LaserVisualWidth) &&
                    Mathf.Approximately(beams[i].endWidth, attack.LaserVisualWidth) &&
                    Mathf.Approximately(warnings[i].startWidth, attack.LaserHitWidth) &&
                    Mathf.Approximately(warnings[i].endWidth, attack.LaserHitWidth), "Independent laser and damage strip widths");
                Require(start.y > floor.y && ProjectileSpace.Ground(start) == ProjectileSpace.Ground(floor) &&
                    beams[i].GetPosition(1) == end, "Airborne laser matches its ground warning");
                // 12시에서 시작해 왼쪽은 반시계, 오른쪽과 홀수 중앙 줄은 시계 방향으로 돈다.
                float side = i * 2 < beams.Length - 1 ? -1f : 1f;
                float target = side * (180f - Mathf.Abs(expected * scale));
                Require(delta.sqrMagnitude > 0 && Mathf.Abs(Mathf.DeltaAngle(degrees, target * progress)) < .01f,
                    "Northward start, mirrored rotation and fixed final angles");
                expected += (i + 1) * 2 == beams.Length ? attack.LaserCenterGap : attack.LaserAngleStep;
            }
        }

        static void CheckHorizontalWarning(GameObject lane,float width)
        {
            var marker=lane.transform;
            Require(Mathf.Abs(marker.right.y)<.001f && Mathf.Approximately(marker.localScale.x,Rules.RoomHalfSize.x*2) &&
                Mathf.Approximately(marker.localScale.y,width) && Mathf.Approximately(marker.position.x,Rules.RoomOrigin.x),
                "Andras lane spans the room horizontally");
        }
    }
}
