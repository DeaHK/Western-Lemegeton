using UnityEngine;

namespace WesternLemegeton
{
    [AddComponentMenu("Western Lemegeton/Jasper View")]
    public sealed class JasperView : MonoBehaviour, VisionManager.IFrameOffsets
    {
        [Min(.1f)] public float BlendSeconds = 2;
        [Min(0)] public float EdgePadding = 1;

        [Header("1페이즈 자동 구도 보정")]
        [Tooltip("화면 기준 상하 이동량입니다. 음수는 아래, 양수는 위로 시야 중심을 옮깁니다.")]
        public float VerticalOffset;
        [Tooltip("화면 기준 좌우 이동량입니다. 음수는 왼쪽, 양수는 오른쪽으로 시야 중심을 옮깁니다.")]
        public float HorizontalOffset;
        [Tooltip("자동 계산한 카메라 거리에 더합니다. 음수는 확대, 양수는 축소합니다.")]
        public float DistanceOffset;

        Vector3 VisionManager.IFrameOffsets.FrameOffsets =>
            new Vector3(HorizontalOffset, VerticalOffset, DistanceOffset);

        VisionManager vision;

        public void Begin(Camera camera, Vector2 perch, float headHeight, Vector2 origin, Vector2 half)
        {
            Release();
            vision = VisionManager.ForCamera(camera);
            if (!vision) return;
            Vector3 top = PaperWorld.Point(perch + Vector2.up * EdgePadding, headHeight);
            Vector3 bottom = PaperWorld.Point(origin - Vector2.up * (half.y + EdgePadding));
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
