using UnityEditor;
using UnityEngine;

namespace U3D.Editor
{
    [CustomEditor(typeof(U3DAvatarManager))]
    [CanEditMultipleObjects]
    public class U3DAvatarManagerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawProjectAvatarNotice();
            DrawDefaultInspector();
        }

        private static void DrawProjectAvatarNotice()
        {
            U3DProjectAvatar project = U3DProjectAvatar.Load();
            if (project == null || project.AvatarPrefab == null) return;

            EditorGUILayout.HelpBox(
                $"Every player wears '{project.AvatarPrefab.name}', this project's avatar. Avatar FBX, " +
                "Avatar Scale Multiplier and Avatar Offset below are ignored. Change the scale and offset on the avatar prefab.",
                MessageType.Info);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Show Avatar Prefab")) EditorGUIUtility.PingObject(project.AvatarPrefab);
            if (GUILayout.Button("Show Project Setting")) Selection.activeObject = project;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(6);
        }
    }
}
