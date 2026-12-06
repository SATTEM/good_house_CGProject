using UnityEngine;

public class AirConditioner : ChangableBase
{
    private Transform _indoorDirection;
    private Transform _outdoorFans;
    private Transform _fanPivot; // 动态生成的旋转中心轴心

    protected override void Awake()
    {
        base.Awake();

        _indoorDirection = transform.Find("Indoor/Direction");
        _outdoorFans = transform.Find("Outdoor/Fans");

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
            float targetX = switch_state ? -50f : -80f;
            _indoorDirection.localRotation = Quaternion.Euler(targetX, _indoorDirection.localEulerAngles.y, _indoorDirection.localEulerAngles.z);
        }
    }

    private void Update()
    {
        // 旋转我们新建的轴心，而不是直接旋转风扇
        if (switch_state && _fanPivot != null)
        {
            _fanPivot.Rotate(Vector3.right, 500f * Time.deltaTime, Space.Self);
        }
    }
}