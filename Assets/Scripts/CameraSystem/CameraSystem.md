# CameraSystem 脚本化接口

脚本 **资产** 按 `脚本表` 的拼写放在 `Assets/Demostrations/<场景名>/CameraSystem/`，使用 Unity 的 `Create > Good House > Camera Initialize Table` 创建 `InitializeTable.asset`，`Create > Good House > Camera Script` 创建 `CameraScript.asset`。C# 源码仍放在已有的 `Assets/Scripts/`，无需新增脚本目录。

| 资产 / 字段 | 类型 | 含义 |
| --- | --- | --- |
| `InitializeTable.asset / camera` | `CameraPose` | 演示开始时唯一主摄像机的机位 |
| `CameraPose.standId` | `string` | 非空时引用 `CameraStand.standId`，忽略下面两个字段 |
| `CameraPose.position` | `Vector3` | 不用机位 ID 时的世界坐标 |
| `CameraPose.eulerAngles` | `Vector3` | 不用机位 ID 时的欧拉角，单位为度 |
| `CameraPose.fieldOfView` | `float` | 目标机位同时指定的垂直视场角；0 表示保持当前 FOV，合法范围为 10–120 |
| `CameraScript.asset / steps` | `List<CameraStep>` | 按 `index` 严格递增的时间步；每步一条相机命令 |
| `CameraStep.command.operation` | `CameraOperation` | `Set`、`Move`、`MoveEase`、`Orbit`、`Bind`、`Unbind`、`Arc`、`OrbitEase`、`Zoom`、`Shake` |
| `command.pose` | `CameraPose` | `Set`、`Move`、`MoveEase`、`Arc` 的目标机位 |
| `command.duration` | `float` | 移动、弧线、环绕、变焦或震动的持续秒数，非负；`Shake` 必须大于 0 |
| `command.orbitCenter`, `orbitDegrees` | `Vector3`, `float` | `Orbit` / `OrbitEase` 的中心和绕世界竖轴旋转角度 |
| `command.characterId` | `string` | `Bind` 的角色对象 ID |
| `command.controlPoint` | `Vector3` | `Arc` 的世界坐标控制点；二次贝塞尔曲线向它弯曲但不经过它 |
| `command.fieldOfView` | `float` | `Zoom` 的目标垂直视场角（10–120） |
| `command.shakeAmplitude`, `shakeFrequency` | `float`, `float` | `Shake` 的震动幅度（度，0–45）与频率（0–60） |

`CameraStand` 是另一个 ScriptableObject，包含 `standId`、`position`、`eulerAngles`、`description`。在 `CameraSystem.stands` 中登记后，`Load(standId, out position, out rotation, out description)` 才能解析 ID。ID 应唯一。`Bind` 每帧通过 `CharacterSystem.TryGetHeadPose` 跟随角色头骨的世界位置和朝向；目标角色不存在时自动解除绑定。
主场景使用 Assets/Configs 下的 Overview（正上方俯视）和 GateOut（正门）两个机位。进入 Wander 时尝试绑定 Player，角色稍后创建时持续重试。手动 Unbind 会取消重试。返回总览或进入演示时切换到 Overview，之后可由演示脚本指定初始机位。`Move` 和 `Orbit` 的持续时间为 0 时会立即完成，不占用后续时间步。

电影化运镜补充：
- `Arc`：从当前位置沿二次贝塞尔曲线平滑飞到 `pose`，同时插值朝向；`controlPoint` 控制弧线的外扩方向与幅度，`pose.fieldOfView` 非 0 时同步变焦。
- `OrbitEase`：与 `Orbit` 相同地绕 `orbitCenter` 旋转并始终 `LookAt` 中心，但角速度使用 SmoothStep 缓入缓出，适合作为镜头收尾的缓慢环绕。
- `Zoom`：位置和朝向不变，只把 FOV 平滑变焦到 `command.fieldOfView`；与机位 `Set` / `MoveEase` 配合可形成推近、拉远和焦点转移。
- `Shake`：在当前机位叠加逐渐衰减的平移与旋转噪声，结束后精确回到原位姿，适合火灾、撞击或警报氛围。
- `Set` / `Move` / `MoveEase` / `Arc` 的 `pose.fieldOfView > 0` 时会把视场角作为该机位的一部分应用或同步插值，避免切换镜头后遗留上一镜头的长焦 FOV。

一段与设计文档示例对应的资产填写方式：初始化表 `camera.position = 正门上方坐标`、`camera.eulerAngles = 朝向房屋的角度`；`steps[0] = { index: 1, operation: Move, pose: 背面上方坐标和角度, duration: 4 }`；`steps[1] = { index: 2, operation: Set, pose.standId: "GateOut" }`。先创建并在 `stands` 登记 `GateOut` 机位。真实坐标由场景制作者填写。

调用方按顺序执行：`LoadScript(initializeTable, cameraScript, out error)` 仅校验并加载；`InitAsScript(out error)` 保存现有位置、朝向、FOV 和绑定并应用初始化表；每次 `PerformScript()` 排队一个时间步，当前移动完成后再执行下一步，完成时触发 `StepFinished(index, success)`；`ExitScript()` 停止运镜并恢复原位姿、FOV 和绑定。`Set` 与 `Move` 同时提供 `(Vector3, Quaternion)` 和机位 ID 重载。`DemostrateSystem` 会按约定自动从 `Assets/Demostrations/<ID>/CameraSystem/` 加载并调度相机资产；进入演示状态时不会提前覆盖现场相机，退出时统一恢复。
