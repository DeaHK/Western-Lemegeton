using UnityEngine;
using UnityEngine.Rendering;
namespace WesternLemegeton
{
 public class LandscapeParallax:MonoBehaviour
 {
  public float Factor;
  Vector3? localAnchor;
  internal Vector3 LocalAnchor
  {
   get => localAnchor ?? transform.localPosition;
   set => localAnchor = value;
  }

  void Start()
  {
   LocalAnchor = transform.localPosition;
  }

  void LateUpdate()
  {
   if (!Dungeon.I) return;
   // 방 크기가 바뀌면 배경의 기준점도 새 위치를 따라갑니다.
   var parent = transform.parent;
   var anchor = parent ? parent.TransformPoint(LocalAnchor) : LocalAnchor;
   float offset = (Dungeon.I.Cam.transform.position.x - Rules.RoomOrigin.x) * Factor;
   transform.position = anchor + Vector3.right * offset;
  }
 }
}
