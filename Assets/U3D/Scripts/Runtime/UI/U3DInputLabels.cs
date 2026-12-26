using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.InputSystem;

namespace U3D.UI
{
    public enum InputDeviceGroup { KeyboardMouse, XR }

    /// <summary>
    /// Turns input bindings into text a visitor can read, such as "WASD" or "Right trigger". The
    /// text follows each binding's effective path, so a remapped key shows as the new key. All text
    /// is ASCII, because the default font has no glyphs beyond Latin-1.
    /// </summary>
    public static class U3DInputLabels
    {
        private static readonly HashSet<string> POSE_CONTROL_TYPES = new HashSet<string> { "Vector3", "Quaternion", "Pose" };

        private static readonly HashSet<string> XR_POSE_CONTROLS = new HashSet<string>
        {
            "deviceposition", "devicerotation", "devicepose", "devicevelocity", "deviceangularvelocity",
            "centereyeposition", "centereyerotation", "pointer", "pointerposition", "pointerrotation",
            "trackingstate", "istracked"
        };

        private static readonly Dictionary<string, string> KEY_DISPLAY_OVERRIDES =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Left Button", "Left Mouse" },
                { "Right Button", "Right Mouse" },
                { "Middle Button", "Middle Mouse" },
                { "Scroll/Y", "Mouse wheel" },
                { "Scroll Y", "Mouse wheel" },
                { "Scroll", "Mouse wheel" },
                { "Delta", "Mouse movement" },
                { "Escape", "Esc" },
                { "Left Shift", "Shift" },
                { "Right Shift", "Shift" },
                { "Left Ctrl", "Ctrl" },
                { "Left Control", "Ctrl" },
                { "Left Alt", "Alt" }
            };

        /// <summary>
        /// Every control bound to the action for the device, joined with "or". Null when there is none.
        /// </summary>
        public static string GetBindingDisplayString(InputAction action, InputDeviceGroup device, bool includeInteractions)
        {
            List<string> entries = CollectEntries(action, device, includeInteractions, false);
            return entries.Count > 0 ? string.Join(" or ", entries) : null;
        }

        /// <summary>
        /// One control bound to the action for the device: the first whose text contains preferred,
        /// otherwise the first bound. Null when there is none.
        /// </summary>
        public static string GetSingleLabel(InputAction action, InputDeviceGroup device, string preferred = null)
        {
            if (action == null || IsPoseAction(action)) return null;

            List<string> entries = CollectEntries(action, device, false, true);
            if (entries.Count == 0) return null;

            if (!string.IsNullOrEmpty(preferred))
            {
                foreach (string entry in entries)
                    if (entry.IndexOf(preferred, StringComparison.OrdinalIgnoreCase) >= 0) return entry;
            }

            return entries[0];
        }

        /// <summary>True for actions that carry a tracked position or rotation, which no one presses.</summary>
        public static bool IsPoseAction(InputAction action)
        {
            return !string.IsNullOrEmpty(action.expectedControlType)
                && POSE_CONTROL_TYPES.Contains(action.expectedControlType);
        }

        private static List<string> CollectEntries(InputAction action, InputDeviceGroup device, bool includeInteractions, bool firstCompositeGroupOnly)
        {
            var entries = new List<string>();
            var bindings = action.bindings;

            for (int i = 0; i < bindings.Count; i++)
            {
                InputBinding binding = bindings[i];

                if (binding.isComposite)
                {
                    int end = i + 1;
                    while (end < bindings.Count && bindings[end].isPartOfComposite)
                        end++;

                    string composite = FormatComposite(bindings, i, end, device, firstCompositeGroupOnly);
                    if (includeInteractions)
                        composite = ApplyInteractions(composite, binding.effectiveInteractions, action.interactions, false);
                    AddUnique(entries, composite);

                    i = end - 1;
                    continue;
                }

                if (binding.isPartOfComposite) continue;

                string path = binding.effectivePath;
                if (!MatchesDevice(path, device)) continue;

                string display = FormatControl(path, device);
                if (includeInteractions)
                    display = ApplyInteractions(display, binding.effectiveInteractions, action.interactions, path.Contains("<Mouse>"));
                AddUnique(entries, display);
            }

            return entries;
        }

        private static void AddUnique(List<string> entries, string value)
        {
            if (!string.IsNullOrEmpty(value) && !entries.Contains(value))
                entries.Add(value);
        }

        private static string ApplyInteractions(string display, string bindingInteractions, string actionInteractions, bool isMouse)
        {
            if (string.IsNullOrEmpty(display)) return display;

            string all = (bindingInteractions ?? string.Empty) + ";" + (actionInteractions ?? string.Empty);

            if (all.IndexOf("MultiTap", StringComparison.OrdinalIgnoreCase) >= 0)
                return (isMouse ? "Double-click " : "Double-press ") + display;

            if (all.IndexOf("Hold", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Hold " + display;

            return display;
        }

        private static string FormatComposite(IReadOnlyList<InputBinding> bindings, int compositeIndex, int end, InputDeviceGroup device, bool firstGroupOnly)
        {
            var partOrder = new List<string>();
            var keysByPart = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            for (int j = compositeIndex + 1; j < end; j++)
            {
                InputBinding part = bindings[j];
                if (!MatchesDevice(part.effectivePath, device)) continue;

                string display = FormatControl(part.effectivePath, device);
                if (string.IsNullOrEmpty(display)) continue;

                string partName = part.name ?? string.Empty;
                if (!keysByPart.TryGetValue(partName, out List<string> keys))
                {
                    keys = new List<string>();
                    keysByPart[partName] = keys;
                    partOrder.Add(partName);
                }
                keys.Add(display);
            }

            if (partOrder.Count == 0) return null;

            if (partOrder.Count == 4
                && keysByPart.ContainsKey("up") && keysByPart.ContainsKey("down")
                && keysByPart.ContainsKey("left") && keysByPart.ContainsKey("right"))
                partOrder = new List<string> { "up", "left", "down", "right" };

            int groupCount = 0;
            foreach (string name in partOrder)
                groupCount = Mathf.Max(groupCount, keysByPart[name].Count);

            var groups = new List<string>();
            for (int g = 0; g < groupCount; g++)
            {
                var groupKeys = new List<string>();
                foreach (string name in partOrder)
                {
                    List<string> keys = keysByPart[name];
                    if (g < keys.Count) groupKeys.Add(keys[g]);
                }
                AddUnique(groups, FormatKeyGroup(groupKeys));
            }

            if (groups.Count == 0) return null;
            return firstGroupOnly ? groups[0] : string.Join(" or ", groups);
        }

        private static string FormatKeyGroup(List<string> keys)
        {
            if (keys.Count == 0) return null;

            if (keys.Count == 4 && keys.TrueForAll(k => k.EndsWith(" Arrow", StringComparison.OrdinalIgnoreCase)))
                return "Arrow keys";

            if (keys.Count == 4 && keys.TrueForAll(k => k.Length == 1))
                return string.Concat(keys);

            return string.Join(" / ", keys);
        }

        private static bool MatchesDevice(string path, InputDeviceGroup device)
        {
            if (string.IsNullOrEmpty(path)) return false;

            bool isXR = path.Contains("<XR") || path.Contains("<WebXR");
            if (device == InputDeviceGroup.XR) return isXR;

            if (isXR) return false;
            return path.Contains("<Keyboard>") || path.Contains("<Mouse>");
        }

        private static string FormatControl(string path, InputDeviceGroup device)
        {
            return device == InputDeviceGroup.XR ? FormatXRControl(path) : FormatKeyboardMouseControl(path);
        }

        private static string FormatKeyboardMouseControl(string path)
        {
            string display = InputControlPath.ToHumanReadableString(
                path,
                InputControlPath.HumanReadableStringOptions.OmitDevice);

            if (string.IsNullOrEmpty(display)) return null;

            return KEY_DISPLAY_OVERRIDES.TryGetValue(display, out string replacement) ? replacement : display;
        }

        private static string FormatXRControl(string path)
        {
            string hand = null;
            if (path.IndexOf("{LeftHand}", StringComparison.OrdinalIgnoreCase) >= 0) hand = "Left";
            else if (path.IndexOf("{RightHand}", StringComparison.OrdinalIgnoreCase) >= 0) hand = "Right";

            int slash = path.IndexOf('/');
            if (slash < 0 || slash >= path.Length - 1) return null;

            string raw = path.Substring(slash + 1)
                .Replace("{", string.Empty)
                .Replace("}", string.Empty)
                .Replace("/", string.Empty)
                .Replace(" ", string.Empty);
            if (raw.Length == 0) return null;

            string key = raw.ToLowerInvariant();
            if (XR_POSE_CONTROLS.Contains(key)) return null;

            string label = GetXRControlLabel(key, hand)
                ?? Regex.Replace(raw, "([a-z0-9])([A-Z])", "$1 $2").ToLowerInvariant();

            if (hand != null) return hand + " " + label;
            return char.ToUpperInvariant(label[0]) + label.Substring(1);
        }

        private static string GetXRControlLabel(string key, string hand)
        {
            switch (key)
            {
                case "trigger":
                case "triggerbutton":
                case "triggerpressed":
                    return "trigger";
                case "grip":
                case "gripbutton":
                case "grippressed":
                    return "grip";
                case "primarybutton":
                case "primarypressed":
                    return hand == "Left" ? "X button" : hand == "Right" ? "A button" : "A / X button";
                case "secondarybutton":
                case "secondarypressed":
                    return hand == "Left" ? "Y button" : hand == "Right" ? "B button" : "B / Y button";
                case "menu":
                case "menubutton":
                    return "menu button";
                case "primary2daxis":
                case "thumbstick":
                case "joystick":
                    return "thumbstick";
                case "primary2daxisclick":
                case "thumbstickclick":
                case "thumbstickclicked":
                case "joystickclicked":
                    return "thumbstick click";
                case "secondary2daxis":
                case "touchpad":
                case "trackpad":
                    return "touchpad";
                case "secondary2daxisclick":
                case "touchpadclicked":
                case "trackpadclicked":
                    return "touchpad click";
                default:
                    return null;
            }
        }
    }
}
