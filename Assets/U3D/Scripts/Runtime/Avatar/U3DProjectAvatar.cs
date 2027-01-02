using UnityEngine;

namespace U3D
{
    /// <summary>
    /// The avatar every player in this project wears. The asset lives in
    /// Assets/U3D_ProjectData/Resources, which template updates never include, and
    /// is created by the Make Avatar tool.
    /// </summary>
    public class U3DProjectAvatar : ScriptableObject
    {
        public const string ResourceName = "U3DProjectAvatar";

        [Tooltip("The avatar prefab every player wears. Leave empty to use Avatar FBX on the player prefabs.")]
        [SerializeField] private GameObject avatarPrefab;

        public GameObject AvatarPrefab => avatarPrefab;

        public static U3DProjectAvatar Load() => Resources.Load<U3DProjectAvatar>(ResourceName);
    }
}
