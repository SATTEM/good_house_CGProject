using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using GoodHouse.Characters; // 引入角色系统命名空间

[DefaultExecutionOrder(-50)]
public class InputSystem : MonoBehaviour, ISubSystem
{
    public static InputSystem Instance { get; private set; }

    [Header("射线与层设置")]
    [SerializeField] private LayerMask _raycastLayerMask = ~0;
    [SerializeField] private float _maxRayDistance = 500f;
    [Tooltip("地板的Layer，用于判断是否点击地面")]
    [SerializeField] private LayerMask _floorLayerMask;

    [Header("交互与移动设置")]
    [SerializeField] private float _interactRange = 2.0f;
    [SerializeField] private float _mouseSensitivity = 5.0f;
    [Tooltip("场景中玩家控制的角色的对象ID")]
    [SerializeField] private string _mainCharacterId = "Player";

    private bool _isMouseDown;
    private bool _hasHit;
    private RaycastHit _currentHit;
    private SystemState _currentState = SystemState.Overview;

    // 角色与交互状态缓存
    private CharacterActor _mainActor;
    private string _pendingInteractId = null;
    private float _expectedTargetState = 0f; // 记录玩家的期望目标状态（0表示想关门，1表示想开门）
    private float _checkTimer = 0f;
    private float _checkInterval = 0.2f;

    // 核心状态锁：记录角色是不是正在因为点击而寻路移动
    private bool _isClickMoving = false;

    public SubSystemType SystemType => SubSystemType.Input;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (MainSystem.Instance != null)
            MainSystem.Instance.RegisterSubSystem(this);
    }

    private void OnDestroy()
    {
        if (MainSystem.Instance != null)
            MainSystem.Instance.UnregisterSubSystem(this);
    }

    public void OnSystemStateChange(SystemState newState)
    {
        _currentState = newState;
        // 切换状态时，清空所有待办任务和移动锁
        _pendingInteractId = null;
        _isClickMoving = false;
    }

    public void ResetToDefault(SystemState newState) { }

    private void Update()
    {
        // 1. Overview 和 Demostrate 状态下，输入静默
        if (_currentState != SystemState.Wander)
        {
            _isMouseDown = false;
            return;
        }

        // 2. 尝试获取主控角色
        if (_mainActor == null)
        {
            var charSys = MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character);
            if (charSys != null)
            {
                // 通过约定的 ID 获取主控角色
                if (!charSys.TryGet(_mainCharacterId, out _mainActor)) return;
            }
            else return;
        }

        HandleMouseLook();
        HandleMouseClick();
        CheckPendingInteraction();
    }

    private void HandleMouseLook()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
        if (!Input.GetMouseButton(1) || Input.GetMouseButton(0)) return;
        float x = Input.GetAxis("Mouse X");
        float y = Input.GetAxis("Mouse Y");
        if (x != 0f || y != 0f)
            _mainActor.RotateView(x * _mouseSensitivity, -y * _mouseSensitivity);
    }

    private void HandleMouseClick()
    {
        _currentHit = default;
        _isMouseDown = Input.GetMouseButtonDown(0) && !Input.GetMouseButton(1);
        _hasHit = false;

        if (!_isMouseDown) return;
        // 防止点击 UI 穿透
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        Camera mainCamera = Camera.main;
        if (mainCamera == null) return;

        Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);
        if (Physics.Raycast(ray, out _currentHit, _maxRayDistance, _raycastLayerMask))
        {
            _hasHit = true;
            ProcessClick(_currentHit);
        }
    }

    private void ProcessClick(RaycastHit hit)
    {
        var interactSys = MainSystem.Instance.GetSubSystem<InteractSystem>(SubSystemType.Interact);
        if (interactSys == null || _mainActor == null) return;

        // 获取射线打中的是否是可交互物件
        string itemId = interactSys.GetItem(hit);

        if (!string.IsNullOrEmpty(itemId))
        {
            // 【情况 A：点中了可交互物体】
            float distance = Vector3.Distance(_mainActor.transform.position, hit.collider.transform.position);

            if (distance <= _interactRange)
            {
                // 在范围内：直接交互
                interactSys.Apply(Command.Switch, new List<string> { itemId });
                _pendingInteractId = null;
                _isClickMoving = false;
            }
            else
            {
                // 不在范围内：记录任务，让角色走过去
                _pendingInteractId = itemId;
                _isClickMoving = true;

                // 记录点击瞬间门的状态。如果是开(1)，期望变关(0)；如果是关(0)，期望变开(1)
                var states = interactSys.GetItemState(itemId);
                if (states != null && states.ContainsKey("switch_state"))
                {
                    _expectedTargetState = states["switch_state"] == 1f ? 0f : 1f;
                }
                else
                {
                    _expectedTargetState = 1f; // 如果获取不到状态，默认期望开门
                }

                if (!_mainActor.TryMoveTo(hit.collider.transform.position, false))
                {
                    _pendingInteractId = null;
                    _isClickMoving = false;
                }
            }
        }
        else if (hit.normal.y > .7f && ((1 << hit.collider.gameObject.layer) & _floorLayerMask) != 0)
        {
            // 【情况 B：点中了地板】
            _pendingInteractId = null;
            _isClickMoving = true;

            // 让角色寻路走到点击点
            _isClickMoving = _mainActor.TryMoveTo(hit.point, false);
        }
    }

    private void CheckPendingInteraction()
    {
        if (!_isClickMoving && string.IsNullOrEmpty(_pendingInteractId)) return;

        _checkTimer += Time.deltaTime;
        if (_checkTimer < _checkInterval) return;
        _checkTimer = 0f;

        // 如果角色停止了移动（到达地板点，或者寻路失败）
        if (!_mainActor.IsBusy)
        {
            _isClickMoving = false;
            if (string.IsNullOrEmpty(_pendingInteractId)) return;
        }

        // 如果带有交互任务，检查距离和状态
        if (!string.IsNullOrEmpty(_pendingInteractId))
        {
            var interactSys = MainSystem.Instance.GetSubSystem<InteractSystem>(SubSystemType.Interact);
            if (interactSys == null) return;

            // 【防双重开门/远距离关门】：获取当前状态，判断是否和期望一致
            var states = interactSys.GetItemState(_pendingInteractId);
            if (states != null && states.ContainsKey("switch_state"))
            {
                float currentState = states["switch_state"];

                // 如果当前状态 == 期望状态（说明角色走过去的过程中，门已经被角色系统 ICharacterDoor 自动改变了）
                if (currentState == _expectedTargetState)
                {
                    _pendingInteractId = null;
                    _isClickMoving = false;
                    return;
                }
            }

            // 检查是否进入了交互范围
            List<string> nearItems = interactSys.GetItemsInRange(_mainActor.transform.position, _interactRange, 2.0f);

            if (!_isClickMoving && !nearItems.Contains(_pendingInteractId))
            {
                _pendingInteractId = null;
                return;
            }
            if (nearItems.Contains(_pendingInteractId))
            {
                // 强制执行交互
                interactSys.Apply(Command.Switch, new List<string> { _pendingInteractId });
                _pendingInteractId = null;

                // 强制打断寻路，停在原地
                _mainActor.CancelAction();
                _isClickMoving = false;
            }
        }
    }

    // ================= 暴露给角色系统的输入接口 =================
    public Vector2 GetMoveInput()
    {
        if (_currentState != SystemState.Wander) return Vector2.zero;

        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");
        Vector2 input = new Vector2(horizontal, vertical).normalized;

        // 如果用键盘移动，自动打断点击寻路
        if (input.magnitude > 0.1f && _isClickMoving)
        {
            _isClickMoving = false;
            _pendingInteractId = null;
            _mainActor.CancelAction();
        }

        return input;
    }

    // ================= 旧版射线接口保留 =================
    public bool IsMouseClick() => _isMouseDown;
    public Ray GetMouseRay() { Camera c = Camera.main; return c != null ? c.ScreenPointToRay(Input.mousePosition) : default; }
    public bool TryGetHit(out GameObject hitObject, out Vector3 hitPoint)
    {
        if (!_hasHit) { hitObject = null; hitPoint = Vector3.zero; return false; }
        hitObject = _currentHit.collider.gameObject; hitPoint = _currentHit.point; return true;
    }
    public RaycastHit GetCurrentHit() => _currentHit;
}