using System;
using UnityEngine;

[CreateAssetMenu(fileName = "Demostrate", menuName = "Good House/Demostrate Meta")]
public sealed class DemostrateMeta : ScriptableObject
{
    public string scriptName;
    [TextArea] public string description;
    [Min(0)] public int length;
    public bool hideRoof;
}

[Serializable]
public sealed class ScriptMetaInfo
{
    public string scriptName;
    public string description;
    public int length;
    public bool hideRoof;
}
