# 방 크기와 카메라 시야 조작 가이드

## 1. Unity에서 설정하고 확인하기

1. **Play를 종료합니다.** Project 창에서 [`Assets/Resources/Session/GameSession.prefab`](../Assets/Resources/Session/GameSession.prefab)을 더블클릭합니다.
2. Hierarchy에서 **GameSession → Game_Systems**를 선택합니다.
3. Inspector에서 바꾸려는 기능을 찾습니다.
   - **방 크기**를 바꿀 때는 **Room Scale Settings**에서 `Normal Room Scale` 또는 `Combat Room Scale`을 수정합니다.
   - **카메라**를 바꿀 때는 **Vision Manager**에서 `Town Room`, `Non Combat Room`, `Combat Room`, `Boss Room` 중 하나를 펼칩니다. 그 안에서 각도, 거리, 시야각, 전환 시간, 이동 범위와 추적률을 수정합니다.
4. **Ctrl + S**로 저장하고 프리팹 편집 화면을 나갑니다. 아래 표에서 확인할 씬을 열고 **Play**를 누릅니다.
5. Game 창에서 헌터를 방 중앙에서 좌우 끝과 상하 끝까지 이동시킵니다. 문과 장애물 위치, 화면에 보이는 범위, 카메라가 따라오다 멈추는 지점을 확인합니다.

| 확인할 내용 | 열어 볼 씬 | 확인 방법 |
|---|---|---|
| 마을과 헌터 하우스 | [Lobby](../Assets/Scenes/Lobby.unity) | 마을에서 이동한 뒤 집 안으로 들어갑니다. |
| 비전투방과 전투방 | [Game](../Assets/Scenes/Game.unity) | 무기 선택실을 나와 전투방으로 이동합니다. 상점과 제단에서도 비교합니다. |
| 보스 선택실과 보스방 | [Debug](../Assets/Scenes/Debug.unity) | 선택실에서 보스를 고르고 시험장으로 들어갑니다. 선택실은 비전투방입니다. |
| 게임 시작부터 전체 흐름 | [MainMenu](../Assets/Scenes/MainMenu.unity) | 메뉴에서 게임을 시작하고 마을을 거쳐 원정에 들어갑니다. |

> **기존 [Main.unity](../Assets/Scenes/Main.unity)를 직접 실행할 때**는 해당 씬의 Hierarchy에서 `Game_Systems`를 선택하고 같은 항목을 수정한 뒤 씬을 저장합니다. 이 씬과 `GameSession.prefab`의 값은 따로 저장됩니다. 두 실행 방식에 모두 적용하려면 양쪽을 수정합니다.

**플레이 중 시험하기** — Hierarchy에서 실행 중인 `Game_Systems`를 검색해 한 항목씩 바꿔 봅니다. 원하는 값을 기록하고 Play를 종료한 뒤 위 절차로 원본에 저장합니다. 실행 중인 오브젝트에만 입력한 값은 종료하면 사라집니다.

### 원하는 결과별 조작 예시

아래 값은 시험용입니다. 거리와 여백은 Unity 월드 좌표 단위로 표시합니다. 한 번에 한 항목씩 바꾸면 효과를 구분하기 쉽습니다.

| 원하는 결과 | 바꿀 항목 | 확인할 변화 |
|---|---|---|
| 일반 전투방의 가로·세로 길이를 20% 늘리기 | `Room Scale Settings → Combat Room Scale`을 `1`에서 `1.2`로 | 방의 크기가 30 × 18에서 36 × 21.6으로 바뀌고 문과 장애물 사이가 벌어집니다. |
| 전투방에서 헌터를 더 크게 보기 | `Vision Manager → Combat Room → Distance`를 `26`에서 `22`로 | 방 크기와 이동 거리는 유지되고 화면에 캐릭터가 크게 보입니다. |
| 마을에서 좌우로 더 멀리 따라가기 | `Town Room → Horizontal Margin`을 `9`에서 `6`으로 | 1배 마을에서 주시점이 중앙에서 좌우로 이동할 수 있는 최대 거리가 6에서 9로 늘어납니다. |
| 보스방에서 상하로만 고정하기 | `Boss Room → Vertical Follow`를 `0`으로 | 일반 추적 중에는 좌우로만 따라갑니다. |
| 방 입장 시 줌 전환 확인하기 | `Combat Room → Distance`를 `30`, `Transition Seconds`를 `2`로 | 거리 26인 방에서 전투방에 들어가면 2초에 걸쳐 멀어집니다. 컷신이 있다면 끝난 뒤 확인합니다. |

## 2. 방마다 어떤 설정이 적용되나요?

**방 크기는 두 그룹, 카메라는 네 그룹**으로 조절합니다. 같은 그룹에 속한 방은 설정을 공유합니다.

| 장소 | Room Scale Settings | Vision Manager |
|---|---|---|
| 마을 야외 | Normal Room Scale | Town Room |
| 무기 선택실, 상점, 성흔 제단, 비전투 입구 | Normal Room Scale | Non Combat Room |
| 헌터 하우스 내부, 보스 선택실 | 별도 제작된 크기 유지 | Non Combat Room |
| 일반 전투방 | Combat Room Scale | Combat Room |
| 스테이지 보스방 | 1배 고정 | Boss Room |
| 보스 시험장 | 시험장 고유 크기 유지 | Boss Room. 직교 카메라 전용 시험장은 별도 구도 사용 |

첫 스테이지에서 전투가 시작되는 입구는 전투방으로 분류합니다. 방을 클리어해도 방 종류는 유지됩니다. 일반 전투방에 보스를 디버그로 소환해도 기본 카메라는 `Combat Room`을 사용합니다.

### Room Scale Settings로 방 크기 조절하기

| 항목 | 분리 씬용 GameSession 프리팹 | 기존 Main 씬 |
|---|---:|---:|
| Normal Room Scale | 1 | 1 |
| Combat Room Scale | 1 | 1.5 |

배율의 최솟값은 `0.1`입니다. 표준 방은 1배일 때 가로 30, 세로 18이며 1.2배일 때 가로 36, 세로 21.6입니다. 배율은 방 중심을 기준으로 바닥과 이동 경계를 넓히고 문, 스폰 지점, 장애물의 위치를 옮깁니다. 헌터, 몬스터, 일반 배치물의 크기는 유지됩니다.

방 크기를 조정할 때는 이 컴포넌트의 배율을 사용합니다. 실행 중에는 방 루트의 `Transform → Scale`이 `(1, 1, 1)`로 정리됩니다. 배율을 변경한 뒤에는 출입문을 통과하고 장애물 옆을 걸어 보며 통행 공간도 확인합니다.

### Vision Manager로 시야 조절하기

**주시점**은 카메라가 바라보는 게임 속 지점입니다. 아래 표에서 가로는 화면의 좌우, 세로는 방의 위아래 방향입니다.

| Inspector 항목 | 입력 범위 | 조절 효과 |
|---|---|---|
| Pitch | 1~89° | 높일수록 지면을 위에서 수직에 가깝게 내려다봅니다. |
| Distance | 0.1 이상 | 주시점에서 카메라까지의 거리입니다. 줄이면 캐릭터가 크게 보입니다. |
| FOV | 1~179° | 세로 시야각입니다. 높이면 같은 거리에서 더 넓게 보입니다. |
| Transition Seconds | 0초 이상 | 입장할 방의 각도·거리·FOV에 도달하는 시간입니다. 0이면 즉시 적용합니다. |
| Horizontal Margin | 0 이상 | 좌우 벽과 주시점 사이에 남길 거리입니다. 줄이면 좌우 이동 범위가 넓어집니다. |
| Vertical Margin | 0 이상 | 상하 벽과 주시점 사이에 남길 거리입니다. 줄이면 상하 이동 범위가 넓어집니다. |
| Horizontal Follow | 0~1 | 방 중심에서 헌터가 좌우로 이동한 거리 중 카메라가 따라가는 비율입니다. |
| Vertical Follow | 0~1 | 방 중심에서 헌터가 위아래로 이동한 거리 중 카메라가 따라가는 비율입니다. |

**Follow**가 0이면 그 축은 방 중앙에 고정됩니다. 헌터가 방 중앙에서 오른쪽으로 4만큼 이동하면 추적률 0.5에서는 주시점이 2만큼, 추적률 1에서는 4만큼 움직입니다. 어느 경우든 **Margin**으로 정한 한계에서 멈춥니다. 추적률은 이동 거리의 비율이며, 카메라가 따라붙는 시간은 별도로 처리됩니다.

### 현재 저장값과 복구 기준

두 실행 방식의 카메라 값은 같습니다. 네 방의 각도와 거리는 개별적으로 다시 조정할 수 있습니다.

| 방 설정 | Pitch | Distance | FOV | 전환 시간 | 좌우 여백 | 상하 여백 | 좌우 추적률 | 상하 추적률 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Town Room | 47° | 26 | 38° | 1초 | 9 | 6.5 | 1 | 1 |
| Non Combat Room | 47° | 26 | 38° | 1초 | 9 | 6.5 | 1 | 1 |
| Combat Room | 47° | 26 | 38° | 1.5초 | 9 | 6.5 | 1 | 1 |
| Boss Room | 47° | 26 | 38° | 2초 | 9 | 6.5 | 0.7 | 0.45 |

방이 바뀌면 주시점은 새 방으로 바로 이동합니다. 각도·거리·FOV가 같은 방끼리는 전환 시간을 길게 설정해도 줌이나 기울기 변화가 보이지 않습니다.

## 3. 프리팹과 컴포넌트 연결 구조

일반적인 수치 조정은 **Game_Systems**에서 끝납니다. 연결은 프로젝트에 이미 설정되어 있습니다. 아래 표는 담당자가 값이 어디에서 적용되는지 확인하거나 연결을 점검할 때 사용합니다.

| 기능 | 위치와 담당 컴포넌트 | 연동 대상과 역할 |
|---|---|---|
| 공용 오브젝트 생성 | 각 분리 씬의 [Scene Content](../Assets/Scripts/SceneContent.cs)와 `GameSession` 루트의 [Game Manager](../Assets/Scripts/GameManager.cs) | 공용 세션이 없으면 프리팹을 생성합니다. 씬이 바뀔 때 마을과 방 정보를 `Dungeon`에 전달합니다. |
| 카메라와 헌터 연결 | `Game_Systems`의 [Game Scene Bindings](../Assets/Scripts/Authoring/GameSceneBindings.cs) | `Game Camera`에 `Main Camera`, `Hunter`에 헌터가 연결됩니다. `Dungeon`이 이 참조를 읽습니다. |
| 방 분류와 설정 전달 | `Game_Systems`의 [Dungeon](../Assets/Scripts/Dungeon.cs) | [ExpeditionProgress](../Assets/Scripts/ExpeditionProgress.cs)와 현재 장소를 보고 방 종류를 정합니다. 방 중심과 헌터 위치를 `Vision Manager`에 전달합니다. |
| 방 배율 적용 | `Game_Systems`의 [Room Scale Settings](../Assets/Scripts/Authoring/RoomScaleSettings.cs) | `Dungeon`과 [Stage Dungeon Builder](../Assets/Scripts/Room/Runtime/StageDungeonBuilder.cs)가 등록한 방의 바닥과 배치를 조정하고 충돌 정보를 갱신합니다. |
| 방 경계와 배치 정보 | [Hirva.prefab](../Assets/Editable/Rooms/Hirva.prefab)과 [Room_01~Room_06 프리팹](../Assets/Editable/Rooms)의 [Room Authoring](../Assets/Scripts/Authoring/RoomAuthoring.cs) | 배율이 반영된 방의 절반 크기를 제공합니다. [Rules.RoomHalfSize](../Assets/Scripts/Rules.cs)가 현재 방의 경계를 읽어 이동과 카메라 추적에 사용합니다. |
| 시야와 추적 | `Game_Systems`의 [Vision Manager](../Assets/Scripts/VisionManager.cs) | 방 경계와 추적 설정으로 주시점을 계산합니다. [PaperWorld](../Assets/Scripts/PaperWorld.cs)가 실제 카메라 위치와 각도, FOV를 적용합니다. |

### 특수 연출과 연결되는 곳

- **컷신**에서는 [Cinematic Director](../Assets/Scripts/Cinematics/CinematicDirector.cs) 또는 보스 전용 연출이 카메라를 제어합니다. 일반 방 설정은 컷신이 끝난 뒤 확인합니다.
- **제스퍼**의 [Jasper.prefab](../Assets/Editable/Actors/Jasper.prefab)에는 `Jasper View`와 `Jasper Blind`가 있습니다. 전자는 1페이즈 전장을 한 화면에 담는 구도를, 후자는 2페이즈 밝기·시야 가림·흔들림을 `Vision Manager`에 요청합니다.
- **팔라딘 전용 시험장**은 직교 카메라를 사용합니다. `Dungeon`의 `SanctuaryFocus`와 `SanctuaryCameraSize`가 패턴에 맞춰 주시점과 표시 범위를 정합니다.

## 4. 설정이 예상과 다를 때

| 증상 | 확인할 내용 |
|---|---|
| 값을 저장했는데 실행하면 그대로임 | 실행한 씬이 `Main`인지 분리 씬인지 확인합니다. 분리 씬은 `GameSession.prefab`에 저장된 값을 읽습니다. |
| 헌터 하우스에서 카메라가 움직이지 않음 | 방의 절반 크기가 좌우 6, 상하 4라 기본 여백보다 작습니다. 움직이게 하려면 `Non Combat Room`의 여백을 각각 6과 4보다 작게 설정합니다. 다른 비전투방에도 적용됩니다. |
| 방을 키웠는데 화면에 방 전체가 들어오지 않음 | 배율을 키우면 이동 가능한 공간이 늘어납니다. 한 화면에 더 많이 담으려면 해당 방의 `Distance` 또는 `FOV`도 높입니다. |
| 프리팹에서 `Hirva`와 `Rooms`가 비어 있음 | 분리 씬에서는 실행할 때 `Scene Content`가 채웁니다. 마을은 `Lobby`의 `Town`, 던전은 `Game`의 `Rooms` 연결을 확인합니다. |
