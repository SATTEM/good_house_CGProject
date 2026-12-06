using UnityEngine;

public class SingleWindow : SwitchableBase
{
    private Transform _windowPane;
    private Quaternion _closedRot;

    protected override void Awake()
    {
        base.Awake();
        _windowPane = transform.Find("Window"); // 子物体名必须叫 Window
        if (_windowPane) _closedRot = _windowPane.localRotation;
    }

    public override void Switch()
    {
        switch_state = !switch_state;
        if (_windowPane) _windowPane.localRotation = switch_state ? Quaternion.Euler(_closedRot.eulerAngles + new Vector3(0, -90, 0)) : _closedRot;
    }
}