using System.Collections.Generic;
using UnityEngine;
using WesternLemegeton.Passives;
using WesternLemegeton.Stigmas;

namespace WesternLemegeton
{
    public enum RunState { Title, Town, Combat, Reward, Exit, Paused, Dead, Victory, Route, WaveBreak, SigilChoice, CardChoice, Cinematic, Dialogue }

    [RequireComponent(typeof(RoomScaleSettings), typeof(VisionManager))]
    public partial class Dungeon : MonoBehaviour
    {
        #region Fields and state by responsibility

        // Singleton / Scene / Runtime references
        public static Dungeon I;
        public GameSceneBindings Scene;
        internal RoomScaleSettings RoomScales { get; private set; }
        public Player Hero;
        public Raven Crow;
        public TownNpcDialogueController NpcDialogue { get; private set; }
        GameHUD hud;
        public StigmaManager Stigmas { get; private set; }
        public readonly RunWallet Wallet = new RunWallet();
        public PassiveManager Passives { get; private set; }
        public PassiveOfferService PassiveOffers { get; private set; }
        public StatModifierContainer PassiveStats { get; private set; }

        // Enemy tracking
        public readonly List<Enemy> Enemies = new List<Enemy>();
        readonly List<Enemy> pendingEnemies = new List<Enemy>();
        // 피격 처리의 foreach 도중에도 안전하게 생성된 적/밧줄을 등록합니다.
        public void QueueEnemy(Enemy enemy, bool suppressLoot = false)
        {
            if (!enemy || Enemies.Contains(enemy) || pendingEnemies.Contains(enemy)) return;
            enemy.SuppressLoot = suppressLoot;
            if (!enemy.SuppressLoot && !enemy.AuxiliaryTarget) enemy.Dying += RollMonsterSeal;
            pendingEnemies.Add(enemy);
        }
        Transform actors;

        // Progress
        public readonly ExpeditionProgress Progress = new ExpeditionProgress();
        public bool RunMapInputBlocked { get; set; }
        public bool UsesGeneratedStage => Progress.GeneratedLayout != null;
        public event System.Action GeneratedMapRequested;
        public event System.Action GeneratedMapCloseRequested;
        public event System.Func<bool> GeneratedRunStartRequested;
        public event System.Action GeneratedStageReleased;
        public event System.Func<bool> GeneratedStageCompletionRequested;
        public event System.Func<int, bool> GeneratedRouteSelectionRequested;
        public string GetRoomName(int index) => UsesGeneratedStage ? GeneratedRoomName(Progress.GeneratedLayout, index) : MapNames[index];
        // Display names for generated rooms, shared by the HUD, door prompts and the room map.
        static string GeneratedRoomName(StageLayout layout, int index)
        {
            switch (layout.Rooms[index].Role)
            {
                case RoomRole.Entry: return "스테이지 입구";
                case RoomRole.Combat: return index == layout.ExitIndex ? "스테이지 출구" : "전투 구역";
                case RoomRole.Sigil: return "성흔 제단";
                case RoomRole.Shop: return "신비주의자 캠프";
                case RoomRole.CardMerchant: return "카드 상인";
                case RoomRole.Boss: return "보스의 방";
                case RoomRole.Event: return "이벤트 구역";
                default: return "갈림길";
            }
        }
        public int Room => Progress.Segment;
        public int MapIndex => Progress.Map;
        public int WaveIndex => Progress.Wave;
        public int WavesInMap => Progress.WaveCount;
        public int MapsCleared => Progress.ClearedMaps;

        // Run state and run counters
        public RunState State = RunState.Title, BeforePause, BeforeRoute;
        public int Kills, Seed, Supplies;
        public float RunTime;
        public bool RouteTravel;
        public readonly bool[] Events = new bool[5];
        public bool Running => !ChangingScene && !RunMapInputBlocked && (!hud || (!hud.SettingsOpen && !hud.StigmaDebugOpen)) && (State == RunState.Town || State == RunState.Combat || State == RunState.Exit || State == RunState.WaveBreak);

        // Room / Logical XY footprints
        public static Rect[] Obstacles = System.Array.Empty<Rect>(), SolidObstacles = System.Array.Empty<Rect>();
        public bool IsTown { get; private set; }
        public ExplorationRoom[] Rooms { get; private set; }
        public ExplorationRoom CurrentRoom => IsTown || Rooms == null ? null : Rooms[MapIndex];
        public ExplorationRoomKind CurrentKind => IsTown ? ExplorationRoomKind.Combat : Progress.KindAt(MapIndex);
        public SealEffects Seals { get; private set; }
        public Vector2 Pos => Hero.transform.position;
        public Vector2 RoomCenter => InBossTrial ? TrialCenter : InsideHouse ? HouseCenter : InPractice ? practiceRoom.Center : IsTown && Scene.Hirva ? Scene.Hirva.Center : CurrentRoom != null ? CurrentRoom.Center : Vector2.zero;
        public Vector2 LocalPos => Pos - RoomCenter;
        public static readonly string[] MapNames = { "붉은 바위 입구", "마차 잔해 전투지", "성흔 제단", "악마카드 역참", "풍차 언덕", "스테이지 출구" };
        public static readonly string[] RoomNames = { "붉은 모래길", "버려진 마차길", "외딴 예배당", "메마른 풍차", "망자의 분지" };
        Transform environment;

        // Wave
        public float WaveCountdown { get; private set; }

        // Camera
        public Camera Cam;
        VisionManager vision;

        // Audio / Cinematic
        AudioSource sound;
        AudioClip hitClip, shotClip;
        public CinematicDirector Cinematics { get; private set; }

        // Notice
        public string Notice = "";
        float noticeTime;

        #endregion

        #region Singleton / Scene Binding / Awake

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!FindAnyObjectByType<Dungeon>() && !FindAnyObjectByType<SceneContent>()) Debug.LogError("Open a game content scene or the authored Main scene.");
        }

        private void Awake()
        {
            I = this;
            RoomScales = GetComponent<RoomScaleSettings>();
            if (!Scene) throw new System.InvalidOperationException("GameSceneBindings is required. Open the authored Main scene.");
            Stigmas = GetComponent<StigmaManager>();
            if (!Stigmas) throw new System.InvalidOperationException("Game_Systems requires StigmaManager and its database.");
            Passives = GetComponent<PassiveManager>();
            PassiveOffers = GetComponent<PassiveOfferService>();
            PassiveStats = GetComponent<StatModifierContainer>();
            if (!Passives || !PassiveOffers || !PassiveStats)
                throw new System.InvalidOperationException("Game_Systems requires PassiveManager, PassiveOfferService and StatModifierContainer.");
            if (!Passives.Database || !GetComponent<PassiveRuntimeContext>() ||
                GetComponent<PassiveRuntimeContext>().DefaultFlatStatTarget != PassiveStats)
                throw new System.InvalidOperationException("Assign the passive database and Game_Systems flat stat target.");
            Seals = gameObject.AddComponent<SealEffects>();
            Seals.Initialize(this);
            hud = GetComponent<GameHUD>();
            Application.targetFrameRate = 120;
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            BindSceneActors();
            InitializeAudio();
            Cinematics = GetComponent<CinematicDirector>();
            actors = Scene.EnemyContainer;
            NpcDialogue = gameObject.AddComponent<TownNpcDialogueController>();
            NpcDialogue.Initialize(this, Scene.UI);
            if (ManagedSession)
            {
                // 명령줄 스모크 테스트는 한 프레임 안에 공간이 바뀐다고 가정하므로 기존 Main 씬에서만 동작합니다.
                foreach (var arg in System.Environment.GetCommandLineArgs())
                    if (arg.StartsWith("--") && arg.EndsWith("-test"))
                        Debug.LogError("Smoke tests (" + arg + ") run only in the legacy Assets/Scenes/Main.unity scene, not in the separated scenes.");
                return;
            }
            BuildTown();
            Hero.transform.position = RoomAuthoring.Point(Scene.Hirva.InitialSpawn);
            Crow.ResetAt(Pos);
            ResetCamera();
            AttachSmokeTest();
        }

        private void BindSceneActors()
        {
            Hero = Scene.Hunter;
            Crow = Scene.Raven;
            Cam = Scene.GameCamera;
            PaperWorld.Configure(Cam);
            vision = VisionManager.ForCamera(Cam);
        }

        #endregion

        #region Run State

        private void Update()
        {
            if (ChangingScene) return;
            if (RunMapInputBlocked)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M))
                    GeneratedMapCloseRequested?.Invoke();
                return;
            }
            if (hud && hud.StigmaDebugOpen) return;
            if (Input.GetKeyDown(KeyCode.Escape) && hud && hud.View && hud.View.StigmaView && hud.View.StigmaView.CloseSealCollection()) return;
            if (State == RunState.Cinematic)
            {
                HandleCinematicInput();
                return;
            }
            if (State == RunState.Dialogue)
            {
                NpcDialogue?.HandleInput();
                return;
            }
            if (GetComponent<GameHUD>().SettingsOpen)
            {
                HandleSettingsInput();
                return;
            }
            if (State == RunState.Route)
            {
                HandleRouteInput();
                return;
            }
            if (State == RunState.SigilChoice || State == RunState.CardChoice)
            {
                HandleServiceInput();
                return;
            }
            if (Input.GetKeyDown(KeyCode.M) && Running && !InsideHouse && !InPractice && !InBossTrial)
            {
                OpenRoute();
                return;
            }
            HandlePauseInput();
            TickNotice();
            if (!Running) return;
            if (HandleTrialInput()) return;
            if (InPractice && Input.GetKeyDown(KeyCode.G) && UseTrainingStation()) return;
            HandlePracticeWeaponInput();
            if (Input.GetKeyDown(KeyCode.F) && TryEntryInteraction()) return;
            if (InsideHouse || InPractice) return;
            if (Input.GetKeyDown(KeyCode.F) && TryInteractTownNpc()) return;
            if (Input.GetKeyDown(KeyCode.F) && TryTravel()) return;
            if (IsTown) return;
            RunTime += Time.deltaTime;
            if (State == RunState.WaveBreak)
            {
                TickWaveBreak();
                return;
            }

            // Cleanup must precede the empty-list check, including the final boss wave.
            RemoveDefeatedEnemies();
            if (State == RunState.Combat && Enemies.TrueForAll(enemy => enemy.AuxiliaryTarget))
            {
                ClearTransient(keepHostileBullets: true);
                if (!Progress.CompleteWave())
                {
                    BeginWaveBreak();
                    return;
                }
                CompleteCombatRoom();
            }
        }

        private void HandleSettingsInput()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) GetComponent<GameHUD>().CloseSettings();
        }

        private void HandlePauseInput()
        {
            if (Input.GetKeyDown(KeyCode.Escape) && State != RunState.Title && State != RunState.Dead && State != RunState.Victory)
            {
                if (State == RunState.Paused) State = BeforePause;
                else
                {
                    BeforePause = State;
                    State = RunState.Paused;
                }
            }
        }

        #endregion

        #region Run Reset / Start

        private void ResetRun()
        {
            ResetEntrance();
            if (UsesGeneratedStage)
            {
                if (Rooms != null) foreach (var room in Rooms) room.Layout.Root.gameObject.SetActive(false);
                GeneratedStageReleased?.Invoke();
            }
            Cinematics.Cancel();
            DestroyTrackedEnemies();
            ClearTransient();
            PassiveOffers.ResetRun();
            Passives.ResetRun();
            Hero.ResetForRun();
            Crow.ResetForRun();
            if (Stigmas) Stigmas.ResetRun();
            Wallet.Reset();
            if (hud) hud.StigmaDebugOpen = false;
            ResetRunProgress();
        }

        private void ResetRunProgress()
        {
            Kills = Supplies = 0;
            RunTime = 0;
            Seed = System.Environment.TickCount;
            Progress.Reset(Seed);
            WaveCountdown = 0;
            System.Array.Clear(Events, 0, 5);
            Random.InitState(Seed);
        }

        public void StartRun()
        {
            if (ManagedSession && GameManager.I.Route(GameSpace.Game, StartRun)) return;
            ResetRun();
            BuildStage();
            BeginPractice();
        }

        #endregion

        #region Town / Stage Entry

        private void ClearEnvironment()
        {
            if (Rooms != null) foreach (var room in Rooms) if (room.Layout.Root) room.Layout.Root.gameObject.SetActive(false);
            if (Scene.Hirva) Scene.Hirva.gameObject.SetActive(false);
            foreach (var room in Scene.Rooms) if (room) room.gameObject.SetActive(false);
            Rooms = null;
        }

        private void BuildTown()
        {
            ClearEnvironment();
            IsTown = true;
            RoomScales.ApplyNormal(Scene.Hirva);
            Scene.Hirva.gameObject.SetActive(true);
            var l = Scene.Hirva.Capture();
            ApplyFootprints(l, Scene.Hirva.Center);
            PrepareHouseEntrance();
            PrepareTrialGate();
        }

        public void EnterTown()
        {
            if (ManagedSession && GameManager.I.Route(GameSpace.Lobby, EnterTown)) return;
            ResetRun();
            BuildTown();
            State = RunState.Town;
            Hero.transform.position = RoomAuthoring.Point(Scene.Hirva.InitialSpawn);
            Crow.ResetAt(Pos);
            Hero.SafeEntry();
            ResetCamera();
            Tell("히르바 · 동쪽 관문에서 F 키로 출발");
        }

        private void BuildStage()
        {
            ClearEnvironment();
            IsTown = false;
            Rooms = new ExplorationRoom[Scene.Rooms.Length];
            for (int i = 0; i < Rooms.Length; i++)
            {
                var room = Scene.Rooms[i];
                RoomScales.ApplyStageRoom(room, null, Progress.Segment);
                Rooms[i] = room.Bind();
            }
        }

        /// <summary>Installs validated generated room instances, retaining the existing progress object and activation pipeline.</summary>
        public void EnterGeneratedStage(StageLayout layout, RoomAuthoring[] authored, int runSeed, int layer, bool newRun)
        {
            if (layout == null || authored == null || authored.Length != 6) throw new System.ArgumentException("Six authored rooms required.");
            foreach (var room in authored) if (!room || !room.InitialSpawn) throw new System.ArgumentException("Room and InitialSpawn required.");
            if (newRun) ResetRun();
            else { Cinematics.Cancel(); DestroyTrackedEnemies(); ClearTransient(); }
            ClearEnvironment();
            Seed = runSeed;
            Random.InitState(layout.Seed);
            WaveCountdown = 0;
            IsTown = false;
            Progress.BeginGeneratedStage(layout, layer, runSeed);
            Rooms = new ExplorationRoom[6];
            for (int i = 0; i < 6; i++) Rooms[i] = authored[i].Bind();
            RouteTravel = false;
            if (newRun) BeginPractice(); else ActivateRoom(-1);
        }

        #endregion

        #region Room Activation / Travel

        // Room objects stay at separate world coordinates for the entire stage.
        private void ActivateRoom(int from)
        {
            ClearTransient();
            ActivateRoomLayout();
            PlaceActorsAtRoomEntry(from);
            Seals.EnterRoom(from < 0, CurrentKind == ExplorationRoomKind.Sigil, Room * 10 + MapIndex);
            BeginRoomContent(from);
        }

        private void ActivateRoomLayout()
        {
            foreach (var room in Rooms) room.Layout.Root.gameObject.SetActive(room.Index == MapIndex);
            CurrentRoom.Layout = CurrentRoom.Layout.Authored.Capture();
            ApplyFootprints(CurrentRoom.Layout, RoomCenter);
        }

        private void PlaceActorsAtRoomEntry(int from)
        {
            var entryDoor = from < 0 ? null : CurrentRoom.Doors.Find(d => d.Destination == from);
            Vector2 entry = RoomAuthoring.Point(entryDoor && entryDoor.Arrival ? entryDoor.Arrival : CurrentRoom.Layout.Authored.InitialSpawn) - RoomCenter;
            Hero.transform.position = Rules.OutsideCover(RoomCenter + entry, .38f);
            Hero.SafeEntry();
            Crow.ResetAt(Pos);
            ResetCamera();
        }

        private void BeginRoomContent(int from)
        {
            if (CurrentKind == ExplorationRoomKind.Entry) Progress.CompleteService();
            if (Progress.MapComplete)
            {
                State = RunState.Exit;
                Tell("정리한 방 · 문을 통해 다른 방으로 이동할 수 있습니다");
            }
            else if (CurrentKind == ExplorationRoomKind.Combat)
            {
                // TODO(BOSS-IMPLEMENTATION-PRIORITY-1): Replace this placeholder when the Boss enemy
                // and its death callback are implemented. The real Boss defeat must complete this
                // room through the normal final-wave flow; until then, entering the Boss room clears it.
                if (UsesGeneratedStage && Progress.GeneratedLayout.StageType == StageType.Boss &&
                    Progress.GeneratedLayout.Rooms[MapIndex].Role == RoomRole.Boss)
                {
                    while (!Progress.MapComplete) Progress.CompleteWave();
                    State = RunState.Exit;
                    Tell("임시 검증: Boss 방에 도착해 Boss 전투를 완료한 것으로 처리했습니다");
                    return;
                }
                SpawnWave();
                if (from < 0) Cinematics.Play(CinematicKind.DungeonEntrance);
            }
            else
            {
                State = RunState.Exit;
                Tell(CurrentKind == ExplorationRoomKind.Sigil ? "성흔 제단 · 중앙 제단에서 F 키로 획득 / 교체 / 강화" : "악마카드 역참 · 중앙 진열대에서 F 키로 카드 선택");
            }
        }

        private void ApplyFootprints(WesternEnvironment.Layout layout, Vector2 center)
        {
            Rules.RoomOrigin = center;
            Obstacles = new Rect[layout.Obstacles.Count];
            SolidObstacles = new Rect[layout.Buildings.Count];
            for (int i = 0; i < Obstacles.Length; i++)
            {
                Rect r = layout.Obstacles[i];
                r.position += center;
                Obstacles[i] = r;
            }
            for (int i = 0; i < SolidObstacles.Length; i++)
            {
                Rect r = layout.Buildings[i];
                r.position += center;
                SolidObstacles[i] = r;
            }
        }

        public RoomDoor NearbyDoor()
        {
            if (CurrentRoom == null) return null;
            RoomDoor closest = null;
            float best = 2.1f;
            foreach (var d in CurrentRoom.Doors)
            {
                if (!d || !d.gameObject.activeInHierarchy) continue;
                float distance = Vector2.Distance(Pos, d.Position);
                if (distance < best)
                {
                    best = distance;
                    closest = d;
                }
            }
            return closest;
        }

        public bool TryDoor(RoomDoor door)
        {
            if (InPractice || !Running || door == null || CurrentRoom == null || !CurrentRoom.Doors.Contains(door) || Vector2.Distance(Pos, door.Position) > 2.1f) return false;
            if (door.RunMapDestination >= 0)
            {
                if (!UsesGeneratedStage || !Progress.SegmentComplete || GeneratedRouteSelectionRequested == null ||
                    !GeneratedRouteSelectionRequested(door.RunMapDestination))
                {
                    Tell("열려 있는 분기 표식 근처에서 F 키를 누르세요");
                    return false;
                }
                return true;
            }
            if (door.StageExit)
            {
                if (!Progress.SegmentComplete)
                {
                    Tell($"출구 봉인 · 아직 정리하지 않은 방 {6-MapsCleared}개");
                    return false;
                }
                if (UsesGeneratedStage)
                {
                    if (GeneratedStageCompletionRequested == null || !GeneratedStageCompletionRequested())
                    {
                        Tell("스테이지 완료 처리에 실패했습니다 · RunMap으로 돌아갈 수 없습니다");
                        return false;
                    }
                    return true;
                }
                OpenRoute(true);
                return State == RunState.Route;
            }
            int previous = MapIndex;
            if (!Progress.TryVisit(door.Destination))
            {
                Tell("모든 웨이브의 적을 처치해야 방 문이 열립니다");
                return false;
            }
            ActivateRoom(previous);
            return true;
        }

        public bool TryTravel()
        {
            if (InBossTrial || NearTrialGate) return Running && TravelTrial();
            if (Running && (HousePrompt != null || InPractice)) return TryEntryInteraction();
            if (InsideHouse || InPractice) return false;
            if (State == RunState.Town && Vector2.Distance(Pos, RoomAuthoring.Point(Scene.Hirva.TownExit)) < 2.1f)
            {
                if (GeneratedRunStartRequested != null) return GeneratedRunStartRequested();
                OpenRoute(true);
                return true;
            }
            if (!Running || IsTown) return false;
            var door = NearbyDoor();
            if (door) return TryDoor(door);
            // Door handling has priority over service-room interaction.
            if (CurrentKind != ExplorationRoomKind.Combat && CurrentKind != ExplorationRoomKind.Entry && Vector2.Distance(Pos, RoomAuthoring.Point(CurrentRoom.Layout.Authored.ServicePoint)) < 2.4f)
            {
                if (Progress.MapComplete && CurrentKind != ExplorationRoomKind.Sigil)
                {
                    Tell("이 방의 보상은 이미 선택했습니다");
                    return false;
                }
                if (CurrentKind == ExplorationRoomKind.DevilCards &&
                    !PassiveOffers.PrepareOffer(PassiveAcquisitionSource.EventReward, Seed, Room, MapIndex, 3,
                        UsesGeneratedStage && Progress.GeneratedLayout.Rooms[MapIndex].Role == RoomRole.Shop))
                {
                    Tell("카드 선택지를 준비하지 못했습니다 · 패시브 데이터 연결을 확인하세요");
                    Debug.LogError("Card room offer preparation failed; room state was preserved.", this);
                    return false;
                }
                State = CurrentKind == ExplorationRoomKind.Sigil ? RunState.SigilChoice : RunState.CardChoice;
                return true;
            }
            return false;
        }

        public bool TryInteractTownNpc()
        {
            return !InsideHouse && HousePrompt == null && Running && IsTown && State == RunState.Town && NpcDialogue && NpcDialogue.TryInteract();
        }

        #endregion

        #region Service Room Interaction


        private void HandleServiceInput()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) CloseService();
        }

        public void CloseService()
        {
            if (FinishEntryChoice(-1)) return;
            if (State == RunState.SigilChoice && !InTrainingRoom) Progress.CompleteService();
            if (State == RunState.SigilChoice || State == RunState.CardChoice) State = RunState.Exit;
        }

        public bool ClaimCard(int choice)
        {
            if (EntryChoiceActive) return choice >= 0 && choice < 3 && FinishEntryChoice(choice);
            if (State != RunState.CardChoice || CurrentKind != ExplorationRoomKind.DevilCards || Progress.MapComplete || choice < 0 || choice > 2) return false;
            if (!PassiveOffers.TryClaim(choice, out PassiveAcquireResult result) || !result.Success)
            {
                Tell("카드 획득 실패 · " + result.Error);
                Debug.LogError("Card acquisition failed: " + result.Error, this);
                return false;
            }
            Progress.CompleteService();
            State = RunState.Exit;
            Tell("악마카드 획득 · 카드 효과가 이번 런에 적용됩니다");
            return true;
        }

        #endregion

        #region Wave Lifecycle

        private void SpawnWave()
        {
            State = RunState.Combat;
            WaveCountdown = 0;
            int count = GetWaveEnemyCount();
            SpawnWaveEnemies(count);
            Tell($"{GetRoomName(MapIndex)} · WAVE {WaveIndex+1}/{WavesInMap} · 적 전멸 시 연결문 개방");
            PlayBossEntrance();
        }

        private void BeginWaveBreak()
        {
            State = RunState.WaveBreak;
            WaveCountdown = 2;
            Tell("다음 웨이브가 접근합니다");
        }

        private void TickWaveBreak()
        {
            WaveCountdown -= Time.deltaTime;
            if (WaveCountdown <= 0) SpawnWave();
        }

        #endregion

        #region Enemy Spawn / Enemy Tracking

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool CanDebugSpawnEnemy => Hero && Hero.Hp > 0 &&
            (State == RunState.Combat || State == RunState.WaveBreak || State == RunState.Exit);

        public bool TryDebugSpawnEnemy(int prefabIndex, out string message, bool startJasperInPhaseTwo = false)
        {
            if (!CanDebugSpawnEnemy) { message = "던전 전투 방에서 소환할 수 있습니다."; return false; }
            if (!Scene || Scene.EnemyPrefabs == null || prefabIndex < 0 || prefabIndex >= Scene.EnemyPrefabs.Length || !Scene.EnemyPrefabs[prefabIndex])
            { message = "Game Scene Bindings의 몬스터 프리팹 연결을 확인하세요."; return false; }
            Enemy prefab = Scene.EnemyPrefabs[prefabIndex];
            if (startJasperInPhaseTwo && !(prefab is JasperEnemy))
            {
                message = "2페이즈로 소환하려면 제스퍼를 선택하세요.";
                return false;
            }
            // 슬롯 번호와 몬스터 Kind는 별개입니다. 목록 뒤에 추가한 전용 몬스터도 원래 종류로 초기화합니다.
            Vector2 at = Vector2.zero;
            bool found = false;
            for (float radius = 4; radius <= 12 && !found; radius += 1)
                for (int i = 0; i < 24; i++)
                {
                    float angle = i * Mathf.PI / 12;
                    Vector2 candidate = Pos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    if ((Rules.ClampToRoom(candidate,1) - candidate).sqrMagnitude > .000001f || !SpawnSafe(candidate)) continue;
                    at = candidate; found = true; break;
                }
            if (!found) { message = "헌터 주변에 장애물·다른 적과 겹치지 않는 소환 공간이 없습니다."; return false; }
            var enemy = Instantiate(prefab, at, Quaternion.identity, actors ? actors : Scene.EnemyContainer);
            if (startJasperInPhaseTwo && enemy is JasperEnemy jasper) jasper.InitInPhaseTwo(Room);
            else enemy.Init(prefab.Kind, Room);
            Enemies.Add(enemy);
            enemy.Dying += RollMonsterSeal;
            Ink.Ring(at,.9f,Ink.Gold,.6f);
            string displayName = prefab.name;
            if (prefab is JasperEnemy) displayName += startJasperInPhaseTwo ? " (2페이즈)" : " (1페이즈)";
            message = displayName + " 소환 완료. 창을 닫으면 몬스터가 행동합니다.";
            return true;
        }
#endif

        private void SpawnWaveEnemies(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Vector2 at = SpawnPoint();
                int kind = GetWaveEnemyKind(i);
                var e = Instantiate(Scene.EnemyPrefabs[kind], at, Quaternion.identity, actors);
                e.Init(kind, Room);
                Enemies.Add(e);
                e.Dying += RollMonsterSeal;
                Ink.Ring(at, .9f, Ink.Gold, .6f);
            }
        }

        private void DestroyTrackedEnemies()
        {
            foreach (var e in pendingEnemies) if (e) Destroy(e.gameObject);
            pendingEnemies.Clear();
            foreach (var e in Enemies)
                if (e) Destroy(e.gameObject);
            Enemies.Clear();
        }

        private void RemoveDefeatedEnemies()
        {
            foreach (var e in pendingEnemies) if (e && !e.Dead && e.gameObject.activeInHierarchy && !Enemies.Contains(e)) Enemies.Add(e);
            pendingEnemies.Clear();
            Enemies.RemoveAll(e => !e || e.Dead);
        }

        private bool SpawnSafe(Vector2 p)
        {
            if (Vector2.Distance(p, Pos) < 4) return false;
            foreach (var r in Obstacles)
                if (Rect.MinMaxRect(r.xMin - 1, r.yMin - 1, r.xMax + 1, r.yMax + 1).Contains(p)) return false;
            foreach (var e in Enemies)
                if (e && !e.Dead && Vector2.Distance(e.transform.position, p) < 1.4f) return false;
            return true;
        }

        private Vector2 SpawnPoint()
        {
            var authoring = CurrentRoom.Layout.Authored;
            for (int i = 0; i < 180; i++)
            {
                var points = authoring.EnemySpawnPoints;
                Vector2 offset = Random.insideUnitCircle * authoring.SpawnRadius;
                Vector2 p = points != null && points.Length > 0
                    ? RoomAuthoring.Point(points[Random.Range(0, points.Length)]) + authoring.Placement(offset) - authoring.Center
                    : authoring.Placement(new Vector2(Random.Range(-12f, 12f), Random.Range(-7f, 7f)));
                if (SpawnSafe(p)) return p;
            }
            for (float y = -7; y <= 7; y += 1.5f)
                for (float x = -12; x <= 12; x += 1.5f)
                {
                    var p = authoring.Placement(new Vector2(x, y));
                    if (SpawnSafe(p)) return p;
                }
            throw new System.InvalidOperationException("No safe spawn");
        }

        public Enemy Nearest(Vector2 p, float radius)
        {
            Enemy result = null;
            float best = radius;
            foreach (var e in Enemies)
                if (e && !e.Dead)
                {
                    float distance = Vector2.Distance(p, e.transform.position);
                    if (distance < best)
                    {
                        best = distance;
                        result = e;
                    }
                }
            return result;
        }

        #endregion

        #region Room Clear / Completion

        private void CompleteCombatRoom()
        {
            FadeHostileBullets();
            Seals.RoomCleared();
            Hero.Hp = Mathf.Min(Hero.MaxHealth, Hero.Hp + 18);
            State = RunState.Exit;
            Tell(Progress.SegmentComplete ? (UsesGeneratedStage ? "여섯 방 정리 완료 · 출구 표식에서 F 키" : "여섯 방 정리 완료 · 출구방의 동쪽 문에서 F 키") : "전투방 정리 완료 · 열린 문으로 다음 방을 탐험하세요");
        }

        #endregion

        #region Route / Stage Progression

        public int NextRoom => IsTown ? 0 : Room + 1;

        private void HandleRouteInput()
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.M)) CloseRoute();
        }

        private bool AtStageExit()
        {
            var d = NearbyDoor();
            return d && d.StageExit && Progress.SegmentComplete;
        }

        public void OpenRoute(bool travel = false)
        {
            if (!Running || InsideHouse || InPractice || InBossTrial) return;
            if (UsesGeneratedStage && (travel || Progress.SegmentComplete)) { GeneratedMapRequested?.Invoke(); return; }
            BeforeRoute = State;
            RouteTravel = travel && (IsTown ? Vector2.Distance(Pos, RoomAuthoring.Point(Scene.Hirva.TownExit)) < 2.1f : AtStageExit());
            State = RunState.Route;
        }

        public void CloseRoute()
        {
            if (State == RunState.Route) State = BeforeRoute;
        }

        public bool ChooseRoom(int index)
        {
            if (UsesGeneratedStage) return false;
            if (State != RunState.Route || !RouteTravel || index != NextRoom || index >= 5) return false;
            if (IsTown) StartRun();
            else
            {
                if (!Progress.NextSegment()) return false;
                BuildStage();
                ActivateRoom(-1);
            }
            return true;
        }

        public bool ChooseEvent(int index) => false;

        #endregion

        #region Player Death / Victory

        public void BeginDeath()
        {
            if (InBossTrial) { retryTrial = true; return; }
            if (Stigmas) Stigmas.Combat?.OnDeath();
            if (!Cinematics.Play(CinematicKind.PlayerDeath)) State = RunState.Dead;
        }

        public void FinishExpedition()
        {
            if (UsesGeneratedStage) return;
            if (State == RunState.Route && RouteTravel && Room == 4 && Progress.SegmentComplete) State = RunState.Victory;
        }

        #endregion

        #region Boss-related existing code

        // Selection and entrance only. Death/clear still use the common Update flow.
        public bool IsBossWave => Progress.FinalBossWave;

        private int GetWaveEnemyCount() => IsBossWave ? 1 : 3 + Room + MapIndex / 2 + WaveIndex;

        private int GetWaveEnemyKind(int i) => IsBossWave ? 3 : (i + Room + MapIndex + WaveIndex) % 3;

        private void PlayBossEntrance()
        {
            if (IsBossWave) Cinematics.Play(CinematicKind.BossEntrance, Enemies[0]);
        }

        #endregion

        #region Camera

        bool InStageBossRoom => !IsTown && !InPractice && !InBossTrial &&
            ExpeditionProgress.IsBossRoomAt(Progress.GeneratedLayout, Progress.Segment, MapIndex);

        VisionManager.RoomType CameraRoom()
        {
            if (InsideHouse || InPractice || InTrialGallery) return VisionManager.RoomType.NonCombat;
            if (InBossTrial || InStageBossRoom) return VisionManager.RoomType.Boss;
            if (IsTown) return VisionManager.RoomType.Town;
            return CurrentKind == ExplorationRoomKind.Combat
                ? VisionManager.RoomType.Combat : VisionManager.RoomType.NonCombat;
        }

        private void ResetCamera()
        {
            Cam.orthographic = InJudicatorArena;
            UpdateFollowCamera(entering: true);
        }

        private void LateUpdate()
        {
            if (ChangingScene || ManagedSession && State == RunState.Title) return;
            if (!Hero) return;
            if (Cinematics && Cinematics.IsPlaying)
            {
                Cinematics.ApplyCamera();
                return;
            }
            if (State != RunState.Cinematic) UpdateFollowCamera();
        }

        private void UpdateFollowCamera(bool entering = false)
        {
            float deltaTime = entering ? 0f : Time.unscaledDeltaTime;
            Vector2? focusOverride = null;
            if (InJudicatorArena)
            {
                float size = SanctuaryCameraSize();
                Cam.orthographicSize = entering ? size : Mathf.MoveTowards(Cam.orthographicSize, size, 18 * deltaTime);
                focusOverride = SanctuaryFocus();
            }
            vision.ApplyRoomView(CameraRoom(), RoomCenter, Pos, deltaTime, entering, focusOverride);
        }

        // 직교 투영 경기장에서는 보스 패턴에 맞춰 주시점을 따로 지정한다.
        Vector2 SanctuaryFocus()
        {
            if (trialBoss is PaladinEncounter paladin && paladin.FramingSlam) return RoomCenter + LocalPos * .5f;
            if (Judicator && Judicator.ShowingSummon) return (Pos+Judicator.SummonPosition)*.5f+Vector2.up;
            if (Judicator && Judicator.IslandRadius>0) return RoomCenter+Vector2.up*.9f;
            if (EchoBarrier) return RoomCenter + Vector2.up*1.2f + LocalPos*(.55f*(1-EchoBarrier.Closure));
            return RoomCenter + Vector2.up*2 + Vector2.Scale(LocalPos,new Vector2(.65f,.55f));
        }

        float SanctuaryCameraSize()
        {
            float size = Mathf.Max(13f, 10 / Cam.aspect);
            if (Judicator && Judicator.ShowingSummon)
                return Mathf.Max(size,(Mathf.Abs(Pos.x-Judicator.SummonPosition.x)*.5f+3)/Cam.aspect);
            // All eight silhouettes must clear the health bar and the lower skill HUD.
            if (Judicator && Judicator.IslandRadius>0) return Mathf.Max(14.5f,13/Cam.aspect);
            if (EchoBarrier) return Mathf.Lerp(size, Mathf.Max(8,6 / Cam.aspect), EchoBarrier.Closure);
            if (trialBoss is PaladinEncounter paladin && paladin.FramingSlam)
                size = Mathf.Max(size,(Mathf.Abs(LocalPos.x)*.5f+4)/Cam.aspect);
            return size;
        }

        #endregion

        #region Audio

        private void InitializeAudio()
        {
            sound = GetComponent<AudioSource>();
            hitClip = Tone(130, .075f);
            shotClip = Tone(65, .12f);
        }

        private AudioClip Tone(float hz, float length)
        {
            int n = (int)(44100 * length);
            var values = new float[n];
            for (int i = 0; i < n; i++) values[i] = (Mathf.Sin(i * hz * 6.28318f / 44100) * (1f - (float)i / n) + Random.Range(-.2f, .2f)) * .12f;
            var clip = AudioClip.Create("Impact", n, 1, 44100, false);
            clip.SetData(values, 0);
            return clip;
        }

        public void Sound(bool gun = false) => sound.PlayOneShot(gun ? shotClip : hitClip);

        #endregion

        #region Cinematic

        private void HandleCinematicInput()
        {
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Escape)) Cinematics.Skip();
            else if (Input.GetKeyDown(KeyCode.P)) Cinematics.SetPaused(!Cinematics.IsPaused);
        }

        #endregion

        #region Utility / Query

        static void FadeHostileBullets()
        {
            foreach (var bullet in FindObjectsByType<Bullet>(FindObjectsSortMode.None))
                bullet.FadeOnRoomClear();
        }

        internal void ClearTransient(bool keepHostileBullets = false)
        {
            foreach (var rope in FindObjectsByType<CowboyRope>(FindObjectsSortMode.None)) rope.Release();
            foreach (var cowboy in FindObjectsByType<CowboyAttack>(FindObjectsSortMode.None)) cowboy.Cancel();
            foreach (var attack in FindObjectsByType<RobeManAttack>(FindObjectsSortMode.None)) attack.Cancel();
            foreach (var bottle in FindObjectsByType<RobeManPoisonBottle>(FindObjectsSortMode.None)) Destroy(bottle.gameObject);
            foreach (var zone in FindObjectsByType<RobeManPoisonZone>(FindObjectsSortMode.None)) Destroy(zone.gameObject);
            foreach (var volley in FindObjectsByType<LoganDynamiteVolley>(FindObjectsSortMode.None)) Destroy(volley.gameObject);
            if (Stigmas) Stigmas.Combat?.Skills.ClearWorldObjects();
            foreach (var bullet in FindObjectsByType<Bullet>(FindObjectsSortMode.None))
            {
                if (keepHostileBullets && bullet.IsHostile) continue;
                Destroy(bullet.gameObject);
            }
            foreach (var f in FindObjectsByType<Fade>(FindObjectsSortMode.None)) Destroy(f.gameObject);
            foreach (var f in FindObjectsByType<SkillEffects>(FindObjectsSortMode.None)) Destroy(f.gameObject);
            foreach (var f in FindObjectsByType<WorldShotEffect>(FindObjectsSortMode.None)) Destroy(f.gameObject);
        }

        public void Tell(string text)
        {
            Notice = text;
            noticeTime = 4;
        }

        private void TickNotice()
        {
            if (noticeTime > 0) noticeTime -= Time.unscaledDeltaTime;
            else Notice = "";
        }

        #endregion

        #region Test / Smoke Entry Points

        private void AttachSmokeTest()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--authoring-test") >= 0) gameObject.AddComponent<AuthoringSmoke>();
            else if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--level-test") >= 0) gameObject.AddComponent<LevelSmoke>();
            else if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--movement-test") >= 0) gameObject.AddComponent<MovementSmoke>();
            else if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--motion-test") >= 0) gameObject.AddComponent<MotionSmoke>();
            else if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "--smoke-test") >= 0) gameObject.AddComponent<RuntimeSmoke>();
        }

        #endregion
    }
}
