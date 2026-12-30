using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace U3D
{
    /// <summary>
    /// Builds the shared parts of quest UI from Unity's default controls and U3DUIStyle.
    /// Only buttons receive clicks.
    /// </summary>
    public static class U3DQuestUIBuilder
    {
        public const float PanelWidth = 300f;

        private const float DefaultCanvasHeight = 200f;
        private const float ButtonHeight = 30f;
        private const float MarkSize = 14f;
        private const float MarkInset = 3f;

        public static Canvas CreateCanvas(string name, Vector2 pivot)
        {
            GameObject canvasObj = new GameObject(name);
            canvasObj.layer = LayerMask.NameToLayer("UI");

            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;

            RectTransform rect = canvasObj.GetComponent<RectTransform>();
            rect.pivot = pivot;
            rect.sizeDelta = new Vector2(PanelWidth, DefaultCanvasHeight);
            rect.localScale = Vector3.one * U3DUIStyle.WorldspaceCanvasScale;

            // U3DGazePointer only finds buttons inside the canvas, so the canvas grows with its panel
            AddVerticalLayout(canvasObj, 0f, new RectOffset());
            ContentSizeFitter fitter = canvasObj.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            return canvas;
        }

        /// <summary>
        /// Create a panel that fills its canvas and grows to fit its content
        /// </summary>
        public static GameObject CreatePanel(Transform parent)
        {
            GameObject panel = DefaultControls.CreatePanel(new DefaultControls.Resources());
            Place(panel, "Panel", parent);
            U3DUIStyle.ApplyPanelStyle(panel);
            panel.GetComponent<Image>().raycastTarget = false;

            AddVerticalLayout(panel, 8f, new RectOffset(15, 15, 15, 15));

            return panel;
        }

        public static TextMeshProUGUI CreateText(string name, Transform parent, string content)
        {
            GameObject textObj = TMP_DefaultControls.CreateText(new TMP_DefaultControls.Resources());
            Place(textObj, name, parent);

            TextMeshProUGUI text = textObj.GetComponent<TextMeshProUGUI>();
            text.text = content;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            U3DUIStyle.ApplyBodyStyle(text);

            return text;
        }

        /// <summary>
        /// Create a button that can be clicked, or pressed with Interact while looking or pointing at it
        /// </summary>
        public static Button CreateButton(string name, Transform parent, string label)
        {
            GameObject buttonObj = TMP_DefaultControls.CreateButton(new TMP_DefaultControls.Resources());
            Place(buttonObj, name, parent);
            U3DUIStyle.ApplyButtonStyle(buttonObj, label);

            TextMeshProUGUI text = buttonObj.GetComponentInChildren<TextMeshProUGUI>();
            text.gameObject.layer = buttonObj.layer;
            text.raycastTarget = false;

            LayoutElement layout = buttonObj.AddComponent<LayoutElement>();
            layout.minHeight = ButtonHeight;
            layout.preferredHeight = ButtonHeight;

            // A clicked button must not stay selected, or Space would press it again
            Button button = buttonObj.GetComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            return button;
        }

        /// <summary>
        /// Create one objective row: a square that fills in when the objective is done, then the text
        /// </summary>
        public static U3DQuestBoardRow CreateObjectiveRow(Transform parent)
        {
            GameObject rowObj = new GameObject("Objective Row", typeof(RectTransform));
            Place(rowObj, rowObj.name, parent);

            HorizontalLayoutGroup layout = rowObj.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            Image box = CreateImage("Mark", rowObj.transform, U3DUIStyle.InsetSurfaceColor);
            LayoutElement boxLayout = box.gameObject.AddComponent<LayoutElement>();
            boxLayout.minWidth = MarkSize;
            boxLayout.preferredWidth = MarkSize;
            boxLayout.minHeight = MarkSize;
            boxLayout.preferredHeight = MarkSize;

            Image doneMark = CreateImage("Done", box.transform, U3DUIStyle.TextColor);
            RectTransform doneRect = doneMark.rectTransform;
            doneRect.anchorMin = Vector2.zero;
            doneRect.anchorMax = Vector2.one;
            doneRect.offsetMin = Vector2.one * MarkInset;
            doneRect.offsetMax = Vector2.one * -MarkInset;

            TextMeshProUGUI text = CreateText("Text", rowObj.transform, "Objective");
            text.alignment = TextAlignmentOptions.Left;
            text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            U3DQuestBoardRow row = rowObj.AddComponent<U3DQuestBoardRow>();
            row.text = text;
            row.doneMark = doneMark.gameObject;

            return row;
        }

        public static VerticalLayoutGroup AddVerticalLayout(GameObject target, float spacing, RectOffset padding)
        {
            VerticalLayoutGroup layout = target.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return layout;
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            GameObject imageObj = DefaultControls.CreateImage(new DefaultControls.Resources());
            Place(imageObj, name, parent);

            Image image = imageObj.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static void Place(GameObject target, string name, Transform parent)
        {
            target.name = name;
            target.layer = LayerMask.NameToLayer("UI");
            target.transform.SetParent(parent, false);
        }
    }
}
