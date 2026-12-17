using UnityEngine;

namespace WesternLemegeton
{
    internal sealed class JasperGrenade : MonoBehaviour
    {
        static Sprite feather;
        internal static Sprite FeatherSprite
        {
            get
            {
                if (feather) return feather;
                const int w = 32, h = 12;
                var pixels = new Color32[w*h];
                for (int x=0;x<w;x++)
                {
                    float t = (x+.5f)/w;
                    for (int y=0;y<h;y++)
                    {
                        float dy = y-5.5f;
                        float width = Mathf.Sin(Mathf.PI*t)*5;
                        bool notch = Mathf.Abs(dy)>1 && (x+(int)Mathf.Abs(dy))%7==0;
                        if (Mathf.Abs(dy)<.7f || (Mathf.Abs(dy)<width && !notch)) pixels[y*w+x] = Color.white;
                    }
                }
                var texture = new Texture2D(w,h,TextureFormat.RGBA32,false);
                texture.SetPixels32(pixels); texture.Apply();
                feather = Sprite.Create(texture,new Rect(0,0,w,h),Vector2.one*.5f,w);
                feather.name = "Jasper feather";
                return feather;
            }
        }

        Vector3 origin;
        Vector2 target;
        float age, radius, damage;
        int control;
        SpriteRenderer shell;
        float flightTime;
        Enemy source;

        // 두 폭발 원의 중심 간 거리로 지름 방향의 겹침을 제한한다.
        internal float Clearance(Vector2 point, float nextRadius, float spacing)
            => Vector2.Distance(point, target) - (radius + nextRadius) * spacing;

        internal static JasperGrenade Launch(Transform parent, Vector3 start, Vector2 end, float radius, float damage, int control, float speed, Enemy source)
        {
            var root = JasperField.Group("Jasper grenade",parent);
            var grenade = root.gameObject.AddComponent<JasperGrenade>();
            grenade.origin = start; grenade.target = end; grenade.radius = radius;
            grenade.damage = damage; grenade.control = control;
            grenade.source = source;
            grenade.flightTime = Mathf.Max(.05f, Vector3.Distance(start,PaperWorld.Point(end)) / Mathf.Max(.1f,speed));
            Ink.Shape("Blast warning",root,end,Vector2.one*radius*2,JasperField.Warning,-405,true);
            grenade.shell = Ink.Shape("Heavy shell",root,ProjectileSpace.Ground(start),
                new Vector2(.92f,.68f),new Color(1,.58f,.14f),170,true);
            JasperField.Height(grenade.shell,start.y);
            return grenade;
        }

        void Update()
        {
            var game = Dungeon.I;
            if (!game || !game.Running || !game.Hero) return;
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age/flightTime);
            shell.transform.position = Vector2.Lerp(ProjectileSpace.Ground(origin),target,t);
            JasperField.Height(shell,Mathf.Lerp(origin.y,0,t)+4*3*t*(1-t));
            if (t < 1) return;
            if (Vector2.Distance(target,game.Pos)<=radius) game.Hero.Hurt(damage,control);
            JasperHitArea.DamageEnemies(game,source,damage,p => Vector2.Distance(target,p)<=radius);
            Ink.Ring(target,radius,Ink.Gold,.25f);
            JasperField.Remove(gameObject);
        }
    }
}
