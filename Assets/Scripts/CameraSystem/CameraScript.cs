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
        // 0 keeps the current field of view.
        public float fieldOfView;
    }

    public enum CameraOperation { Set, Move, MoveEase, Orbit, Bind, Unbind, Arc, OrbitEase, Zoom, Shake }

    [Serializable]
    public sealed class CameraCommand
    {
        public CameraOperation operation;
        public CameraPose pose = new CameraPose();
        public float duration = 1f;
        public Vector3 orbitCenter;
        public float orbitDegrees = 90f;
        public string characterId;
        // World-space control point for Arc (the curve bends toward it without passing through it).
        public Vector3 controlPoint;
        public float fieldOfView;
        public float shakeAmplitude = 1.5f;
        public float shakeFrequency = 18f;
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
