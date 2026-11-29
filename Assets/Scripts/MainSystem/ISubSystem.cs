// 公共接口。主系统只需要维护一个 List<ISubSystem>。
public interface ISubSystem
{
    // 子系统类型，用于主系统区分不同的子系统
    SubSystemType SystemType { get; } 
    // 让子系统把内部状态重置为默认状态
    void ResetToDefault(SystemState newState);
    // 告诉子系统当前系统状态发生了变化
    void OnSystemStateChange(SystemState newState);
}