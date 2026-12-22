using UnityEngine;

namespace WesternLemegeton
{
    // 전장 장식과 공격 예고를 제스퍼의 논리 좌표(XY)에 만들고 화면에는 XZ 바닥으로 표시한다.
    internal sealed class JasperField
    {
        internal static readonly Color Warning = new Color(1,.12f,.12f,.46f);
        internal static readonly Color Feather = new Color(.81f,.47f,1);
        internal readonly Transform Root;
        internal Transform Platform { get; private set; }
        internal Transform Effects { get; private set; }
        readonly Transform Andras;
        readonly PaperCard[] apparitionCards;
        readonly Material lineMaterial;
        readonly Transform[] plumes = new Transform[2];
        float wingPhase;
        internal JasperField(Enemy owner)
        {
            Root = new GameObject("Jasper arena").transform;
            SceneOwnership.Follow(Root.gameObject, owner.gameObject);
            lineMaterial = owner.AuthoredSprite.sharedMaterial;
            Andras = Group("Andras apparition", Root);
            Andras.gameObject.SetActive(false);
            var violet = new Color(.55f,.44f,.95f,.8f);
            Ink.Shape("Body", Andras, Vector2.zero, new Vector2(.9f,1.65f), violet, 150,true);
            plumes[0] = Ink.Shape("Left wing",Andras,new Vector2(-.83f,.32f),new Vector2(1.7f,.49f),violet,151,true,28).transform;
            plumes[1] = Ink.Shape("Right wing",Andras,new Vector2(.83f,.32f),new Vector2(1.7f,.49f),violet,151,true,-28).transform;
            Ink.Shape("Eye",Andras,new Vector2(0,.3f),new Vector2(.31f,.18f),Ink.Gold,152,true);
            apparitionCards = Andras.GetComponentsInChildren<PaperCard>(true);
            Effects = Group("Pattern", Root);
        }

        internal void BuildPlatform(Vector2 half, Vector2 perch)
        {
            Platform = Group("North wall platform", Root);
            var deck = Ink.Shape("Raised walkway", Platform, perch, new Vector2(half.x*2,2.4f),
                new Color(.36f,.25f,.21f), -540);
            Height(deck, 1.1f);
            var trim = Ink.Shape("Walkway front", Platform, perch + Vector2.down, new Vector2(half.x*2,.3f), Ink.Gold, -530);
            Height(trim,1.1f);
        }

        internal static Transform Group(string name, Transform parent)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            return root;
        }

        internal static void Height(SpriteRenderer renderer, float height)
        {
            var card = renderer.GetComponent<PaperCard>();
            if (card) card.RenderOffset = Vector3.up * height;
        }

        internal void MoveApparition(Vector2 point, float height)
        {
            Andras.position = point;
            // 몸통·눈·양 날개의 표시 높이만 올린다. 공격이 지나갈 바닥 좌표는 그대로 둔다.
            foreach (var card in apparitionCards) card.RenderOffset = Vector3.up * height;
            if (!Andras.gameObject.activeSelf) Andras.gameObject.SetActive(true);
        }

        internal void HideApparition() => Andras.gameObject.SetActive(false);

        internal void FlapWings(float dt)
        {
            wingPhase = Mathf.Repeat(wingPhase + dt * 3f * Mathf.PI, 2f * Mathf.PI);
            float tilt = 25 + Mathf.Sin(wingPhase) * 18;
            plumes[0].localRotation = Quaternion.Euler(0,0,tilt);
            plumes[1].localRotation = Quaternion.Euler(0,0,-tilt);
        }

        internal LineRenderer Beam(string name,float width,Color tint)
        {
            var beam = Group(name,Effects).gameObject.AddComponent<LineRenderer>();
            beam.sharedMaterial = lineMaterial;
            beam.startColor = beam.endColor = tint;
            beam.startWidth = beam.endWidth = width;
            beam.sortingOrder = 1001;
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            return beam;
        }

        internal SpriteRenderer Disc(string name, Vector2 p, float radius, Color tint) =>
            Ink.Shape(name,Effects,p, Vector2.one * (2*radius),tint,-410,true);

        internal SpriteRenderer Strip(string name, Vector2 a, Vector2 b, float width, Color tint)
        {
            Vector2 d = b-a;
            float angle = Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg;
            return Ink.Shape(name,Effects,(a+b)*.5f,new Vector2(d.magnitude,width),tint,-410,false,angle);
        }

        internal LineRenderer Arc(string name, Vector2 origin, float radius, float heading, float degrees, Color tint)
        {
            var line = Group(name,Effects).gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.startColor = line.endColor = tint;
            line.startWidth = line.endWidth = .13f;
            line.sortingOrder = -3950;
            line.useWorldSpace = false;
            line.transform.position = PaperWorld.Point(origin,.06f);
            bool sector = degrees < 359.9f;
            const int steps = 48;
            line.positionCount = sector ? steps+2 : steps;
            line.loop = true;
            int first = sector ? 1 : 0;
            if (sector) line.SetPosition(0,Vector3.zero);
            for (int i=0;i<line.positionCount-first;i++)
            {
                float angle = (heading - degrees*.5f + degrees*i/steps)*Mathf.Deg2Rad;
                line.SetPosition(first+i,new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius));
            }
            return line;
        }

        internal void ResetPattern()
        {
            // 안드라스는 1페이즈 내내 남고, 공격에 속한 예고와 이펙트만 정리한다.
            Remove(Effects.gameObject);
            Effects = Group("Pattern", Root);
        }

        internal static void Remove(GameObject go)
        {
            if (!go) return;
            go.SetActive(false);
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
        }
    }
}
