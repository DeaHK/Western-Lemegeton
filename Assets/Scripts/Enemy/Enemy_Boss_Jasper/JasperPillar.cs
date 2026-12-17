using UnityEngine;
using WesternLemegeton.Stigmas;

namespace WesternLemegeton
{
    // 보조 피격체로 등록하여 헌터와 까마귀의 평소 공격 경로에서 피해를 받는다.
    public sealed class JasperPillar : Enemy
    {
        JasperPhaseOne encounter;
        Vector2 feet;
        SpriteRenderer shaft, cap;
        Color stone = new Color(.53f, .44f, .39f);

        public void Build(JasperPhaseOne boss, Vector2 position, float health)
        {
            encounter = boss;
            AuxiliaryTarget = true;
            feet = position;
            transform.position = feet;
            Hp = MaxHp = Mathf.Max(1, health);
            shaft = Ink.Shape("Pillar shaft", transform, Vector2.zero, new Vector2(.95f, 2.8f), stone, 18);
            var card = shaft.GetComponent<PaperCard>();
            if (card) card.RenderOffset = Vector3.up * 1.25f;
            cap = Ink.Shape("Pillar capital", transform, Vector2.zero, new Vector2(1.35f,.32f), Ink.Gold, 19);
            var capCard = cap.GetComponent<PaperCard>();
            if (capCard) capCard.RenderOffset = Vector3.up * 2.3f;
            Ink.Shape("Pillar base", transform, Vector2.zero, new Vector2(1.4f,.45f), stone, 17);
            var body = CombatBody.For(this);
            // 피격 상자도 그림과 같은 2.5D 좌표에 배치한다.
            var anchor = new GameObject("Pillar hitbox").transform;
            anchor.SetParent(transform, false);
            anchor.SetPositionAndRotation(PaperWorld.Point(feet,1.25f), Quaternion.Euler(PaperWorld.Pitch,0,0));
            body.BodyAnchor = anchor;
            body.BodySize = new Vector3(1.25f, 2.8f, .7f);
        }

        protected override void LateUpdate() { transform.position = feet; }
        public override void TakeStigmaDamage(float damage, StigmaOwner attacker, bool slowed) => Strike(damage);
        public override void TakeEnvironmentDamage(float damage) => Strike(damage);

        void Strike(float damage)
        {
            if (damage <= 0 || Dead || !isActiveAndEnabled || !Dungeon.I || !Dungeon.I.Running) return;
            Hp = Mathf.Max(0, Hp - damage);
            shaft.color = Color.Lerp(new Color(.23f,.11f,.12f), stone, Hp / MaxHp);
            if (!Dead) return;
            gameObject.SetActive(false);
            encounter.PillarBroken();
        }
    }
}
