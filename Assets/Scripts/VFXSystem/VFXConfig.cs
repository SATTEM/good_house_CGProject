using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "VFXConfig", menuName = "VFX/VFXConfig")]
public class VFXConfig : ScriptableObject 
{
    [Serializable]
    public class VFXPrefabEntry 
    {
        public VFXID vfxID;
        public VFXObject prefab; // 注意这里，必须是 VFXObject 类型！
    }

    public List<VFXPrefabEntry> entries = new List<VFXPrefabEntry>();
}