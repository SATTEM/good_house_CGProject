using UnityEngine;

public class Window : SwitchableBase
{
    [Header("手动设置滑动的距离（X轴）")]
    public float _openDistance = -0.5f; // 负数代表向左滑，正数代表向右滑

    private Transform _leftFrame, _leftGlass;
    private Vector3 _leftFrameClosed, _leftFrameOpen;
    private Vector3 _leftGlassClosed, _leftGlassOpen;

    protected override void Awake()
    {
        base.Awake();

        _leftFrame = transform.Find("LeftFrame");
        _leftGlass = transform.Find("Left");

        // 只要找到了左侧物体，记录它现在的坐标（哪怕是0）
        if (_leftFrame)
        {
            _leftFrameClosed = _leftFrame.localPosition;
            // 打开位置 = 初始位置 + 我们手动给的偏移量
            _leftFrameOpen = _leftFrameClosed + new Vector3(_openDistance, 0, 0);
        }
        if (_leftGlass)
        {
            _leftGlassClosed = _leftGlass.localPosition;
            _leftGlassOpen = _leftGlassClosed + new Vector3(_openDistance, 0, 0);
        }
    }

    public override void Switch()
    {
        switch_state = !switch_state;

        // 移动
        if (_leftFrame) _leftFrame.localPosition = switch_state ? _leftFrameOpen : _leftFrameClosed;
        if (_leftGlass) _leftGlass.localPosition = switch_state ? _leftGlassOpen : _leftGlassClosed;
    }
}