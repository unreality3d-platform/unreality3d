using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using U3D.UI;

namespace U3D.Editor
{
    /// <summary>
    /// Places the Instructions card in the scene, and builds its prefab from U3DUIStyle when the
    /// project has none.
    /// </summary>
    public static class U3DInstructionsTools
    {
        private const string CardPrefabPath = "Assets/U3D/Prefabs/U3D Instructions Card.prefab";
        private const string InputActionsPath = "Assets/Settings/U3DInputActions.inputactions";
        private const string CardInstanceName = "U3D Instructions Card";

        /// <summary>
        /// Adds the card to the scene, or selects the one already there. The card is screen UI, so it
        /// has no place in the world to choose.
        /// </summary>
        public static void AddInstructions()
        {
            U3DInstructionsCard existing = Object.FindAnyObjectByType<U3DInstructionsCard>(FindObjectsInactive.Include);
            if (existing != null)
            {
                Select(existing.gameObject);
                EditorUtility.DisplayDialog("Add Instructions",
                    "This scene already has an Instructions card. It is now selected, so you can choose what it shows in the Inspector.",
                    "OK");
                return;
            }

            GameObject instance = CreateCard();
            if (instance != null) Select(instance);
        }

        /// <summary>
        /// Places the card prefab in the open scene and returns the instance. Builds the prefab first if
        /// the project doesn't have it, which is a one-time step in the template source project.
        /// </summary>
        public static GameObject CreateCard()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardPrefabPath);
            if (prefab == null) prefab = BuildCardPrefab();

            if (prefab == null)
            {
                EditorUtility.DisplayDialog("Instructions Card Not Found",
                    "Could not find or create the Instructions card prefab at:\n" + CardPrefabPath +
                    "\n\nMake sure the U3D template folders have not been moved or renamed.",
                    "OK");
                return null;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = CardInstanceName;
            Undo.RegisterCreatedObjectUndo(instance, "Add Instructions");
            return instance;
        }

        /// <summary>
        /// The player whose settings decide which lines show: the one in the open scene if there is
        /// one, otherwise the template's player prefab.
        /// </summary>
        public static U3DPlayerController FindPlayerForFlags()
        {
            U3DPlayerController inScene = Object.FindAnyObjectByType<U3DPlayerController>(FindObjectsInactive.Include);
            if (inScene != null) return inScene;

            foreach (string guid in AssetDatabase.FindAssets("U3D_PlayerController t:Prefab"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (prefab != null && prefab.TryGetComponent(out U3DPlayerController controller)) return controller;
            }

            return null;
        }

        private static InputActionAsset FindInputActionAsset()
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            if (asset != null) return asset;

            string[] guids = AssetDatabase.FindAssets("U3DInputActions t:InputActionAsset");
            return guids.Length > 0
                ? AssetDatabase.LoadAssetAtPath<InputActionAsset>(AssetDatabase.GUIDToAssetPath(guids[0]))
                : null;
        }

        private static void Select(GameObject target)
        {
            Selection.activeGameObject = target;
            EditorGUIUtility.PingObject(target);
        }

        // ---------- Prefab builder ----------

        private static GameObject BuildCardPrefab()
        {
            var uiResources = new DefaultControls.Resources();
            var tmpResources = new TMP_DefaultControls.Resources();

            var root = new GameObject("U3D Instructions Card");
            U3DInstructionsCard component = root.AddComponent<U3DInstructionsCard>();

            // The card has no Graphic Raycaster and no raycast targets: it must never take a click.
            Canvas cardCanvas = CreateCanvas(root.transform, "Card Canvas", -3);
            CanvasGroup group = cardCanvas.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            GameObject card = DefaultControls.CreatePanel(uiResources);
            card.name = "Card";
            card.transform.SetParent(cardCanvas.transform, false);
            U3DUIStyle.ApplyPanelStyle(card);
            card.GetComponent<Image>().raycastTarget = false;
            RectTransform cardRect = card.GetComponent<RectTransform>();
            cardRect.anchorMin = cardRect.anchorMax = cardRect.pivot = new Vector2(0f, 1f);
            cardRect.anchoredPosition = new Vector2(40f, -40f);

            VerticalLayoutGroup cardLayout = card.AddComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(16, 16, 12, 12);
            cardLayout.spacing = 8f;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = true;
            cardLayout.childForceExpandWidth = true;
            cardLayout.childForceExpandHeight = false;
            ContentSizeFitter fitter = card.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // A second panel layer, like the header on the player menu, so the text reads over any scene.
            GameObject backing = DefaultControls.CreatePanel(uiResources);
            backing.name = "Backing";
            backing.transform.SetParent(card.transform, false);
            U3DUIStyle.ApplyPanelStyle(backing);
            backing.GetComponent<Image>().raycastTarget = false;
            backing.AddComponent<LayoutElement>().ignoreLayout = true;

            TextMeshProUGUI titleLabel = CreateText(card.transform, "Title", string.Empty, tmpResources);
            U3DUIStyle.ApplyTitleStyle(titleLabel);
            WrapWithin(titleLabel);
            titleLabel.gameObject.SetActive(false);

            TextMeshProUGUI promptLabel = CreateText(card.transform, "Prompt", "Click to start", tmpResources);
            U3DUIStyle.ApplyTitleStyle(promptLabel);
            promptLabel.alignment = TextAlignmentOptions.TopLeft;
            WrapWithin(promptLabel);

            var rows = new GameObject("Controls", typeof(RectTransform));
            rows.transform.SetParent(card.transform, false);
            HorizontalLayoutGroup rowsLayout = rows.AddComponent<HorizontalLayoutGroup>();
            rowsLayout.spacing = 20f;
            rowsLayout.childControlWidth = true;
            rowsLayout.childControlHeight = true;
            rowsLayout.childForceExpandWidth = false;
            rowsLayout.childForceExpandHeight = false;

            TextMeshProUGUI inputsLabel = CreateColumn(rows.transform, "Inputs", "WASD\nMouse\nR\nX", tmpResources);
            TextMeshProUGUI actionsLabel = CreateColumn(rows.transform, "Actions", "Move\nLook\nInteract or Drop\nRemove or Exit", tmpResources);

            TextMeshProUGUI messageLabel = CreateText(card.transform, "Message", string.Empty, tmpResources);
            U3DUIStyle.ApplyButtonTextStyle(messageLabel);
            messageLabel.alignment = TextAlignmentOptions.TopLeft;
            WrapWithin(messageLabel);
            messageLabel.gameObject.SetActive(false);

            TextMeshProUGUI noteLabel = CreateText(card.transform, "Note", "Press I to close or reopen", tmpResources);
            U3DUIStyle.ApplyButtonTextStyle(noteLabel);
            noteLabel.fontStyle = FontStyles.Italic;
            noteLabel.alignment = TextAlignmentOptions.TopLeft;
            WrapWithin(noteLabel);

            Canvas buttonCanvas = CreateCanvas(root.transform, "Button Canvas", -4);
            buttonCanvas.gameObject.AddComponent<GraphicRaycaster>();

            GameObject button = TMP_DefaultControls.CreateButton(tmpResources);
            button.name = "Instructions Button";
            button.transform.SetParent(buttonCanvas.transform, false);
            U3DUIStyle.ApplyButtonStyle(button, "i");
            TextMeshProUGUI buttonLabel = button.GetComponentInChildren<TextMeshProUGUI>();
            U3DUIStyle.ApplyTitleStyle(buttonLabel);
            buttonLabel.raycastTarget = false;

            Image buttonImage = button.GetComponent<Image>();
            buttonImage.color = U3DUIStyle.PanelColor;
            // Extends the pressable area past the visible 30-point chip to a 44-point fingertip.
            buttonImage.raycastPadding = new Vector4(-7f, -7f, -7f, -7f);

            Button buttonComponent = button.GetComponent<Button>();
            ColorBlock colors = buttonComponent.colors;
            colors.normalColor = Color.white;
            buttonComponent.colors = colors;
            buttonComponent.navigation = new Navigation { mode = Navigation.Mode.None };

            RectTransform buttonRect = button.GetComponent<RectTransform>();
            buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(1f, 1f);
            buttonRect.sizeDelta = new Vector2(30f, 30f);
            buttonRect.anchoredPosition = new Vector2(-12f, -12f);

            // Shown by the component on touch and in VR only.
            buttonCanvas.enabled = false;

            var so = new SerializedObject(component);
            so.FindProperty("inputActions").objectReferenceValue = FindInputActionAsset();
            so.FindProperty("cardCanvas").objectReferenceValue = cardCanvas;
            so.FindProperty("card").objectReferenceValue = cardRect;
            so.FindProperty("cardGroup").objectReferenceValue = group;
            so.FindProperty("titleLabel").objectReferenceValue = titleLabel;
            so.FindProperty("promptLabel").objectReferenceValue = promptLabel;
            so.FindProperty("inputsLabel").objectReferenceValue = inputsLabel;
            so.FindProperty("actionsLabel").objectReferenceValue = actionsLabel;
            so.FindProperty("messageLabel").objectReferenceValue = messageLabel;
            so.FindProperty("noteLabel").objectReferenceValue = noteLabel;
            so.FindProperty("buttonCanvas").objectReferenceValue = buttonCanvas;
            so.FindProperty("button").objectReferenceValue = buttonRect;
            so.ApplyModifiedPropertiesWithoutUndo();

            SetLayerRecursively(root, LayerMask.NameToLayer("UI"));

            GameObject asset = PrefabUtility.SaveAsPrefabAsset(root, CardPrefabPath, out bool success);
            Object.DestroyImmediate(root);
            if (!success) return null;

            AssetDatabase.SaveAssets();
            return asset;
        }

        private static Canvas CreateCanvas(Transform parent, string name, int sortingOrder)
        {
            var canvasObj = new GameObject(name, typeof(RectTransform));
            canvasObj.transform.SetParent(parent, false);
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            canvasObj.AddComponent<U3DCanvasCssScaler>();
            return canvas;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, TMP_DefaultControls.Resources tmpResources)
        {
            GameObject textObj = TMP_DefaultControls.CreateText(tmpResources);
            textObj.name = name;
            textObj.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.richText = false;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static TextMeshProUGUI CreateColumn(Transform parent, string name, string text, TMP_DefaultControls.Resources tmpResources)
        {
            TextMeshProUGUI tmp = CreateText(parent, name, text, tmpResources);
            U3DUIStyle.ApplyTitleStyle(tmp);
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.lineSpacing = 30f;
            return tmp;
        }

        /// <summary>Wraps the text at the card's width instead of widening the card to fit it.</summary>
        private static void WrapWithin(TextMeshProUGUI tmp)
        {
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.gameObject.AddComponent<LayoutElement>().preferredWidth = 200f;
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            if (layer < 0) return;
            target.layer = layer;
            foreach (Transform child in target.transform)
                SetLayerRecursively(child.gameObject, layer);
        }
    }
}
