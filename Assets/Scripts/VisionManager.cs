using UnityEngine;
using UnityEngine.UI;

namespace WesternLemegeton
{
    // Game_Systems에서 방별 기본 구도와 일시적인 시야 연출을 한 카메라에 적용한다.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(220)]
    public sealed class VisionManager : MonoBehaviour
    {
        internal enum RoomType { Town, NonCombat, Combat, Boss }

        // 자동 구도에 더할 화면 기준 좌우(X), 상하(Y), 거리(Z)를 연출 중에도 읽는다.
        internal interface IFrameOffsets
        {
            Vector3 FrameOffsets { get; }
        }

        [System.Serializable]
        struct RoomView
        {
            [Range(1f, 89f), Tooltip("지면을 내려다보는 각도(도). 90에 가까울수록 위에서 내려다봅니다.")]
            public float pitch;
            [Min(.1f), Tooltip("카메라에서 주시점까지의 거리입니다. 커질수록 멀리서 봅니다.")]
            public float distance;
            [Range(1f, 179f), Tooltip("세로 시야각(도). 커질수록 더 넓은 영역이 보입니다.")]
            public float FOV;
            [Min(0f), Tooltip("이 방의 구도에 도달하는 시간(초). 0이면 즉시 변경합니다.")]
            public float transitionSeconds;

            [Header("카메라 이동 범위와 추적률")]
            [Min(0f), Tooltip("좌우 벽과 주시점 사이에 남길 거리입니다. 작을수록 좌우 이동 범위가 넓어집니다.")]
            public float horizontalMargin;
            [Min(0f), Tooltip("상하 벽과 주시점 사이에 남길 거리입니다. 작을수록 상하 이동 범위가 넓어집니다.")]
            public float verticalMargin;
            [Range(0f, 1f), Tooltip("헌터의 좌우 이동을 따라가는 비율입니다. 0이면 중앙에 고정하고 1이면 이동 한계까지 전부 따라갑니다.")]
            public float horizontalFollow;
            [Range(0f, 1f), Tooltip("헌터의 상하 이동을 따라가는 비율입니다. 0이면 중앙에 고정하고 1이면 이동 한계까지 전부 따라갑니다.")]
            public float verticalFollow;

            public RoomView(float pitch, float distance, float fov, float seconds,
                float horizontalFollow = 1f, float verticalFollow = 1f)
            {
                this.pitch = pitch;
                this.distance = distance;
                FOV = fov;
                transitionSeconds = seconds;
                horizontalMargin = 9f;
                verticalMargin = 6.5f;
                this.horizontalFollow = horizontalFollow;
                this.verticalFollow = verticalFollow;
            }

            public Vector2 FollowFocus(Vector2 center, Vector2 player, Vector2 halfSize)
            {
                // 방 배율이 바뀌어도 벽과의 여백을 유지한다. 작은 방에서는 해당 축을 중앙에 고정한다.
                Vector2 offset = player - center;
                float limitX = Mathf.Max(0f, halfSize.x - horizontalMargin);
                float limitY = Mathf.Max(0f, halfSize.y - verticalMargin);
                return center + new Vector2(
                    Mathf.Clamp(offset.x * horizontalFollow, -limitX, limitX),
                    Mathf.Clamp(offset.y * verticalFollow, -limitY, limitY));
            }

            // 추적 설정은 매 프레임 따로 읽으므로 변경해도 진행 중인 시야 전환을 다시 시작하지 않는다.
            public bool SameProjection(RoomView other) =>
                pitch == other.pitch && distance == other.distance && FOV == other.FOV &&
                transitionSeconds == other.transitionSeconds;

            public static RoomView Interpolate(RoomView from, RoomView to, float t)
            {
                to.pitch = Mathf.Lerp(from.pitch, to.pitch, t);
                to.distance = Mathf.Lerp(from.distance, to.distance, t);
                to.FOV = Mathf.Lerp(from.FOV, to.FOV, t);
                return to;
            }
        }

        [Header("방별 카메라 설정")]
        [SerializeField, Tooltip("마을 야외")]
        RoomView townRoom = new RoomView(PaperWorld.DefaultPitch, PaperWorld.DefaultDistance, 38f, 1f);
        [SerializeField, Tooltip("비전투방, 헌터 하우스, 훈련실, 보스 선택실")]
        RoomView nonCombatRoom = new RoomView(PaperWorld.DefaultPitch, PaperWorld.DefaultDistance, 38f, 1f);
        [SerializeField, Tooltip("일반 전투방")]
        RoomView combatRoom = new RoomView(PaperWorld.DefaultPitch, PaperWorld.DefaultDistance, 38f, 1.5f);
        [SerializeField, Tooltip("보스방과 보스 시험장. 별도 시야 연출이 있으면 해당 연출이 우선합니다.")]
        RoomView bossRoom = new RoomView(PaperWorld.DefaultPitch, PaperWorld.DefaultDistance, 38f, 2f, .7f, .45f);

        RoomView previous, current, target;
        Vector2 cameraFocus, cameraVelocity;
        float transitionElapsed, returnElapsed;
        bool hasRoomView, wasFraming;
        Vector3? returnStart;

        static readonly int OverallBrightness = Shader.PropertyToID("_OverallBrightness");
        static readonly int EdgeBrightness = Shader.PropertyToID("_EdgeBrightness");
        static readonly int ViewportScale = Shader.PropertyToID("_ViewportScale");
        static readonly int ClearRadius = Shader.PropertyToID("_ClearRadius");

        Camera viewCamera;
        Behaviour frameOwner, irisOwner;
        Vector3 start, top, bottom;
        float halfWidth, blend, blendSeconds, fallbackBottomFraction;
        RectTransform bottomUI;
        readonly Vector3[] uiCorners = new Vector3[4];

        Canvas effectCanvas;
        RawImage overlay;
        Material brightnessMaterial;
        Vector3 shakeOffset, unshakenPosition, shakenPosition;
        bool shakeApplied;

        public static VisionManager ForCamera(Camera camera)
        {
            if (!camera) return null;
            // 기존 연출도 Game_Systems의 매니저를 사용한다. 단독 테스트 카메라만 별도로 처리한다.
            var game = Dungeon.I;
            VisionManager manager;
            if (game && game.Cam == camera && game.TryGetComponent(out manager))
            {
                manager.viewCamera = camera;
                return manager;
            }
            if (!camera.TryGetComponent(out manager))
                manager = camera.gameObject.AddComponent<VisionManager>();
            manager.viewCamera = camera;
            return manager;
        }

        RoomView SettingsFor(RoomType room)
        {
            // 직교 투영 전용 경기장은 배경을 제작한 기준 각도와 거리를 유지한다.
            if (viewCamera.orthographic)
                return new RoomView(PaperWorld.DefaultPitch, PaperWorld.DefaultDistance, 38f, 0f);
            return room switch
            {
                RoomType.Town => townRoom,
                RoomType.Combat => combatRoom,
                RoomType.Boss => bossRoom,
                _ => nonCombatRoom
            };
        }

        static float Progress(float elapsed, float seconds) =>
            seconds <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, elapsed / seconds);

        internal void ApplyRoomView(RoomType room, Vector2 center, Vector2 player, float deltaTime,
            bool entering = false, Vector2? focusOverride = null)
        {
            RestoreShake();
            var next = SettingsFor(room);
            Vector2 focus = focusOverride ?? next.FollowFocus(center, player, Rules.RoomHalfSize);
            if (entering || !hasRoomView)
            {
                // 방 사이의 빈 공간을 지나가지 않도록 주시점만 새 방으로 즉시 옮긴다.
                cameraFocus = focus;
                cameraVelocity = Vector2.zero;
                wasFraming = false;
                returnStart = null;
            }
            else if (deltaTime > 0f)
            {
                cameraFocus = Vector2.SmoothDamp(cameraFocus, focus, ref cameraVelocity,
                    .24f, Mathf.Infinity, deltaTime);
            }
            if (!hasRoomView || !target.SameProjection(next))
            {
                // 이동 도중 다른 방으로 가거나 Inspector 값이 바뀌면 현재 보이는 구도에서 이어간다.
                previous = hasRoomView ? current : next;
                target = next;
                transitionElapsed = 0f;
                hasRoomView = true;
            }
            transitionElapsed += deltaTime;
            current = RoomView.Interpolate(previous, target, Progress(transitionElapsed, target.transitionSeconds));
            PaperWorld.ApplyCameraView(viewCamera, current.pitch, current.distance, current.FOV);

            if (frameOwner && frameOwner.isActiveAndEnabled) return;

            // 특수 구도가 끝나면 현재 방의 움직이는 주시점으로 부드럽게 복귀한다.
            if (wasFraming)
            {
                wasFraming = false;
                returnStart = viewCamera.transform.position;
                returnElapsed = 0f;
            }
            Vector3 position = PaperWorld.CameraPosition(cameraFocus);
            if (returnStart.HasValue)
            {
                returnElapsed += deltaTime;
                float t = Progress(returnElapsed, target.transitionSeconds);
                position = Vector3.Lerp(returnStart.Value, position, t);
                if (t >= 1f) returnStart = null;
            }
            viewCamera.transform.position = position;
        }

        // 위·아래 월드 좌표와 반너비가 모두 들어오도록 카메라 구도를 잡는다.
        public void FrameArena(Behaviour owner, Vector3 upperPoint, Vector3 lowerPoint, float arenaHalfWidth,
            float transitionSeconds, RectTransform bottomInset = null, float fallbackInset = 0f)
        {
            if (!owner) return;
            RestoreShake();
            frameOwner = owner;
            start = viewCamera.transform.position;
            top = upperPoint;
            bottom = lowerPoint;
            halfWidth = arenaHalfWidth;
            blendSeconds = Mathf.Max(.1f, transitionSeconds);
            bottomUI = bottomInset;
            fallbackBottomFraction = Mathf.Clamp(fallbackInset, 0f, .45f);
            blend = 0f;
        }

        // 패턴의 경과 시간(초)을 매 틱 전달한다. halfCycleSeconds는 한 방향으로 움직이는 시간이다.
        public void ShowPulsingIris(Behaviour owner, float elapsed, float halfCycleSeconds,
            float overallBrightness, float edgeBrightness, float shakeAmplitude = 0f)
        {
            if (!owner || !owner.isActiveAndEnabled) return;
            EnsureOverlay();
            irisOwner = owner;
            effectCanvas.targetDisplay = viewCamera.targetDisplay;
            effectCanvas.gameObject.SetActive(true);
            var rect = overlay.rectTransform;
            rect.anchorMin = viewCamera.rect.min;
            rect.anchorMax = viewCamera.rect.max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;

            Vector2 size = viewCamera.pixelRect.size;
            float shortSide = Mathf.Max(1f, Mathf.Min(size.x, size.y));
            Vector2 scale = size / shortSide;
            float phase = Mathf.PingPong(Mathf.Max(0f, elapsed) / Mathf.Max(.01f, halfCycleSeconds), 1f);
            float radius = Mathf.SmoothStep(.5f * scale.magnitude, .24f, phase);
            brightnessMaterial.SetFloat(OverallBrightness, Mathf.Clamp01(overallBrightness));
            brightnessMaterial.SetFloat(EdgeBrightness, Mathf.Clamp01(edgeBrightness));
            brightnessMaterial.SetVector(ViewportScale, new Vector4(scale.x, scale.y, 0f, 0f));
            brightnessMaterial.SetFloat(ClearRadius, radius);
            shakeOffset = (viewCamera.transform.right * Mathf.Sin(elapsed * 37f) +
                viewCamera.transform.up * Mathf.Sin(elapsed * 47f + .7f)) * shakeAmplitude;
        }

        void EnsureOverlay()
        {
            if (effectCanvas) return;
            var root = new GameObject("Boss vision overlay", typeof(RectTransform), typeof(Canvas));
            SceneOwnership.Follow(root, gameObject);
            effectCanvas = root.GetComponent<Canvas>();
            effectCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            effectCanvas.sortingOrder = -100;
            var layer = new GameObject("Viewport brightness", typeof(RectTransform), typeof(RawImage));
            layer.transform.SetParent(root.transform, false);
            overlay = layer.GetComponent<RawImage>();
            overlay.raycastTarget = false;
            overlay.maskable = false;
            if (!brightnessMaterial)
                brightnessMaterial = new Material(Resources.Load<Shader>("BossVision/ViewportBrightness"));
            overlay.material = brightnessMaterial;
        }

        public void EndPulsingIris(Behaviour owner)
        {
            if (irisOwner == owner) ClearIris();
        }

        public void Release(Behaviour owner)
        {
            if (frameOwner == owner)
            {
                frameOwner = null;
                bottomUI = null;
            }
            EndPulsingIris(owner);
        }

        void ClearIris()
        {
            irisOwner = null;
            RestoreShake();
            shakeOffset = Vector3.zero;
            if (effectCanvas) effectCanvas.gameObject.SetActive(false);
        }

        void Update() => RestoreShake();

        void OnDisable()
        {
            frameOwner = null;
            bottomUI = null;
            ClearIris();
        }

        void OnDestroy()
        {
            if (effectCanvas)
            {
                if (Application.isPlaying) Destroy(effectCanvas.gameObject);
                else DestroyImmediate(effectCanvas.gameObject);
            }
            if (brightnessMaterial)
            {
                if (Application.isPlaying) Destroy(brightnessMaterial);
                else DestroyImmediate(brightnessMaterial);
            }
        }

        void RestoreShake()
        {
            if (shakeApplied && viewCamera && viewCamera.transform.position == shakenPosition)
                viewCamera.transform.position = unshakenPosition;
            shakeApplied = false;
        }

        void LateUpdate()
        {
            if (effectCanvas && effectCanvas.gameObject.activeSelf && (!irisOwner || !irisOwner.isActiveAndEnabled))
                ClearIris();
            var game = Dungeon.I;
            if (!viewCamera || !game || game.State == RunState.Cinematic ||
                (game.Cinematics && game.Cinematics.IsPlaying)) return;
            if (frameOwner && frameOwner.isActiveAndEnabled) ApplyFraming(game.Running);
            if (game.Running && shakeOffset.sqrMagnitude > 0f)
            {
                unshakenPosition = viewCamera.transform.position;
                shakenPosition = unshakenPosition + shakeOffset;
                viewCamera.transform.position = shakenPosition;
                shakeApplied = true;
            }
        }

        void ApplyFraming(bool running)
        {
            wasFraming = true;
            if (running) blend = Mathf.Min(1f, blend + Time.deltaTime / blendSeconds);
            Vector3 focus = (top + bottom) * .5f;
            float tangent = Mathf.Tan(viewCamera.fieldOfView * .5f * Mathf.Deg2Rad) * .93f;
            float width = halfWidth / Mathf.Max(.1f, viewCamera.aspect);
            float distance = Mathf.Max(29f, Mathf.Max(Fit(top - focus, width, tangent), Fit(bottom - focus, width, tangent)));
            float fraction = BottomInsetFraction();
            float bottomDepth = distance + viewCamera.transform.InverseTransformDirection(bottom - focus).z;
            float extraHeight = 2f * tangent * Mathf.Max(.1f, bottomDepth) * fraction / (1f - fraction);
            Vector3 extendedBottom = bottom - viewCamera.transform.up * extraHeight;
            focus = (top + extendedBottom) * .5f;
            distance = Mathf.Max(29f, Mathf.Max(Fit(top - focus, width, tangent), Fit(extendedBottom - focus, width, tangent)));
            // 방 크기와 UI 여백 계산을 마친 뒤 보정해야 중심을 옮겨도 배율이 유지된다.
            if (frameOwner is IFrameOffsets settings)
            {
                Vector3 offset = settings.FrameOffsets;
                focus += viewCamera.transform.right * offset.x + viewCamera.transform.up * offset.y;
                distance = Mathf.Max(viewCamera.nearClipPlane + .1f, distance + offset.z);
            }
            viewCamera.transform.position = Vector3.Lerp(start, focus - viewCamera.transform.forward * distance,
                Mathf.SmoothStep(0f, 1f, blend));
        }

        float BottomInsetFraction()
        {
            if (!bottomUI || viewCamera.pixelHeight <= 0) return fallbackBottomFraction;
            var canvas = bottomUI.GetComponentInParent<Canvas>();
            Camera uiCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            bottomUI.GetWorldCorners(uiCorners);
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (var corner in uiCorners)
            {
                float y = RectTransformUtility.WorldToScreenPoint(uiCamera, corner).y;
                low = Mathf.Min(low, y);
                high = Mathf.Max(high, y);
            }
            return Mathf.Clamp((high - low) / viewCamera.pixelHeight, 0f, .45f);
        }

        float Fit(Vector3 offset, float width, float tangent)
        {
            Vector3 local = viewCamera.transform.InverseTransformDirection(offset);
            return Mathf.Max(Mathf.Abs(local.y), width) / tangent - local.z;
        }
    }
}
