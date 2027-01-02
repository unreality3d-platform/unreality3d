using System.Collections.Generic;
using System.IO;
using U3D.Net;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace U3D.Editor
{
    /// <summary>
    /// The Make Avatar tool: turns a humanoid rig into an avatar prefab, and optionally
    /// makes it the avatar every player in the project wears.
    /// </summary>
    public static class U3DAvatarTools
    {
        private const string Title = "Make Avatar";
        private const string AvatarFolder = "Assets/Avatars";
        private const string ProjectDataFolder = "Assets/U3D_ProjectData/Resources";

        public static void ApplyMakeAvatar()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null)
            {
                Debug.LogWarning("Please select an object first");
                return;
            }

            string sourcePath = FindSourceAssetPath(selected);
            GameObject source = string.IsNullOrEmpty(sourcePath)
                ? null
                : AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);

            if (source == null)
            {
                Tell($"'{selected.name}' was built in the scene, so there is no model or prefab to make an avatar from.\n\n" +
                     "Select the model or prefab in your Project window, then click Make Avatar.");
                return;
            }

            bool isAvatar = source.GetComponent<U3DAvatar>() != null;

            if (!isAvatar && !EnsureHumanoid(sourcePath)) return;

            source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);

            if (!HasHumanoidRoot(source))
            {
                Tell($"'{source.name}' has no Humanoid rig on its top object.\n\n" +
                     "Select the character's model file in your Project window, then click Make Avatar.");
                return;
            }

            GameObject avatarPrefab = isAvatar ? source : CreateAvatarPrefab(source);

            if (avatarPrefab == null)
            {
                Tell($"The avatar prefab for '{source.name}' could not be saved. Check the Console for the reason.");
                return;
            }

            AskToUseForAll(avatarPrefab, isAvatar);

            Selection.activeGameObject = avatarPrefab;
            EditorGUIUtility.PingObject(avatarPrefab);
        }

        private static string FindSourceAssetPath(GameObject selected)
        {
            string path = null;

            if (AssetDatabase.Contains(selected))
            {
                path = AssetDatabase.GetAssetPath(selected);
            }
            else if (PrefabUtility.IsPartOfPrefabInstance(selected))
            {
                path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(selected);
            }
            else
            {
                var stage = PrefabStageUtility.GetCurrentPrefabStage();
                if (stage != null && stage.IsPartOfPrefabContents(selected))
                {
                    path = stage.assetPath;
                }
            }

            return path;
        }

        private static bool HasHumanoidRoot(GameObject source)
        {
            if (source == null) return false;

            Animator animator = source.GetComponent<Animator>();
            return animator != null
                   && animator.avatar != null
                   && animator.avatar.isValid
                   && animator.avatar.isHuman;
        }

        /// <summary>
        /// Makes sure the rig behind the selection is imported as Humanoid, offering to
        /// change the import setting when it is not. Puts the setting back if Unity cannot
        /// map the bones.
        /// </summary>
        private static bool EnsureHumanoid(string sourcePath)
        {
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (HasHumanoidRoot(source)) return true;

            string modelPath = FindModelPath(sourcePath, source);
            var importer = modelPath == null ? null : AssetImporter.GetAtPath(modelPath) as ModelImporter;

            if (importer == null)
            {
                Tell($"'{source.name}' has no rigged model, so it can't be an avatar.\n\n" +
                     "Select a humanoid character's model or prefab, then click Make Avatar.");
                return false;
            }

            // A prefab that wraps the model further down: changing the import setting would
            // not give its top object a rig, so nothing is changed.
            if (modelPath != sourcePath && source.GetComponent<Animator>() == null)
            {
                return true;
            }

            if (importer.animationType == ModelImporterAnimationType.Human)
            {
                Avatar existing = LoadModelAvatar(modelPath);
                if (modelPath != sourcePath || (existing != null && existing.isValid && existing.isHuman))
                {
                    return true;
                }

                TellUnmappable(modelPath);
                return false;
            }

            string modelName = Path.GetFileName(modelPath);

            bool change = EditorUtility.DisplayDialog(
                Title,
                $"'{modelName}' is not set up as Humanoid, which avatars need.\n\n" +
                "Change its Animation Type to Humanoid and reimport it?",
                "Change to Humanoid", "Cancel");

            if (!change) return false;

            ModelImporterAnimationType previousType = importer.animationType;
            ModelImporterAvatarSetup previousSetup = importer.avatarSetup;

            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();

            Avatar avatar = LoadModelAvatar(modelPath);
            if (avatar != null && avatar.isValid && avatar.isHuman) return true;

            importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            importer.animationType = previousType;
            importer.avatarSetup = previousSetup;
            importer.SaveAndReimport();

            TellUnmappable(modelPath);
            return false;
        }

        private static string FindModelPath(string sourcePath, GameObject source)
        {
            if (AssetImporter.GetAtPath(sourcePath) is ModelImporter) return sourcePath;

            foreach (var skinned in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skinned.sharedMesh == null) continue;

                string meshPath = AssetDatabase.GetAssetPath(skinned.sharedMesh);
                if (AssetImporter.GetAtPath(meshPath) is ModelImporter) return meshPath;
            }

            return null;
        }

        private static Avatar LoadModelAvatar(string modelPath)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
            {
                if (asset is Avatar avatar) return avatar;
            }

            return null;
        }

        private static void TellUnmappable(string modelPath)
        {
            Tell($"Unity couldn't match the bones in '{Path.GetFileName(modelPath)}' to a human body, so no avatar was made.\n\n" +
                 "The character needs a spine, a head, two arms and two legs. To see which bones are missing, " +
                 "select the model, open the Rig tab, set Animation Type to Humanoid and click Configure.");
        }

        /// <summary>
        /// Saves a variant of the source, so a re-export of the model still reaches the
        /// avatar. Built in a preview scene so no open scene is touched.
        /// </summary>
        private static GameObject CreateAvatarPrefab(GameObject source)
        {
            if (!AssetDatabase.IsValidFolder(AvatarFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Avatars");
            }

            string path = AssetDatabase.GenerateUniqueAssetPath($"{AvatarFolder}/{source.name}.prefab");
            Scene preview = EditorSceneManager.NewPreviewScene();

            try
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(source, preview);
                instance.AddComponent<U3DAvatar>();
                return PrefabUtility.SaveAsPrefabAsset(instance, path);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static void AskToUseForAll(GameObject avatarPrefab, bool alreadyExisted)
        {
            string message = alreadyExisted
                ? $"'{avatarPrefab.name}' is an avatar."
                : $"Saved the avatar to {AssetDatabase.GetAssetPath(avatarPrefab)}.";

            List<string> extras = FindExtraComponents(avatarPrefab);
            if (extras.Count > 0)
            {
                message += "\n\nIt also carries " + string.Join(", ", extras) + ". These can interfere with the player. " +
                           "Nothing was removed.";
            }

            message += "\n\nUse this for all players?";

            if (EditorUtility.DisplayDialog(Title, message, "Yes", "No"))
            {
                SetProjectAvatar(avatarPrefab);
            }
        }

        private static List<string> FindExtraComponents(GameObject prefab)
        {
            var extras = new List<string>();

            if (prefab.GetComponentInChildren<NetEntity>(true) != null) extras.Add("a Net Entity");
            if (prefab.GetComponentInChildren<Rigidbody>(true) != null) extras.Add("a Rigidbody");
            if (prefab.GetComponentInChildren<Collider>(true) != null) extras.Add("colliders");
            if (prefab.GetComponentInChildren<Camera>(true) != null) extras.Add("a camera");

            return extras;
        }

        private static void SetProjectAvatar(GameObject avatarPrefab)
        {
            string path = $"{ProjectDataFolder}/{U3DProjectAvatar.ResourceName}.asset";
            var project = AssetDatabase.LoadAssetAtPath<U3DProjectAvatar>(path);

            if (project == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/U3D_ProjectData"))
                {
                    AssetDatabase.CreateFolder("Assets", "U3D_ProjectData");
                }

                if (!AssetDatabase.IsValidFolder(ProjectDataFolder))
                {
                    AssetDatabase.CreateFolder("Assets/U3D_ProjectData", "Resources");
                }

                project = ScriptableObject.CreateInstance<U3DProjectAvatar>();
                AssetDatabase.CreateAsset(project, path);
            }

            var serialized = new SerializedObject(project);
            serialized.FindProperty("avatarPrefab").objectReferenceValue = avatarPrefab;
            serialized.ApplyModifiedProperties();

            EditorUtility.SetDirty(project);
            AssetDatabase.SaveAssets();
        }

        private static void Tell(string message)
        {
            EditorUtility.DisplayDialog(Title, message, "OK");
        }
    }
}
