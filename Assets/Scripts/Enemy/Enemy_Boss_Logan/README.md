# Logan

패턴의 순서와 프리팹 수치는 [몬스터 도감](../../../../Docs/Monsters.md#001-logan)에서 확인한다.

- `LoganBossAttack`과 `LoganPhaseTwo`는 같은 컴포넌트다. 페이즈 전환, 평타와 스킬 선택, 후딜과 쿨타임을 관리한다. 로건 프리팹의 **Basic Attack Cooldown**과 **Skill Cooldown**으로 두 주기를 독립적으로 조정한다.
- **Machine Gun → Shot Interval**은 기관총 탄환 사이 시간이다. **Machine Gun Spread**는 좌우 탄퍼짐의 전체 각도다.
- `LoganMovement`는 거리를 유지하며 선회하거나 헌터에게 접근한다. **Orbit Radius**는 선회 거리이고 공격 시작 거리는 각 패턴에서 정한다.
- `LoganDynamiteVolley`는 폭탄과 도화선을 관리하고 `LoganAttachedDynamite`는 헌터에게 붙어 있는 동안의 피격 처리를 담당한다. 부착 표적은 실행 시 생성된다.
- `LoganGunRange`는 사격 범위를 표시하고 `LoganDynamiteDodge`는 회피 도약할 위치를 찾는다.

Unity 검사 메뉴는 **Western Lemegeton → Tests → Check Logan**이다.
