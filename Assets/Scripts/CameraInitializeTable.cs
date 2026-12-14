using UnityEngine;

namespace GoodHouse.Cameras
{
    [CreateAssetMenu(menuName = "Good House/Camera Initialize Table")]
    public sealed class CameraInitializeTable : ScriptableObject
    {
        public CameraPose camera = new CameraPose();
    }
}
