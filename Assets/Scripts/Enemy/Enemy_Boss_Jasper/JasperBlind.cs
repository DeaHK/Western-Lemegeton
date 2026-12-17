using UnityEngine;

namespace WesternLemegeton
{
    [AddComponentMenu("Western Lemegeton/Jasper Blind")]
    public sealed class JasperBlind : MonoBehaviour
    {
        [Tooltip("2페이즈 진입 또는 직전 시야 가림 종료 후 다음 가림까지의 시간(초)입니다.")]
        [Min(.1f)] public float MagicInterval = 10f;
        [Min(.1f)] public float MagicDuration = 3f;
        [Tooltip("패턴 동안 전투 화면 전체에 적용하는 밝기 배율입니다.")]
        [Range(0, 1)] public float PatternBrightness = .67f;
        [Tooltip("전체 밝기에 추가로 곱하는 원 바깥의 밝기 배율입니다.")]
        [Range(0, 1)] public float MinimumBrightness = .4f;
        [Tooltip("원이 가장 넓은 상태에서 가장 좁은 상태까지 걸리는 시간입니다. 확대도 같은 시간이 걸립니다.")]
        [Min(.01f)] public float IrisHalfCycleSeconds = .5f;
        [Min(0)] public float ShakeAmplitude = .16f;

        VisionManager vision;
        float clock;

        internal void Begin(Camera camera)
        {
            Release();
            vision = VisionManager.ForCamera(camera);
        }

        // 보스가 행동할 수 있는 시간만 받아 일시정지 중에는 패턴 시간도 멈춘다.
        internal void Tick(float deltaTime)
        {
            if (!vision) return;
            clock += deltaTime;
            float elapsed = clock - MagicInterval;
            if (elapsed >= MagicDuration)
            {
                Release();
                return;
            }
            if (elapsed < 0f)
            {
                vision.EndPulsingIris(this);
                return;
            }

            float shakeStrength = Mathf.Clamp01(Mathf.Min(elapsed, MagicDuration - elapsed) * 3f);
            vision.ShowPulsingIris(this, elapsed, IrisHalfCycleSeconds, PatternBrightness,
                MinimumBrightness, ShakeAmplitude * shakeStrength);
        }

        internal void Release()
        {
            clock = 0f;
            if (vision) vision.EndPulsingIris(this);
        }

        void OnDisable() => Release();
    }
}
