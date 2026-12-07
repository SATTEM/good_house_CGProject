using System.Collections.Generic;
using UnityEngine;


/// <summary>
/// 环境对象抽象基类，挂载于场景中 Environment 空物体的子物体上。
/// </summary>
public abstract class EnvironmentObjectBase : MonoBehaviour, IEnvironmentObject
{
    protected bool _isAvailable;
    protected EnvironmentState _defaultState;

    public abstract EnvironmentObjectID ObjectID { get; }
    public string ObjectName => gameObject.name;
    public bool IsAvailable => _isAvailable;


    public virtual void Initialize(EnvironmentState defaultState)
    {
        _defaultState = defaultState != null ? defaultState.Clone() : EnvironmentState.CreateDefault();
        _isAvailable = true;
        ApplyDefaultState();
    }


    public void MarkAvailability(bool available)
    {
        _isAvailable = available;
    }


    public virtual void ResetToDefault()
    {
        if (_defaultState == null)
        {
            _defaultState = EnvironmentState.CreateDefault();
        }

        ApplyDefaultState();
    }


    protected abstract void ApplyDefaultState();


    public abstract Dictionary<string, float> GetValues();


    public abstract bool TryGetProperty(EnvironmentPropertyType property, out float value);


    public abstract bool TrySetProperty(EnvironmentPropertyType property, float value);
}
