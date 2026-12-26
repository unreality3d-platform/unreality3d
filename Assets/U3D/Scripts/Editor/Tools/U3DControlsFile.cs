using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using U3D.Input;
using U3D.Networking;
using U3D.UI;

namespace U3D.Editor
{
    /// <summary>
    /// Writes u3d-controls.json into the root of a WebGL build, so the published page can show the
    /// Instructions card on its loading screen. The file is written on every publish, including when
    /// there is nothing to show, so an older copy in the creator's repository is always replaced.
    ///
    /// The card is read from the first scene of the build, whichever scene is open, because that is
    /// the scene the page loads. Nothing here may stop a publish: a failure is a warning, and the
    /// loading screen then shows no controls.
    /// </summary>
    public static class U3DControlsFile
    {
        public const string FileName = "u3d-controls.json";

        private const int Version = 1;
        private const int MaxCellLength = 40;

        private class Contents
        {
            public int v = Version;
            public bool show;
            public string title = "";
            public string message = "";
            public List<string[]> desktop = new List<string[]>();
            public List<string[]> touch = new List<string[]>();
            public List<string[]> vr = new List<string[]>();
        }

        /// <summary>Writes the file for a build of these scenes. Returns whether it was written.</summary>
        public static bool Write(string buildPath, string[] scenePaths)
        {
            var contents = new Contents();

            try
            {
                if (scenePaths != null && scenePaths.Length > 0) contents = Read(scenePaths[0]);
            }
            catch (Exception e)
            {
                Debug.LogWarning("The controls for the loading screen could not be read, so it will not show them. The publish is not affected. " + e.Message);
            }

            try
            {
                string json = JsonConvert.SerializeObject(contents, Formatting.Indented);
                File.WriteAllText(Path.Combine(buildPath, FileName), json, new UTF8Encoding(false));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning(FileName + " could not be written, so the loading screen may show no controls or older ones. The publish is not affected. " + e.Message);
                return false;
            }
        }

        private static Contents Read(string scenePath)
        {
            var contents = new Contents();

            // A preview scene is read from disk, as the build is, and leaves the open scenes alone.
            Scene scene = EditorSceneManager.OpenPreviewScene(scenePath);
            try
            {
                U3DInstructionsCard card = Find<U3DInstructionsCard>(scene, false);
                if (card == null || !card.enabled || !card.ShowOnLoading) return contents;

                InputActionAsset actions = FindActions(scene, card);
                U3DPlayerController player = FindPlayer(scene);
                bool hasSettingsUI = Find<U3DSettingsUI>(scene, false) != null;

                contents.title = Limit(card.Title, U3DInstructionsCard.MaxTitleLength);
                contents.message = Limit(card.Message, U3DInstructionsCard.MaxMessageLength);
                contents.desktop = Lines(card, U3DInstructionsCard.Device.Desktop, actions, player, hasSettingsUI);
                contents.touch = Lines(card, U3DInstructionsCard.Device.Touch, actions, player, hasSettingsUI);
                contents.vr = Lines(card, U3DInstructionsCard.Device.VR, actions, player, hasSettingsUI);
                contents.show = true;
                return contents;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static List<string[]> Lines(
            U3DInstructionsCard card,
            U3DInstructionsCard.Device device,
            InputActionAsset actions,
            U3DPlayerController player,
            bool hasSettingsUI)
        {
            var cells = new List<string[]>();
            foreach (U3DInstructionsCard.Line line in card.BuildLines(device, actions, player, hasSettingsUI))
            {
                if (cells.Count == U3DInstructionsCard.RecommendedMaxLines) break;
                cells.Add(new[] { Limit(line.Input, MaxCellLength), Limit(line.Action, MaxCellLength) });
            }
            return cells;
        }

        /// <summary>The bindings the published scene will use, falling back to the card's own.</summary>
        private static InputActionAsset FindActions(Scene scene, U3DInstructionsCard card)
        {
            U3DPlayerInput input = Find<U3DPlayerInput>(scene, true);
            if (input != null && input.ActionAsset != null) return input.ActionAsset;

            return new SerializedObject(card).FindProperty("inputActions").objectReferenceValue as InputActionAsset;
        }

        /// <summary>The player the published scene will spawn, whose settings decide which lines show.</summary>
        private static U3DPlayerController FindPlayer(Scene scene)
        {
            U3DNetworkBootstrap bootstrap = Find<U3DNetworkBootstrap>(scene, true);
            if (bootstrap != null)
            {
                SerializedProperty reference = new SerializedObject(bootstrap).FindProperty("localPlayerPrefab.prefab");
                var prefab = reference != null ? reference.objectReferenceValue as GameObject : null;
                if (prefab != null && prefab.TryGetComponent(out U3DPlayerController player)) return player;
            }

            return U3DInstructionsTools.FindPlayerForFlags();
        }

        private static T Find<T>(Scene scene, bool includeInactive) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(includeInactive);
                if (found != null) return found;
            }
            return null;
        }

        private static string Limit(string text, int length)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Trim();
            if (text.Length <= length) return text;
            if (char.IsHighSurrogate(text[length - 1])) length--;
            return text.Substring(0, length);
        }
    }
}
