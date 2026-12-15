using UnityEngine;

namespace GoodHouse.Cameras
{
    [CreateAssetMenu(menuName = "Good House/Camera Stand")]
    public sealed class CameraStand : ScriptableObject
    {
        public string standId;
        public Vector3 position;
        public Vector3 eulerAngles;
        [TextArea] public string description;
    }
}
