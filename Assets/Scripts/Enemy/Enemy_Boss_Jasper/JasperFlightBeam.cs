using UnityEngine;

namespace WesternLemegeton
{
    // 공중의 깃털 눈에서 나오는 광선과 바닥의 피해 범위를 같은 방향으로 갱신한다.
    internal sealed class JasperFlightBeam
    {
        static readonly Vector2 PlumeRoot = Vector2.up * .65f;
        readonly Vector2 source;
        readonly Vector3 floor;
        readonly SpriteRenderer plume, eye;
        readonly LineRenderer shaft, footprint;
        readonly float reach, hitWidth, sweepDegrees;
        float previousDegrees, currentDegrees;

        internal static JasperFlightBeam[] CreateFan(JasperField field, JasperPhaseOne settings, Vector2 center)
        {
            int count = Mathf.Clamp(settings.LaserCount, 1, 32);
            float angleStep = settings.LaserAngleStep;
            float visualWidth = Mathf.Max(.01f, settings.LaserVisualWidth);
            float hitWidth = Mathf.Max(.01f, settings.LaserHitWidth);
            var beams = new JasperFlightBeam[count];
            int pairs = count / 2;
            bool hasCenter = count % 2 == 1;
            if (hasCenter) beams[pairs] = new JasperFlightBeam(field, center, 0, 0, visualWidth, hitWidth);

            // 짝수는 중앙 간격의 절반부터, 홀수는 중앙 빔에서 한 간격 떨어진 곳부터 시작한다.
            float first = hasCenter ? angleStep : settings.LaserCenterGap * .5f;
            float outer = first + (pairs - 1) * angleStep;
            float scale = outer > 89f ? 89f / outer : 1f;
            // 개수를 늘려도 발사점이 꼬리깃 너비(3유닛)를 벗어나지 않도록 한다.
            float spacing = Mathf.Min(.5f, 3f / Mathf.Max(1, count - 1));
            for (int i = 0; i < pairs; i++)
            {
                float angle = (first + i * angleStep) * scale;
                float x = (i + (hasCenter ? 1f : .5f)) * spacing;
                beams[pairs - 1 - i] = new JasperFlightBeam(field, center, -angle, -x, visualWidth, hitWidth);
                beams[count - pairs + i] = new JasperFlightBeam(field, center, angle, x, visualWidth, hitWidth);
            }
            return beams;
        }

        JasperFlightBeam(JasperField field, Vector2 center, float degrees, float eyeX, float visualWidth, float hitWidth)
        {
            this.hitWidth = hitWidth;
            // 6시 기준 최종 각도를 12시에서 출발하는 회전량으로 바꾼다. 홀수의 중앙 줄은 시계 방향이다.
            sweepDegrees = degrees < 0 ? -180f - degrees : 180f - degrees;
            source = center + Vector2.right * eyeX;
            floor = PaperWorld.Point(source,.08f);
            reach = Rules.RoomHalfSize.magnitude*2+2;
            plume = field.Strip("Tail plume",center + PlumeRoot,source,.5f,JasperField.Feather);
            plume.sprite = JasperGrenade.FeatherSprite;
            eye = field.Disc("Feather eye",source,.18f,Ink.Gold);
            // 깃털 무늬는 공중에, 위험 띠는 바닥에 표시한다.
            plume.sortingOrder = 150;
            eye.sortingOrder = 151;
            shaft = field.Beam("Diagonal laser",visualWidth,new Color(1,.3f,.69f,.92f));
            footprint = field.Beam("Laser warning",hitWidth,JasperField.Warning);
        }

        static Vector2 Direction(float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        }

        internal void Draw(float height, bool firing, float progress)
        {
            previousDegrees = currentDegrees;
            currentDegrees = sweepDegrees * progress;
            JasperField.Height(plume,height);
            JasperField.Height(eye,height);
            var ray = new Ray(floor,ProjectileSpace.Direction(Direction(currentDegrees)));
            float length = ProjectileSpace.WallDistance(ray,reach,0);
            Vector3 end = ray.GetPoint(length);
            footprint.SetPosition(0,floor);
            footprint.SetPosition(1,end);
            shaft.enabled = firing;
            shaft.SetPosition(0,PaperWorld.Point(source,height));
            shaft.SetPosition(1,end);
        }

        internal bool Hits(Vector2 previous, Vector2 current)
        {
            // 긴 프레임도 2도 이하로 나눠 회전하는 빔이 대상을 건너뛰지 않도록 한다.
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(currentDegrees - previousDegrees) / 2f));
            Vector2 start = previous - source;
            float fromAngle = previousDegrees;
            Vector2 fromDirection = Direction(fromAngle);
            for (int i = 1; i <= steps; i++)
            {
                float fraction = (float)i / steps;
                float toAngle = Mathf.Lerp(previousDegrees, currentDegrees, fraction);
                Vector2 toDirection = Direction(toAngle);
                Vector2 end = Vector2.Lerp(previous, current, fraction) - source;
                if (JasperHitArea.BeamContact(start, end, fromDirection, toDirection, reach, hitWidth,
                    out float t, out float along))
                {
                    // 실제로 닿은 방향의 벽·엄폐물까지만 피해를 준다.
                    Vector2 direction = Direction(Mathf.Lerp(fromAngle, toAngle, t));
                    var ray = new Ray(floor, ProjectileSpace.Direction(direction));
                    if (along <= ProjectileSpace.WallDistance(ray, reach, 0) + .001f) return true;
                }
                start = end;
                fromAngle = toAngle;
                fromDirection = toDirection;
            }
            return false;
        }
    }
}
