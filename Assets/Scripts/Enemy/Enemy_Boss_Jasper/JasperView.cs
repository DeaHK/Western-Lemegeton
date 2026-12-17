using UnityEngine;

namespace WesternLemegeton
{
    [AddComponentMenu("Western Lemegeton/Jasper View")]
    public sealed class JasperView : MonoBehaviour
    {
        [Min(.1f)] public float BlendSeconds = 2;
        [Min(0)] public float EdgePadding = 1;
        [Min(0)] public float BottomPadding = .5f;

        VisionManager vision;

        public void Begin(Camera camera, Vector2 perch, float headHeight, Vector2 origin, Vector2 half)
        {
            Release();
            vision = VisionManager.ForCamera(camera);
            if (!vision) return;
            Vector3 top = PaperWorld.Point(perch + Vector2.up * EdgePadding, headHeight);
            Vector3 bottom = PaperWorld.Point(origin - Vector2.up * (half.y + EdgePadding + Mathf.Max(0f, BottomPadding)));
            RectTransform weaponUI = null;
            var ui = FindAnyObjectByType<GameUIView>();
            if (ui)
            {
                foreach (var reference in ui.References)
                {
                    if (reference.Key != "WeaponInset" || !reference.Target) continue;
                    weaponUI = reference.Target.transform as RectTransform;
                    break;
                }
            }
            vision.FrameArena(this, top, bottom, half.x + EdgePadding, BlendSeconds, weaponUI, 73f / 720f);
        }

        public void Release()
        {
            if (vision) vision.Release(this);
        }

        void OnDisable() => Release();
    }
}
