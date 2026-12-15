using System.Collections.Generic;
using UnityEngine;

// 所有可交互物体的基础接口
public interface IInteractable
{
    bool Check(Command command);
    void Apply(Command command);
    Dictionary<string, float> Get();
    void Reset();
}

// 基础实现类，所有具体物件都继承自它
public abstract class InteractableBase : MonoBehaviour, IInteractable
{
    // 用于存储所有可用的交互命令
    protected HashSet<Command> _validCommands = new HashSet<Command>();
    private string _autoId; // 缓存自动生成的唯一ID

    protected virtual void Awake()
    {
        InitValidCommands();
        GenerateID();
    }

    // 核心逻辑：根据父节点名字和自身名字自动拼接 ID
    private void GenerateID()
    {
        string itemName = transform.name;
        Transform parent = transform.parent;

        // 如果父节点为空，或者父节点是 House（说明是没前缀的 Gate 等）
        if (parent == null || parent.name == "House")
            _autoId = itemName;
        else
            _autoId = $"{parent.name}-{itemName}"; // 拼接：如 BottomLeft-Window
    }

    public string GetID() => _autoId;

    protected abstract void InitValidCommands();
    public bool Check(Command command) => _validCommands.Contains(command);
    public abstract void Apply(Command command);
    public abstract Dictionary<string, float> Get();
    public abstract void Reset();
}