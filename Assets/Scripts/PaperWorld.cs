using UnityEngine;
using UnityEngine.Rendering;

namespace WesternLemegeton
{
    // Gameplay stays in XY. Visible cards live in XZ with a perspective camera.
    // A separate render representation prevents 3D presentation from changing combat distances.
    [DefaultExecutionOrder(200)]
    public class PaperWorld:MonoBehaviour
    {
        public const int LogicLayer=30;
        public const float DefaultPitch = 47f, DefaultDistance = 26f;
        // ExecuteAlways로 동작하는 카드가 플레이 종료 후 마지막 방의 각도를 쓰지 않게 한다.
        static float cameraPitch = DefaultPitch;
        public static float Pitch => Application.isPlaying ? cameraPitch : DefaultPitch;
        static float cameraDistance = DefaultDistance;
        public static Vector3 Point(Vector2 p,float height=0)=>new Vector3(p.x,height,p.y);
        public static void Attach(SpriteRenderer source,bool flat)
        {
            if(!Application.isPlaying)return;
            source.gameObject.layer=LogicLayer;
            var card=source.gameObject.AddComponent<PaperCard>();card.Source=source;card.Flat=flat;
        }
        public static Vector2 Mouse(Camera camera,Vector3 screen)
        {
            var ray=camera.ScreenPointToRay(screen);
            if(new Plane(Vector3.up,Vector3.zero).Raycast(ray,out float distance)){var p=ray.GetPoint(distance);return new Vector2(p.x,p.z);}return Vector2.zero;
        }
        public static Vector2 Screen(Camera camera,Vector2 logical,float height=0)
        {var p=camera.WorldToScreenPoint(Point(logical,height));return new Vector2(p.x/UnityEngine.Screen.width*1280,(1-p.y/UnityEngine.Screen.height)*720);}
        public static void Configure(Camera camera)
        {
            camera.orthographic=false;camera.nearClipPlane=.1f;
            camera.rect=new Rect(0,0,1,1);camera.cullingMask=~(1<<LogicLayer);
            camera.backgroundColor=new Color(.08f,.065f,.10f);
            ApplyCameraView(camera, DefaultPitch, DefaultDistance, 38f);
        }
        // 캐릭터의 표시 각도와 컷신의 카메라 위치도 현재 구도를 기준으로 계산한다.
        internal static void ApplyCameraView(Camera camera, float pitch, float distance, float fov)
        {
            cameraPitch = Mathf.Clamp(pitch, 1f, 89f);
            cameraDistance = Mathf.Max(.1f, distance);
            // 거리를 크게 지정해도 방이 원거리 절단면 너머로 사라지지 않도록 한다.
            camera.farClipPlane = Mathf.Max(130f, cameraDistance + 50f);
            camera.fieldOfView = Mathf.Clamp(fov, 1f, 179f);
            camera.transform.rotation = Quaternion.Euler(cameraPitch, 0f, 0f);
        }
        public static Vector3 CameraPosition(Vector2 focus)
        {
            var angle = Quaternion.Euler(Pitch, 0f, 0f);
            float distance = Application.isPlaying ? cameraDistance : DefaultDistance;
            return Point(focus, 1.5f) - angle * Vector3.forward * distance;
        }
    }
    
}


