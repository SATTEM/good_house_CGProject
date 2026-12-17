using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class VFXScriptStep
{
    public List<VFXRecord> vfxList = new List<VFXRecord>();
}

[CreateAssetMenu(fileName = "VFXScript", menuName = "VFX/VFX Script")]
public sealed class VFXScriptAsset : ScriptableObject
{
    public List<VFXScriptStep> steps = new List<VFXScriptStep>();
}
