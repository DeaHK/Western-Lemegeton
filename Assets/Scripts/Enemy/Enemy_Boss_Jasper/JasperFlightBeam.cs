using UnityEngine;

namespace WesternLemegeton
{
    // 공중의 깃털 눈에서 나오는 광선과 바닥의 피해 범위를 같은 방향으로 갱신한다.
    internal sealed class JasperFlightBeam
    {
        static readonly Vector2 PlumeRoot = Vector2.up * .65f;
        readonly Vector2 direction, offset;
        readonly SpriteRenderer plume, eye;
        readonly LineRenderer shaft, footprint;
        readonly float reach, hitWidth;

        internal static JasperFlightBeam[] CreateFan(JasperField field, JasperPhaseOne settings)
        {
            int count = Mathf.Clamp(settings.LaserCount, 1, 32);
            float angleStep = settings.LaserAngleStep;
            float visualWidth = Mathf.Max(.01f, settings.LaserVisualWidth);
            float hitWidth = Mathf.Max(.01f, settings.LaserHitWidth);
            var beams = new JasperFlightBeam[count];
            int pairs = count / 2;
            bool hasCenter = count % 2 == 1;
            if (hasCenter) beams[pairs] = new JasperFlightBeam(field, 0, 0, visualWidth, hitWidth);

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
                beams[pairs - 1 - i] = new JasperFlightBeam(field, -angle, -x, visualWidth, hitWidth);
                beams[count - pairs + i] = new JasperFlightBeam(field, angle, x, visualWidth, hitWidth);
            }
            return beams;
        }

        JasperFlightBeam(JasperField field, float degrees, float eyeX, float visualWidth, float hitWidth)
        {
            this.hitWidth = hitWidth;
            // 방 아래쪽을 0°로 두고 예고와 피격에 같은 방향을 쓴다.
            float angle = degrees * Mathf.Deg2Rad;
            direction = new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle));
            offset = Vector2.right * eyeX;
            reach = Rules.RoomHalfSize.magnitude*2+2;
            plume = field.Strip("Tail plume",PlumeRoot,offset,.5f,JasperField.Feather);
            plume.sprite = JasperGrenade.FeatherSprite;
            eye = field.Disc("Feather eye",Vector2.zero,.18f,Ink.Gold);
            // 깃털 무늬는 공중에, 위험 띠는 바닥에 표시한다.
            plume.sortingOrder = 150;
            eye.sortingOrder = 151;
            shaft = field.Beam("Diagonal laser",visualWidth,new Color(1,.3f,.69f,.92f));
            footprint = field.Beam("Laser warning",hitWidth,JasperField.Warning);
        }

        internal void Draw(Vector2 feet,float height,bool firing)
        {
            Vector2 source = feet+offset;
            plume.transform.position = feet + (PlumeRoot + offset) * .5f;
            eye.transform.position = source;
            JasperField.Height(plume,height);
            JasperField.Height(eye,height);
            Vector3 floor = PaperWorld.Point(source,.08f);
            var ray = new Ray(floor,ProjectileSpace.Direction(direction));
            float length = ProjectileSpace.WallDistance(ray,reach,0);
            Vector3 end = ray.GetPoint(length);
            footprint.SetPosition(0,floor);
            footprint.SetPosition(1,end);
            shaft.enabled = firing;
            shaft.SetPosition(0,PaperWorld.Point(source,height));
            shaft.SetPosition(1,end);
        }

        internal bool Hits(Vector2 previousHunter,Vector2 previousFeet,Vector2 hunter,Vector2 feet)
        {
            // 이동하는 빔을 기준으로 헌터의 선분을 검사해 한 프레임에 빔을 건너도 맞게 한다.
            Vector2 start = previousHunter-previousFeet-offset, end = hunter-feet-offset;
            if (!JasperHitArea.BeamContact(start,end,direction,reach,hitWidth,out float t,out float along)) return false;
            Vector2 source = Vector2.Lerp(previousFeet,feet,t)+offset;
            var ray = new Ray(PaperWorld.Point(source,.08f),ProjectileSpace.Direction(direction));
            return along <= ProjectileSpace.WallDistance(ray,reach,0)+.001f;
        }
    }
}
