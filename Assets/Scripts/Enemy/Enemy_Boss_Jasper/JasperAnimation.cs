using UnityEngine;
#if WNN_SPINE
using Spine.Unity;
#endif

namespace WesternLemegeton
{
    // 모든 전투 Update가 끝난 뒤, Spine의 메시 생성과 PaperCard 표시보다 먼저 결정한다.
    [DefaultExecutionOrder(-10)]
    [DisallowMultipleComponent, RequireComponent(typeof(JasperPhaseOne), typeof(ActorPresentation))]
    public sealed class JasperAnimation : MonoBehaviour
    {
        public const string NormalIdle = "대기";
        public const string GangIdle = "대기(턱괴기)";

#if WNN_SPINE
        [Tooltip("1페이즈 대기 전용 Spine입니다. 기존 몸체의 표시 위치와 발판 높이를 따라갑니다.")]
        [SerializeField] SkeletonAnimation idleSkeleton;
#endif
        JasperPhaseOne encounter;
        ActorPresentation presentation;

        void Awake()
        {
            encounter = GetComponent<JasperPhaseOne>();
            presentation = GetComponent<ActorPresentation>();
        }

        // 공격 중에는 소환 상태에 관계없이 기존 스프라이트를 사용한다.
        // 공격이 끝나는 프레임에 살아 있는 갱단원을 다시 확인한다.
        public static string IdleClipFor(JasperPhaseOne encounter)
        {
            if (!encounter || !encounter.isActiveAndEnabled || !encounter.IsPerchedIdle) return null;
            return encounter.HasLivingGang ? GangIdle : NormalIdle;
        }

        void LateUpdate()
        {
            var game = Dungeon.I;
            bool cinematic = game && (game.State == RunState.Cinematic ||
                (game.Cinematics && game.Cinematics.IsPlaying));
            string clip = cinematic ? null : IdleClipFor(encounter);
            bool visible = false;
#if WNN_SPINE
            if (idleSkeleton)
            {
                if (clip != null)
                    visible = PlayIdle(clip, game && game.Running ? Time.deltaTime : 0f);
                if (!visible && idleSkeleton.gameObject.activeSelf)
                    idleSkeleton.gameObject.SetActive(false);
            }
#endif
            presentation.SetSpriteMotion(encounter.Motion.ToString(), visible);
        }

#if WNN_SPINE
        bool PlayIdle(string clip, float deltaTime)
        {
            if (!idleSkeleton.gameObject.activeSelf) idleSkeleton.gameObject.SetActive(true);
            if (!idleSkeleton.isActiveAndEnabled) return false;
            idleSkeleton.Initialize(false);
            if (!idleSkeleton.IsValid) return false;

            var state = idleSkeleton.AnimationState;
            var track = state.GetTrack(0);
            // 패턴 사이의 휴식이 클립보다 짧으므로 같은 대기로 복귀하면 멈춘 부분부터 이어간다.
            if (track == null || track.Animation.Name != clip)
            {
                var animation = idleSkeleton.Skeleton.Data.FindAnimation(clip);
                if (animation == null) return false;
                state.SetAnimation(0, animation, true).MixDuration = 0f;
            }
            idleSkeleton.Update(deltaTime);
            return true;
        }
#endif

        void OnDisable()
        {
#if WNN_SPINE
            if (idleSkeleton) idleSkeleton.gameObject.SetActive(false);
#endif
            if (presentation) presentation.SetSpriteMotion(null, false);
        }
    }
}
