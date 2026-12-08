using System.Collections.Generic;
using UnityEngine;

// 在其他脚本的 Awake() 之前初始化主系统
[DefaultExecutionOrder(-100)]

public class MainSystem : MonoBehaviour
{
    // 单例模式，方便其他脚本访问主系统
    public static MainSystem Instance { get; private set; }

    // 当前系统状态，默认为总览状态
    private SystemState _currentState = SystemState.Overview;
    // 维护所有子系统的字典
    private readonly Dictionary<SubSystemType, ISubSystem> _subSystems = new Dictionary<SubSystemType, ISubSystem>();


    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }


    // 注册子系统，主系统会在状态切换时通知所有子系统
    public void RegisterSubSystem(ISubSystem subSystem)
    {
        if (subSystem == null || _subSystems.ContainsKey(subSystem.SystemType))
        {
            return; // 防止重复注册同类型系统
        }

        _subSystems.Add(subSystem.SystemType, subSystem);
        subSystem.OnSystemStateChange(_currentState);
    }


    // 注销子系统
    public void UnregisterSubSystem(ISubSystem subSystem)
    {
        if (subSystem != null &&
            _subSystems.TryGetValue(subSystem.SystemType, out ISubSystem registeredSystem) &&
            registeredSystem == subSystem)
        {
            _subSystems.Remove(subSystem.SystemType);
        }
    }


    // 获取指定类型的子系统，如果不存在则返回null
    public T GetSubSystem<T>(SubSystemType type) where T : class, ISubSystem
    {
        if (_subSystems.TryGetValue(type, out ISubSystem system))
        {
            return system as T;
        }
        return null;
    }


    // 获取当前系统状态
    public SystemState GetCurrentState()
    {
        return _currentState;
    }


    public void SwitchTo(SystemState newState)
    {
        if (newState == _currentState)
        {
            return;
        }

        _currentState = newState;
        NotifySystemStateChange(newState);
    }


    // 给演示系统等需要统一恢复的调用方使用；主系统不会自动调用
    public void ResetAllSubSystems(SystemState targetState)
    {
        var systems = new List<ISubSystem>(_subSystems.Values);
        for (int i = systems.Count - 1; i >= 0; i--)
        {
            systems[i].ResetToDefault(targetState);
        }
    }


    // 通知所有子系统当前系统状态发生了变化
    private void NotifySystemStateChange(SystemState newState)
    {
        var systems = new List<ISubSystem>(_subSystems.Values);
        for (int i = systems.Count - 1; i >= 0; i--)
        {
            systems[i].OnSystemStateChange(newState);
        }
    }
}