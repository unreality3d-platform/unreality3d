using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using U3D.Input;
using U3D.XR;

namespace U3D.UI
{
    /// <summary>
    /// A short card telling a visitor the controls for the device they are using. It shows once per
    /// page load when the visitor arrives, fades after they start moving, and can be reopened with a
    /// key on desktop or the small i button on touch and in VR. A reopened card stays until closed.
    ///
    /// Creators choose which actions appear, never key names: the text is read from the live input
    /// bindings, so a remapped key shows as the new key, and an action the player has turned off
    /// loses its line.
    ///
    /// The card has two canvases. The card itself never receives clicks, because the cursor will not
    /// lock on a click over UI and movement stops while the mouse is over UI. Only the i button does.
    /// In VR the card stands in the world in front of the visitor, placed once and not locked to the
    /// head, and the i button is held on the left wrist beside the Settings chip by U3DWristMount.
    /// </summary>
    [DisallowMultipleComponent]
    public class U3DInstructionsCard : MonoBehaviour
    {
        public enum Device
        {
            Desktop = 0,
            Touch = 1,
            VR = 2
        }

        /// <summary>One line of the card: what to press, and what it does.</summary>
        public readonly struct Line
        {
            public readonly string Input;
            public readonly string Action;

            public Line(string input, string action)
            {
                Input = input;
                Action = action;
            }
        }

        public const int RecommendedMaxLines = 6;
        public const int MaxTitleLength = 60;
        public const int MaxMessageLength = 140;

        [Header("Where It Shows")]
        [Tooltip("Show these controls on the loading screen of the published page.")]
        [SerializeField] private bool showOnLoading = true;
        [Tooltip("Show the card once when a visitor arrives. When off, visitors can still open it themselves.")]
        [SerializeField] private bool showOnArrival = true;

        [Header("Text")]
        [Tooltip("Optional heading above the controls.")]
        [SerializeField] private string title = "";
        [Tooltip("Optional short message below the controls, up to 140 characters.")]
        [SerializeField, TextArea(2, 4)] private string message = "";

        [Header("Actions")]
        [SerializeField] private bool move = true;
        [SerializeField] private bool look = true;
        [Tooltip("Interact also lets go of an object the visitor is holding.")]
        [SerializeField] private bool interact = true;
        [Tooltip("Takes off a worn item, or leaves a vehicle or costume.")]
        [SerializeField] private bool remove = true;
        [SerializeField] private bool jump = false;
        [SerializeField] private bool sprint = false;
        [SerializeField] private bool crouch = false;
        [SerializeField] private bool fly = false;
        [SerializeField] private bool teleport = false;
        [SerializeField] private bool zoom = false;

        [Header("Reopening")]
        [Tooltip("Key that opens and closes the card on desktop. Ignored while a visitor is typing in a text field.")]
        [SerializeField] private InputAction reopenKey = new InputAction("Show Instructions", InputActionType.Button, "<Keyboard>/i");

        [Header("Timing (seconds)")]
        [Tooltip("The least time the card stays on arrival. On desktop this starts when the visitor clicks to start.")]
        [SerializeField, Min(0f)] private float minimumTime = 5f;
        [Tooltip("How long the card stays after the visitor first moves.")]
        [SerializeField, Min(0f)] private float timeAfterMoving = 3f;
        [SerializeField, Min(0f)] private float fadeTime = 0.6f;

        [Header("Layout")]
        [Tooltip("Distance from the top left corner on desktop, in screen points.")]
        [SerializeField] private Vector2 desktopMargin = new Vector2(40f, 40f);
        [Tooltip("Gap kept from the screen edges and from other menus on touch devices, in screen points.")]
        [SerializeField] private float touchMargin = 12f;
        [Tooltip("How far in front of the visitor the card stands in VR, in metres.")]
        [SerializeField, Range(0.8f, 4f)] private float vrDistance = 1.6f;
        [Tooltip("How far below eye level the centre of the card sits in VR, in metres.")]
        [SerializeField] private float vrDrop = 0.15f;
        [Tooltip("Size of one screen point in VR, in metres.")]
        [SerializeField] private float vrMetresPerPoint = 0.002f;

        [Header("Parts")]
        [Tooltip("Used until the visitor's own input is ready. Assigned by the Add Instructions tool.")]
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private Canvas cardCanvas;
        [SerializeField] private RectTransform card;
        [SerializeField] private CanvasGroup cardGroup;
        [SerializeField] private TextMeshProUGUI titleLabel;
        [Tooltip("Reads Click to start on desktop until the cursor locks.")]
        [SerializeField] private TextMeshProUGUI promptLabel;
        [SerializeField] private TextMeshProUGUI inputsLabel;
        [SerializeField] private TextMeshProUGUI actionsLabel;
        [SerializeField] private TextMeshProUGUI messageLabel;
        [SerializeField] private TextMeshProUGUI noteLabel;
        [SerializeField] private Canvas buttonCanvas;
        [SerializeField] private RectTransform button;

        private enum State { Waiting, Arrival, Reopened, Fading, Hidden }

        private const string ClickPrompt = "Click to start";
        private const string HeadsetPageNote = "These controls apply after you press Enter VR.";
        private const float PollInterval = 0.25f;
        private const float VRPlaceDelay = 0.5f;
        private const float MoveThreshold = 0.1f;
        private const float WristButtonCanvasSize = 44f;
        private const float ButtonGap = 8f;
        private const float SmallestScale = 0.6f;
        private const float WallClearance = 0.1f;
        private const float NearestWallDistance = 0.5f;

        private static bool _arrivalShown;
        private static bool _vrArrivalShown;

        private readonly List<Rect> _occupied = new List<Rect>();
        private readonly Vector3[] _corners = new Vector3[4];

        private State _state = State.Waiting;
        private U3DPlayerController _player;
        private U3DSettingsUI _settings;
        private U3DPlayerMenu _menu;
        private U3DTouchControlHints _hints;
        private Button _buttonComponent;
        private Device _device;
        private bool _headsetPage;
        private bool _hasLoadingCamera;
        private bool _settingsOpen;
        private bool _rebuildPending;
        private bool _cursorHasLocked;
        private bool _floating;
        private bool _buttonHeld;
        private float _nextPoll;
        private float _countStart = -1f;
        private float _movedAt = -1f;
        private float _fadeStart;
        private float _vrPlaceAt;

        /// <summary>Whether the controls should show on the published page's loading screen.</summary>
        public bool ShowOnLoading => showOnLoading;
        /// <summary>Whether the card shows by itself when a visitor arrives.</summary>
        public bool ShowOnArrival => showOnArrival;
        public string Title => title;
        public string Message => message;
        public InputAction ReopenKey => reopenKey;

        /// <summary>Whether the card is on screen now and not on its way out.</summary>
        public bool IsOpen => _state == State.Arrival || _state == State.Reopened;

        private bool CardWanted => IsOpen || _state == State.Fading;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPageLoad()
        {
            _arrivalShown = false;
            _vrArrivalShown = false;
        }

        void OnValidate()
        {
            if (title != null && title.Length > MaxTitleLength) title = title.Substring(0, MaxTitleLength);
            if (message != null && message.Length > MaxMessageLength) message = message.Substring(0, MaxMessageLength);
        }

        void Awake()
        {
            if (cardCanvas != null) cardCanvas.enabled = false;
            if (buttonCanvas != null) buttonCanvas.enabled = false;

            if (cardGroup != null)
            {
                cardGroup.blocksRaycasts = false;
                cardGroup.interactable = false;
            }

            if (button != null)
            {
                _buttonComponent = button.GetComponent<Button>();
                if (_buttonComponent != null) _buttonComponent.onClick.AddListener(OnButtonPressed);
            }

            if (!showOnArrival || _arrivalShown) _state = State.Hidden;
        }

        void OnEnable()
        {
            InputSystem.onActionChange += OnActionChange;
            U3DWebXRManager.OnVRModeChanged += OnVRModeChanged;
            U3DSettingsUI.PanelOpenChanged += OnSettingsPanelChanged;
            reopenKey?.Enable();
            _rebuildPending = true;
            _nextPoll = 0f;
        }

        void OnDisable()
        {
            InputSystem.onActionChange -= OnActionChange;
            U3DWebXRManager.OnVRModeChanged -= OnVRModeChanged;
            U3DSettingsUI.PanelOpenChanged -= OnSettingsPanelChanged;
            reopenKey?.Disable();

            ReleaseCard();
            if (cardCanvas != null) cardCanvas.enabled = false;
            if (buttonCanvas != null) buttonCanvas.enabled = false;
        }

        void OnDestroy()
        {
            if (_buttonHeld) U3DWristMount.Discard(buttonCanvas);
        }

        void Start()
        {
            _hasLoadingCamera = FindAnyObjectByType<U3DLoadingCamera>() != null;
        }

        void Update()
        {
            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + PollInterval;
                Poll();
            }

            ResolveDevice();

            if (reopenKey != null && reopenKey.WasPressedThisFrame() && !IsTyping())
                Toggle();

            if (_state == State.Arrival) UpdateArrival();
            if (_state == State.Fading) UpdateFade();
        }

        void LateUpdate()
        {
            if (_rebuildPending)
            {
                _rebuildPending = false;
                RefreshText();
            }

            Present();
        }

        // ---------- Opening and closing ----------

        /// <summary>Opens the card, or closes it if it is open.</summary>
        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        /// <summary>Opens the card. It stays until Close or Toggle.</summary>
        public void Open()
        {
            _arrivalShown = true;
            if (_device == Device.VR) _vrArrivalShown = true;
            ReleaseCard();
            _vrPlaceAt = 0f;
            SetState(State.Reopened);
        }

        public void Close()
        {
            SetState(State.Hidden);
        }

        private void OnButtonPressed()
        {
            Toggle();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        private void SetState(State state)
        {
            _state = state;
            if (state != State.Fading && cardGroup != null) cardGroup.alpha = 1f;
            _rebuildPending = true;
        }

        private void BeginArrival()
        {
            _arrivalShown = true;
            _countStart = -1f;
            _movedAt = -1f;
            SetState(State.Arrival);
        }

        private void UpdateArrival()
        {
            if (_device == Device.Desktop && !_cursorHasLocked)
            {
                if (Cursor.lockState != CursorLockMode.Locked) return;
                _cursorHasLocked = true;
                _rebuildPending = true;
            }

            if (_device == Device.VR && !_floating) return;

            float now = Time.unscaledTime;
            if (_countStart < 0f) _countStart = now;

            if (_movedAt < 0f && _player != null
                && (!_player.EnableMovement || _player.MoveInput.sqrMagnitude > MoveThreshold * MoveThreshold))
                _movedAt = now;

            if (_movedAt < 0f) return;
            if (now < _countStart + minimumTime || now < _movedAt + timeAfterMoving) return;

            _fadeStart = now;
            SetState(State.Fading);
        }

        private void UpdateFade()
        {
            float progress = fadeTime > 0f ? (Time.unscaledTime - _fadeStart) / fadeTime : 1f;
            if (cardGroup != null) cardGroup.alpha = 1f - Mathf.Clamp01(progress);
            if (progress >= 1f) SetState(State.Hidden);
        }

        private static bool IsTyping()
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected == null) return false;
            if (selected.TryGetComponent(out TMP_InputField tmpField)) return tmpField.isFocused;
            return selected.TryGetComponent(out InputField field) && field.isFocused;
        }

        // ---------- Scene and device ----------

        private void Poll()
        {
            if (_player == null)
            {
                _player = U3DPlayerController.FindLocalPlayer();
                if (_player != null) _rebuildPending = true;
            }

            if (_settings == null)
            {
                _settings = FindAnyObjectByType<U3DSettingsUI>();
                if (_settings != null) _rebuildPending = true;
            }

            if (_menu == null) _menu = FindAnyObjectByType<U3DPlayerMenu>();
            if (_hints == null) _hints = FindAnyObjectByType<U3DTouchControlHints>();

            if (_state == State.Waiting && _player != null && (!_hasLoadingCamera || U3DLoadingCamera.HandoffComplete))
                BeginArrival();
        }

        private void ResolveDevice()
        {
            bool inVR = U3DWebXRManager.Instance != null && U3DWebXRManager.Instance.IsVRActive;
            bool headsetPage = !inVR && U3DSimpleTouchZones.IsHeadsetBrowser;

            Device device = inVR || headsetPage ? Device.VR
                : U3DSimpleTouchZones.ShouldShowTouchHints ? Device.Touch
                : Device.Desktop;

            // The headset's flat page shows the VR lines but behaves like a screen, so it is not VR here.
            Device behaviour = headsetPage ? Device.Touch : device;

            if (behaviour == _device && headsetPage == _headsetPage) return;
            _device = behaviour;
            _headsetPage = headsetPage;
            _rebuildPending = true;
        }

        private void OnVRModeChanged(bool inVR)
        {
            ResolveDevice();
            _rebuildPending = true;
            if (!inVR) return;

            _vrPlaceAt = Time.unscaledTime + VRPlaceDelay;

            if (showOnArrival && !_vrArrivalShown && _state != State.Reopened)
                BeginArrival();
            else if (_state == State.Fading)
                SetState(State.Hidden);

            _vrArrivalShown = true;
        }

        private void OnSettingsPanelChanged(bool open, float panelBottom)
        {
            _settingsOpen = open;
        }

        private void OnActionChange(object changed, InputActionChange change)
        {
            if (change == InputActionChange.BoundControlsChanged)
                _rebuildPending = true;
        }

        // ---------- Text ----------

        /// <summary>
        /// The card's lines for a device. A null player shows every chosen action, and a null asset
        /// leaves out every line that needs a binding. The Inspector preview and the published page's
        /// loading screen use this too, so all three agree.
        /// </summary>
        public List<Line> BuildLines(Device device, InputActionAsset asset, U3DPlayerController player, bool hasSettingsUI)
        {
            var lines = new List<Line>();
            InputActionMap map = asset != null ? asset.FindActionMap("Player") : null;
            bool canMove = player == null || player.EnableMovement;
            bool canSprint = sprint && canMove && (player == null || player.EnableSprintToggle);

            if (move && canMove)
                Add(lines, device == Device.Touch ? "Drag left side" : Label(map, "Move", device), "Move");

            // Beside Move on touch, because both use the left side of the screen.
            if (canSprint && device == Device.Touch)
                Add(lines, "Press left side, wait, then drag", "Sprint");

            if (look)
                Add(lines, LookInput(map, device, player), device == Device.VR ? "Turn" : "Look");

            if (interact)
                Add(lines, device == Device.Touch ? "Double-tap middle" : Label(map, "Interact", device, "trigger"), "Interact or Drop");

            if (remove)
            {
                string input = device != Device.Touch ? Label(map, "Remove", device)
                    : hasSettingsUI ? "Settings, then Remove / Exit" : null;
                Add(lines, input, "Remove or Exit");
            }

            if (jump && canMove && (player == null || player.EnableJumping))
                Add(lines, device == Device.Touch ? "Double-tap bottom middle" : Label(map, "Jump", device), "Jump");

            if (device == Device.Touch) return lines;

            if (canSprint)
                Add(lines, Label(map, "Sprint", device), "Sprint");

            if (crouch && canMove && (player == null || player.EnableCrouchToggle))
                Add(lines, Label(map, "Crouch", device), "Crouch");

            if (fly && (player == null || player.EnableFlying))
                Add(lines, Label(map, "Fly", device), "Fly");

            if (teleport && (player == null || player.EnableTeleport))
                Add(lines, Prefixed(device == Device.Desktop ? "Double-click " : null, Label(map, "Teleport", device)), "Teleport");

            // The headset supplies the view each frame, so Zoom does nothing in VR.
            if (zoom && device == Device.Desktop && (player == null || player.EnableViewZoom))
                Add(lines, Prefixed("Hold ", Label(map, "Zoom", device)), "Zoom");

            return lines;
        }

        private static void Add(List<Line> lines, string input, string action)
        {
            if (!string.IsNullOrEmpty(input)) lines.Add(new Line(input, action));
        }

        private static string Prefixed(string prefix, string label)
        {
            return label == null ? null : prefix + label;
        }

        private static string LookInput(InputActionMap map, Device device, U3DPlayerController player)
        {
            switch (device)
            {
                case Device.Touch: return "Drag right side";
                case Device.VR: return Label(map, "Look", device);
                default:
                    if (player == null || player.EnableAlwaysFreeLook) return "Mouse";
                    return Prefixed("Hold ", Label(map, "MouseRight", device));
            }
        }

        private static string Label(InputActionMap map, string actionName, Device device, string preferredInVR = null)
        {
            InputAction action = map != null ? map.FindAction(actionName) : null;
            if (action == null) return null;

            if (device != Device.VR)
                return U3DInputLabels.GetSingleLabel(action, InputDeviceGroup.KeyboardMouse);

            string label = U3DInputLabels.GetSingleLabel(action, InputDeviceGroup.XR, preferredInVR);
            if (label == null) return null;

            label = label.Replace("thumbstick", "stick");
            foreach (string face in new[] { "X button", "Y button", "A button", "B button" })
                if (label.EndsWith(face, System.StringComparison.Ordinal)) return face;
            return label;
        }

        private InputActionAsset ResolveInputAsset()
        {
            U3DPlayerInput playerInput = U3DPlayerInput.Instance;
            return playerInput != null && playerInput.ActionAsset != null ? playerInput.ActionAsset : inputActions;
        }

        private void RefreshText()
        {
            List<Line> lines = BuildLines(_headsetPage ? Device.VR : _device, ResolveInputAsset(), _player, _settings != null);
            bool waitingForClick = _state == State.Arrival && _device == Device.Desktop && !_cursorHasLocked;

            var inputs = new List<string>();
            var actions = new List<string>();
            foreach (Line line in lines)
            {
                inputs.Add(line.Input);
                actions.Add(line.Action);
            }

            SetText(inputsLabel, string.Join("\n", inputs));
            SetText(actionsLabel, string.Join("\n", actions));
            SetText(titleLabel, title);
            SetText(promptLabel, waitingForClick ? ClickPrompt : null);
            SetText(messageLabel, message);
            SetText(noteLabel, Note());

            if (card != null) LayoutRebuilder.ForceRebuildLayoutImmediate(card);
        }

        private string Note()
        {
            if (_headsetPage) return HeadsetPageNote;
            if (_device != Device.Desktop) return null;
            string key = U3DInputLabels.GetSingleLabel(reopenKey, InputDeviceGroup.KeyboardMouse);
            return key != null ? $"Press {key} to {(_state == State.Reopened ? "close" : "close or reopen")}" : null;
        }

        private static void SetText(TextMeshProUGUI label, string text)
        {
            if (label == null) return;
            bool hasText = !string.IsNullOrWhiteSpace(text);
            label.text = hasText ? text : string.Empty;
            label.gameObject.SetActive(hasText);
        }

        // ---------- Presentation ----------

        private void Present()
        {
            bool inVR = _device == Device.VR;
            PresentButton(inVR);

            if (cardCanvas == null || card == null) return;

            if (!CardWanted)
            {
                ReleaseCard();
                cardCanvas.enabled = false;
                return;
            }

            if (inVR)
            {
                if (!_floating) TryFloat();
                return;
            }

            ReleaseCard();
            bool coveredBySettings = _settingsOpen && _device == Device.Touch;
            cardCanvas.enabled = !coveredBySettings;
            if (!coveredBySettings) PlaceCardOnScreen();
        }

        private void ReleaseCard()
        {
            if (!_floating) return;
            _floating = false;
            U3DWristMount.Release(cardCanvas);
        }

        private void TryFloat()
        {
            cardCanvas.enabled = false;
            if (Time.unscaledTime < _vrPlaceAt || _player == null) return;

            Camera view = U3DGazePointer.Instance != null ? U3DGazePointer.Instance.PlayerCamera : null;
            if (view == null) return;

            Vector3 eye = _player.GetVREyePosition();
            Vector3 ahead = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
            if (ahead.sqrMagnitude < 0.01f) ahead = Vector3.ProjectOnPlane(view.transform.up, Vector3.up);
            if (ahead.sqrMagnitude < 0.01f) ahead = _player.transform.forward;

            Vector3 offset = ahead.normalized * vrDistance + Vector3.down * vrDrop;
            float nearness = 1f;
            if (Physics.Raycast(eye, offset.normalized, out RaycastHit wall, offset.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !wall.collider.transform.IsChildOf(_player.transform))
                nearness = Mathf.Max(NearestWallDistance, wall.distance - WallClearance) / offset.magnitude;
            nearness = Mathf.Min(1f, nearness);

            card.localScale = Vector3.one;
            Place(card, new Vector2(0.5f, 0.5f), Vector2.zero);
            _floating = true;
            U3DWristMount.Float(cardCanvas, card.rect.size, vrMetresPerPoint * nearness,
                eye + offset * nearness, Quaternion.LookRotation(offset));
        }

        private void PlaceCardOnScreen()
        {
            Rect canvas = ((RectTransform)cardCanvas.transform).rect;
            float margin = _device == Device.Touch ? touchMargin : desktopMargin.y;
            float top = margin;

            if (_device == Device.Touch)
            {
                top += U3DCanvasCssScaler.SafeAreaTopCss;
                CollectOccupied(canvas.height);
                foreach (Rect taken in _occupied)
                    if (taken.yMin < canvas.height * 0.5f) top = Mathf.Max(top, taken.yMax + margin);
            }

            float side = _device == Device.Touch ? touchMargin : desktopMargin.x;
            Vector2 size = card.rect.size;
            float scale = 1f;
            if (size.y > 0f) scale = Mathf.Min(scale, (canvas.height - top - margin) / size.y);
            if (size.x > 0f) scale = Mathf.Min(scale, (canvas.width - 2f * side) / size.x);
            scale = Mathf.Clamp(scale, SmallestScale, 1f);

            if (_device == Device.Touch)
            {
                scale = FitBetweenHints(canvas, top, size, scale);
                // A long card on a very short screen may not fit below the menus. Cover them rather than run off the screen.
                top = Mathf.Max(margin, Mathf.Min(top, canvas.height - margin - size.y * scale));
            }

            card.localScale = Vector3.one * scale;

            if (_device == Device.Touch) Place(card, new Vector2(0.5f, 1f), new Vector2(0f, -top));
            else Place(card, new Vector2(0f, 1f), new Vector2(side, -top));
        }

        /// <summary>Shrinks a centred card that would touch the Move and Look circles, so it sits between them.</summary>
        private float FitBetweenHints(Rect canvas, float top, Vector2 size, float scale)
        {
            if (_hints == null || !_hints.isActiveAndEnabled || size.x <= 0f) return scale;
            foreach (Image hint in _hints.GetComponentsInChildren<Image>())
            {
                Rect circle = ToPoints(hint.rectTransform, cardCanvas.scaleFactor, canvas.height);
                if (circle.yMax < top || circle.yMin > top + size.y * scale) continue;
                float centre = canvas.width * 0.5f;
                float room = circle.center.x < centre ? centre - circle.xMax : circle.xMin - centre;
                scale = Mathf.Min(scale, 2f * (room - ButtonGap) / size.x);
            }

            return Mathf.Max(scale, SmallestScale);
        }

        private void PresentButton(bool inVR)
        {
            if (buttonCanvas == null || button == null) return;

            if (inVR)
            {
                if (_buttonHeld) return;
                _buttonHeld = true;
                Place(button, new Vector2(0.5f, 0.5f), Vector2.zero);
                buttonCanvas.enabled = true;
                U3DWristMount.Hold(buttonCanvas, U3DWristMount.Slot.Side, Vector2.one * WristButtonCanvasSize, button.rect.height);
                return;
            }

            if (_buttonHeld)
            {
                _buttonHeld = false;
                U3DWristMount.Release(buttonCanvas);
            }

            bool show = _device == Device.Touch && _state != State.Waiting && !_settingsOpen;
            buttonCanvas.enabled = show;
            if (show) PlaceButtonOnScreen();
        }

        /// <summary>Beside the Settings chip, or in the top right corner clear of any other menu.</summary>
        private void PlaceButtonOnScreen()
        {
            Rect canvas = ((RectTransform)buttonCanvas.transform).rect;
            Vector2 size = button.rect.size;
            CollectOccupied(canvas.height);

            if (_settings != null && _occupied.Count > 0 && TryGetTopRect(_settings, canvas.height, out Rect chip))
            {
                float left = chip.xMax + ButtonGap;
                if (left + size.x > canvas.width) left = chip.xMin - ButtonGap - size.x;
                Place(button, new Vector2(0f, 1f), new Vector2(left, -(chip.center.y - size.y * 0.5f)));
                return;
            }

            var spot = new Rect(canvas.width - touchMargin - size.x, touchMargin + U3DCanvasCssScaler.SafeAreaTopCss, size.x, size.y);
            foreach (Rect taken in _occupied)
                if (taken.Overlaps(spot)) spot.y = taken.yMax + ButtonGap;
            Place(button, new Vector2(0f, 1f), new Vector2(spot.x, -spot.y));
        }

        /// <summary>
        /// The parts of the Settings UI and player menu on screen now, in screen points measured down
        /// from the top left. Read from the canvases, so restyled menus are measured as they are.
        /// </summary>
        private void CollectOccupied(float canvasHeight)
        {
            _occupied.Clear();
            Collect(_settings, canvasHeight);
            Collect(_menu, canvasHeight);
        }

        private void Collect(Component menu, float canvasHeight)
        {
            Canvas canvas = ScreenCanvasOf(menu);
            if (canvas == null) return;
            foreach (Transform child in canvas.transform)
                if (child.gameObject.activeInHierarchy && child.TryGetComponent(out Graphic graphic) && graphic.enabled)
                    _occupied.Add(ToPoints((RectTransform)child, canvas.scaleFactor, canvasHeight));
        }

        private bool TryGetTopRect(Component menu, float canvasHeight, out Rect top)
        {
            top = default;
            bool found = false;
            Canvas canvas = ScreenCanvasOf(menu);
            if (canvas == null) return false;
            foreach (Transform child in canvas.transform)
            {
                if (!child.gameObject.activeInHierarchy || !child.TryGetComponent(out Graphic graphic) || !graphic.enabled) continue;
                Rect rect = ToPoints((RectTransform)child, canvas.scaleFactor, canvasHeight);
                if (found && rect.yMin >= top.yMin) continue;
                top = rect;
                found = true;
            }
            return found;
        }

        private static Canvas ScreenCanvasOf(Component menu)
        {
            if (menu == null) return null;
            Canvas canvas = menu.GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            canvas = canvas.rootCanvas;
            return canvas.enabled && canvas.renderMode == RenderMode.ScreenSpaceOverlay ? canvas : null;
        }

        private Rect ToPoints(RectTransform rect, float pixelsPerPoint, float canvasHeight)
        {
            rect.GetWorldCorners(_corners);
            float scale = pixelsPerPoint > 0f ? pixelsPerPoint : 1f;
            Vector2 min = _corners[0] / scale;
            Vector2 max = _corners[2] / scale;
            return Rect.MinMaxRect(min.x, canvasHeight - max.y, max.x, canvasHeight - min.y);
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
        }
    }
}
