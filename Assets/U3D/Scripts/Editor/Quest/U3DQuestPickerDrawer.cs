using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace U3D.Editor
{
    /// <summary>
    /// Draws a quest or objective reference as a dropdown, with the object field below it for
    /// creators who prefer to drag, and a warning when a needed reference is empty
    /// </summary>
    [CustomPropertyDrawer(typeof(U3DQuestPickerAttribute))]
    public class U3DQuestPickerDrawer : PropertyDrawer
    {
        private Object labelledObject;
        private string labelText;

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            U3DQuestPickerAttribute picker = (U3DQuestPickerAttribute)attribute;
            Rect row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);

            // A prefab asset can't refer to objects in a scene, so it only gets the object field
            if (EditorUtility.IsPersistent(property.serializedObject.targetObject))
            {
                EditorGUI.PropertyField(row, property, label);
                return;
            }

            float rowStep = EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

            EditorGUI.BeginProperty(row, label, property);
            Rect dropdownRect = EditorGUI.PrefixLabel(row, label);
            GUIContent current = new GUIContent(property.hasMultipleDifferentValues ? "\u2014" : GetCurrentLabel(property, picker));
            if (EditorGUI.DropdownButton(dropdownRect, current, FocusType.Keyboard))
                ShowMenu(dropdownRect, property, picker);
            EditorGUI.EndProperty();

            row.y += rowStep;
            EditorGUI.PropertyField(row, property, new GUIContent(" "));

            if (ShowsWarning(property, picker))
            {
                row.y += rowStep;
                row.height = GetWarningHeight(picker);
                EditorGUI.HelpBox(row, picker.EmptyWarning, MessageType.Warning);
            }
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float line = EditorGUIUtility.singleLineHeight;
            if (EditorUtility.IsPersistent(property.serializedObject.targetObject)) return line;

            U3DQuestPickerAttribute picker = (U3DQuestPickerAttribute)attribute;
            float spacing = EditorGUIUtility.standardVerticalSpacing;
            float height = line * 2f + spacing;

            return ShowsWarning(property, picker) ? height + spacing + GetWarningHeight(picker) : height;
        }

        private static bool ShowsWarning(SerializedProperty property, U3DQuestPickerAttribute picker)
        {
            return !string.IsNullOrEmpty(picker.EmptyWarning)
                && !property.hasMultipleDifferentValues
                && property.objectReferenceValue == null;
        }

        private static float GetWarningHeight(U3DQuestPickerAttribute picker)
        {
            // Leaves room for the warning icon
            float width = EditorGUIUtility.currentViewWidth - 80f;
            return Mathf.Max(38f, EditorStyles.helpBox.CalcHeight(new GUIContent(picker.EmptyWarning), width));
        }

        // Scans the scene only when the reference changes, because the Inspector redraws often
        private string GetCurrentLabel(SerializedProperty property, U3DQuestPickerAttribute picker)
        {
            Object current = property.objectReferenceValue;
            if (current == null) return picker.EmptyLabel;

            if (labelText == null || labelledObject != current)
            {
                labelledObject = current;
                labelText = GetLabels(FindChoices(property)).TryGetValue(current, out string found) ? found : current.name;
            }

            return labelText;
        }

        private void ShowMenu(Rect rect, SerializedProperty property, U3DQuestPickerAttribute picker)
        {
            GenericMenu menu = new GenericMenu();
            Object current = property.hasMultipleDifferentValues ? null : property.objectReferenceValue;
            bool isEmpty = !property.hasMultipleDifferentValues && current == null;
            labelText = null;

            menu.AddItem(new GUIContent(picker.EmptyLabel), isEmpty, () => Assign(property, null));
            menu.AddSeparator("");

            Dictionary<Object, string> labels = GetLabels(FindChoices(property));
            foreach (KeyValuePair<Object, string> choice in labels)
            {
                Object value = choice.Key;

                // GenericMenu turns a slash into a submenu
                menu.AddItem(new GUIContent(choice.Value.Replace("/", "\u2215")), value == current, () => Assign(property, value));
            }

            if (labels.Count == 0)
                menu.AddDisabledItem(new GUIContent("No quests in this scene yet"));

            menu.DropDown(rect);
        }

        private static void Assign(SerializedProperty property, Object value)
        {
            property.serializedObject.Update();
            property.objectReferenceValue = value;
            property.serializedObject.ApplyModifiedProperties();
        }

        /// <summary>
        /// The quests or objectives in the same scene as the inspected object, in Hierarchy order
        /// </summary>
        private List<Component> FindChoices(SerializedProperty property)
        {
            Component target = (Component)property.serializedObject.targetObject;

            return target.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren(fieldInfo.FieldType, true))
                .ToList();
        }

        /// <summary>
        /// Names each choice by its title. Choices with the same title also show their Hierarchy
        /// name, then a number.
        /// </summary>
        private static Dictionary<Object, string> GetLabels(List<Component> choices)
        {
            Dictionary<Object, string> labels = new Dictionary<Object, string>();

            foreach (IGrouping<string, Component> sameTitle in choices.GroupBy(choice => GetTitle(choice, false)))
            {
                bool isUnique = sameTitle.Count() == 1;

                foreach (IGrouping<string, Component> sameName in sameTitle.GroupBy(choice => GetTitle(choice, !isUnique)))
                {
                    int number = 1;
                    foreach (Component choice in sameName)
                    {
                        labels[choice] = number == 1 ? sameName.Key : $"{sameName.Key} {number}";
                        number++;
                    }
                }
            }

            return choices.ToDictionary(choice => (Object)choice, choice => labels[choice]);
        }

        private static string GetTitle(Component choice, bool withHierarchyName)
        {
            U3DQuest quest = choice.GetComponentInParent<U3DQuest>(true);
            string title = quest != null ? quest.questTitle : choice.name;

            if (withHierarchyName && quest != null)
                title += $" ({quest.name})";

            return choice is U3DQuestObjective objective
                ? $"{title}: {objective.objectiveDescription}"
                : title;
        }
    }
}
