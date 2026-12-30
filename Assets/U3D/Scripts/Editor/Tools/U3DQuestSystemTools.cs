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
            U3DQuestManager existingManager = Object.FindAnyObjectByType<U3DQuestManager>();
            if (existingManager != null)
            {
                EditorUtility.DisplayDialog("Quest System",
                    "Quest System already exists in the scene!\n\nFound QuestManager on: " + existingManager.gameObject.name +
                    "\n\nTo add a quest board, use GameObject > U3D > Quest System > U3D Quest Board.",
                    "OK");
                Selection.activeGameObject = existingManager.gameObject;
                return;
            }

            // Create QuestManager GameObject
            GameObject questManagerObj = new GameObject("QuestManager");
            U3DQuestManager questManager = questManagerObj.AddComponent<U3DQuestManager>();

            // Add AudioSource for quest sounds
            AudioSource audioSource = questManagerObj.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;

            questManagerObj.transform.position = Vector3.zero;
            Undo.RegisterCreatedObjectUndo(questManagerObj, "Add Quest System");

            CreateQuestBoard();

            // Select the QuestManager for immediate configuration
            Selection.activeGameObject = questManagerObj;
            EditorGUIUtility.PingObject(questManagerObj);

            Debug.Log("✅ Quest System created successfully! Place the Quest Board where players will see it, and configure quests in the QuestManager component.");
        }

        /// <summary>
        /// Create a world-space board that shows one quest, built from Unity's default controls
        /// </summary>
        public static void CreateQuestBoard()
        {
            Canvas canvas = U3DQuestUIBuilder.CreateCanvas("Quest Board", new Vector2(0.5f, 0f));
            GameObject boardObj = canvas.gameObject;

            U3DWorldspaceUI worldspaceUI = boardObj.AddComponent<U3DWorldspaceUI>();
            worldspaceUI.faceCamera = false;
            worldspaceUI.showDistance = 8f;
            worldspaceUI.hideDistance = 15f;

            GameObject panel = U3DQuestUIBuilder.CreatePanel(boardObj.transform, 0f);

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

            Undo.RegisterCreatedObjectUndo(boardObj, "Add Quest Board");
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

            Selection.activeGameObject = questObj;
            EditorGUIUtility.PingObject(questObj);

            Debug.Log("✅ Basic quest created! Configure the quest details in the Inspector.");
        }

        /// <summary>
        /// Create a quest giver NPC with automatic setup - UPDATED for URP Lit magenta material
        /// </summary>
        public static void CreateQuestGiver()
        {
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

            Selection.activeGameObject = giverObj;
            EditorGUIUtility.PingObject(giverObj);

            Debug.Log("✅ Quest Giver created with URP Lit magenta material! Assign a quest and configure interaction choices in the Inspector.");
        }

        /// <summary>
        /// Create a quest trigger for collectibles or interactions
        /// </summary>
        public static void CreateQuestTrigger()
        {
            GameObject[] selectedObjects = Selection.gameObjects;

            if (selectedObjects.Length == 0)
            {
                // Create new trigger object
                GameObject triggerObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                triggerObj.name = "Quest Trigger";

                // Configure as trigger
                Collider collider = triggerObj.GetComponent<Collider>();
                collider.isTrigger = true;

                // Make it semi-transparent
                Renderer renderer = triggerObj.GetComponent<Renderer>();
                Material material = new Material(Shader.Find("Standard"));
                material.color = new Color(0, 1, 0, 0.3f);
                material.SetFloat("_Mode", 3); // Transparent mode
                material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0);
                material.DisableKeyword("_ALPHATEST_ON");
                material.EnableKeyword("_ALPHABLEND_ON");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                material.renderQueue = 3000;
                renderer.material = material;

                // Add quest trigger component
                U3DQuestTrigger questTrigger = triggerObj.AddComponent<U3DQuestTrigger>();

                // Position nicely
                if (SceneView.lastActiveSceneView != null)
                {
                    triggerObj.transform.position = SceneView.lastActiveSceneView.pivot;
                }

                Selection.activeGameObject = triggerObj;
                Debug.Log("✅ Quest Trigger created! Connect it to a Quest Objective in the Inspector.");
            }
            else
            {
                // Add trigger components to selected objects
                foreach (GameObject obj in selectedObjects)
                {
                    if (obj.GetComponent<U3DQuestTrigger>() == null)
                    {
                        // Ensure object has a collider
                        Collider collider = obj.GetComponent<Collider>();
                        if (collider == null)
                        {
                            collider = obj.AddComponent<BoxCollider>();
                        }
                        collider.isTrigger = true;

                        // Add quest trigger component
                        U3DQuestTrigger questTrigger = obj.AddComponent<U3DQuestTrigger>();

                        Undo.RegisterCreatedObjectUndo(questTrigger, "Add Quest Trigger");
                    }
                }

                Debug.Log($"✅ Added Quest Trigger components to {selectedObjects.Length} object(s). Connect them to Quest Objectives in the Inspector.");
            }
        }
    }
}