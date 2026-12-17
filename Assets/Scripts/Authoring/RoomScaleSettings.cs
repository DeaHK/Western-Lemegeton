using System.Collections.Generic;
using UnityEngine;

namespace WesternLemegeton
{
    // 플레이어와 적이 움직이기 전에 방 크기와 충돌 정보를 갱신합니다.
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class RoomScaleSettings : MonoBehaviour
    {
        [SerializeField, Min(0.1f)]
        [Tooltip("마을, 무기 선택실, 상점 등 일반 방의 바닥과 오브젝트 간격을 조절합니다.")]
        private float normalRoomScale = 1f;

        [SerializeField, Min(0.1f)]
        [Tooltip("일반 전투 방의 바닥과 오브젝트 간격을 조절합니다. 보스방은 1배입니다.")]
        private float combatRoomScale = 1f;

        // 생성된 방과 그 방에 적용할 배율 종류를 함께 기억합니다.
        private sealed class RoomEntry
        {
            public RoomAuthoring Room;
            public bool IsCombat;
            public bool IsBoss;
            public readonly Dictionary<Transform, Vector3> Positions = new Dictionary<Transform, Vector3>();
            public readonly Dictionary<Transform, Vector3> FloorSizes = new Dictionary<Transform, Vector3>();
        }

        private readonly List<RoomEntry> registeredRooms =
            new List<RoomEntry>();

        private Dungeon dungeon;

        private void Awake()
        {
            dungeon = GetComponent<Dungeon>();
        }

        // 기존 마을·무기 선택실 생성 코드가 호출하는 함수입니다.
        internal void ApplyNormal(RoomAuthoring room)
        {
            RegisterRoom(room, false, false);
        }

        // 기존 전투 방 생성 코드가 호출하는 함수입니다.
        internal void ApplyStageRoom(
            RoomAuthoring room,
            StageLayout layout,
            int segment)
        {
            if (room == null) return;

            int index = room.RoomIndex;

            bool isBoss =
                ExpeditionProgress.IsBossRoomAt(layout, segment, index);

            bool isCombat =
                ExpeditionProgress.KindAt(layout, segment, index)
                == ExplorationRoomKind.Combat;

            RegisterRoom(room, isCombat, isBoss);
        }

        // 같은 방은 중복 등록하지 않고 분류만 갱신합니다.
        private void RegisterRoom(
            RoomAuthoring room,
            bool isCombat,
            bool isBoss)
        {
            if (room == null) return;

            RoomEntry entry = registeredRooms.Find(
                item => item.Room == room);

            if (entry == null)
            {
                entry = new RoomEntry { Room = room };
                registeredRooms.Add(entry);
            }

            entry.IsCombat = isCombat;
            entry.IsBoss = isBoss;

            ApplyScale(entry);
        }

        private void Update()
        {
            // 비활성화된 방도 목록에 있으므로 함께 갱신됩니다.
            for (int i = registeredRooms.Count - 1; i >= 0; i--)
            {
                RoomEntry entry = registeredRooms[i];

                // 씬 전환 등으로 삭제된 방은 목록에서 제거합니다.
                if (entry.Room == null)
                {
                    registeredRooms.RemoveAt(i);
                    continue;
                }

                ApplyScale(entry);
            }
        }

        private void ApplyScale(RoomEntry entry)
        {
            RoomAuthoring room = entry.Room;

            float scale = entry.IsBoss
                ? 1f
                : Mathf.Max(
                    0.1f,
                    entry.IsCombat ? combatRoomScale : normalRoomScale);

            if (Mathf.Approximately(room.LayoutScale, scale) && room.transform.localScale == Vector3.one)
                return;

            room.transform.localScale = Vector3.one;
            ApplyLayout(entry, room.transform, scale);
            room.LayoutScale = scale;

            if (room.RuntimeClearAreas.Count > 0)
                room.RefreshRuntimeClearAreas();
            RefreshCollisionData(room);
        }

        // 배치된 오브젝트의 기준점만 옮깁니다. 그림자, 이미지, 충돌 영역은 원래 간격을 유지합니다.
        private static void ApplyLayout(RoomEntry entry, Transform parent, float scale)
        {
            foreach (Transform child in parent)
            {
                MoveAnchor(entry, child, scale);
                if (child.TryGetComponent(out RoomDoor door))
                {
                    // 생성형 방의 도착 지점은 방 바로 아래에서 별도로 처리됩니다.
                    if (door.Arrival && door.Arrival.parent == child)
                        MoveAnchor(entry, door.Arrival, scale);
                    continue;
                }

                if (child.TryGetComponent(out WorldProp prop))
                {
                    if (prop.Flat && prop.name is "floor_texture_original" or "Trail soil" or "Sunlit dust road")
                        ResizeFloor(entry, child, scale);
                    continue;
                }

                if (child.childCount > 0 && !child.TryGetComponent<Renderer>(out _) &&
                    !child.TryGetComponent<WorldFootprint>(out _))
                    ApplyLayout(entry, child, scale);
            }
        }

        private static Vector3 ScaleXZ(Vector3 value, float scale)
        {
            return new Vector3(value.x * scale, value.y, value.z * scale);
        }

        private static void MoveAnchor(RoomEntry entry, Transform target, float scale)
        {
            target.TryGetComponent(out LandscapeParallax parallax);
            if (!entry.Positions.TryGetValue(target, out var original))
            {
                // 복제한 방과 뒤늦게 생긴 분기 문도 처음 발견했을 때 1배 좌표를 저장합니다.
                var position = parallax ? parallax.LocalAnchor : target.localPosition;
                original = ScaleXZ(position, 1f / entry.Room.LayoutScale);
                entry.Positions.Add(target, original);
            }

            target.localPosition = ScaleXZ(original, scale);
            if (parallax) parallax.LocalAnchor = target.localPosition;
        }

        private static void ResizeFloor(RoomEntry entry, Transform floor, float scale)
        {
            if (!entry.FloorSizes.TryGetValue(floor, out var size))
            {
                size = ScaleXZ(floor.localScale, 1f / entry.Room.LayoutScale);
                entry.FloorSizes.Add(floor, size);
            }
            floor.localScale = ScaleXZ(size, scale);
        }

        private void RefreshCollisionData(RoomAuthoring room)
        {
            if (dungeon == null)
                dungeon = GetComponent<Dungeon>();

            if (dungeon == null) return;

            // 변경된 Transform을 기준으로 장애물 범위를 다시 읽습니다.
            WesternEnvironment.Layout captured = room.Capture();

            // 방문하지 않은 방의 저장된 충돌 정보도 갱신합니다.
            if (dungeon.Rooms != null)
            {
                foreach (ExplorationRoom runtimeRoom in dungeon.Rooms)
                {
                    if (runtimeRoom == null ||
                        runtimeRoom.Layout == null ||
                        runtimeRoom.Layout.Authored != room)
                    {
                        continue;
                    }

                    runtimeRoom.Layout.Obstacles.Clear();
                    runtimeRoom.Layout.Obstacles.AddRange(
                        captured.Obstacles);

                    runtimeRoom.Layout.Buildings.Clear();
                    runtimeRoom.Layout.Buildings.AddRange(
                        captured.Buildings);
                }
            }

            // 전역 충돌 배열에는 현재 플레이하는 방만 넣어야 합니다.
            if (GetActiveRoom() != room) return;

            dungeon.RefreshActiveRoomLayout(captured);
        }

        private RoomAuthoring GetActiveRoom()
        {
            // 별도로 만든 실내·보스 시험실의 충돌 정보를 덮어쓰지 않습니다.
            if (dungeon.InsideHouse || dungeon.InBossTrial)
                return null;

            if (dungeon.InPractice)
                return dungeon.PracticeRoom;

            if (dungeon.IsTown)
                return dungeon.Scene ? dungeon.Scene.Hirva : null;

            if (dungeon.Rooms == null ||
                dungeon.MapIndex < 0 ||
                dungeon.MapIndex >= dungeon.Rooms.Length)
            {
                return null;
            }

            ExplorationRoom current =
                dungeon.Rooms[dungeon.MapIndex];

            return current?.Layout?.Authored;
        }

    }
}
