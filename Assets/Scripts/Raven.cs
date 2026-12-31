using UnityEngine;
using WesternLemegeton.Passives;
using WesternLemegeton.Stigmas;
namespace WesternLemegeton
{
 public enum RavenState { Idle, Follow, Attack, Return, ComboWindup, ComboDash, LinkAttack }
 [DefaultExecutionOrder(350)]
 public class Raven:MonoBehaviour
 {
  [Tooltip("이 거리 안에 들어오면 접근을 멈추고 공격합니다.")]
  [Min(.1f)] public float AttackRange=1.3f;
  [Tooltip("그림자는 지면에 두고 외형만 띄우는 높이")]
  [Min(0)] public float FlightHeight=1.2f;
  const int RavenRenderOrder=8000;
  float EffectiveAttackRange=>Mathf.Max(.1f,AttackRange);

  // 한 프레임의 이동량이 커도 사거리를 지나쳐 적 중심까지 들어가지 않습니다.
  Vector2 ApproachTarget(Vector2 from,Vector2 target,float step)
  {
   float distance=Vector2.Distance(from,target);
   if(distance<=EffectiveAttackRange)return from;
   return Vector2.MoveTowards(from,target,Mathf.Min(step,distance-EffectiveAttackRange*.99f));
  }
  void LateUpdate()
  {
   // PaperCard(300)가 표시 위치를 계산한 뒤 외형만 조정합니다.
   // 루트 이동 좌표와 그림자를 올리지 않으므로 전투 거리 판정은 유지됩니다.
   if(art)
   {
    var card=art.GetComponent<PaperCard>();
    if(card&&card.Visible)
    {
     card.Visible.transform.position=PaperWorld.Point(art.transform.position)+card.RenderOffset+Vector3.up*Mathf.Max(0,FlightHeight);
     card.Visible.sortingOrder=RavenRenderOrder;
     var group=card.Visible.GetComponent<UnityEngine.Rendering.SortingGroup>();
     if(group){group.sortAtRoot=true;group.sortingOrder=RavenRenderOrder;}
    }
   }
   var presentation=GetComponent<ActorPresentation>();
   if(presentation&&presentation.UseCustomVisual&&presentation.CustomVisual)
   {
    if(presentation.SpriteFrames)
     presentation.CustomVisual.position=PaperWorld.Point(presentation.SpriteFrames.transform.position)+presentation.VisualOffset+Vector3.up*Mathf.Max(0,FlightHeight);
    var group=presentation.CustomVisual.GetComponent<UnityEngine.Rendering.SortingGroup>();
    if(!group)group=presentation.CustomVisual.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
    group.sortAtRoot=true;group.sortingOrder=RavenRenderOrder;
   }
  }
  public float Active,Cooldown,LinkWindow,LinkCooldown,ComboFlash;public string Status="동행";
  public RavenState CurrentState {get;private set;}
  public bool ComboBusy=>comboPhase!=0;
  public Enemy AttackTarget=>comboTarget;
  public int ComboDashStarts {get;private set;} public int ComboEffects {get;private set;} public int LastComboHits {get;private set;}
  readonly System.Collections.Generic.Queue<Enemy> comboQueue=new System.Collections.Generic.Queue<Enemy>();
  readonly System.Collections.Generic.HashSet<int> comboVictims=new System.Collections.Generic.HashSet<int>();
  Enemy comboTarget;bool returning;int comboPhase;float comboElapsed,trailClock;Vector2 dashStart;
  const float ActivityRadius=7,WindupDuration=.18f,ComboDashDuration=.24f;
  public bool Linking=>linkTime>0; public Enemy LinkTarget=>linkTarget;
  Enemy marked,linkTarget;float attack,linkTime;long offerId=-1;[SerializeField] SpriteRenderer art;
  void Awake(){if(!art)art=CombatArt.Actor(transform,"Raven",1.1f);}
  public void ResetForRun(){Cooldown=LinkCooldown=attack=0;offerId=-1;ComboDashStarts=ComboEffects=LastComboHits=0;ResetAt(Vector2.zero);}
  public void ResetAt(Vector2 p){transform.position=p+new Vector2(-1,1);Active=LinkWindow=linkTime=ComboFlash=0;returning=false;marked=linkTarget=null;Status="동행";comboPhase=0;comboTarget=null;comboQueue.Clear();comboVictims.Clear();CurrentState=RavenState.Idle;}
  Enemy RavenNearest(Vector2 point, float radius)
  {
   Enemy best=null;
   foreach(var e in Dungeon.I.Enemies)
   {
    if(!e || e.Dead || e.ExcludeFromRavenTarget || !e.gameObject.activeInHierarchy)continue;
    float distance=Vector2.Distance(point,e.transform.position);
    if(distance<radius){radius=distance;best=e;}
   }
   return best;
  }
  public void Mark(Enemy e){marked=e && !e.ExcludeFromRavenTarget ? e : null;}
  public void Command(){if(Cooldown>0||!Dungeon.I.Running||Dungeon.I.IsTown)return;Active=Dungeon.I.PassiveStats.Evaluate("CrowDuration",60);Cooldown=10*Dungeon.I.Seals.RavenCooldownScale;attack=0;Ink.Ring(transform.position,1.1f,Ink.Cyan);}
  public void OfferLink(Enemy e,long id)
  {
   if(LinkCooldown>0||Linking)return;var g=Dungeon.I;
   if(!e||e.Dead||e.ExcludeFromRavenTarget)e=RavenNearest(g.Pos,7);if(!e||Vector2.Distance(e.transform.position,g.Pos)>7)return;
   if(id!=offerId||!linkTarget||linkTarget.Dead||e.AttackPower>linkTarget.AttackPower)linkTarget=e;
   offerId=id;LinkWindow=6;
  }
  public bool TryLink()
  {
   var g=Dungeon.I;if(!g.Running||g.IsTown||LinkWindow<=0||LinkCooldown>0||Linking||ComboBusy||comboQueue.Count>0)return false;
   if(!linkTarget||linkTarget.Dead||linkTarget.ExcludeFromRavenTarget||Vector2.Distance(linkTarget.transform.position,g.Pos)>7)linkTarget=RavenNearest(g.Pos,7);
   if(!linkTarget)return false;
   linkTime=.6f;LinkWindow=0;Status="연계 공격";return true;
  }
  public void ComboFollowup(Enemy original)
  {
   var g=Dungeon.I;if(!g||!g.Running||g.IsTown)return;ComboFlash=1.5f;
   var marker=new GameObject("Crow combo indicator",typeof(SpriteRenderer));marker.transform.position=g.Pos+Vector2.up*1.8f;
   var sr=marker.GetComponent<SpriteRenderer>();sr.sprite=CombatArt.Get("RavenPortrait");marker.transform.localScale=Vector3.one*(.85f/sr.sprite.bounds.size.y);sr.sortingOrder=1100;PaperWorld.Attach(sr,false);marker.AddComponent<Fade>().Init(.75f);
   comboQueue.Enqueue(original);
   if(!ComboBusy&&!Linking)BeginCombo();
  }
  bool ValidComboTarget(Enemy e)=>e&&!e.Dead&&!e.ExcludeFromRavenTarget&&!comboVictims.Contains(e.GetInstanceID())&&Vector2.Distance(e.transform.position,Dungeon.I.Pos)<=ActivityRadius;
  Enemy Replacement(Vector2 origin)
  {
   Enemy best=null;float distance=float.MaxValue;
   foreach(var e in Dungeon.I.Enemies)if(ValidComboTarget(e)){float d=Vector2.Distance(origin,e.transform.position);if(d<distance){distance=d;best=e;}}
   return best;
  }
  void BeginCombo()
  {
   comboVictims.Clear();LastComboHits=0;var requested=comboQueue.Dequeue();comboTarget=ValidComboTarget(requested)?requested:Replacement(Dungeon.I.Pos);
   // The icon has already spawned. No target means no dash or dash effects.
   if(!comboTarget){EndCombo();return;}
   comboPhase=1;comboElapsed=0;CurrentState=RavenState.ComboWindup;Status="연계 준비";
  }
  void EndCombo(){returning=true;comboPhase=0;comboTarget=null;CurrentState=RavenState.Return;Status="복귀";}
  void TickCombo(float dt)
  {
   if(!ValidComboTarget(comboTarget))
   {
    comboTarget=Replacement(Dungeon.I.Pos);
    if(!comboTarget){EndCombo();return;}
    comboPhase=1;comboElapsed=0;
   }
   comboElapsed+=dt;
   if(comboPhase==1)
   {
    CurrentState=RavenState.ComboWindup;Status="연계 준비";CombatArt.Pose(art,"Raven",1.2f);
    art.transform.localRotation=Quaternion.Euler(0,0,-15);
    if(comboElapsed<WindupDuration)return;
    comboPhase=2;comboElapsed=0;trailClock=0;dashStart=transform.position;ComboDashStarts++;
   }
   CurrentState=RavenState.ComboDash;Status="콤보 돌진";
   CombatArt.Pose(art,"Raven",1.45f);Vector2 end=ApproachTarget(dashStart,comboTarget.transform.position,float.MaxValue);art.flipX=comboTarget.transform.position.x<transform.position.x;
   Vector2 previous=transform.position;float t=Mathf.Clamp01(comboElapsed/ComboDashDuration);
   transform.position=Vector2.Lerp(dashStart,end,t*t*(3-2*t));art.transform.localRotation=Quaternion.Euler(0,0,(art.flipX?1:-1)*18);
   trailClock-=dt;if(trailClock<=0&&Vector2.Distance(previous,transform.position)>.01f)
   {trailClock=.035f;Ink.Line(previous,transform.position,new Color(.67f,.34f,1),.23f,.18f);ComboEffects++;}
   if(t<1)return;
   Enemy hit=comboTarget;comboVictims.Add(hit.GetInstanceID());LastComboHits++;
   DealDamage(hit,18,StigmaAttackKind.Followup);Ink.Ring(transform.position,.85f,new Color(.75f,.45f,1),.22f);Ink.Burst(transform.position,Ink.Cyan,6);ComboEffects++;
   if(LastComboHits>=2){EndCombo();return;}
   comboTarget=Replacement(transform.position);if(!comboTarget){EndCombo();return;}
   comboPhase=1;comboElapsed=0;
  }
  void Update()
  {
   var g=Dungeon.I;if(!g.Running || g.InsideHouse)return;float dt=Time.deltaTime;
   if (Active == 0 && Cooldown > 0)
   {
   Cooldown = Mathf.Max(0, Cooldown - dt);
   }
   LinkCooldown=Mathf.Max(0,LinkCooldown-dt);LinkWindow=Mathf.Max(0,LinkWindow-dt);ComboFlash=Mathf.Max(0,ComboFlash-dt);Active=Mathf.Max(0,Active-dt);attack-=dt;
   if(ComboBusy){TickCombo(dt);return;}
   if(!Linking&&comboQueue.Count>0){BeginCombo();if(ComboBusy)return;}
   if(Linking)
   {
    CurrentState=RavenState.LinkAttack;linkTime-=dt;CombatArt.Pose(art,"RavenLink",1.8f);
    if(linkTarget&&!linkTarget.Dead)transform.position=ApproachTarget(transform.position,linkTarget.transform.position,dt*25);
    if(linkTime<=0){Vector2 p=linkTarget&&!linkTarget.Dead?(Vector2)linkTarget.transform.position:(Vector2)transform.position;foreach(var e in g.Enemies)if(e&&!e.Dead&&Vector2.Distance(p,e.transform.position)<2.5f)DealDamage(e,45,StigmaAttackKind.Link);Ink.Ring(p,2.5f,Ink.Cyan,.4f);LinkCooldown=8*g.Seals.SkillCooldownScale;linkTarget=null;}return;
   }
   CombatArt.Pose(art,"Raven",1.1f);
   Vector2 follow=g.Pos+new Vector2(-.95f,1.15f+Mathf.Sin(Time.time*3)*.15f),goal=follow;Enemy target=null;
   float searchRadius = g.PassiveStats.Evaluate(WesternPassiveStatKeys.RavenRange, ActivityRadius);
   if(Active>0&&!returning){target=marked&&!marked.Dead&&!marked.ExcludeFromRavenTarget&&Vector2.Distance(marked.transform.position,g.Pos)<searchRadius?marked:RavenNearest(g.Pos,searchRadius);if(target){goal=target.transform.position;Status="공격";}else Status="탐색";}
   else Status=returning?"복귀":Vector2.Distance(transform.position,follow)>1?"추적":"동행";
   if(returning&&Vector2.Distance(transform.position,follow)<.3f){returning=false;Status="동행";}
   if(Vector2.Distance(transform.position,g.Pos)>9){Ink.Burst(transform.position,Ink.Cyan,4);transform.position=follow;target=null;goal=follow;Status="복귀";}
   CurrentState=Status=="공격"?RavenState.Attack:Status=="복귀"?RavenState.Return:Status=="동행"?RavenState.Idle:RavenState.Follow;
   art.flipX=goal.x<transform.position.x;
   float step=dt*Mathf.Max(5,g.PassiveStats.Evaluate(StigmaStats.RavenMove,10));
   transform.position=target?ApproachTarget(transform.position,goal,step):Vector2.MoveTowards(transform.position,goal,step);
   art.transform.localRotation=Quaternion.Euler(0,0,Mathf.Sin(Time.time*13)*8);
   if(target&&Vector2.Distance(transform.position,target.transform.position)<=EffectiveAttackRange&&attack<=0){attack=.5f/Mathf.Max(.1f,g.PassiveStats.Evaluate(StigmaStats.RavenSpeed,1));DealDamage(target,10,StigmaAttackKind.Basic);Ink.Line(transform.position,target.transform.position,Ink.Cyan,.13f,.2f);g.Sound();}
  }
  void DealDamage(Enemy enemy,float damage,StigmaAttackKind kind)
  {
   var g=Dungeon.I;
   if (enemy.HandlesDirectHit(StigmaOwner.Raven, false, 0)) return;
   g.Stigmas.Combat.Hit(enemy,StigmaOwner.Raven,kind,EvaluateRavenDamage(damage));
   g.Seals.RavenHit(enemy);
  }
  // Evaluate the owner's common attack modifiers once before routing the hit.
  private float EvaluateRavenDamage(float baseDamage)=>Dungeon.I.PassiveStats.Evaluate(WesternPassiveStatKeys.RavenAttack,baseDamage);
 }
}




