using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace U3D
{
    /// <summary>
    /// What a quest board does when its quest is complete
    /// </summary>
    public enum U3DQuestBoardCompletion
    {
        StayVisible,
        Hide
    }

    /// <summary>
    /// Shows one quest and its objectives on a panel in the world.
    /// Every part of the panel is a normal UI object that can be moved, restyled or deleted.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("U3D/Quest System/U3D Quest Board")]
    public class U3DQuestBoard : MonoBehaviour
    {
        [Header("Quest")]
        [Tooltip("The quest this board shows. Leave empty to show whichever active quest started most recently.")]
        [U3DQuestPicker("Most recently started quest")]
        [SerializeField] private U3DQuest quest;

        [Header("When Complete")]
        [Tooltip("Stay Visible keeps the completed objectives on the board. Hide removes the panel until another quest starts.")]
        [SerializeField] private U3DQuestBoardCompletion whenComplete = U3DQuestBoardCompletion.StayVisible;

        [Tooltip("Shown under the completed objectives when the board stays visible. Leave empty for no message.")]
        [TextArea(1, 3)]
        [SerializeField] private string doneMessage = "Complete";

        [Header("Other Text")]
        [Tooltip("Shown before a quest starts. Leave empty to hide the panel until one does.")]
        [TextArea(1, 3)]
        [SerializeField] private string noQuestMessage = "No active quest";

        [Tooltip("Progress line for quests with more than one objective. {0} is how many are done and {1} is how many there are. Leave empty for no progress line.")]
        [SerializeField] private string progressFormat = "{0} of {1} done";

        [Header("Panel Parts")]
        [Tooltip("The object that is shown and hidden. It must be a child of this board, not the board itself.")]
        [SerializeField] private GameObject panel;

        [SerializeField] private TextMeshProUGUI titleText;
        [SerializeField] private TextMeshProUGUI descriptionText;

        [Tooltip("The board copies this row for each objective. Restyle it to restyle them all.")]
        [SerializeField] private U3DQuestBoardRow objectiveRow;

        [SerializeField] private TextMeshProUGUI progressText;
        [SerializeField] private TextMeshProUGUI messageText;

        private const float RefreshInterval = 0.25f;

        private readonly List<U3DQuest> sceneQuests = new List<U3DQuest>();
        private readonly List<U3DQuest> startOrder = new List<U3DQuest>();
        private readonly HashSet<U3DQuest> finishedQuests = new HashSet<U3DQuest>();
        private readonly List<U3DQuestBoardRow> rows = new List<U3DQuestBoardRow>();

        private bool showsOneQuest;
        private U3DQuest shownQuest;
        private float nextRefreshTime;

        private void Awake()
        {
            showsOneQuest = quest != null;

            if (objectiveRow != null)
                objectiveRow.gameObject.SetActive(false);

            sceneQuests.AddRange(FindObjectsByType<U3DQuest>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        }

        private void Start()
        {
            Refresh();
        }

        private void Update()
        {
            if (Time.unscaledTime < nextRefreshTime) return;

            Refresh();
        }

        private void Refresh()
        {
            nextRefreshTime = Time.unscaledTime + RefreshInterval;

            shownQuest = showsOneQuest ? quest : FindLatestQuest();

            if (shownQuest != null && shownQuest.IsActive)
                ShowQuest(false);
            else if (shownQuest != null && shownQuest.IsCompleted)
                ShowQuest(true);
            else
                ShowNoQuest();
        }

        /// <summary>
        /// The active quest that started last, or the completed quest already on the board
        /// </summary>
        private U3DQuest FindLatestQuest()
        {
            startOrder.RemoveAll(q => q == null || (!q.IsActive && !q.IsCompleted));

            // The manager lists quests in the order they started, including ones spawned after this board
            U3DQuestManager manager = U3DQuestManager.Instance;
            if (manager != null)
            {
                foreach (U3DQuest candidate in manager.GetActiveQuests())
                    TrackQuest(candidate);
            }

            foreach (U3DQuest candidate in sceneQuests)
                TrackQuest(candidate);

            U3DQuest latestActive = startOrder.FindLast(q => q.IsActive);
            if (latestActive != null)
                return latestActive;

            if (shownQuest != null && shownQuest.IsCompleted)
                return shownQuest;

            return startOrder.Count > 0 ? startOrder[startOrder.Count - 1] : null;
        }

        private void TrackQuest(U3DQuest candidate)
        {
            if (candidate == null) return;

            if (candidate.IsActive)
            {
                // A repeated quest counts as newly started
                if (finishedQuests.Remove(candidate))
                    startOrder.Remove(candidate);
            }
            else if (candidate.IsCompleted)
            {
                finishedQuests.Add(candidate);
            }
            else
            {
                finishedQuests.Remove(candidate);
                return;
            }

            if (!startOrder.Contains(candidate))
                startOrder.Add(candidate);
        }

        private void ShowQuest(bool complete)
        {
            if (complete && whenComplete == U3DQuestBoardCompletion.Hide)
            {
                SetPanelVisible(false);
                return;
            }

            SetPanelVisible(true);
            SetText(titleText, shownQuest.questTitle);
            SetText(descriptionText, shownQuest.questDescription);

            int total = 0;
            int done = 0;
            foreach (U3DQuestObjective objective in shownQuest.Objectives)
            {
                if (objective == null) continue;

                bool isDone = complete || objective.IsCompleted;
                string content = objective.TargetCount > 1
                    ? $"{objective.objectiveDescription} ({objective.ProgressText})"
                    : objective.objectiveDescription;

                ShowRow(total, content, isDone);
                total++;
                if (isDone) done++;
            }
            HideRowsFrom(total);

            bool showProgress = !complete && total > 1 && !string.IsNullOrEmpty(progressFormat);
            SetText(progressText, showProgress
                ? progressFormat.Replace("{0}", done.ToString()).Replace("{1}", total.ToString())
                : null);
            SetText(messageText, complete ? doneMessage : null);
        }

        private void ShowNoQuest()
        {
            SetPanelVisible(!string.IsNullOrEmpty(noQuestMessage));
            SetText(titleText, null);
            SetText(descriptionText, null);
            HideRowsFrom(0);
            SetText(progressText, null);
            SetText(messageText, noQuestMessage);
        }

        private void ShowRow(int index, string content, bool done)
        {
            if (objectiveRow == null) return;

            if (index == rows.Count)
            {
                U3DQuestBoardRow row = Instantiate(objectiveRow, objectiveRow.transform.parent);
                row.name = $"{objectiveRow.name} {index + 1}";
                row.transform.SetSiblingIndex(objectiveRow.transform.GetSiblingIndex() + 1 + index);
                rows.Add(row);
            }

            rows[index].gameObject.SetActive(true);
            rows[index].Show(content, done);
        }

        private void HideRowsFrom(int index)
        {
            for (int i = index; i < rows.Count; i++)
                rows[i].gameObject.SetActive(false);
        }

        private void SetPanelVisible(bool visible)
        {
            if (panel != null)
                panel.SetActive(visible);
        }

        /// <summary>
        /// Show the text, or hide its object when there is nothing to show
        /// </summary>
        private static void SetText(TextMeshProUGUI target, string content)
        {
            if (target == null) return;

            bool hasContent = !string.IsNullOrEmpty(content);
            if (hasContent && target.text != content)
                target.text = content;

            target.gameObject.SetActive(hasContent);
        }
    }
}
