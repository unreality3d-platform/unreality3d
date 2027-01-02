using UnityEngine;

namespace U3D
{
    /// <summary>
    /// Sits on the root of an avatar prefab and holds how that body is placed on a player.
    /// </summary>
    [DisallowMultipleComponent]
    public class U3DAvatar : MonoBehaviour
    {
        [Tooltip("Size of the body. 1 is the model's imported size.")]
        [SerializeField] private float scaleMultiplier = 1f;

        [Tooltip("Moves the body relative to the player, in metres.")]
        [SerializeField] private Vector3 offset = Vector3.zero;

        public float ScaleMultiplier => scaleMultiplier;
        public Vector3 Offset => offset;

        private void OnValidate()
        {
            if (scaleMultiplier <= 0f) scaleMultiplier = 1f;
        }
    }
}
