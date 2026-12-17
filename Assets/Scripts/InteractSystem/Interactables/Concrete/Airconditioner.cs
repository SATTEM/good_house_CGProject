using UnityEngine;

public class AirConditioner : ChangableBase
{
    private Transform _indoorDirection;
    private Transform _outdoorFans;
    private Transform _fanPivot; // 动态生成的旋转中心轴心
    [SerializeField] private float louverOpenAngle = -50f;
    [SerializeField] private float louverClosedAngle = -80f;
    [SerializeField] private float louverTransitionDuration = 1.2f;
    private float _louverAngle;
    private float _louverStartAngle;
    private float _louverTargetAngle;
    private float _louverElapsed;
    private bool _louverMoving;

    protected override void Awake()
    {
        base.Awake();

        _indoorDirection = transform.Find("Indoor/Direction");
        _outdoorFans = transform.Find("Outdoor/Fans");
        if (_indoorDirection != null)
        {
            _louverAngle = _indoorDirection.localEulerAngles.x;
            if (_louverAngle > 180f) _louverAngle -= 360f;
            _louverStartAngle = _louverTargetAngle = _louverAngle;
        }

        // 如果找到了风扇，就在代码里为它创建一个几何中心轴心
        if (_outdoorFans != null)
        {
            // 1. 新建一个空物体作为轴心
            GameObject pivotObj = new GameObject("FanPivot_Dynamic");
            _fanPivot = pivotObj.transform;

            // 2. 让它和风扇原来的父节点平级
            _fanPivot.SetParent(_outdoorFans.parent);

            // 3. 计算风扇的几何中心（Bounds.center）
            Renderer fanRenderer = _outdoorFans.GetComponentInChildren<Renderer>();
            if (fanRenderer != null)
            {
                _fanPivot.position = fanRenderer.bounds.center;
            }
            else
            {
                _fanPivot.position = _outdoorFans.position; // 兜底方案
            }

            // 4. 把风扇塞进这个新轴心里，并保持世界坐标不变
            _outdoorFans.SetParent(_fanPivot, true);
        }
    }

    public override void Switch()
    {
        switch_state = !switch_state;
        if (_indoorDirection)
        {
            _louverStartAngle = _louverAngle;
            _louverTargetAngle = switch_state ? louverOpenAngle : louverClosedAngle;
            _louverElapsed = 0f;
            _louverMoving = Mathf.Abs(_louverTargetAngle - _louverAngle) > 0.01f;
            if (!_louverMoving || louverTransitionDuration <= 0f)
            {
                _louverMoving = false;
                _louverAngle = _louverTargetAngle;
                ApplyLouverAngle();
            }
        }
    }

    private void ApplyLouverAngle()
    {
        if (_indoorDirection == null) return;
        _indoorDirection.localRotation = Quaternion.Euler(_louverAngle,
            _indoorDirection.localEulerAngles.y, _indoorDirection.localEulerAngles.z);
    }

    private void Update()
    {
        if (_indoorDirection != null && _louverMoving)
        {
            _louverElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_louverElapsed / louverTransitionDuration);
            float smooth = t * t * (3f - 2f * t);
            _louverAngle = Mathf.Lerp(_louverStartAngle, _louverTargetAngle, smooth);
            ApplyLouverAngle();
            if (t >= 1f)
            {
                _louverMoving = false;
                _louverAngle = _louverTargetAngle;
                ApplyLouverAngle();
            }
        }

        // 旋转我们新建的轴心，而不是直接旋转风扇
        if (switch_state && _fanPivot != null)
        {
            _fanPivot.Rotate(Vector3.right, 500f * Time.deltaTime, Space.Self);
        }
    }
}