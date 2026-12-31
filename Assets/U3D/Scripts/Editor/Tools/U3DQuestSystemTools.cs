using UnityEngine;
using UnityEditor;
using TMPro;
using U3D;

namespace U3D.Editor
{
    /// <summary>
    /// Editor tools for creating quest system components with Unity 6+ default setup
    /// Now includes automatic interaction choice setup
    /// </summary>
    public static class U3DQuestSystemTools
    {
        /// <summary>
        /// Create a complete quest system in the scene
        /// </summary>
        public static void CreateQuestSystem()
        {
            // Check if QuestManager already exists
            U3DQuestManager existingManager = FindQuestManager();
            if (existingManager != null)
            {
                EditorUtility.DisplayDialog("Quest System",
                    "Quest System already exists in the scene!\n\nFound QuestManager on: " + existingManager.gameObject.name +
                    "\n\nTo add more to it, use Add Another Quest or Add Another Quest Board.",
                    "OK");
                Selection.activeGameObject = existingManager.gameObject;
                return;
            }

            CreateQuestManager();
            CreateQuestBoard();

            // The quest is created last so it ends up selected for immediate configuration
            CreateBasicQuest();

            Debug.Log("✅ Quest System created successfully! Place the Quest Board where players will see it, and set up your first quest in the Inspector.");
        }

        private static U3DQuestManager FindQuestManager()
        {
            return Object.FindAnyObjectByType<U3DQuestManager>(FindObjectsInactive.Include);
        }

        private static void CreateQuestManager()
        {
            GameObject questManagerObj = new GameObject("QuestManager");
            questManagerObj.AddComponent<U3DQuestManager>();

            // Add AudioSource for quest sounds
            AudioSource audioSource = questManagerObj.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;

            questManagerObj.transform.position = Vector3.zero;
            Undo.RegisterCreatedObjectUndo(questManagerObj, "Add Quest System");
        }

        /// <summary>
        /// Quests need a QuestManager in the scene, so tools that add quest objects create a missing one
        /// </summary>
        private static void EnsureQuestManager()
        {
            if (FindQuestManager() == null)
                CreateQuestManager();
        }

        /// <summary>
        /// Create a world-space board that shows one quest, built from Unity's default controls
        /// </summary>
        public static void CreateQuestBoard()
        {
            EnsureQuestManager();

            Canvas canvas = U3DQuestUIBuilder.CreateCanvas("Quest Board", new Vector2(0.5f, 0f));
            GameObject boardObj = canvas.gameObject;

            U3DWorldspaceUI worldspaceUI = boardObj.AddComponent<U3DWorldspaceUI>();
            worldspaceUI.faceCamera = false;
            worldspaceUI.showDistance = 8f;
            worldspaceUI.hideDistance = 15f;

            GameObject panel = U3DQuestUIBuilder.CreatePanel(boardObj.transform);

            TextMeshProUGUI title = U3DQuestUIBuilder.CreateText("Title", panel.transform, "Quest Title");
            U3DUIStyle.ApplyTitleStyle(title);

            TextMeshProUGUI description = U3DQuestUIBuilder.CreateText("Description", panel.transform, "Quest description");
            description.alignment = TextAlignmentOptions.Left;

            U3DQuestBoardRow row = U3DQuestUIBuilder.CreateObjectiveRow(panel.transform);

            TextMeshProUGUI progress = U3DQuestUIBuilder.CreateText("Progress", panel.transform, "Progress");
            U3DUIStyle.ApplyStatusStyle(progress);

            TextMeshProUGUI message = U3DQuestUIBuilder.CreateText("Message", panel.transform, "Message");

            SerializedObject board = new SerializedObject(boardObj.AddComponent<U3DQuestBoard>());
            board.FindProperty("panel").objectReferenceValue = panel;
            board.FindProperty("titleText").objectReferenceValue = title;
            board.FindProperty("descriptionText").objectReferenceValue = description;
            board.FindProperty("objectiveRow").objectReferenceValue = row;
            board.FindProperty("progressText").objectReferenceValue = progress;
            board.FindProperty("messageText").objectReferenceValue = message;
            board.ApplyModifiedPropertiesWithoutUndo();

            if (SceneView.lastActiveSceneView != null)
                boardObj.transform.position = SceneView.lastActiveSceneView.pivot;

            Undo.RegisterCreatedObjectUndo(boardObj, "Add Another Quest Board");
            Selection.activeGameObject = boardObj;
            EditorGUIUtility.PingObject(boardObj);
        }

        /// <summary>
        /// Add a dialog to a quest giver so its look can be customized in the scene
        /// </summary>
        public static void CreateQuestGiverDialog(U3DQuestGiver questGiver)
        {
            Undo.RecordObject(questGiver, "Create Quest Giver Dialog");
            Canvas canvas = questGiver.CreateDialog();
            Undo.RegisterCreatedObjectUndo(canvas.gameObject, "Create Quest Giver Dialog");

            EditorUtility.SetDirty(questGiver);
            PrefabUtility.RecordPrefabInstancePropertyModifications(questGiver);
        }

        /// <summary>
        /// Create a basic quest with one objective
        /// </summary>
        public static void CreateBasicQuest()
        {
            EnsureQuestManager();

            GameObject questObj = new GameObject("New Quest");

            // Add Quest component
            U3DQuest quest = questObj.AddComponent<U3DQuest>();
            quest.questTitle = "Complete the Task";
            quest.questDescription = "This is a sample quest. Configure the objectives below.";

            // Create objective child object
            GameObject objectiveObj = new GameObject("Objective 1");
            objectiveObj.transform.SetParent(questObj.transform);

            U3DQuestObjective objective = objectiveObj.AddComponent<U3DQuestObjective>();
            objective.objectiveDescription = "Complete this objective";

            // Refresh objectives in quest
            quest.RefreshObjectives();

            // Position nicely in scene
            if (SceneView.lastActiveSceneView != null)
            {
                questObj.transform.position = SceneView.lastActiveSceneView.pivot;
            }

            Undo.RegisterCreatedObjectUndo(questObj, "Add Another Quest");
            Selection.activeGameObject = questObj;
            EditorGUIUtility.PingObject(questObj);

            Debug.Log("✅ Basic quest created! Configure the quest details in the Inspector.");
        }

        /// <summary>
        /// Add an objective to the selected quest, or to the quest the selected objective belongs to
        /// </summary>
        public static void CreateQuestObjective()
        {
            GameObject selected = Selection.activeGameObject;
            U3DQuest quest = selected != null && !EditorUtility.IsPersistent(selected)
                ? selected.GetComponentInParent<U3DQuest>(true)
                : null;

            if (quest == null)
            {
                EditorUtility.DisplayDialog("Add Quest Objective",
                    "Objectives belong to a quest. Select a quest in the Hierarchy, then click Add Quest Objective.\n\n" +
                    "To create a quest, use Add Another Quest.",
                    "OK");
                return;
            }

            EnsureQuestManager();

            GameObject objectiveObj = new GameObject("Quest Objective");
            objectiveObj.transform.SetParent(quest.transform, false);

            U3DQuestObjective objective = objectiveObj.AddComponent<U3DQuestObjective>();
            objective.objectiveDescription = "Complete this objective";
            Undo.RegisterCreatedObjectUndo(objectiveObj, "Add Quest Objective");

            // Only the new objective is added, so objectives a creator assigned from elsewhere stay in the list
            SerializedObject so = new SerializedObject(quest);
            SerializedProperty objectives = so.FindProperty("objectives");
            objectives.arraySize++;
            objectives.GetArrayElementAtIndex(objectives.arraySize - 1).objectReferenceValue = objective;
            so.ApplyModifiedProperties();

            Selection.activeGameObject = objectiveObj;
            EditorGUIUtility.PingObject(objectiveObj);
        }

        /// <summary>
        /// Create a quest giver NPC with automatic setup - UPDATED for URP Lit magenta material
        /// </summary>
        public static void CreateQuestGiver()
        {
            EnsureQuestManager();

            GameObject giverObj = new GameObject("Quest Giver");

            // Add visual representation (cube)
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            visual.transform.SetParent(giverObj.transform);
            visual.transform.localPosition = Vector3.zero;

            // Use URP Lit shader with magenta color
            Renderer renderer = visual.GetComponent<Renderer>();
            Material material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.color = Color.magenta;
            renderer.material = material;

            // Add quest giver component
            U3DQuestGiver questGiver = giverObj.AddComponent<U3DQuestGiver>();
            questGiver.giverName = "Quest Giver";

            // Add interaction collider
            SphereCollider interactionCollider = giverObj.AddComponent<SphereCollider>();
            interactionCollider.isTrigger = true;
            interactionCollider.radius = 3f;

            // Position nicely in scene
            if (SceneView.lastActiveSceneView != null)
            {
                giverObj.transform.position = SceneView.lastActiveSceneView.pivot;
            }

            questGiver.CreateDialog();

            Undo.RegisterCreatedObjectUndo(giverObj, "Add Quest Giver");
            Selection.activeGameObject = giverObj;
            EditorGUIUtility.PingObject(giverObj);

            Debug.Log("✅ Quest Giver created with URP Lit magenta material! Assign a quest and configure interaction choices in the Inspector.");
        }

        /// <summary>
        /// Create a trigger zone that progresses a quest objective
        /// </summary>
        public static void CreateQuestTrigger()
        {
            GameObject triggerObj = new GameObject("Quest Trigger");

            BoxCollider collider = triggerObj.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(2f, 2f, 2f);
            collider.center = new Vector3(0f, 1f, 0f);

            triggerObj.AddComponent<U3DQuestTrigger>();

            if (SceneView.lastActiveSceneView != null)
                triggerObj.transform.position = SceneView.lastActiveSceneView.pivot;

            Undo.RegisterCreatedObjectUndo(triggerObj, "Add Quest Trigger");
            Selection.activeGameObject = triggerObj;
            EditorGUIUtility.PingObject(triggerObj);
        }

        /// <summary>
        /// Turn the selected object into a quest trigger
        /// </summary>
        public static void MakeQuestTrigger()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null)
            {
                Debug.LogWarning("Please select an object first. To create a new trigger instead, use Add Quest Trigger.");
                return;
            }

            Collider collider = selected.GetComponent<Collider>();
            if (collider == null)
                collider = Undo.AddComponent<BoxCollider>(selected);

            Undo.RecordObject(collider, "Make Quest Trigger");
            collider.isTrigger = true;

            if (selected.GetComponent<U3DQuestTrigger>() == null)
                Undo.AddComponent<U3DQuestTrigger>(selected);

            EditorUtility.SetDirty(selected);
        }
    }
}