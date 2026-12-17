using UnityEngine;
using WesternLemegeton.Stigmas;

namespace WesternLemegeton
{
    // 기둥 전투가 끝나기 전에는 본체 체력으로 다음 페이즈를 건너뛸 수 없다.
    public sealed class JasperEnemy : Enemy
    {
        JasperPhaseOne encounter;
        internal bool StartingOnGround { get; private set; }

        // 이 인스턴스의 이번 초기화에만 적용한다. 체력과 나머지 모듈은 일반 소환과 같이 초기화한다.
        public void InitInPhaseTwo(int room)
        {
            StartingOnGround = true;
            try { Init(Kind, room); }
            finally { StartingOnGround = false; }
        }

        bool Protected
        {
            get
            {
                if (!encounter) encounter = GetComponent<JasperPhaseOne>();
                return encounter && (encounter.Phase != JasperPhase.Ground || encounter.AboveArena);
            }
        }

        public override bool HandlesDirectHit(StigmaOwner attacker, bool daggerSkill, long attackId) => Protected;
        public override void TakeStigmaDamage(float damage, StigmaOwner attacker, bool slowed)
        {
            if (!Protected) base.TakeStigmaDamage(damage, attacker, slowed);
        }
        public override void TakeEnvironmentDamage(float damage)
        {
            if (!Protected) base.TakeEnvironmentDamage(damage);
        }
    }
}
