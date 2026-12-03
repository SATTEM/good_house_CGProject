// 这是测试子系统的实现示例，演示如何与主系统进行交互。
using UnityEngine;

public class TestSubSystem : MonoBehaviour, ISubSystem
{
    // 告诉主系统这个子系统的类型是 Test
    public SubSystemType SystemType => SubSystemType.Test;

    private void Awake()
    {
        // 向主系统注册自己
        MainSystem.Instance.RegisterSubSystem(this);
    }

    private void OnDestroy()
    {
        if (MainSystem.Instance != null)
            MainSystem.Instance.UnregisterSubSystem(this);
    }

    public void ResetToDefault(SystemState newState)
    {
        Debug.Log($"<color=orange>[TestSubSystem] 收到重置指令，目标状态: {newState}</color>");
    }

    public void OnSystemStateChange(SystemState newState)
    {
        Debug.Log($"<color=cyan>[TestSubSystem] 收到状态改变通知: {newState}</color>");
    }
}