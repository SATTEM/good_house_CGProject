// 这是一个用于测试主系统状态切换和输入系统射线检测的脚本。
// 它监听键盘输入以切换主系统的状态，并在鼠标点击时检测是否击中了物体。
// 这里用主键盘上方的数字键1、2、3来切换状态，分别对应Wander、Demostrate和Overview状态。
using UnityEngine;

public class TestMainAndInput : MonoBehaviour
{
    private void Update()
    {
        // 测试主系统状态切换
        if (Input.GetKeyDown(KeyCode.Alpha1))
            MainSystem.Instance.SwitchTo(SystemState.Wander);

        if (Input.GetKeyDown(KeyCode.Alpha2))
            MainSystem.Instance.SwitchTo(SystemState.Demostrate);

        if (Input.GetKeyDown(KeyCode.Alpha3))
            MainSystem.Instance.SwitchTo(SystemState.Overview);

        // 测试输入系统射线检测
        if (InputSystem.Instance.IsMouseClick() &&
            InputSystem.Instance.TryGetHit(out GameObject hitObject, out Vector3 hitPoint))
        {
            Debug.Log($"<color=green>[InputTest] 击中物体: {hitObject.name}，坐标: {hitPoint}</color>");
        }
    }
}