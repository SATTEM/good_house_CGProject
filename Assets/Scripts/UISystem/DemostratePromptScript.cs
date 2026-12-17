using System;
using System.Collections.Generic;
using UnityEngine;

namespace GoodHouse.UI
{
    [Serializable]
    public sealed class DemostratePromptStep
    {
        public int index;
        [TextArea] public string message;
    }

    [CreateAssetMenu(fileName = "PromptScript", menuName = "Good House/Demostrate Prompt Script")]
    public sealed class DemostratePromptScript : ScriptableObject
    {
        public List<DemostratePromptStep> steps = new List<DemostratePromptStep>();
    }
}
