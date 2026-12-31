using UnityEngine;

namespace U3D
{
    /// <summary>
    /// Shows a U3DQuest or U3DQuestObjective field as a dropdown of the ones in the scene,
    /// above the normal object field
    /// </summary>
    public sealed class U3DQuestPickerAttribute : PropertyAttribute
    {
        public string EmptyLabel { get; }
        public string EmptyWarning { get; }

        public U3DQuestPickerAttribute(string emptyLabel, string emptyWarning = null)
        {
            EmptyLabel = emptyLabel;
            EmptyWarning = emptyWarning;
        }
    }
}
