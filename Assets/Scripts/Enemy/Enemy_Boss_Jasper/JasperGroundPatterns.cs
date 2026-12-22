using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace WesternLemegeton
{
    public sealed partial class JasperPhaseOne
    {
        [Header("2페이즈")]
        [Min(0)] public float ApproachSpeed = 3.2f;
        [Min(.2f)] public float TailRange = 4.5f;
        [Range(10,360)] public float TailDegrees = 150;
        [Min(0)] public float TailDamage = 25;

        [Header("날아오기 · 1페이즈 환영 / 2페이즈 본체")]
        [Min(.05f)] public float SweepTakeoffTime = .25f;
        [Min(.05f)] public float SweepLandingTime = .35f;

        [Header("2페이즈 · 원거리 깃털")]
        [Tooltip("헌터가 근접 범위 밖에 있을 때 한 번의 연사로 발사하는 직선 깃털의 총 개수입니다.")]
        [Min(1)] public int RangedFeatherCount = 7;
        [Tooltip("깃털 한 발과 다음 발 사이의 시간(초)입니다. 첫 발은 즉시 발사합니다.")]
        [Min(.001f)] public float RangedFeatherInterval = .01f;

        [Header("2페이즈 · 꼬리깃 레이저")]
        [Tooltip("레이저 총 개수입니다. 짝수는 중앙을 비우고, 홀수는 중앙에 한 줄을 쏩니다.")]
        [Range(1,32)] public int LaserCount = 6;
        [Tooltip("짝수일 때 회전이 끝난 뒤 중앙 두 줄 사이의 각도(°)입니다. 40이면 6시 방향에서 좌우 20°에 멈춥니다.")]
        [Range(.1f,178f)] public float LaserCenterGap = 40f;
        [Tooltip("회전이 끝난 뒤 같은 쪽 레이저 사이의 각도(°)입니다. 홀수는 중앙부터 적용하고, 바깥쪽이 89°를 넘으면 전체 각도를 비례 축소합니다.")]
        [Range(.1f,89f)] public float LaserAngleStep = 15f;
        [Tooltip("공중에서 발사되는 레이저의 굵기입니다. 피해 판정에는 영향을 주지 않습니다.")]
        [Min(.01f)] public float LaserVisualWidth = .36f;
        [Tooltip("바닥 예고선과 실제 피격 영역의 전체 폭입니다. 중심선 좌우에 절반씩 적용됩니다.")]
        [Min(.01f)] public float LaserHitWidth = .48f;
        [Min(0)] public float LaserDamage = 18;
        [Tooltip("패턴 시작 시 방 중앙까지 점프하는 시간(초)입니다.")]
        [Min(.1f)] public float LaserJumpTime = .9f;
        [Tooltip("점프의 최고 높이입니다. 레이저 발사 높이보다 낮게 설정하면 발사 높이까지 올라갑니다.")]
        [Min(.1f)] public float LaserJumpHeight = 5.5f;
        [Tooltip("중앙에 도착한 뒤 예고와 발사 중에 유지하는 높이입니다.")]
        [Min(.1f)] public float LaserHeight = 3;
        [FormerlySerializedAs("LaserCrossingTime")]
        [Tooltip("방 중앙에서 12시 방향으로 발사한 레이저가 좌우의 최종 각도까지 회전하는 시간(초)입니다.")]
        [Min(.1f)] public float LaserSweepTime = 4;
        [Tooltip("회전이 끝난 뒤 최종 각도에서 피해를 주며 유지하는 시간(초)입니다.")]
        [Min(0)] public float LaserHoldTime = .5f;

        [Header("2페이즈 · 다리 내려찍기")]
        [Min(0)] public float StompDamage = 40;
        [Min(.2f)] public float StompRadius = 2;
        [Min(.1f)] public float WaveTravel = 3.5f;
        [Min(0)] public float WaveDamage = 10;

        IEnumerator<float> NextGroundAttack()
        {
            // 특수 패턴의 순서는 유지하고, 일반 공격을 고를 때만 근접 거리를 확인한다.
            int turn = rotation % 8;
            switch (turn)
            {
                case 3: return BodySweep();
                case 5: return Lasers();
                case 7: return Stomps();
            }
            if (Vector2.Distance(Position, game.Pos) > TailRange) return StraightFeatherBurst();
            return turn == 1 ? Feathers(true) : Tail(false);
        }

        internal bool AboveArena { get; private set; }
        readonly Plane[] flightPlanes = new Plane[6];
        bool ravenExcludedBeforeFlight;

        // 이륙·예고·착륙 중에는 지상에 남은 논리 좌표를 공격 대상으로 삼지 않는다.
        void SetAboveArena(bool above)
        {
            AboveArena = above;
            if (owner) owner.ExcludeFromRavenTarget = above || ravenExcludedBeforeFlight;
        }

        IEnumerator<float> BodySweep()
        {
            Vector3 home = transform.position;
            ravenExcludedBeforeFlight = owner.ExcludeFromRavenTarget;
            // 본체와 별도로 그려지는 그림자·체력바·성흔 표시를 출발점에 남기지 않는다.
            var hidden = new List<PaperCard>();
            foreach (var card in GetComponentsInChildren<PaperCard>(true))
            {
                if (card == art || card.OverrideHidden) continue;
                card.OverrideHidden = true;
                hidden.Add(card);
            }
            try
            {
                SetAboveArena(true);
                using (var sweep = Sweep(true))
                    while (sweep.MoveNext()) yield return sweep.Current;
            }
            finally
            {
                // 그로기·사망·전장 해제 때문에 열거자가 중단되어도 원래 자리와 표시 상태를 복원한다.
                transform.position = home;
                Lift(0);
                SetAboveArena(false);
                foreach (var card in hidden) if (card) card.OverrideHidden = false;
            }
        }

        // 카메라의 위쪽(3) 또는 좌우(0, 1) 경계 너머로 스프라이트 전체가 빠지는 거리를 구한다.
        float DistanceOffscreen(Vector3 center, Vector3 outward, int planeIndex, bool useBody)
        {
            if (!game.Cam) return Rules.RoomHalfSize.magnitude + 4;
            GeometryUtility.CalculateFrustumPlanes(game.Cam, flightPlanes);
            Plane plane = flightPlanes[planeIndex];
            // 환영은 회전 중인 날개 끝까지 화면 밖으로 나가도록 여유를 둔다.
            float extent = useBody ? owner.AuthoredSprite.bounds.extents.magnitude + .5f : 2.25f;
            float projection = -Vector3.Dot(plane.normal, outward);
            if (projection <= .001f) return Rules.RoomHalfSize.magnitude + 4;
            return Mathf.Max(0, (plane.GetDistanceToPoint(center) + extent) / projection);
        }

        float AboveScreenHeight(bool useBody)
        {
            if (!useBody) return DistanceOffscreen(PaperWorld.Point(ApparitionHome, ApparitionHeight), Vector3.up, 3, false);
            // 현재 상승량을 뺀 지상 기준점에서 다시 계산해 카메라가 움직여도 높이가 누적되지 않는다.
            Vector3 ground = body.Center - (art ? art.RenderOffset - baseOffset : Vector3.zero);
            return DistanceOffscreen(ground, Vector3.up, 3, true);
        }

        void MoveFlyer(bool useBody, Vector2 point, float height)
        {
            if (useBody)
            {
                transform.position = point;
                Lift(height);
            }
            else field.MoveApparition(point, height);
        }

        IEnumerator<float> FlyPastEdge(Vector2 edge, Vector2 outward, bool entering, bool useBody)
        {
            // 방 경계가 화면 안에 있는 경우에도 양옆에서 자연스럽게 진입·퇴장한다. 이 구간에는 피해가 없다.
            MoveFlyer(useBody, edge, SweepHeight);
            Vector3 center = useBody ? body.Center : PaperWorld.Point(edge, SweepHeight);
            float extra = DistanceOffscreen(center, ProjectileSpace.Direction(outward), outward.x < 0 ? 0 : 1, useBody);
            Vector2 outside = edge + outward * extra;
            if (useBody && entering) SetAboveArena(false);
            for (float t = 0; t < 1 && extra > .001f;)
            {
                t = Mathf.Min(1, t + dt / Mathf.Min(.15f, extra / 36f));
                MoveFlyer(useBody, Vector2.Lerp(edge, outside, entering ? 1 - t : t), SweepHeight);
                yield return 0;
            }
            if (useBody && !entering) SetAboveArena(true);
        }

        IEnumerator<float> StraightFeatherBurst()
        {
            // 연사 도중 설정을 바꿔도 진행 중인 공격은 시작할 때 읽은 값으로 마친다.
            int count = Mathf.Max(1, RangedFeatherCount);
            double interval = Mathf.Max(.001f, RangedFeatherInterval);
            var hunter = CombatBody.For(game.Hero);
            var sight = field.Arc("Feather burst aim", game.Pos, .32f, 0, 360, Ink.Red);
            sight.sortingOrder = FeatherSpriteOrder * 10;
            sight.startWidth = sight.endWidth = .05f;
            Vector3 previous = hunter.Center;
            double elapsed = 0;
            int fired = 0;
            while (fired < count)
            {
                Vector3 target = hunter.Center;
                sight.transform.position = target;
                // 한 프레임이 발사 간격보다 길면 해당 프레임에 쏠 발수를 모두 처리한다.
                while (fired < count && fired * interval <= elapsed + .000001f)
                {
                    float age = Mathf.Max(0, (float)(elapsed - fired * interval));
                    // 발사 시각의 조준점을 구한다. 발사된 깃털 자체는 방향을 바꾸지 않는다.
                    Vector3 aim = Vector3.Lerp(target, previous, age / dt);
                    Vector3 origin = body.Muzzle;
                    origin.y = aim.y;
                    Vector3 delta = aim - origin;
                    Vector3 direction = delta.sqrMagnitude > .000001f ? delta.normalized : Vector3.back;
                    var shot = LaunchFeather(origin, direction * GroundFeatherSpeed, 0);
                    // 한 프레임에 여러 발이 생겨도 각 발이 이동한 거리와 충돌을 따로 계산한다.
                    if (age > 0) shot.Advance(age);
                    fired++;
                }
                if (fired == count) yield break;
                previous = target;
                yield return 0;
                elapsed += dt;
            }
        }

        IEnumerator<float> Tail(bool ambush)
        {
            if (ambush)
            {
                Vector2 goal = Rules.OutsideCover(game.Pos,.7f);
                Vector2 start = Position;
                float travel = Mathf.Min(Vector2.Distance(goal,start),6);
                goal = Vector2.MoveTowards(start,goal,travel);
                for (float t=0;t<1;)
                {
                    t = Mathf.Min(1,t+dt/.28f);
                    transform.position = Rules.ResolveDash(Position,Vector2.Lerp(start,goal,t),.7f);
                    yield return 0;
                }
            }
            Vector2 origin = Position;
            Vector2 heading = (game.Pos-origin).normalized;
            if (heading.sqrMagnitude < .01f) heading = Vector2.down;
            float angle = Mathf.Atan2(heading.y,heading.x)*Mathf.Rad2Deg;
            var rim = field.Arc("Tail sweep sector",origin,TailRange,angle,TailDegrees,Ink.Red);
            yield return ambush ? .18f : .58f;
            Vector2 delta = game.Pos-origin;
            if (delta.magnitude <= TailRange && Vector2.Angle(heading,delta) <= TailDegrees*.5f)
                game.Hero.Hurt(TailDamage,CrowdControl);
            JasperHitArea.DamageEnemies(game,owner,TailDamage,
                p => Vector2.Distance(p,origin)<=TailRange && Vector2.Angle(heading,p-origin)<=TailDegrees*.5f);
            rim.startColor = rim.endColor = Ink.Gold;
            var tail = field.Strip("Sweeping tail",origin,origin+heading*TailRange,.55f,JasperField.Feather);
            for (float t=0;t<1;)
            {
                t = Mathf.Min(1,t+dt/.23f);
                float turn = angle + Mathf.Lerp(-TailDegrees*.5f,TailDegrees*.5f,t);
                Vector2 dir = Unit(turn);
                tail.transform.position = origin + dir*(TailRange*.5f);
                tail.transform.rotation = Quaternion.Euler(0,0,turn);
                yield return 0;
            }
        }

        IEnumerator<float> Groggy(bool fake)
        {
            Color tint = fake ? new Color(1,.25f,.12f) : Ink.Cyan;
            // 진짜는 내려앉은 푸른 원 하나, 가짜는 맥동하는 붉은 눈과 교차 표시다.
            var mark = field.Disc(fake ? "False groggy eye" : "True groggy halo",Position,1.25f,tint);
            if (fake)
            {
                field.Strip("Claw slash",Position-Vector2.one,Position+Vector2.one,.24f,Ink.Gold);
                field.Strip("Cross slash",Position+new Vector2(-1,1),Position+new Vector2(1,-1),.24f,Ink.Gold);
            }
            float duration = fake ? 2 : 4;
            for (float t=0;t<duration;)
            {
                transform.position = (Vector2)mark.transform.position;
                t = Mathf.Min(duration,t+dt);
                float pulse = fake ? Mathf.PingPong(t*4,1) : .35f;
                owner.AuthoredSprite.color = Color.Lerp(normalTint,tint,.48f+pulse*.4f);
                mark.transform.localScale = Vector3.one*(2.1f+pulse*.6f);
                Lift(fake ? pulse*.2f : -.28f);
                yield return 0;
            }
            field.ResetPattern();
            owner.AuthoredSprite.color = normalTint;
            Lift(0);
            if (fake)
            {
                Motion = JasperMotionState.Attack;
                using (var strike = Tail(true)) while (strike.MoveNext()) yield return strike.Current;
            }
        }

        static Vector2 Unit(float degrees)
        {
            float rad = degrees*Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(rad),Mathf.Sin(rad));
        }

        IEnumerator<float> Lasers()
        {
            Vector2 center = Rules.RoomOrigin;
            Vector2 start = Position;
            float jumpTime = Mathf.Max(.1f, LaserJumpTime);
            float hoverHeight = Mathf.Max(.1f, LaserHeight);
            float peak = Mathf.Max(hoverHeight, LaserJumpHeight);
            // 포물선의 꼭짓점에서 지면과 발사 높이까지의 낙차로 상승·하강 시간을 나눈다.
            float rise = Mathf.Sqrt(peak);
            float fall = Mathf.Sqrt(peak - hoverHeight);
            for (float t=0;t<1;)
            {
                t = Mathf.Min(1, t + dt / jumpTime);
                transform.position = Vector2.Lerp(start, center, t);
                float fromPeak = Mathf.Lerp(-rise, fall, t);
                Lift(peak - fromPeak * fromPeak);
                yield return 0;
            }

            // 중앙에서 다시 착지하지 않고 바로 공중에서 12시 방향을 예고한다.
            Lift(hoverHeight);
            var beams = JasperFlightBeam.CreateFan(field, this, center);
            for (float t=0;t<1;)
            {
                t = Mathf.Min(1,t+dt/.65f);
                transform.position = center;
                float height = body.Center.y;
                foreach (var beam in beams) beam.Draw(height, false, 0f);
                yield return 0;
            }

            // 모든 줄이 같은 시간 기준을 쓰고, 재피격 시각은 대상별로 기록한다.
            float sweepTime = Mathf.Max(.1f, LaserSweepTime);
            float duration = sweepTime + Mathf.Max(0f, LaserHoldTime);
            const double hitInterval = .65;
            double beamTime = 0, nextHunterHit = 0;
            Vector2 previousHunter = game.Pos;
            var previousEnemies = new Dictionary<Enemy,Vector2>();
            var nextEnemyHits = new Dictionary<Enemy,double>();
            foreach (var enemy in JasperHitArea.Targets(game,owner)) previousEnemies[enemy] = enemy.transform.position;
            // 첫 발은 정확히 12시다. 회전이 끝나면 같은 각도로 표시와 피격을 유지한다.
            while (true)
            {
                transform.position = center;
                float progress = Mathf.Clamp01((float)beamTime / sweepTime);
                float height = body.Center.y;
                foreach (var beam in beams)
                {
                    beam.Draw(height, true, progress);
                    if (beamTime >= nextHunterHit && beam.Hits(previousHunter,game.Pos))
                    {
                        game.Hero.Hurt(LaserDamage,CrowdControl);
                        nextHunterHit = beamTime + hitInterval;
                    }
                }
                // 적도 프레임 사이에 지나간 경로까지 검사한다.
                foreach (var enemy in JasperHitArea.Targets(game,owner))
                {
                    Vector2 at = enemy.transform.position;
                    if (!previousEnemies.TryGetValue(enemy,out var before)) before = at;
                    if (!nextEnemyHits.TryGetValue(enemy,out double nextHit) || beamTime >= nextHit)
                    {
                        foreach (var beam in beams)
                        {
                            if (!beam.Hits(before,at)) continue;
                            nextEnemyHits[enemy] = beamTime + hitInterval;
                            enemy.TakeEnvironmentDamage(LaserDamage);
                            break;
                        }
                    }
                    previousEnemies[enemy] = at;
                }
                previousHunter = game.Pos;
                yield return 0;
                if (beamTime >= duration) break;
                beamTime += dt;
            }

            field.ResetPattern();
            // 중앙에 장애물이 있는 방에서 디버그 소환한 경우에도 착지 후 움직일 수 있게 한다.
            Vector2 landingPoint = Rules.OutsideCover(center,.7f);
            for (float t=0;t<1;)
            {
                t = Mathf.Min(1,t+dt/.45f);
                transform.position = Vector2.Lerp(center,landingPoint,t);
                Lift(hoverHeight*(1-Mathf.SmoothStep(0,1,t)));
                yield return 0;
            }
        }

        IEnumerator<float> Stomps()
        {
            for (int jump=0;jump<3;jump++)
            {
                Vector2 start = Position;
                Vector2 goal = Rules.OutsideCover(game.Pos,.7f);
                field.Disc("Stomp landing",goal,StompRadius,JasperField.Warning);
                for (float t=0;t<1;)
                {
                    t = Mathf.Min(1,t+dt/.9f);
                    transform.position = Vector2.Lerp(start,goal,t);
                    Lift(5.5f * 4*t*(1-t));
                    yield return 0;
                }
                Lift(0);
                bool struck = Vector2.Distance(goal,game.Pos) <= StompRadius;
                if (struck) game.Hero.Hurt(StompDamage,CrowdControl);
                var struckEnemies = new HashSet<Enemy>();
                JasperHitArea.DamageEnemies(game,owner,StompDamage,
                    p => Vector2.Distance(goal,p)<=StompRadius,struckEnemies);
                var previousEnemies = new Dictionary<Enemy,float>();
                foreach (var enemy in JasperHitArea.Targets(game,owner))
                    previousEnemies[enemy] = Vector2.Distance(goal,enemy.transform.position);
                field.ResetPattern();
                var ring = field.Arc("Landing shockwave",goal,1,0,360,Ink.Gold);
                float previous = StompRadius;
                float previousHunter = Vector2.Distance(goal,game.Pos);
                for (float t=0;t<1;)
                {
                    t = Mathf.Min(1,t+dt/.65f);
                    float radius = StompRadius+WaveTravel*t;
                    ring.transform.localScale = Vector3.one*radius;
                    float distance = Vector2.Distance(goal,game.Pos);
                    if (!struck && JasperHitArea.CrossedWave(previousHunter,previous,distance,radius))
                    { game.Hero.Hurt(WaveDamage,CrowdControl); struck = true; }
                    // 착지에 맞은 적은 같은 도약의 충격파에 다시 맞지 않는다.
                    foreach (var enemy in JasperHitArea.Targets(game,owner))
                    {
                        float enemyDistance = Vector2.Distance(goal,enemy.transform.position);
                        if (!previousEnemies.TryGetValue(enemy,out float before)) before = enemyDistance;
                        if (!struckEnemies.Contains(enemy) && JasperHitArea.CrossedWave(before,previous,enemyDistance,radius))
                        {
                            struckEnemies.Add(enemy);
                            enemy.TakeEnvironmentDamage(WaveDamage);
                        }
                        previousEnemies[enemy] = enemyDistance;
                    }
                    previous = radius;
                    previousHunter = distance;
                    yield return 0;
                }
                field.ResetPattern();
                yield return .28f;
            }
        }
    }
}
