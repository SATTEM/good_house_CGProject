using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class VFXRecord 
{
    public VFXID vfxID;
    public Vector3 position;
    public Quaternion rotation;
    public Vector3 scale;
    public Color mainColor;
    public float playbackSpeed;
    public float extraFloatValue;
    public bool isPlaying;
    public List<Vector3> points = new List<Vector3>();

    public VFXDescription ToDescription() 
    {
        VFXDescription description = ScriptableObject.CreateInstance<VFXDescription>();
        description.vfxID = vfxID;
        description.position = position;
        description.rotation = rotation;
        description.scale = scale;
        description.mainColor = mainColor;
        description.playbackSpeed = playbackSpeed;
        description.extraFloatValue = extraFloatValue;
        description.playOnCreate = isPlaying;
        description.points = new List<Vector3>(points);
        return description;
    }
}

[Serializable]
public class VFXSaveData 
{
    public List<VFXRecord> records = new List<VFXRecord>();
}