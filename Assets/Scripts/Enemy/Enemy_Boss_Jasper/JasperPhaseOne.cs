using System.Collections.Generic;
using UnityEngine;

namespace WesternLemegeton
{
    public enum JasperPhase { Perched, Descending, Ground }
    public enum JasperMotionState { Idle, Move, Attack, Descend, Groggy, Death }

    public sealed partial class JasperPhaseOne : EnemyAttackModule
    {
        [Header("전장과 기둥")]
        [Min(0)] public float WallOffset = .75f;
        [Min(1)] public float PillarHealth = 60;
        public Enemy GangMemberPrefab;
        [Min(.1f)] public float SummonInterval = 14;
        [Min(.1f)] public float SummonSpacing = .65f;
        [Header("1페이즈 패턴")]
        [Min(.1f)] public float PatternRest = 1.25f;
        [Min(1)] public int GrenadeCount = 7;
        [Tooltip("유탄 난사 시작부터 첫 발까지, 이후 다음 유탄을 발사할 때까지의 대기 시간(초)")]
        [Min(.01f)] public float GrenadeShotInterval = .32f;
        [Min(0)] public float GrenadeDamage = 22;
        [Min(.1f)] public float GrenadeRadius = 1.6f;
        [Min(.1f)] public float GrenadeScatter = 3.5f;
        // 폭발 지름 기준 허용 겹침률. 0은 겹침 금지, 100은 제한 없음.
        [Range(0,100)] public float GrenadeMaxOverlapPercent = 35f;
        [Tooltip("유탄 한 발마다 이 범위에서 비행 속도를 뽑는다 (유닛/초).")]
        public Vector2 GrenadeSpeedRange = new Vector2(7,14);
        [Min(.05f)] public float FeatherWarningTime = .35f;
        [Min(0)] public float FeatherDamage = 10;
        [Min(.1f)] public float FeatherSpeed = 8;
        [Min(.1f)] public float FastFeatherSpeed = 13;
        [Min(.1f)] public float FeatherScale = 2;
        [Min(1)] public float FeatherHealth = 20;
        [Tooltip("기존 3발 일제사격의 초당 유도 각도입니다. 2페이즈 원거리 깃털은 항상 직진합니다.")]
        [Min(0)] public float FeatherHomingDegrees = 90;
        // 두 페이즈 모두 발사 순간부터 이 시간까지 생존합니다.
        [Min(.01f)] public float FeatherLifetime = 5f;
        [Min(0)] public float SweepDamage = 24;

        public JasperPhase Phase { get; private set; }
        // 페이즈는 전투 규칙을 결정하고, Motion은 지금 보여 줄 동작만 나타낸다.
        public JasperMotionState Motion { get; private set; }
        public bool IsPerchedIdle => field != null && Phase == JasperPhase.Perched &&
            Motion == JasperMotionState.Idle && owner && !owner.Dead;
        // 이 인스턴스가 직접 소환한 갱단원만 센다. 대기열에 등록한 첫 프레임에도 확인할 수 있다.
        public bool HasLivingGang => gang.Exists(member => member && !member.Dead && member.gameObject.activeInHierarchy);
        public int BrokenPillars { get; private set; }
        public override bool Telegraphing => pattern != null;
        public override float AttackPower => Phase == JasperPhase.Ground ? TailDamage : GrenadeDamage;
        public override float AttackRange => float.PositiveInfinity;
        Enemy owner;
        CombatBody body;
        JasperField field;
        JasperView view;
        JasperBlind blind;
        PaperCard art;
        Vector3 baseOffset;
        Vector2 perch, landing;
        Color normalTint;
        Dungeon game;
        readonly List<Enemy> gang = new List<Enemy>();
        readonly List<JasperGrenade> activeGrenades = new List<JasperGrenade>();
        IEnumerator<float> pattern;
        float wait, dt, summonTimer;
        int rotation, summonsLeft;
        bool showPillarGoal, trueGroggyUsed, fakeGroggyUsed, inGroggy;
        const float DeckHeight = 1.1f;
        const float ApparitionHeight = DeckHeight + 1.6f;
        const float SweepHeight = 1.1f;
        Vector2 ApparitionHome => perch + Vector2.right * 3f;
        // PaperCard는 원본 스프라이트 순서의 10배로 그린다. 월드 예고선도 같은 전경 순서를 쓴다.
        const int FeatherSpriteOrder = 1200;
        Vector2 Position => transform.position;

        public override void Initialize(Enemy enemy)
        {
            DisposeArena();
            owner = enemy;
            game = Dungeon.I;
            body = CombatBody.For(enemy);
            art = enemy.AuthoredSprite.GetComponent<PaperCard>();
            baseOffset = art ? art.RenderOffset : Vector3.zero;
            normalTint = enemy.AuthoredSprite.color;
            Vector2 center = Rules.RoomOrigin, half = Rules.RoomHalfSize;
            perch = center + Vector2.up * (half.y + WallOffset);
            landing = Rules.OutsideCover(center + Vector2.up * half.y * .5f, .7f);
            bool startOnGround = enemy is JasperEnemy jasper && jasper.StartingOnGround;
            field = new JasperField(enemy);
            view = GetComponent<JasperView>();
            blind = GetComponent<JasperBlind>();
            BrokenPillars = rotation = summonsLeft = 0;
            trueGroggyUsed = fakeGroggyUsed = inGroggy = false;
            Motion = JasperMotionState.Idle;
            showPillarGoal = !startOnGround;
            wait = PatternRest;
            owner.Dying += OwnerDied;
            if (startOnGround)
            {
                EnterGroundPhase(Position);
                return;
            }

            Phase = JasperPhase.Perched;
            body.BeyondNorthWall = true;
            transform.position = perch;
            Lift(DeckHeight);
            field.BuildPlatform(half, perch);
            field.MoveApparition(ApparitionHome, ApparitionHeight);
            for (int i=0; i<4; i++)
            {
                var pillar = JasperField.Group("Jasper pillar " + (i+1), field.Platform).gameObject.AddComponent<JasperPillar>();
                var feet = center + new Vector2(half.x * ((i + .5f)/4*2 - 1),half.y - 1.1f);
                pillar.Build(this,feet,PillarHealth);
                game.QueueEnemy(pillar);
            }
            if (view && view.isActiveAndEnabled) view.Begin(game.Cam,perch,DeckHeight + 4,center,half);
            summonTimer = SummonInterval;
        }

        internal void PillarBroken()
        {
            if (Phase != JasperPhase.Perched) return;
            BrokenPillars++;
            if (BrokenPillars < 3) game.Tell($"북벽 기둥 파괴 {BrokenPillars}/3");
        }

        public override bool Tick(Dungeon dungeon, float speedMultiplier, float deltaTime)
        {
            if (field == null || !dungeon.Hero || dungeon.Hero.Hp <= 0 || deltaTime <= 0) return true;
            dt = deltaTime;
            if (Phase == JasperPhase.Perched)
            {
                if (showPillarGoal) { game.Tell("북벽의 기둥 3개를 파괴하세요."); showPillarGoal = false; }
                transform.position = perch;
                if (BrokenPillars >= 3) BeginDescent();
                else
                {
                    field.FlapWings(dt);
                    TickSummons();
                }
            }
            else if (Phase == JasperPhase.Ground)
            {
                if (blind && blind.isActiveAndEnabled) blind.Tick(dt);
                if (!inGroggy && ((!trueGroggyUsed && owner.Hp <= 400) || (!fakeGroggyUsed && owner.Hp <= 200)))
                {
                    bool fake = trueGroggyUsed;
                    if (fake) fakeGroggyUsed = true; else trueGroggyUsed = true;
                    EndPattern();
                    inGroggy = true;
                    Motion = JasperMotionState.Groggy;
                    pattern = Groggy(fake);
                    wait = 0;
                }
                if (pattern == null)
                {
                    Vector2 before = Position;
                    if (Vector2.Distance(before,dungeon.Pos) > TailRange*.65f)
                    {
                        Vector2 next = Vector2.MoveTowards(before,dungeon.Pos,ApproachSpeed * speedMultiplier * dt);
                        transform.position = Rules.ResolveObstacles(before,next,.7f);
                    }
                    Motion = Position != before ? JasperMotionState.Move : JasperMotionState.Idle;
                }
            }
            wait -= dt;
            if (wait > 0) return true;
            if (pattern == null)
            {
                Motion = JasperMotionState.Attack;
                pattern = Phase == JasperPhase.Perched ? NextWallAttack() : NextGroundAttack();
                rotation++;
            }
            if (pattern.MoveNext()) wait = pattern.Current;
            else { EndPattern(); wait = PatternRest; }
            return true;
        }

        IEnumerator<float> NextWallAttack()
        {
            switch (rotation % 3)
            {
                case 0: return Grenades();
                case 1: return Feathers(false);
                default: return Sweep(false);
            }
        }

        IEnumerator<float> Grenades()
        {
            float slow = Mathf.Max(.1f,Mathf.Min(GrenadeSpeedRange.x,GrenadeSpeedRange.y));
            float fast = Mathf.Max(slow,Mathf.Max(GrenadeSpeedRange.x,GrenadeSpeedRange.y));
            for (int i=0; i<GrenadeCount; i++)
            {
                yield return Mathf.Max(.01f, GrenadeShotInterval);
                Vector2 goal = ChooseGrenadeTarget(game.Pos);
                activeGrenades.Add(JasperGrenade.Launch(field.Platform, body.Muzzle, goal, GrenadeRadius,
                    GrenadeDamage, CrowdControl, Random.Range(slow,fast), owner));
            }
        }

        Vector2 ChooseGrenadeTarget(Vector2 center)
        {
            activeGrenades.RemoveAll(g => !g || !g.gameObject.activeInHierarchy);
            float spacing = 1f - Mathf.Clamp01(GrenadeMaxOverlapPercent * .01f);
            // 먼저 기존 산포 원 안에서 발사 순간의 헌터 위치를 기준으로 무작위 착탄점을 찾는다.
            for (int i = 0; i < 64; i++)
            {
                Vector2 point = center + Random.insideUnitCircle * GrenadeScatter;
                if ((Rules.ClampToRoom(point,.35f) - point).sqrMagnitude > .000001f) continue;
                if (GrenadeClearance(point, spacing) >= 0) return point;
            }

            // 빈자리가 없으면 산포 원 밖까지 넓힌다. 같은 거리에서는 다른 유탄과 가장 멀리 떨어진 쪽을 쓴다.
            Vector2 best = Rules.ClampToRoom(center, .35f);
            float bestGap = GrenadeClearance(best, spacing);
            float limit = Vector2.Distance(center, Rules.RoomOrigin) + Rules.RoomHalfSize.magnitude;
            float step = Mathf.Max(.25f, GrenadeRadius * .5f, limit / 64f);
            for (float distance = step; bestGap < 0 && distance <= limit + step; distance += step)
            {
                for (int angle = 0; angle < 360; angle += 10)
                {
                    Vector2 candidate = Rules.ClampToRoom(center + Unit(angle) * distance, .35f);
                    float gap = GrenadeClearance(candidate, spacing);
                    if (gap <= bestGap) continue;
                    best = candidate;
                    bestGap = gap;
                }
            }
            // 방 전체가 포화된 경우에도 발사를 늦추지 않고 겹침이 가장 적은 후보를 선택한다.
            return best;
        }

        float GrenadeClearance(Vector2 point, float spacing)
        {
            float gap = float.PositiveInfinity;
            foreach (var grenade in activeGrenades)
                gap = Mathf.Min(gap, grenade.Clearance(point, GrenadeRadius, spacing));
            return gap;
        }

        float GroundFeatherSpeed => Mathf.Max(FeatherSpeed + .1f, FastFeatherSpeed);

        // 깃털의 외형과 피격체는 공통으로 만들고, 유도 여부는 발사 패턴이 정한다.
        Bullet LaunchFeather(Vector3 origin, Vector3 velocity, float homingDegrees)
        {
            float lifetime = Mathf.Max(.01f, FeatherLifetime);
            var shot = Bullet.SpawnWorld(origin,velocity,FeatherDamage,true,lifetime,
                crowdControl:CrowdControl,fromNorthWall:Phase == JasperPhase.Perched);
            var sprite = shot.GetComponent<SpriteRenderer>();
            sprite.sortingOrder = FeatherSpriteOrder;
            sprite.sprite = JasperGrenade.FeatherSprite;
            sprite.color = JasperField.Feather;
            shot.transform.localScale = new Vector3(.8f,.3f,1) * Mathf.Max(.1f, FeatherScale);
            shot.HomingDegreesPerSecond = Mathf.Max(0, homingDegrees);
            Enemy source = owner;
            shot.EnemyHitFilter = targetEnemy => JasperHitArea.CanHit(targetEnemy,source);
            JasperFeatherTarget.Create(shot, FeatherHealth, FeatherScale);
            return shot;
        }

        IEnumerator<float> Feathers(bool fast)
        {
            var directions = new Vector3[3];
            LineRenderer[] guides = null;
            if (!fast)
            {
                guides = new LineRenderer[directions.Length];
                for (int i=0;i<guides.Length;i++)
                {
                    guides[i] = field.Beam("Feather trajectory",.13f,Ink.Red);
                    guides[i].sortingOrder = FeatherSpriteOrder*10;
                }
            }
            for (int volley=0; volley<4; volley++)
            {
                Vector3 target = CombatBody.For(game.Hero).Center;
                Vector3 origin = body.Muzzle;
                // 발판 높이와 관계없이 이 일제사격의 예고·비행·피격 검사를 헌터 몸통의 수평면에 맞춘다.
                origin.y = target.y;
                Vector3 delta = target-origin;
                Vector3 aim = delta.sqrMagnitude > .000001f ? delta.normalized : Vector3.back;
                float speed = fast ? GroundFeatherSpeed : FeatherSpeed;
                float reach = Rules.RoomHalfSize.magnitude*2 + WallOffset + 5;
                for (int i=0;i<directions.Length;i++)
                {
                    Vector3 dir = Quaternion.AngleAxis((i-1)*13,Vector3.up)*aim;
                    directions[i] = dir;
                    if (guides != null)
                    {
                        float travel = ProjectileSpace.WallDistance(new Ray(origin,dir),reach,.125f,origin.z);
                        var guide = guides[i];
                        guide.enabled = true;
                        guide.SetPosition(0,origin);
                        guide.SetPosition(1,origin+dir*travel);
                    }
                }
                if (guides != null)
                {
                    yield return FeatherWarningTime;
                    foreach (var guide in guides) guide.enabled = false;
                }
                foreach (Vector3 direction in directions)
                    LaunchFeather(origin, direction * speed, FeatherHomingDegrees);
                yield return fast ? .65f : Mathf.Max(.05f,.65f-FeatherWarningTime);
            }
        }

        // 1페이즈는 환영만, 2페이즈는 본체가 같은 방식으로 예고한 가로 구간을 통과한다.
        IEnumerator<float> Sweep(bool useBody)
        {
            // 1페이즈는 환영만 움직이고, 2페이즈는 제스퍼 본체가 같은 경로로 비행한다.
            Vector2 home = useBody ? Position : ApparitionHome;
            float restHeight = useBody ? 0f : ApparitionHeight;
            for (float t = 0; t < 1;)
            {
                t = Mathf.Min(1, t + dt / Mathf.Max(.05f, SweepTakeoffTime));
                MoveFlyer(useBody, home, restHeight + AboveScreenHeight(useBody) * t);
                yield return 0;
            }

            // 화면 위로 사라진 뒤에만 헌터가 있는 줄을 확정한다.
            float width = useBody ? 4.8f : 2.6f;
            JasperHitArea.SweepLane(Rules.RoomOrigin, Rules.RoomHalfSize, game.Pos.y, width, Random.value < .5f,
                out var from, out var to);
            Vector2 direction = (to-from).normalized;
            float length = Vector2.Distance(from,to);
            var warning = field.Strip(useBody ? "Jasper sweep" : "Andras sweep",from,to,width,JasperField.Warning);
            float leadTime = useBody ? 1f : 2f;
            for (float elapsed=0;elapsed<leadTime;)
            {
                elapsed = Mathf.Min(leadTime,elapsed+dt);
                MoveFlyer(useBody, home, restHeight + AboveScreenHeight(useBody));
                yield return 0;
            }
            using (var entry = FlyPastEdge(from, -direction, true, useBody))
                while (entry.MoveNext()) yield return entry.Current;
            warning.color = new Color(.72f,.24f,.94f,.28f);
            float duration = length / (useBody ? 36 : 23);
            Vector2 last = from;
            bool struck = false;
            var struckEnemies = new HashSet<Enemy>();
            for (float t=0; t<duration;)
            {
                t = Mathf.Min(duration,t+dt);
                Vector2 next = Vector2.Lerp(from,to,t/duration);
                MoveFlyer(useBody, next, SweepHeight);
                if (!struck && JasperHitArea.Strip(game.Pos,last-direction*.25f,direction,(next-last).magnitude+.5f,width))
                { game.Hero.Hurt(SweepDamage,CrowdControl); struck = true; }
                JasperHitArea.DamageEnemies(game,owner,SweepDamage,
                    p => JasperHitArea.Strip(p,last-direction*.25f,direction,(next-last).magnitude+.5f,width),struckEnemies);
                last = next;
                yield return 0;
            }
            warning.gameObject.SetActive(false);
            using (var exit = FlyPastEdge(to, direction, false, useBody))
                while (exit.MoveNext()) yield return exit.Current;

            // 반대편 화면 밖에서 출발점 위로 돌아온 다음 대기 높이까지 내려온다.
            MoveFlyer(useBody, home, restHeight);
            float height = AboveScreenHeight(useBody);
            MoveFlyer(useBody, home, restHeight + height);
            yield return 0;
            for (float t = 0; t < 1;)
            {
                t = Mathf.Min(1, t + dt / Mathf.Max(.05f, SweepLandingTime));
                MoveFlyer(useBody, home, restHeight + height * (1 - Mathf.SmoothStep(0, 1, t)));
                yield return 0;
            }
        }

        void TickSummons()
        {
            if (!GangMemberPrefab) return;
            summonTimer -= dt;
            if (summonTimer > 0) return;
            if (summonsLeft == 0) summonsLeft = Random.Range(3,6);
            Vector2 half = Rules.RoomHalfSize - Vector2.one*.75f;
            int side = Random.Range(0,4);
            Vector2 edge = side<2 ? new Vector2(side==0 ? -half.x : half.x, Random.Range(-half.y,half.y))
                : new Vector2(Random.Range(-half.x,half.x), side==2 ? -half.y : half.y);
            Vector2 at = Rules.OutsideCover(Rules.RoomOrigin + edge,.5f);
            Enemy member = Instantiate(GangMemberPrefab,at,Quaternion.identity);
            SceneOwnership.Follow(member.gameObject,owner.gameObject);
            member.Init(GangMemberPrefab.Kind,game.Room);
            game.QueueEnemy(member, suppressLoot: true);
            gang.RemoveAll(e => !e || e.Dead);
            gang.Add(member);
            summonTimer = --summonsLeft == 0 ? SummonInterval : SummonSpacing;
        }

        void BeginDescent()
        {
            EndPattern();
            field.HideApparition();
            Phase = JasperPhase.Descending;
            Motion = JasperMotionState.Descend;
            field.Platform.gameObject.SetActive(false);
            foreach (var pillar in field.Platform.GetComponentsInChildren<JasperPillar>(true)) pillar.Hp = 0;
            if (view) view.Release();
            game.Tell("발판이 무너집니다. 제스퍼가 내려옵니다!");
            pattern = Descend();
            wait = 0;
        }

        IEnumerator<float> Descend()
        {
            for (float t=0;t<1;)
            {
                t = Mathf.Min(1,t+dt);
                transform.position = Vector2.Lerp(perch,landing,Mathf.SmoothStep(0,1,t));
                Lift(DeckHeight*(1-t) + Mathf.Sin(t*Mathf.PI)*2);
                yield return 0;
            }
            EnterGroundPhase(landing);
        }

        void EnterGroundPhase(Vector2 position)
        {
            transform.position = position;
            Lift(0);
            body.BeyondNorthWall = false;
            Phase = JasperPhase.Ground;
            rotation = 0;
            if (blind) blind.Begin(game.Cam);
        }

        void Lift(float height)
        {
            if (art) art.RenderOffset = baseOffset + Vector3.up * height;
        }

        void LateUpdate()
        {
            if (field != null && Phase == JasperPhase.Perched) transform.position = perch;
        }

        void EndPattern()
        {
            pattern?.Dispose();
            pattern = null;
            Motion = JasperMotionState.Idle;
            inGroggy = false;
            if (field != null) field.ResetPattern();
            if (owner && owner.AuthoredSprite) owner.AuthoredSprite.color = normalTint;
            Lift(Phase == JasperPhase.Perched ? DeckHeight : 0);
        }

        void OwnerDied(Enemy _)
        {
            Motion = JasperMotionState.Death;
            DisposeArena();
        }
        void OnDisable() => DisposeArena();
        public override void Cancel()
        {
            // Brain만 꺼진 동안에는 타이머도 정지한다. 보스가 방을 떠나면 전장 전체를 정리한다.
            if (!gameObject.activeInHierarchy) DisposeArena();
        }

        void DisposeArena()
        {
            if (owner) owner.Dying -= OwnerDied;
            if (view) view.Release();
            if (blind) blind.Release();
            pattern?.Dispose();
            pattern = null;
            if (field != null && field.Root)
            {
                foreach (var pillar in field.Root.GetComponentsInChildren<JasperPillar>(true)) pillar.Hp = 0;
                JasperField.Remove(field.Root.gameObject);
            }
            field = null;
            activeGrenades.Clear();
            foreach (var member in gang)
                if (member) { member.Hp = 0; JasperField.Remove(member.gameObject); }
            gang.Clear();
            Lift(0);
        }
    }
}
