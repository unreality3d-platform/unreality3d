using UnityEditor;
using UnityEngine;

namespace U3D.Editor
{
    /// <summary>
    /// Custom Editor for U3DQuestManager. The manager fills its quest lists itself, so they are
    /// shown read-only in Play mode. Available Quests can be edited when Auto Discover is off.
    /// </summary>
    [CustomEditor(typeof(U3DQuestManager))]
    [CanEditMultipleObjects]
    public class U3DQuestManagerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            SerializedProperty autoDiscover = serializedObject.FindProperty("autoDiscoverQuests");
            bool discoversQuests = autoDiscover.boolValue && !autoDiscover.hasMultipleDifferentValues;

            SerializedProperty property = serializedObject.GetIterator();
            for (bool enterChildren = true; property.NextVisible(enterChildren); enterChildren = false)
            {
                bool isAvailableQuests = property.name == "availableQuests";
                bool isQuestList = isAvailableQuests || property.name == "activeQuests";

                if (isQuestList && !Application.isPlaying && (discoversQuests || !isAvailableQuests))
                    continue;

                using (new EditorGUI.DisabledScope(property.name == "m_Script" || (isQuestList && Application.isPlaying)))
                    EditorGUILayout.PropertyField(property, true);
            }

            serializedObject.ApplyModifiedProperties();
        }
    }
}
