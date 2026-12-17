using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
namespace WesternLemegeton
{
    [System.Serializable] public class AnimationRequest:UnityEvent<string,bool,float>{}
    [System.Serializable] public class MotionBinding
    {public string State,Animation;public bool Loop;public MotionBinding(string s,string a,bool loop){State=s;Animation=a;Loop=loop;}}
    [DefaultExecutionOrder(250)]
    public sealed class ActorPresentation:MonoBehaviour
    {
        [Tooltip("Enable after placing a Spine/Animator visual in the Custom Visual slot.")]
        public bool UseCustomVisual;
        // 구버전 달리기 전용 프리팹은 대기 동작을 기존 스프라이트로 표시한다.
        [HideInInspector] public bool SpineRunOnly;
        [Tooltip("대기와 앞·뒤 달리기에만 Spine을 사용합니다. 공격·회피·스킬은 기존 스프라이트로 표시합니다.")]
        public bool SpineLocomotionOnly;
        internal bool UsesPartialSpine => SpineRunOnly || SpineLocomotionOnly;
        public Transform CustomVisual;
        public SpriteRenderer SpriteFrames;
        public PaperCard SpriteCard;
        public Animator Animator;
        public ActorAnimationDriver AnimationDriver;
        public AnimationRequest AnimationRequested=new AnimationRequest();
        public MotionBinding[] Animations={new MotionBinding("Idle","idle",true),new MotionBinding("Run","run",true),new MotionBinding("Walk","walk",true),new MotionBinding("Dodge","dodge",false),new MotionBinding("Attack","attack",false),new MotionBinding("Attack01","attack01",false),new MotionBinding("Attack02","attack02",false),new MotionBinding("Attack03","attack03",false),new MotionBinding("Attack04","attack04",false),new MotionBinding("Slash","slash",false),new MotionBinding("Slam","slam",false),new MotionBinding("Shot","shot",false),new MotionBinding("Barrage","barrage",false),new MotionBinding("Death","death",false),new MotionBinding("Entrance","entrance",false),new MotionBinding("Follow","fly",true),new MotionBinding("Return","fly",true),new MotionBinding("ComboWindup","anticipation",false),new MotionBinding("ComboDash","dash",false),new MotionBinding("LinkAttack","link",false)};
        public Vector3 VisualOffset;
        public string CurrentMotion {get;private set;}
        // 특정 동작에만 별도 그림을 사용하는 개체도 기존 스프라이트의 위치와 피격 기준을 유지한다.
        string spriteMotion;
        bool spriteReplaced;
        internal void SetSpriteMotion(string motion, bool replacementVisible)
        {
            spriteMotion = motion;
            spriteReplaced = replacementVisible;
        }
        Vector3 customScale;Player player;Raven raven;Enemy enemy;string last;long lastSequence=-1;
        void Awake(){player=GetComponent<Player>();raven=GetComponent<Raven>();enemy=GetComponent<Enemy>();if(CustomVisual)customScale=CustomVisual.localScale;}
        // 오른쪽 위·위·왼쪽 위로 이동할 때만 뒷모습을 사용한다. 연결이 없으면 앞 달리기를 유지한다.
        string RunState()
        {
            int sector = player.Locomotion.Sector;
            if (SpineLocomotionOnly && sector >= 1 && sector <= 3)
                foreach (var binding in Animations)
                    if (binding.State == "RunBack" && !string.IsNullOrEmpty(binding.Animation)) return "RunBack";
            return "Run";
        }
        void LateUpdate()
        {
            if(!SpriteFrames)return;var g=Dungeon.I;
            string state="Idle";float speed=1;
            if(player){state=player.ActiveSkill>0?new[]{"","Slash","Slam","Shot","Barrage"}[player.ActiveSkill]:player.BasicBusy?"Attack"+player.BasicStage.ToString("D2"):player.Dodging?"Dodge":player.Locomotion.State==LocomotionState.Moving?RunState():"Idle";speed=player.Locomotion.State==LocomotionState.Moving?player.Locomotion.Speed/5.6f:1;}
            else if(raven)state=raven.CurrentState.ToString();
            else if(enemy)state=enemy.Dead?"Death":spriteMotion ?? (enemy.Telegraphing?"Attack":"Run");
            if(g&&g.Cinematics&&g.Cinematics.IsPlaying&&(player||enemy&&g.IsBossWave))state=g.Cinematics.Kind==CinematicKind.PlayerDeath?"Death":"Entrance";
            CurrentMotion=state;
            // 방향키를 바꾸는 짧은 정지 구간에는 마지막 진행 방향의 달리기를 이어 간다.
            if (UsesPartialSpine && player && state == "Idle" && player.Locomotion.State == LocomotionState.Settling)
                state = RunState();
            bool showCustom = UseCustomVisual && (!UsesPartialSpine || state == "Run" ||
                (SpineLocomotionOnly && (state == "Idle" || state == "RunBack")));
            if(SpriteCard)SpriteCard.OverrideHidden=showCustom || spriteReplaced;
            if(!CustomVisual)return;CustomVisual.gameObject.SetActive(showCustom);if(!showCustom)return;
            CustomVisual.position=PaperWorld.Point(SpriteFrames.transform.position)+VisualOffset;
            CustomVisual.rotation=Quaternion.Euler(PaperWorld.Pitch,0,0)*Quaternion.Euler(0,0,SpriteFrames.transform.eulerAngles.z);
            var scale=customScale;scale.x*=SpriteFrames.flipX?-1:1;CustomVisual.localScale=scale;
            var sort=CustomVisual.GetComponent<SortingGroup>();if(sort&&g){sort.sortAtRoot=true;sort.sortingOrder=WorldDepth.Order(transform.position.y-g.RoomCenter.y-.35f)*10+12;}
            float playback=g&&(g.Running||g.Cinematics.IsPlaying&&!g.Cinematics.IsPaused)?speed:0;
            if(Animator)Animator.speed=playback;if(AnimationDriver)AnimationDriver.SetPlaybackSpeed(playback);
            long sequence=player?player.PresentationSequence:0;if(last==state&&lastSequence==sequence)return;last=state;lastSequence=sequence;
            foreach(var binding in Animations)if(binding.State==state)
            {if(Animator&&!string.IsNullOrEmpty(binding.Animation)&&Animator.HasState(0,UnityEngine.Animator.StringToHash(binding.Animation)))Animator.Play(binding.Animation,0,0);if(AnimationDriver)AnimationDriver.Play(binding.Animation,binding.Loop,playback);AnimationRequested.Invoke(binding.Animation,binding.Loop,playback);break;}
        }
    }
}
