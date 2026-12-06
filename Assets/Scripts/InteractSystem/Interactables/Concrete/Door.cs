using UnityEngine;

public class Door : SwitchableBase
{
    private Transform _realDoor; // 用来存储真正需要旋转的门板节点
    private Quaternion _closedRot;

    protected override void Awake()
    {
        base.Awake();

        // 根据截图层级：寻找 Frame1 下的 Door
        _realDoor = transform.Find("Frame1/Door");

        if (_realDoor != null)
        {
            // 记录这个真实门板初始关闭时的旋转角度
            _closedRot = _realDoor.localRotation;
        }
        else
        {
            Debug.LogError($"[{GetID()}] 找不到子物体 'Frame1/Door'，请检查模型的层级结构！");
        }
    }

    public override void Switch()
    {
        switch_state = !switch_state;

        if (_realDoor != null)
        {
            // 旋转真正的门板子物体
            _realDoor.localRotation = switch_state ?
                Quaternion.Euler(_closedRot.eulerAngles + new Vector3(0, 90, 0)) :
                _closedRot;
        }
    }
}