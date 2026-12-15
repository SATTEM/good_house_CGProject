using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(0)]
public class InteractSystem : MonoBehaviour, ISubSystem
{
    public static InteractSystem Instance { get; private set; }

    // Debug开关：勾选后开启综合调试模式（自动全开、点击生效、按键打印状态）
    [Header("调试设置")]
    [Tooltip("勾选后：1. 运行时自动全开；2. 点击物体自动交互；3. 按P键打印状态。退出时自动重置。")]
    [SerializeField] private bool _debugAutoOpenAll = false;

    private Dictionary<string, IInteractable> _interactables = new Dictionary<string, IInteractable>();
    public SubSystemType SystemType => SubSystemType.Interact;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        Initialize();
        if (MainSystem.Instance != null)
            MainSystem.Instance.RegisterSubSystem(this);
    }

    private void Start()
    {
        if (_debugAutoOpenAll)
        {
            List<string> allIds = new List<string>(_interactables.Keys);
            Apply(Command.Switch, allIds);
            Debug.Log($"<color=yellow>[InteractSystem Debug] 自动打开了 {allIds.Count} 个交互物件。</color>");
        }
    }

    private void Update()
    {
        // 只有在 Debug 模式下，才处理临时的测试输入
        if (!_debugAutoOpenAll) return;

        // 1. 点击测试：点击场景中的物体，自动触发 Switch
        if (InputSystem.Instance != null && InputSystem.Instance.IsMouseClick())
        {
            RaycastHit hit = InputSystem.Instance.GetCurrentHit();
            if (hit.collider != null)
            {
                string id = GetItem(hit);
                if (!string.IsNullOrEmpty(id))
                {
                    Apply(Command.Switch, new List<string> { id });
                }
            }
        }

        // 2. 状态打印测试：按下 P 键，在控制台打印所有物体的实时状态
        if (Input.GetKeyDown(KeyCode.P))
        {
            Debug.Log("<color=yellow>========== 交互物件状态列表 ==========</color>");
            foreach (var kvp in _interactables)
            {
                var states = kvp.Value.Get();
                if (states == null) continue;

                string stateStr = "";
                foreach (var s in states)
                {
                    stateStr += $"{s.Key}:{s.Value} ";
                }
                Debug.Log($"<color=white>ID: {kvp.Key}</color> | 状态: {stateStr}");
            }
            Debug.Log("<color=yellow>=======================================</color>");
        }
    }

    private void OnApplicationQuit()
    {
        if (_debugAutoOpenAll)
        {
            List<string> allIds = new List<string>(_interactables.Keys);
            Apply(Command.Reset, allIds);
            Debug.Log("<color=yellow>[InteractSystem Debug] 退出前已自动关闭所有交互物件。</color>");
        }
    }

    private void OnDestroy()
    {
        if (MainSystem.Instance != null)
            MainSystem.Instance.UnregisterSubSystem(this);
        if (Instance == this)
            Instance = null;
    }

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

    public void Apply(Command command, List<string> ids)
    {
        foreach (var id in ids)
        {
            if (_interactables.TryGetValue(id, out IInteractable item))
            {
                if (item.Check(command))
                {
                    item.Apply(command);
                    if (_debugAutoOpenAll) Debug.Log($"<color=cyan>[Debug] 执行成功: {id} -> {command}</color>");
                }
                else if (_debugAutoOpenAll)
                {
                    Debug.LogWarning($"<color=orange>[Debug] 拒绝执行: {id} 不支持命令 {command}</color>");
                }
            }
            else if (_debugAutoOpenAll)
            {
                Debug.LogWarning($"<color=red>[Debug] 找不到目标: ID {id} 不存在！</color>");
            }
        }
    }

    public string GetItem(RaycastHit hit)
    {
        if (hit.collider == null) return null;
        IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
        if (interactable is InteractableBase baseItem) return baseItem.GetID();
        return null;
    }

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