using UnityEngine;

public class VFXObject : MonoBehaviour 
{
    public VFXID VfxID { get; private set; }
    public bool IsPlaying { get; private set; }
    
    protected VFXDescription _description; // 设为 protected，让以后继承的适配器脚本可以读取


    // 使用 virtual 允许以后外部下载的特效重写这个方法
    public virtual void Initialize(VFXDescription description) 
    {
        _description = description;
        VfxID = description.vfxID;
        
        transform.position = description.position;
        transform.rotation = description.rotation;
        transform.localScale = description.scale;
        
        ApplyVisualParameters();
    }


    protected virtual void ApplyVisualParameters() 
    {
        // 1. 默认尝试兼容粒子系统
        ParticleSystem[] particleSystems = GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem ps in particleSystems) 
        {
            var main = ps.main;
            // 保护资源包原本的颜色：只有外部传了非纯白色，才覆盖
            if (_description.mainColor != Color.white) 
            {
                main.startColor = _description.mainColor;
            }
            main.simulationSpeed = _description.playbackSpeed;
        }

        // 2. 默认尝试兼容线渲染器 (发光线、流体箭头)
        LineRenderer lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer != null) 
        {
            if (_description.mainColor != Color.white) 
            {
                lineRenderer.startColor = _description.mainColor;
                lineRenderer.endColor = _description.mainColor;
            }
            
            if (_description.points != null && _description.points.Count > 0) 
            {
                lineRenderer.positionCount = _description.points.Count;
                lineRenderer.SetPositions(_description.points.ToArray());
            }
        }
    }


    public virtual void Play() 
    {
        gameObject.SetActive(true);
        IsPlaying = true;

        ParticleSystem[] particleSystems = GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem ps in particleSystems) ps.Play();

        LineRenderer lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer != null) lineRenderer.enabled = true;
    }


    public virtual void Stop() 
    {
        IsPlaying = false;

        ParticleSystem[] particleSystems = GetComponentsInChildren<ParticleSystem>(true);
        foreach (ParticleSystem ps in particleSystems) 
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        LineRenderer lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer != null) lineRenderer.enabled = false;
    }
}