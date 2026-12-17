using UnityEngine;
namespace WesternLemegeton
{
 [System.Serializable]public class SandDrift
 {
  public Transform Root;
  public SpriteRenderer Sprite;
  public float Speed,Alpha,Phase;
  public bool Cloud;
  [System.NonSerialized] public Vector2? DriftPosition;
 }
 public sealed class AuthoredAtmosphere:MonoBehaviour
 {
  public SandDrift[] Particles;public RoomAuthoring Room;float age;
  void Update()
  {
   var g=Dungeon.I;if(!g||!g.Running&&g.State!=RunState.Title&&g.State!=RunState.Cinematic)return;
   age+=Time.deltaTime;float gust=.85f+.65f*Mathf.Pow(.5f+.5f*Mathf.Sin(age*.7f),2);
   foreach(var d in Particles)
   {
    if(!d.Root||!d.Sprite)continue;
    // 모래의 이동은 1배 좌표에서 계산하고, 그릴 때만 방의 가로·세로 배율을 적용합니다.
    var local = d.Root.localPosition;
    var p = d.DriftPosition ?? new Vector2(local.x, local.z) / Room.LayoutScale;
    p.x += d.Speed * gust * Time.deltaTime;
    p.y -= d.Speed * .13f * Time.deltaTime;
    if (p.x > 26) { p.x = -26; p.y = -11 + Mathf.Repeat(p.y + 17.3f, 27); }
    d.DriftPosition = p;
    var offset = p * Room.LayoutScale;
    d.Root.localPosition = new Vector3(offset.x, local.y, offset.y);
    float edge=Mathf.Clamp01((26-Mathf.Abs(p.x))/4),distance=Vector2.Distance(offset,g.Pos-Room.Center);float clear=Mathf.Lerp(d.Cloud?.22f:.5f,1,Mathf.InverseLerp(2,7,distance));
    d.Sprite.color=new Color(1,.78f,.5f,d.Alpha*edge*clear*(.5f+.5f*gust));
   }
  }
 }
}
