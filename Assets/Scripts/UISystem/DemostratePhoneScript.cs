using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.UI
{
    public enum DemostratePhoneTone
    {
        Info,
        Alert,
        Success
    }

    [Serializable]
    public sealed class DemostratePhoneStep
    {
        public int index;
        public bool visible = true;
        public string appName;
        public string title;
        [TextArea] public string message;
        public string actionText;
        public string iconText;
        public DemostratePhoneTone tone;
    }

    [CreateAssetMenu(fileName = "PhoneScript", menuName = "Good House/Demostrate Phone Script")]
    public sealed class DemostratePhoneScript : ScriptableObject
    {
        public List<DemostratePhoneStep> steps = new List<DemostratePhoneStep>();
    }
}
