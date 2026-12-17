using System.Collections.Generic;
using UnityEngine;
namespace WesternLemegeton
{
    public sealed class RoomAuthoring:MonoBehaviour
    {
        public int RoomIndex;public bool Town;
        public Transform InitialSpawn,ServicePoint,TownExit;
        public RoomDoor[] Doors;
        public Transform[] EnemySpawnPoints;
        [Min(.1f)]public float SpawnRadius=2;
        [System.NonSerialized] public readonly List<Rect> RuntimeClearAreas = new List<Rect>();
        // 방의 배율은 XZ 평면의 배치와 경계에만 사용합니다.
        public float LayoutScale { get; internal set; } = 1f;
        public Vector2 HalfSize => new Vector2(15f, 9f) * LayoutScale;
        public Vector2 Center=>new Vector2(transform.position.x,transform.position.z);
        public static Vector2 Point(Transform t)=>new Vector2(t.position.x,t.position.z);
        // Convert authored map offsets through the room scale exactly once.
        public Vector2 Placement(Vector2 local)
        {
            var world = transform.TransformPoint(new Vector3(local.x, 0, local.y) * LayoutScale);
            return new Vector2(world.x, world.z);
        }
        // 문과 스폰 지점의 위치가 바뀌어도 통행에 필요한 여유 폭은 월드 단위로 유지합니다.
        internal void RefreshRuntimeClearAreas()
        {
            RuntimeClearAreas.Clear();
            foreach (var door in Doors)
            {
                if (!door || !door.Arrival || door.RunMapDestination >= 0) continue;
                Vector2 entrance = door.Position - Center;
                Vector2 arrival = Point(door.Arrival) - Center;
                Vector2 margin = Vector2.one * 1.8f;
                Vector2 min = Vector2.Min(entrance, arrival) - margin;
                Vector2 max = Vector2.Max(entrance, arrival) + margin;
                RuntimeClearAreas.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
            }
            Vector2 spawn = Point(InitialSpawn) - Center;
            RuntimeClearAreas.Add(new Rect(spawn - Vector2.one * 1.5f, Vector2.one * 3));
        }

        public WesternEnvironment.Layout Capture()
        {
            var layout=new WesternEnvironment.Layout{Root=transform,Town=Town,Authored=this};
            foreach(var f in GetComponentsInChildren<WorldFootprint>(true))
            {
                if(!f.enabled||!ActiveWithinRoom(f.transform))continue;var r=f.Bounds;r.position-=Center;
                if(RuntimeClearAreas.Exists(area=>area.Overlaps(r)))continue;
                layout.Obstacles.Add(r);if(f.BlocksDodge)layout.Buildings.Add(r);
            }
            return layout;
        }
        public ExplorationRoom Bind(){var r=new ExplorationRoom{Index=RoomIndex,Layout=Capture()};r.Doors.AddRange(Doors);return r;}
        bool ActiveWithinRoom(Transform child){while(child!=transform&&child!=null){if(!child.gameObject.activeSelf)return false;child=child.parent;}return true;}
        void OnDrawGizmosSelected()
        {
            var previousMatrix = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(.1f, .8f, 1, .5f);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(HalfSize.x * 2, .1f, HalfSize.y * 2));
            Gizmos.matrix = previousMatrix;
        }
    }
}
