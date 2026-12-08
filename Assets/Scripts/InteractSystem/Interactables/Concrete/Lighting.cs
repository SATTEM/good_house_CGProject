using System.Collections.Generic;
using UnityEngine;

public class Lighting : SwitchableBase
{
    public float intensity = 1.5f;
    private UnityEngine.Light[] _lights;

    protected override void Awake()
    {
        base.Awake();
        Transform lightingNode = transform.Find("Lighting"); // 找子物体 Lighting
        if (lightingNode != null) _lights = lightingNode.GetComponentsInChildren<UnityEngine.Light>(true);
    }

    public override Dictionary<string, float> Get()
    {
        var dict = base.Get();
        dict.Add("intensity", intensity); // 添加灯光强度信息
        return dict;
    }

    public override void Switch()
    {
        switch_state = !switch_state;
        if (_lights == null) return;
        foreach (var l in _lights)
        {
            if (l == null) continue;
            l.enabled = switch_state;
            if (switch_state) l.intensity = intensity;
        }
    }
}