using UnityEngine;

public class Gate : SwitchableBase
{
    private Transform _leftDoor, _rightDoor;
    private Quaternion _leftClosed, _rightClosed;

    protected override void Awake()
    {
        base.Awake();
        _leftDoor = transform.Find("Left"); // 必须找名为 Left 的子物体
        _rightDoor = transform.Find("Right");
        if (_leftDoor) _leftClosed = _leftDoor.localRotation;
        if (_rightDoor) _rightClosed = _rightDoor.localRotation;
    }

    public override void Switch()
    {
        switch_state = !switch_state;
        if (_leftDoor) _leftDoor.localRotation = switch_state ? Quaternion.Euler(_leftClosed.eulerAngles + new Vector3(0, 90, 0)) : _leftClosed;
        if (_rightDoor) _rightDoor.localRotation = switch_state ? Quaternion.Euler(_rightClosed.eulerAngles + new Vector3(0, -90, 0)) : _rightClosed;
    }
}