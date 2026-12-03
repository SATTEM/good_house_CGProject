using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewVFXDescription", menuName = "VFX/VFXDescription")]
public class VFXDescription : ScriptableObject 
{
    public VFXID vfxID;
    public Vector3 position;
    public Quaternion rotation = Quaternion.identity;
    public Vector3 scale = Vector3.one;
    public Color mainColor = Color.white;
    public float playbackSpeed = 1f;      // 播放速度
    public float extraFloatValue = 0f;    // 万能扩展参数（给第三方资源预留）
    public bool playOnCreate = true;
    public List<Vector3> points = new List<Vector3>();
}