using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.AI;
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
    private float _expectedTargetState = 0f;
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

        Debug.Log($"[Input] hit={hit.collider.name}, parent={hit.collider.transform.parent?.name}, layer={LayerMask.LayerToName(hit.collider.gameObject.layer)}");

        string itemId = interactSys.GetItem(hit);

        Debug.Log($"[Input] itemId={itemId ?? "null"}, dist={Vector3.Distance(_mainActor.transform.position, hit.point):F2}");

        if (!string.IsNullOrEmpty(itemId))
        {
            float distance = Vector3.Distance(_mainActor.transform.position, hit.point);

            if (distance <= _interactRange)
            {
                interactSys.Apply(Command.Switch, new List<string> { itemId });
                _pendingInteractId = null;
                _isClickMoving = false;
            }
            else
            {
                _pendingInteractId = itemId;
                _isClickMoving = true;

                var states = interactSys.GetItemState(itemId);
                if (states != null && states.ContainsKey("switch_state"))
                {
                    _expectedTargetState = states["switch_state"] == 1f ? 0f : 1f;
                }
                else
                {
                    _expectedTargetState = 1f;
                }

                Vector3 moveTarget;
                if (!TryResolveInteractMoveTarget(hit, out moveTarget))
                {
                    Debug.LogWarning($"[Input] {itemId} 附近没有可达 NavMesh，取消寻路");
                    _pendingInteractId = null;
                    _isClickMoving = false;
                    return;
                }

                Debug.Log($"[Input] MoveTo interact target={itemId}, moveTarget={moveTarget}");

                if (!_mainActor.TryMoveTo(moveTarget, false))
                {
                    Debug.LogWarning($"[Input] TryMoveTo 失败，目标={moveTarget}");
                    _pendingInteractId = null;
                    _isClickMoving = false;
                }
            }
        }
        else if (hit.normal.y > .7f && ((1 << hit.collider.gameObject.layer) & _floorLayerMask) != 0)
        {
            _pendingInteractId = null;
            _isClickMoving = true;

            Vector3 floorTarget = hit.point;

            if (NavMesh.SamplePosition(floorTarget, out NavMeshHit floorNavHit, 2f, NavMesh.AllAreas))
            {
                floorTarget = floorNavHit.position;
            }
            bool is_running = IsRunPressed();
            bool ok = _mainActor.TryMoveTo(floorTarget, is_running);
            _isClickMoving = ok;

            var agent = _mainActor.GetComponent<NavMeshAgent>();
            Debug.Log($"[Input] Floor TryMoveTo ok={ok}, hitPoint={hit.point}, moveTarget={floorTarget}, actorPos={_mainActor.transform.position}, isOnNavMesh={(agent != null && agent.isOnNavMesh)}");
        }
    }


    public bool IsRunPressed()
    {
        if (_currentState != SystemState.Wander) return false;
        return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    }


    /// <summary>
    /// 计算可交互物体的近距离寻路目标：
    /// 1. 优先使用物体下的 InteractPoint；
    /// 2. 没有则向下射线找门窗正下方地面；
    /// 3. 最后小半径采样 NavMesh，避免吸附到太远处。
    /// </summary>
    private bool TryResolveInteractMoveTarget(RaycastHit hit, out Vector3 target)
    {
        target = hit.point;

        var baseInteractable = hit.collider.GetComponentInParent<InteractableBase>();
        if (baseInteractable != null)
        {
            Transform interactPoint = baseInteractable.transform.Find("InteractPoint");
            if (interactPoint != null)
            {
                target = interactPoint.position;

                if (NavMesh.SamplePosition(target, out NavMeshHit ipHit, 1.0f, NavMesh.AllAreas))
                {
                    target = ipHit.position;
                }
                return true;
            }

            // 没有 InteractPoint：从命中点向下找地面
            Ray downRay = new Ray(hit.point + Vector3.up * 0.2f, Vector3.down);
            if (Physics.Raycast(downRay, out RaycastHit groundHit, 6f, _floorLayerMask, QueryTriggerInteraction.Ignore))
            {
                Vector3 groundCandidate = groundHit.point;

                if (NavMesh.SamplePosition(groundCandidate, out NavMeshHit groundNavHit, 1.2f, NavMesh.AllAreas))
                {
                    target = groundNavHit.position;
                    return true;
                }
            }
        }

        // 兜底：对命中点小半径采样，不要用 4 米大半径
        if (NavMesh.SamplePosition(hit.point, out NavMeshHit rawHit, 1.5f, NavMesh.AllAreas))
        {
            target = rawHit.position;
            return true;
        }

        return false;
    }

    private void CheckPendingInteraction()
    {
        if (!_isClickMoving && string.IsNullOrEmpty(_pendingInteractId)) return;

        _checkTimer += Time.deltaTime;
        if (_checkTimer < _checkInterval) return;
        _checkTimer = 0f;

        var interactSys = MainSystem.Instance.GetSubSystem<InteractSystem>(SubSystemType.Interact);
        if (interactSys == null) return;

        // 触发半径恢复为 _interactRange，不再强制放大到 3 米
        float triggerRadius = _interactRange;
        float stopCheckRadius = triggerRadius;
        float checkHeight = 5.0f;

        if (!_mainActor.IsBusy)
        {
            _isClickMoving = false;

            if (!string.IsNullOrEmpty(_pendingInteractId))
            {
                List<string> nearItemsWhenStopped = interactSys.GetItemsInRange(
                    _mainActor.transform.position, stopCheckRadius, checkHeight);

                if (!nearItemsWhenStopped.Contains(_pendingInteractId))
                {
                    Debug.Log($"[Input] 寻路结束但未进入范围，放弃交互 {_pendingInteractId}, actorPos={_mainActor.transform.position}");
                    _pendingInteractId = null;
                    return;
                }
            }
            else
            {
                return;
            }
        }

        if (!string.IsNullOrEmpty(_pendingInteractId))
        {
            var states = interactSys.GetItemState(_pendingInteractId);
            if (states != null && states.ContainsKey("switch_state"))
            {
                float currentState = states["switch_state"];

                if (currentState == _expectedTargetState)
                {
                    _pendingInteractId = null;
                    _isClickMoving = false;
                    return;
                }
            }

            List<string> nearItems = interactSys.GetItemsInRange(
                _mainActor.transform.position, triggerRadius, checkHeight);

            if (nearItems.Contains(_pendingInteractId))
            {
                Debug.Log($"[Input] 进入交互范围，执行 {_pendingInteractId}");

                interactSys.Apply(Command.Switch, new List<string> { _pendingInteractId });
                _pendingInteractId = null;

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