using UnityEngine;
using UnityEngine.EventSystems;

// 执行顺序为 主系统 -> 输入系统 -> 其他脚本
[DefaultExecutionOrder(-50)]
public class InputSystem : MonoBehaviour
{
    public static InputSystem Instance { get; private set; }

    [SerializeField] private LayerMask _raycastLayerMask = ~0; // ~0表示选中所有层
    [SerializeField] private float _maxRayDistance = 500f;

    private bool _isMouseDown;
    private bool _hasHit;
    // 当前射线检测的碰撞信息
    private RaycastHit _currentHit;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void Update()
    {
        _isMouseDown = Input.GetMouseButtonDown(0);
        _hasHit = false;

        if (!_isMouseDown)
        {
            return;
        }

        // 核心逻辑：防止点击UI时穿透到3D场景
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            return;
        }

        Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);
        if (Physics.Raycast(ray, out _currentHit, _maxRayDistance, _raycastLayerMask))
        {
            _hasHit = true;
        }
    }

    // 鼠标是否按下
    public bool IsMouseClick()
    {
        return _isMouseDown;
    }

    // 获取鼠标点击的射线
    public Ray GetMouseRay()
    {
        Camera mainCamera = Camera.main;
        if (mainCamera == null) return default;
        return mainCamera.ScreenPointToRay(Input.mousePosition);
    }

    // 射线是否击中了物体，如果返回true，则hitObject和hitPoint会被赋值为击中的物体和击中点
    public bool TryGetHit(out GameObject hitObject, out Vector3 hitPoint)
    {
        if (!_hasHit)
        {
            hitObject = null;
            hitPoint = Vector3.zero;
            return false;
        }

        hitObject = _currentHit.collider.gameObject;
        hitPoint = _currentHit.point;
        return true;
    }

    // 获取当前射线检测的碰撞信息
    public RaycastHit GetCurrentHit()
    {
        return _currentHit;
    }
}