using System;
using System.Collections.Generic;
using UnityEngine;

public enum InteractScriptAction
{
    Toggle,
    SetOn,
    SetOff,
    Reset
}

[Serializable]
public sealed class InteractScriptCommand
{
    public string objectId;
    public InteractScriptAction action;
}

[Serializable]
public sealed class InteractScriptStep
{
    public int index;
    public List<InteractScriptCommand> commands = new List<InteractScriptCommand>();
}

[CreateAssetMenu(fileName = "InteractScript", menuName = "Good House/Interact Script")]
public sealed class InteractScriptAsset : ScriptableObject
{
    public List<InteractScriptStep> steps = new List<InteractScriptStep>();
}
