using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using U3D.UI;

namespace U3D
{
    /// <summary>
    /// Runtime owner of the Instructions canvas text. The Add Instructions editor tool bakes a
    /// preview of this text at creation time; at runtime this component rebuilds it from the live
    /// input asset and the spawned local player's feature flags, and rebuilds again whenever
    /// bindings change (for example, a visitor remapping a key in the Settings UI).
    ///
    /// BuildText is the single source of truth for the text. The editor tool calls it for the
    /// preview bake, so preview and runtime can't drift.
    ///
    /// All emitted text is ASCII. The default LiberationSans SDF font asset has no glyphs beyond
    /// Latin-1; anything outside that range renders as a missing-glyph box.
    ///
    /// Replaced by U3DInstructionsCard, which Add Instructions now creates. Kept so panels already
    /// in scenes keep working.
    /// </summary>
    [AddComponentMenu("")]
    [Obsolete("Use U3D.UI.U3DInstructionsCard. Panels already in scenes keep working.")]
    public class U3DControlsInstructions : MonoBehaviour
    {
        [Tooltip("The input actions asset to read bindings from. Assigned automatically by the Add Instructions tool. At runtime the live player input asset is preferred, because it holds any rebinding overrides.")]
        [SerializeField] private InputActionAsset inputActions;

        [Tooltip("The text element this component writes the controls list into. Assigned automatically by the Add Instructions tool. If empty, falls back to a child named 'Instructions Text'.")]
        [SerializeField] private TextMeshProUGUI targetText;

        private const float PLAYER_WAIT_TIMEOUT = 15f;
        private const float PLAYER_POLL_INTERVAL = 0.5f;

        private const string SECTION_RULE = "-----------------------------";
        private const string INPUT_COLUMN = "42%";
        private const int MAX_COLUMN_LABEL_LENGTH = 16;

        private const string VR_MENU_TEXT = "Look at the back of your hand to open the menu";
        private const string TOUCH_MENU_TEXT = "Tap menus and buttons directly";
        private const string TOUCH_MOVE_TEXT = "Drag on the left side of the screen";
        private const string TOUCH_LOOK_TEXT = "Drag on the right side of the screen";

        // Bindings exist in the asset but do nothing in a VR session by camera architecture:
        // Zoom (WebXR supplies per-eye projection every frame) and PerspectiveSwitch (head-bone
        // camera lock in U3DPlayerController). Remove names here when VR camera work makes them functional.
        private static readonly HashSet<string> VR_NON_FUNCTIONAL_ACTIONS = new HashSet<string> { "Zoom", "PerspectiveSwitch" };

        private static readonly HashSet<string> DESKTOP_DOUBLE_CLICK_ACTIONS = new HashSet<string> { "Teleport" };

        private enum InputNote { None, Toggle, Hold }

        private readonly struct Row
        {
            public readonly string Label;
            public readonly string Input;
            public Row(string label, string input) { Label = label; Input = input; }
        }

        private sealed class FeatureFlags
        {
            public readonly bool Movement, Jump, Sprint, Crouch, Fly, AutoRun, Teleport, Zoom, CameraDistance;

            public FeatureFlags(U3DPlayerController pc)
            {
                bool all = pc == null;
                Movement = all || pc.EnableMovement;
                Jump = all || pc.EnableJumping;
                Sprint = all || pc.EnableSprintToggle;
                Crouch = all || pc.EnableCrouchToggle;
                Fly = all || pc.EnableFlying;
                AutoRun = all || pc.EnableAutoRun;
                Teleport = all || pc.EnableTeleport;
                Zoom = all || pc.EnableViewZoom;
                CameraDistance = all || pc.EnableScrollCameraDistance;
            }

            public bool IsActionEnabled(string actionName)
            {
                switch (actionName)
                {
                    case "Move":
                    case "TurnLeft":
                    case "TurnRight":
                    case "StrafeLeft":
                    case "StrafeRight": return Movement;
                    case "Jump": return Movement && Jump;
                    case "Sprint": return Movement && Sprint;
                    case "Crouch": return Movement && Crouch;
                    case "AutoRun":
                    case "AutoRunToggle": return Movement && AutoRun;
                    case "Fly": return Fly;
                    case "Teleport": return Teleport;
                    case "Zoom": return Zoom;
                    case "PerspectiveSwitch": return CameraDistance;
                    default: return true;
                }
            }
        }

        private sealed class BuildContext
        {
            public readonly InputActionMap Map;
            public readonly InputDeviceGroup Device;
            public readonly FeatureFlags Flags;
            public readonly HashSet<string> Consumed = new HashSet<string>();

            public BuildContext(InputActionMap map, InputDeviceGroup device, FeatureFlags flags)
            {
                Map = map;
                Device = device;
                Flags = flags;
            }

            public void Consume(params string[] actionNames)
            {
                foreach (string name in actionNames) Consumed.Add(name);
            }
        }

        private U3DPlayerController _localPlayer;
        private bool _initialized;
        private bool _rebuildPending;

        /// <summary>
        /// Called by the Add Instructions editor tool at canvas creation to wire the serialized
        /// references.
        /// </summary>
        public void Configure(InputActionAsset actions, TextMeshProUGUI text)
        {
            inputActions = actions;
            targetText = text;
        }

        private void OnEnable()
        {
            InputSystem.onActionChange += HandleActionChange;
        }

        private void OnDisable()
        {
            InputSystem.onActionChange -= HandleActionChange;
        }

        private void Start()
        {
            StartCoroutine(RefreshWhenPlayerReady());
        }

        private IEnumerator RefreshWhenPlayerReady()
        {
            float deadline = Time.time + PLAYER_WAIT_TIMEOUT;
            U3DPlayerController player = U3DPlayerController.FindLocalPlayer();

            while (player == null && Time.time < deadline)
            {
                yield return new WaitForSeconds(PLAYER_POLL_INTERVAL);
                player = U3DPlayerController.FindLocalPlayer();
            }

            _localPlayer = player;
            _initialized = true;
            _rebuildPending = false;
            ApplyText();
        }

        private void HandleActionChange(object changed, InputActionChange change)
        {
            if (change == InputActionChange.BoundControlsChanged)
                _rebuildPending = true;
        }

        private void LateUpdate()
        {
            if (!_initialized || !_rebuildPending) return;
            _rebuildPending = false;
            ApplyText();
        }

        private void ApplyText()
        {
            TextMeshProUGUI text = ResolveTargetText();
            if (text == null) return;

            if (_localPlayer == null)
                _localPlayer = U3DPlayerController.FindLocalPlayer();

            text.text = BuildText(ResolveInputAsset(), _localPlayer);
        }

        private InputActionAsset ResolveInputAsset()
        {
            var playerInput = U3D.Input.U3DPlayerInput.Instance;
            if (playerInput != null && playerInput.ActionAsset != null)
                return playerInput.ActionAsset;
            return inputActions;
        }

        private TextMeshProUGUI ResolveTargetText()
        {
            if (targetText != null) return targetText;

            foreach (TextMeshProUGUI candidate in GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                if (candidate.name == "Instructions Text")
                {
                    targetText = candidate;
                    break;
                }
            }
            return targetText;
        }

        /// <summary>
        /// Builds the full controls text from the given input asset and player controller.
        /// Either argument may be null: a null controller shows every feature line; a null asset
        /// shows the menu and touch sections with a note in place of the device bindings.
        /// Called at runtime by this component and at edit time by the Add Instructions tool.
        /// </summary>
        public static string BuildText(InputActionAsset inputActions, U3DPlayerController playerController)
        {
            var flags = new FeatureFlags(playerController);
            InputActionMap map = inputActions != null ? inputActions.FindActionMap("Player") : null;
            var sb = new StringBuilder();

            List<Row> desktopRows = null;
            List<Row> vrRows = null;
            if (map != null)
            {
                desktopRows = BuildDesktopRows(new BuildContext(map, InputDeviceGroup.KeyboardMouse, flags));
                vrRows = BuildVRRows(new BuildContext(map, InputDeviceGroup.XR, flags));
            }
            bool hasVR = vrRows != null && vrRows.Count > 0;

            AppendSection(sb, "MENUS AND BUTTONS", BuildMenuRows(map, hasVR));

            if (map == null)
            {
                string note = inputActions == null ? "(Input Action asset not found)" : "(Player action map not found)";
                AppendSection(sb, "KEYBOARD AND MOUSE", null, note);
            }
            else
            {
                AppendSection(sb, "KEYBOARD AND MOUSE", desktopRows, "(No keyboard or mouse bindings)");
                if (hasVR) AppendSection(sb, "VR CONTROLLERS", vrRows);
            }

            AppendSection(sb, "PHONE AND TABLET", BuildTouchRows(flags));

            return sb.ToString().TrimEnd();
        }

        private static List<Row> BuildMenuRows(InputActionMap map, bool includeVR)
        {
            var rows = new List<Row>();

            string freeCursor = map != null ? DescribeAction(map, "Pause", InputDeviceGroup.KeyboardMouse, false) : null;
            string click = map != null ? DescribeAction(map, "MouseLeft", InputDeviceGroup.KeyboardMouse, false) : null;
            string clickText = click ?? "the mouse";

            if (freeCursor != null)
                rows.Add(new Row("Desktop", $"Press {freeCursor} to free the cursor, then click with {clickText}"));
            else
                rows.Add(new Row("Desktop", $"Click menus and buttons with {clickText}"));

            string exit = map != null ? DescribeAction(map, "Escape", InputDeviceGroup.KeyboardMouse, false) : null;
            if (exit != null)
                rows.Add(new Row("Browser", $"Press {exit} to give the cursor back to your browser"));

            if (includeVR)
                rows.Add(new Row("VR", VR_MENU_TEXT));

            rows.Add(new Row("Phone / tablet", TOUCH_MENU_TEXT));
            return rows;
        }

        private static List<Row> BuildDesktopRows(BuildContext ctx)
        {
            var rows = new List<Row>();
            ctx.Consume("Look", "MouseLeft", "MouseRight", "Pause", "Escape");

            string leftMouse = DescribeAction(ctx.Map, "MouseLeft", ctx.Device, false);
            string rightMouse = DescribeAction(ctx.Map, "MouseRight", ctx.Device, false);

            AddRow(rows, "Move", Describe(ctx, InputNote.None, "Move"));
            AddRow(rows, "Turn", Describe(ctx, InputNote.None, "TurnLeft", "TurnRight"));
            AddRow(rows, "Strafe", Describe(ctx, InputNote.None, "StrafeLeft", "StrafeRight"));

            if (ctx.Flags.Movement && leftMouse != null && rightMouse != null)
            {
                AddRow(rows, "Walk forward", $"Hold {leftMouse} + {rightMouse}");
                AddRow(rows, "Steer", $"Hold {leftMouse} + {rightMouse}, move the mouse");
            }

            AddSharedMovementRows(rows, ctx);

            if (rightMouse != null)
                AddRow(rows, "Look around", $"Hold {rightMouse}, move the mouse");

            AddRow(rows, "Zoom", Describe(ctx, InputNote.Hold, "Zoom"));
            AddRow(rows, "Camera distance", Describe(ctx, InputNote.None, "PerspectiveSwitch"));

            AddInteractionRows(rows, ctx);
            AddRemainingRows(rows, ctx);
            return rows;
        }

        private static List<Row> BuildVRRows(BuildContext ctx)
        {
            var rows = new List<Row>();
            ctx.Consume("MouseLeft", "MouseRight", "Pause", "Escape", "Zoom", "PerspectiveSwitch");

            AddRow(rows, "Move", Describe(ctx, InputNote.None, "Move"));
            AddRow(rows, "Turn", Describe(ctx, InputNote.None, "TurnLeft", "TurnRight"));
            AddRow(rows, "Strafe", Describe(ctx, InputNote.None, "StrafeLeft", "StrafeRight"));

            AddSharedMovementRows(rows, ctx);

            AddRow(rows, "Look around", Describe(ctx, InputNote.None, "Look"));

            AddInteractionRows(rows, ctx);
            AddRemainingRows(rows, ctx);
            return rows;
        }

        private static List<Row> BuildTouchRows(FeatureFlags flags)
        {
            var rows = new List<Row>();
            if (flags.Movement) rows.Add(new Row("Move", TOUCH_MOVE_TEXT));
            rows.Add(new Row("Look around", TOUCH_LOOK_TEXT));
            return rows;
        }

        private static void AddSharedMovementRows(List<Row> rows, BuildContext ctx)
        {
            AddRow(rows, "Jump", Describe(ctx, InputNote.None, "Jump"));
            AddRow(rows, "Sprint", Describe(ctx, InputNote.Toggle, "Sprint"));
            AddRow(rows, "Crouch", Describe(ctx, InputNote.Toggle, "Crouch"));
            AddRow(rows, "Auto-run", Describe(ctx, InputNote.Toggle, "AutoRun", "AutoRunToggle"));
            AddRow(rows, "Fly", Describe(ctx, InputNote.Toggle, "Fly"));
            AddRow(rows, "Teleport", Describe(ctx, InputNote.None, "Teleport"));
        }

        private static void AddInteractionRows(List<Row> rows, BuildContext ctx)
        {
            AddRow(rows, "Interact", Describe(ctx, InputNote.None, "Interact"));
            AddRow(rows, "Detach / exit", Describe(ctx, InputNote.None, "Remove"));
        }

        private static void AddRemainingRows(List<Row> rows, BuildContext ctx)
        {
            foreach (InputAction action in ctx.Map.actions)
            {
                if (ctx.Consumed.Contains(action.name)) continue;
                if (U3DInputLabels.IsPoseAction(action)) continue;
                if (!ctx.Flags.IsActionEnabled(action.name)) continue;
                AddRow(rows, PrettifyActionName(action.name), U3DInputLabels.GetBindingDisplayString(action, ctx.Device, true));
            }
        }

        private static void AddRow(List<Row> rows, string label, string input)
        {
            if (!string.IsNullOrEmpty(input))
                rows.Add(new Row(label, input));
        }

        private static string Describe(BuildContext ctx, InputNote note, params string[] actionNames)
        {
            var parts = new List<string>();

            foreach (string name in actionNames)
            {
                ctx.Consumed.Add(name);
                if (!ctx.Flags.IsActionEnabled(name)) continue;
                if (ctx.Device == InputDeviceGroup.XR && VR_NON_FUNCTIONAL_ACTIONS.Contains(name)) continue;

                string display = DescribeAction(ctx.Map, name, ctx.Device, true);
                if (display == null) continue;

                if (ctx.Device == InputDeviceGroup.KeyboardMouse
                    && DESKTOP_DOUBLE_CLICK_ACTIONS.Contains(name)
                    && !display.StartsWith("Double", StringComparison.Ordinal))
                    display = "Double-click " + display;

                if (!parts.Contains(display)) parts.Add(display);
            }

            if (parts.Count == 0) return null;

            string joined = string.Join(" / ", parts);
            switch (note)
            {
                case InputNote.Toggle:
                    return joined + " (toggle)";
                case InputNote.Hold:
                    return joined.StartsWith("Hold ", StringComparison.Ordinal) ? joined : "Hold " + joined;
                default:
                    return joined;
            }
        }

        private static string DescribeAction(InputActionMap map, string actionName, InputDeviceGroup device, bool includeInteractions)
        {
            InputAction action = map.FindAction(actionName);
            if (action == null || U3DInputLabels.IsPoseAction(action)) return null;
            return U3DInputLabels.GetBindingDisplayString(action, device, includeInteractions);
        }

        private static string PrettifyActionName(string actionName)
        {
            string spaced = Regex.Replace(actionName, "([a-z0-9])([A-Z])", "$1 $2");
            if (spaced.Length <= 1) return spaced;
            return char.ToUpperInvariant(spaced[0]) + spaced.Substring(1).ToLowerInvariant();
        }

        private static void AppendSection(StringBuilder sb, string title, List<Row> rows, string emptyNote = null)
        {
            bool hasRows = rows != null && rows.Count > 0;
            if (!hasRows && emptyNote == null) return;

            sb.Append("<b>").Append(title).AppendLine("</b>");
            sb.AppendLine(SECTION_RULE);

            if (hasRows)
            {
                foreach (Row row in rows)
                    AppendRow(sb, row);
            }
            else
            {
                sb.AppendLine(emptyNote);
            }

            sb.AppendLine();
        }

        private static void AppendRow(StringBuilder sb, Row row)
        {
            if (row.Label.Length <= MAX_COLUMN_LABEL_LENGTH)
                sb.Append(row.Label).Append("<indent=").Append(INPUT_COLUMN).Append('>').Append(row.Input).AppendLine("</indent>");
            else
                sb.Append(row.Label).Append(": ").AppendLine(row.Input);
        }
    }
}