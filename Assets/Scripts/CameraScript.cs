using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.Cameras
{
    [Serializable]
    public sealed class CameraPose
    {
        // Specify standId OR position and eulerAngles.
        public string standId;
        public Vector3 position;
        public Vector3 eulerAngles;
    }

    public enum CameraOperation { Set, Move, MoveEase, Orbit, Bind, Unbind }

    [Serializable]
    public sealed class CameraCommand
    {
        public CameraOperation operation;
        public CameraPose pose = new CameraPose();
        public float duration = 1f;
        public Vector3 orbitCenter;
        public float orbitDegrees = 90f;
        public string characterId;
    }

    [Serializable]
    public sealed class CameraStep
    {
        public int index;
        public CameraCommand command = new CameraCommand();
    }

    [CreateAssetMenu(menuName = "Good House/Camera Script")]
    public sealed class CameraScript : ScriptableObject
    {
        public List<CameraStep> steps = new List<CameraStep>();
    }
}
