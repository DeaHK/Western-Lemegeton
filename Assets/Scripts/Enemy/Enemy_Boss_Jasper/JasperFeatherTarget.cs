using UnityEngine;
using WesternLemegeton.Stigmas;
namespace WesternLemegeton
{
    // 탄환과 함께 제거되는 보조 피격체이며 일반 몬스터 보상과 까마귀 표적에서 제외합니다.
    public sealed class JasperFeatherTarget : Enemy
    {
        Bullet shot;
        Transform anchor;
        public static void Create(Bullet bullet, float health, float scale)
        {
            var go = new GameObject("Jasper feather target");
            go.transform.SetParent(bullet.transform, false);
            var target = go.AddComponent<JasperFeatherTarget>();
            target.shot = bullet;
            target.AuxiliaryTarget = target.ExcludeFromRavenTarget = true;
            target.Hp = target.MaxHp = Mathf.Max(1, health);
            target.anchor = new GameObject("Feather hitbox").transform;
            target.anchor.SetParent(go.transform, false);
            var body = CombatBody.For(target);
            body.BodyAnchor = target.anchor;
            // 기존 길이를 한 변으로 사용하여 공격받는 면을 정사각형으로 만듭니다.
            body.BodySize = new Vector3(.8f, .8f, .5f) * Mathf.Max(.1f, scale);
            target.Sync();
            Dungeon.I.QueueEnemy(target);
        }
        public void Sync()
        {
            if (!shot || !anchor) return;
            anchor.position = shot.WorldPosition;
            anchor.rotation = Quaternion.Euler(PaperWorld.Pitch, 0, 0) * shot.transform.rotation;
            anchor.localScale = new Vector3(1 / transform.lossyScale.x, 1 / transform.lossyScale.y, 1 / transform.lossyScale.z);
        }
        protected override void Update() { }
        protected override void LateUpdate() => Sync();
        public override void TakeStigmaDamage(float damage, StigmaOwner attacker, bool slowed)
        {
            if (attacker != StigmaOwner.Player || Dead || damage <= 0) return;
            Hp = Mathf.Max(0, Hp - damage);
            if (!Dead) return;
            shot.gameObject.SetActive(false);
            Destroy(shot.gameObject);
        }
        public override void TakeEnvironmentDamage(float damage) { }
    }
}
