using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using U3D.UI;

namespace U3D.Editor
{
    /// <summary>
    /// Shows the card's text for each device as it is edited, and warns about choices that would make
    /// the card too long, unreadable, or fight with another key.
    /// </summary>
    [CustomEditor(typeof(U3DInstructionsCard))]
    public class U3DInstructionsCardEditor : UnityEditor.Editor
    {
        private const string PlayerMapName = "Player";
        private static readonly string[] DeviceNames = { "Desktop", "Touch", "VR" };

        private int _previewDevice;
        private U3DPlayerController _player;
        private bool _hasSettingsUI;

        private void OnEnable()
        {
            _player = U3DInstructionsTools.FindPlayerForFlags();
            _hasSettingsUI = Object.FindAnyObjectByType<U3DSettingsUI>(FindObjectsInactive.Include) != null;
        }

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var card = (U3DInstructionsCard)target;
            var actions = serializedObject.FindProperty("inputActions").objectReferenceValue as InputActionAsset;

            DrawWarnings(card, actions);
            DrawPreview(card, actions);
        }

        private void DrawWarnings(U3DInstructionsCard card, InputActionAsset actions)
        {
            for (int i = 0; i < DeviceNames.Length; i++)
            {
                int count = Lines(card, actions, i).Count;
                if (count > U3DInstructionsCard.RecommendedMaxLines)
                    EditorGUILayout.HelpBox(
                        $"The {DeviceNames[i]} card has {count} lines. Visitors read a short card, and the loading screen shows only the first {U3DInstructionsCard.RecommendedMaxLines}. Turn off the actions they can find out for themselves.",
                        MessageType.Warning);
            }

            if (HasUnsupportedCharacters(card.Title) || HasUnsupportedCharacters(card.Message))
                EditorGUILayout.HelpBox(
                    "The title or message has characters the default font may not include, such as curly quotes, long dashes or emoji. They can show as empty boxes. Use plain letters and punctuation.",
                    MessageType.Warning);

            string conflict = FindKeyConflict(card, actions);
            if (conflict != null)
                EditorGUILayout.HelpBox(
                    $"The Reopen Key is also the key for {conflict}, so one press would do both. Choose another key.",
                    MessageType.Warning);
        }

        private void DrawPreview(U3DInstructionsCard card, InputActionAsset actions)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            _previewDevice = GUILayout.Toolbar(_previewDevice, DeviceNames);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (!string.IsNullOrWhiteSpace(card.Title))
                    EditorGUILayout.LabelField(card.Title, EditorStyles.boldLabel);

                List<U3DInstructionsCard.Line> lines = Lines(card, actions, _previewDevice);
                foreach (U3DInstructionsCard.Line line in lines)
                    EditorGUILayout.LabelField(line.Input, line.Action);

                if (lines.Count == 0)
                    EditorGUILayout.LabelField("No controls to show on this device.");

                if (!string.IsNullOrWhiteSpace(card.Message))
                    EditorGUILayout.LabelField(card.Message, EditorStyles.wordWrappedLabel);
            }

            EditorGUILayout.LabelField(
                "Keys come from the input settings, and actions turned off on the player are left out.",
                EditorStyles.wordWrappedMiniLabel);
        }

        private List<U3DInstructionsCard.Line> Lines(U3DInstructionsCard card, InputActionAsset actions, int device)
        {
            return card.BuildLines((U3DInstructionsCard.Device)device, actions, _player, _hasSettingsUI);
        }

        private static bool HasUnsupportedCharacters(string text)
        {
            return !string.IsNullOrEmpty(text) && text.Any(c => c > 126 || (c < 32 && c != '\n' && c != '\r'));
        }

        private static string FindKeyConflict(U3DInstructionsCard card, InputActionAsset actions)
        {
            InputActionMap map = actions != null ? actions.FindActionMap(PlayerMapName) : null;
            if (map == null || card.ReopenKey == null) return null;

            foreach (InputBinding key in card.ReopenKey.bindings)
            {
                if (string.IsNullOrEmpty(key.effectivePath)) continue;
                foreach (InputBinding used in map.bindings)
                    if (string.Equals(used.effectivePath, key.effectivePath, System.StringComparison.OrdinalIgnoreCase))
                        return used.action;
            }

            return null;
        }
    }
}
