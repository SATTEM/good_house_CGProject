using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(0)]
public class InteractSystem : MonoBehaviour, ISubSystem
{
    public static InteractSystem Instance { get; private set; }

    // Debug开关：勾选后，运行游戏自动打开所有物体，退出时自动关闭
    [Header("调试设置")]
    [Tooltip("勾选后，运行游戏会尝试打开所有可交互物体（如门窗、灯）。退出运行时自动重置。")]
    [SerializeField] private bool _debugAutoOpenAll = false;

    private Dictionary<string, IInteractable> _interactables = new Dictionary<string, IInteractable>();
    public SubSystemType SystemType => SubSystemType.Interact;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(transform.root.gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(transform.root.gameObject);

        Initialize();
        MainSystem.Instance.RegisterSubSystem(this); // 注册到主系统
    }

    private void Start()
    {
        if (_debugAutoOpenAll)
        {
            // 获取所有物体的ID列表
            List<string> allIds = new List<string>(_interactables.Keys);

            // 发送 Switch 命令，让门窗、灯全部打开
            Apply(Command.Switch, allIds);
            Debug.Log($"<color=yellow>[Debug] 自动打开了 {allIds.Count} 个交互物件。</color>");
        }
    }

    // 把原来的 OnDestroy 中的重置逻辑剥离出来，放到 OnApplicationQuit 中
    private void OnApplicationQuit()
    {
        if (_debugAutoOpenAll)
        {
            List<string> allIds = new List<string>(_interactables.Keys);
            Apply(Command.Reset, allIds);
            Debug.Log("<color=yellow>[Debug] 退出前已自动关闭所有交互物件。</color>");
        }
    }

    private void OnDestroy()
    {
        // OnDestroy 里只保留注销主系统的逻辑，不要操作场景物体了
        if (MainSystem.Instance != null)
            MainSystem.Instance.UnregisterSubSystem(this);
    }

    // 自动扫描场景中的所有可交互物体
    private void Initialize()
    {
        InteractableBase[] allItems = FindObjectsOfType<InteractableBase>();
        foreach (var item in allItems)
        {
            string id = item.GetID();
            if (!_interactables.ContainsKey(id)) _interactables.Add(id, item);
            else Debug.LogError($"[InteractSystem] ID冲突：{id} 重复！");
        }
        Debug.Log($"<color=green>[InteractSystem] 成功装载了 {_interactables.Count} 个交互物件！</color>");
    }

    public void OnSystemStateChange(SystemState newState) { }
    public void ResetToDefault(SystemState newState) { }

    // 外部系统调用批量命令接口
    public void Apply(Command command, List<string> ids)
    {
        foreach (var id in ids)
        {
            if (_interactables.TryGetValue(id, out IInteractable item))
            {
                if (item.Check(command)) item.Apply(command);
            }
        }
    }

    // 处理射线，返回对应 ID
    public string GetItem(RaycastHit hit)
    {
        if (hit.collider == null) return null;
        // 核心：无论点中哪个零件，向父节点查找脚本组件
        IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
        if (interactable is InteractableBase baseItem) return baseItem.GetID();
        return null;
    }

    // 获取指定范围内的物体 ID 列表（用于自动照明等）
    public List<string> GetItemsInRange(Vector3 center, float radius, float height)
    {
        List<string> result = new List<string>();
        float halfHeight = height / 2f;
        foreach (var kvp in _interactables)
        {
            MonoBehaviour mono = kvp.Value as MonoBehaviour;
            if (mono == null) continue;
            Vector3 itemPos = mono.transform.position;
            Vector2 flatCenter = new Vector2(center.x, center.z);
            Vector2 flatItem = new Vector2(itemPos.x, itemPos.z);

            if (Vector2.Distance(flatCenter, flatItem) <= radius && Mathf.Abs(itemPos.y - center.y) <= halfHeight)
                result.Add(kvp.Key);
        }
        return result;
    }

    public Dictionary<string, float> GetItemState(string id)
    {
        if (_interactables.TryGetValue(id, out IInteractable item)) return item.Get();
        return null;
    }
}