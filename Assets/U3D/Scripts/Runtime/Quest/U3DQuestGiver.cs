using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;
using System.Collections.Generic;
using UnityEngine.Events;

namespace U3D
{
    /// <summary>
    /// Interaction choice modes for Quest Giver - ADDED for mutually exclusive system
    /// </summary>
    public enum U3DInteractionMode
    {
        Single,     // Default: Accept
        Binary,     // Accept, Decline
        Multiple    // Option A, Option B, Option C
    }

    /// <summary>
    /// NPC or object that gives quests to players.
    /// UnityEvent field names updated to avoid interface method conflicts
    /// </summary>
    [AddComponentMenu("U3D/Quest System/U3D Quest Giver")]
    public partial class U3DQuestGiver : MonoBehaviour, IU3DInteractable
    {
        [Header("Quest Giver Configuration")]
        [Tooltip("Name of this quest giver (shown in dialog)")]
        public string giverName = "Quest Giver";

        [Tooltip("The quest this NPC will give to players")]
        [U3DQuestPicker("Choose a quest", "Choose a quest, or this Quest Giver won't offer anything.")]
        [SerializeField] private U3DQuest questToGive;

        [Tooltip("Can this quest giver give the same quest multiple times?")]
        [SerializeField] private bool allowRepeatQuests = false;

        [Header("Interaction Settings")]
        [Tooltip("How close the player needs to be to interact (0 = no distance limit)")]
        [SerializeField] private float interactionRange = 3f;

        [Tooltip("Should interaction happen automatically when player gets close?")]
        [SerializeField] private bool autoInteract = false;

        [Header("Interaction Choices")]
        // Mutually exclusive interaction mode system
        [Tooltip("Choose the interaction style for this quest giver")]
        [SerializeField] private U3DInteractionMode interactionMode = U3DInteractionMode.Single;

        [Tooltip("Single choice configuration (Accept button)")]
        [SerializeField] private U3DInteractionChoice singleChoice = new U3DInteractionChoice(KeyCode.None, "Accept", "accept");

        [Tooltip("Binary choice configuration (Accept/Decline buttons)")]
        [SerializeField] private U3DInteractionChoice acceptChoice = new U3DInteractionChoice(KeyCode.None, "Accept", "accept");
        [SerializeField] private U3DInteractionChoice declineChoice = new U3DInteractionChoice(KeyCode.None, "Decline", "decline");

        [Tooltip("Multiple choice configuration (Quiz-style options)")]
        [SerializeField]
        private List<U3DInteractionChoice> multipleChoices = new List<U3DInteractionChoice>
        {
            new U3DInteractionChoice(KeyCode.None, "Option A", "option_1"),
            new U3DInteractionChoice(KeyCode.None, "Option B", "option_2"),
            new U3DInteractionChoice(KeyCode.None, "Option C", "option_3")
        };

        [Header("UI Dialog")]
        [Tooltip("Canvas for the quest dialog. If empty, a default dialog is created when the player arrives.")]
        [SerializeField] private Canvas dialogCanvas;

        [Tooltip("TextMeshPro component for quest giver's name. Auto-created if not assigned.")]
        [SerializeField] private TextMeshProUGUI giverNameText;

        [Tooltip("TextMeshPro component for quest description. Auto-created if not assigned.")]
        [SerializeField] private TextMeshProUGUI questDescriptionText;

        [Tooltip("Parent object for interaction choice display. Auto-created if not assigned.")]
        [SerializeField] private Transform choicesParent;

        [Tooltip("Label of the button copied for each choice. Restyle the button to restyle them all. Text without a button also works, but players can't point at it. If empty, choices use the default button.")]
        [SerializeField] private TextMeshProUGUI choiceTemplate;

        [Tooltip("Transform that defines where the dialog will appear. Dialog will be created here if assigned, otherwise 2 units above the Quest Giver.")]
        [SerializeField] private Transform dialogPositionTransform;

        [Header("Visual Indicators")]
        [Tooltip("GameObject shown when quest is available (like an exclamation mark)")]
        [SerializeField] private GameObject questAvailableIndicator;

        [Tooltip("GameObject shown when quest has been completed")]
        [SerializeField] private GameObject questCompletedIndicator;

        [Header("Dialog Text")]
        [Tooltip("What the quest giver says when offering the quest")]
        [TextArea(2, 4)]
        [SerializeField] private string questOfferText = "I have a task for you. Are you interested?";

        [Tooltip("What the quest giver says if quest is already active")]
        [TextArea(2, 4)]
        [SerializeField] private string questActiveText = "You're already working on my quest. Good luck!";

        [Tooltip("What the quest giver says if quest is completed")]
        [TextArea(2, 4)]
        [SerializeField] private string questCompletedText = "Thank you for completing my quest!";

        [Header("Creator Events")]
        [Tooltip("Called when a choice is selected")]
        public U3DInteractionChoiceEvent OnChoiceSelected;

        [Tooltip("Called when player enters interaction range")]
        public UnityEvent OnPlayerEnterRangeEvent;

        [Tooltip("Called when player exits interaction range")]
        public UnityEvent OnPlayerExitRangeEvent;

        private Transform playerTransform;
        private float nextPlayerSearchTime;
        private const float PlayerSearchInterval = 0.25f;
        private bool playerInRange = false;
        private bool questGiven = false;
        private readonly List<GameObject> choiceDisplays = new List<GameObject>();

        private bool IsDialogOpen => dialogCanvas != null && dialogCanvas.gameObject.activeInHierarchy;
        private bool CanChoose => IsDialogOpen && (playerInRange || interactionRange <= 0);

        private void Awake()
        {
            // Updated to use new mutually exclusive system
            ValidateInteractionChoices();

            if (choiceTemplate != null)
                GetChoiceTemplateRoot().SetActive(false);

            CloseDialog();
        }

        // Validation for new choice system
        private void ValidateInteractionChoices()
        {
            switch (interactionMode)
            {
                case U3DInteractionMode.Single:
                    singleChoice.choiceKey = U3DKeyManager.GetSafeAlternative(singleChoice.choiceKey);
                    break;
                case U3DInteractionMode.Binary:
                    acceptChoice.choiceKey = U3DKeyManager.GetSafeAlternative(acceptChoice.choiceKey);
                    declineChoice.choiceKey = U3DKeyManager.GetSafeAlternative(declineChoice.choiceKey);
                    break;
                case U3DInteractionMode.Multiple:
                    for (int i = 0; i < multipleChoices.Count; i++)
                    {
                        multipleChoices[i].choiceKey = U3DKeyManager.GetSafeAlternative(multipleChoices[i].choiceKey);
                    }
                    break;
            }
        }

        private void Start()
        {
            FindPlayer();
            UpdateVisualState();
        }

        // The player spawns after the scene loads, so Update calls this until one is found
        private void FindPlayer()
        {
            if (Time.unscaledTime < nextPlayerSearchTime) return;

            nextPlayerSearchTime = Time.unscaledTime + PlayerSearchInterval;

            U3DPlayerController player = U3DPlayerController.FindLocalPlayer();
            if (player != null)
                playerTransform = player.transform;
        }

        private void Update()
        {
            if (playerTransform == null)
                FindPlayer();

            if (playerTransform != null && interactionRange > 0)
            {
                float distance = Vector3.Distance(transform.position, playerTransform.position);
                bool nowInRange = distance <= interactionRange;

                if (nowInRange != playerInRange)
                {
                    playerInRange = nowInRange;

                    // Refresh the text and choices on every visit, not only the first
                    if (playerInRange && CanGiveQuest())
                        StartInteraction();
                    else
                        CloseDialog();

                    if (playerInRange)
                    {
                        OnPlayerEnterRangeEvent?.Invoke();
                        if (autoInteract)
                            StartInteraction();
                    }
                    else
                    {
                        OnPlayerExitRangeEvent?.Invoke();
                        CloseDialog();
                    }

                    UpdateVisualState();
                }
            }

            if (CanChoose)
            {
                HandleInput();
            }
        }

        private void UpdateVisualState()
        {
            if (questAvailableIndicator != null)
                questAvailableIndicator.SetActive(CanOfferQuest() && (!questGiven || questToGive.IsCompleted));

            if (questCompletedIndicator != null)
                questCompletedIndicator.SetActive(questToGive != null && questToGive.IsCompleted && !CanOfferQuest());
        }

        /// <summary>
        /// True when the player can accept the quest now, including a finished quest that may be repeated
        /// </summary>
        private bool CanOfferQuest()
        {
            if (questToGive == null || questToGive.IsActive) return false;

            return !questToGive.IsCompleted || allowRepeatQuests;
        }

        private void HandleInput()
        {
            // Updated to use new choice system
            List<U3DInteractionChoice> availableChoices = GetAvailableChoices();

            foreach (U3DInteractionChoice choice in availableChoices)
            {
                if (choice.WasKeyPressed())
                {
                    HandleChoiceSelected(choice);
                    break;
                }
            }
        }

        // The Interact press, from every device. A button the player is aiming at gets the press first.
        public void OnInteract()
        {
            if (CanInteract())
                HandleChoiceSelected(GetAvailableChoices()[0]);
        }

        // With several choices the player aims at a button instead
        public bool CanInteract()
        {
            return isActiveAndEnabled && CanChoose && GetAvailableChoices().Count == 1;
        }

        public void OnPlayerEnterRange() { }
        public void OnPlayerExitRange() { }

        public string GetInteractionPrompt()
        {
            List<U3DInteractionChoice> choices = GetAvailableChoices();
            return choices.Count == 1 ? choices[0].choiceLabel : "Interact";
        }

        private void HandleChoiceSelected(U3DInteractionChoice choice)
        {
            OnChoiceSelected?.Invoke(choice);

            switch (choice.choiceID.ToLower())
            {
                case "accept":
                    AcceptQuest();
                    break;
                case "decline":
                case "close":
                    CloseDialog();
                    break;
                default:
                    CloseDialog();
                    break;
            }
        }

        public void StartInteraction()
        {
            if (questToGive == null) return;

            string dialogText = GetAppropriateDialogText();
            ShowDialog(dialogText);
        }

        private string GetAppropriateDialogText()
        {
            if (CanOfferQuest())
                return questOfferText;
            else if (questToGive.IsCompleted)
                return questCompletedText;
            else
                return questActiveText;
        }

        private void ShowDialog(string dialogText)
        {
            if (dialogCanvas == null)
                CreateDialog();

            if (dialogCanvas != null)
            {
                dialogCanvas.gameObject.SetActive(true);

                if (giverNameText != null)
                    giverNameText.text = giverName;

                if (questDescriptionText != null)
                    questDescriptionText.text = dialogText;

                UpdateChoicesDisplay();
                U3DGazePointer.RefreshWorldCanvases();
            }
        }

        private void UpdateChoicesDisplay()
        {
            if (choicesParent == null) return;

            foreach (GameObject choiceDisplay in choiceDisplays)
            {
                if (choiceDisplay == null) continue;

                choiceDisplay.SetActive(false);
                Destroy(choiceDisplay);
            }
            choiceDisplays.Clear();

            // Updated to use new choice system
            List<U3DInteractionChoice> availableChoices = GetAvailableChoices();

            foreach (U3DInteractionChoice choice in availableChoices)
            {
                CreateChoiceDisplay(choice);
            }
        }

        // Updated to use mutually exclusive system
        private List<U3DInteractionChoice> GetAvailableChoices()
        {
            List<U3DInteractionChoice> available = new List<U3DInteractionChoice>();

            if (!CanOfferQuest())
            {
                available.Add(new U3DInteractionChoice(KeyCode.None, "Close", "close"));
            }
            else
            {
                switch (interactionMode)
                {
                    case U3DInteractionMode.Single:
                        available.Add(singleChoice);
                        break;
                    case U3DInteractionMode.Binary:
                        available.Add(acceptChoice);
                        available.Add(declineChoice);
                        break;
                    case U3DInteractionMode.Multiple:
                        available.AddRange(multipleChoices);
                        break;
                }
            }

            return available;
        }

        private void CreateChoiceDisplay(U3DInteractionChoice choice)
        {
            if (choicesParent == null)
            {
                Debug.LogError("choicesParent is null! Cannot create choice display.");
                return;
            }

            GameObject choiceObj = choiceTemplate != null
                ? Instantiate(GetChoiceTemplateRoot(), choicesParent)
                : U3DQuestUIBuilder.CreateButton("Choice", choicesParent, "").gameObject;

            choiceObj.name = $"Choice_{choice.choiceLabel}";
            choiceObj.SetActive(true);

            // Text without a button can't be aimed at, so it shows its shortcut key
            Button button = choiceObj.GetComponent<Button>();
            if (button != null)
                button.onClick.AddListener(() => HandleChoiceSelected(choice));

            TextMeshProUGUI choiceText = choiceObj.GetComponentInChildren<TextMeshProUGUI>(true);
            if (choiceText != null)
                choiceText.text = button != null ? choice.choiceLabel : choice.GetDisplayText();

            choiceDisplays.Add(choiceObj);
        }

        private GameObject GetChoiceTemplateRoot()
        {
            Button button = choiceTemplate.GetComponentInParent<Button>(true);
            return button != null ? button.gameObject : choiceTemplate.gameObject;
        }

        // Quest acceptance to properly connect with QuestManager
        private void AcceptQuest()
        {
            if (CanOfferQuest())
            {
                // Allow Repeat Quests on the giver is enough, without Is Repeatable on the quest
                if (questToGive.IsCompleted)
                    questToGive.ResetQuest();

                // CRITICAL: Use QuestManager.StartQuest() to ensure UI creation
                U3DQuestManager questManager = U3DQuestManager.Instance;
                if (questManager != null)
                {
                    // This will call questManager.StartQuest() which triggers CreateQuestUI()
                    questManager.StartQuest(questToGive);
                    questGiven = true;
                }
                else
                {
                    // Fallback: Direct quest start if no QuestManager (logs warning)
                    questToGive.StartQuest();
                    questGiven = true;
                    Debug.LogWarning("No QuestManager found! Quest started without UI registration.");
                }

                UpdateVisualState();
                CloseDialog();
            }
        }

        public void CloseDialog()
        {
            if (dialogCanvas != null)
                dialogCanvas.gameObject.SetActive(false);
        }

        public bool CanGiveQuest()
        {
            if (questToGive == null) return false;

            if (questToGive.IsCompleted && !allowRepeatQuests) return false;

            if (questToGive.IsActive) return true; // Can talk to show quest progress

            return true; // Can give quest
        }

        /// <summary>
        /// Create a dialog in the default U3D style and assign it to this quest giver.
        /// In the Editor it becomes a child of the quest giver, ready to customize.
        /// </summary>
        public Canvas CreateDialog()
        {
            dialogCanvas = U3DQuestUIBuilder.CreateCanvas("QuestGiver_Dialog", new Vector2(0.5f, 0.5f));
            dialogCanvas.sortingOrder = 100;
            dialogCanvas.gameObject.AddComponent<GraphicRaycaster>();

            Transform canvasTransform = dialogCanvas.transform;
            Transform dialogPosition = transform.Find("Dialog Position");
            if (dialogPosition != null)
            {
                canvasTransform.SetPositionAndRotation(dialogPosition.position, dialogPosition.rotation);
                canvasTransform.localScale = dialogPosition.localScale;
            }
            else
            {
                canvasTransform.SetPositionAndRotation(transform.position + transform.rotation * Vector3.up * 2f, transform.rotation);
            }

            Transform panel = U3DQuestUIBuilder.CreatePanel(canvasTransform).transform;

            giverNameText = U3DQuestUIBuilder.CreateText("GiverName", panel, giverName);
            U3DUIStyle.ApplyTitleStyle(giverNameText);

            questDescriptionText = U3DQuestUIBuilder.CreateText("QuestDescription", panel, questOfferText);

            GameObject choicesObj = new GameObject("Choices", typeof(RectTransform));
            choicesObj.layer = LayerMask.NameToLayer("UI");
            choicesObj.transform.SetParent(panel, false);
            U3DQuestUIBuilder.AddVerticalLayout(choicesObj, 4f, new RectOffset());
            choicesParent = choicesObj.transform;

            Button choiceButton = U3DQuestUIBuilder.CreateButton("Choice", choicesParent, singleChoice.choiceLabel);
            choiceTemplate = choiceButton.GetComponentInChildren<TextMeshProUGUI>();

            if (Application.isPlaying)
            {
                dialogCanvas.worldCamera = Camera.main;
                choiceButton.gameObject.SetActive(false);
            }
            else
            {
                canvasTransform.SetParent(transform, true);
            }

            return dialogCanvas;
        }

        [ContextMenu("Reset Quest Giver")]
        public void ResetQuestGiver()
        {
            questGiven = false;
            UpdateVisualState();
            CloseDialog();
        }

        private void OnDrawGizmosSelected()
        {
            if (interactionRange > 0)
            {
                Gizmos.color = Color.blue;
                Gizmos.DrawWireSphere(transform.position, interactionRange);
            }
        }
    }
}