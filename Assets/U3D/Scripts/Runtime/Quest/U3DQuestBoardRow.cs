using TMPro;
using UnityEngine;

namespace U3D
{
    /// <summary>
    /// One objective on a U3D Quest Board. The board copies this row for each objective,
    /// so restyling it restyles them all.
    /// </summary>
    [AddComponentMenu("U3D/Quest System/U3D Quest Board Row")]
    public class U3DQuestBoardRow : MonoBehaviour
    {
        [Tooltip("Text that shows the objective")]
        public TextMeshProUGUI text;

        [Tooltip("Object shown only when the objective is done")]
        public GameObject doneMark;

        public void Show(string content, bool done)
        {
            if (text != null && text.text != content)
                text.text = content;

            if (doneMark != null)
                doneMark.SetActive(done);
        }
    }
}
