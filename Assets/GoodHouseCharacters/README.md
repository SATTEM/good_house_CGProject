# Good House 角色系统

适配仓库的 Unity 2022.3.62f3c1。命名空间为 `GoodHouse.Characters`。将本目录放在 `Assets/GoodHouseCharacters` 下使用。系统不依赖第三方插件，寻路使用 Unity 内置 `NavMeshAgent`。

本模块实现仓库现有的 `ISubSystem`，向 `MainSystem` 注册为 `SubSystemType.Character`。主系统的 `ResetAllSubSystems` 会调用 `ExitScript` 恢复演示前角色；状态切换本身不自动开始演示。可通过 `MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character)` 获取它。

## 快速运行

1. 在 Unity 中执行 **Good House → Characters → Create Demo Assets**，生成 `Demo` 模型目录、预制体和带 `Idle/Walk/Run/Wave` 的 Animator Controller。该模型是胶囊体，只用于验证接口。
2. 在有地面和已烘焙 NavMesh 的场景中创建空对象，挂载 `CharacterSystem` 与 `CharacterDemo`。将生成的 `DemoCatalog` 拖到 `CharacterSystem.Catalog`。
3. Play 后依次按 **Load example script → Enter script mode → Next time step**。第二次按 **Next time step** 会让角色转向。可在前一步还未完成时连续按按钮：后续步骤会排队，待当前步骤结束才执行。按 **Exit and restore** 恢复演示前的角色对象。
4. 如果 `Move` 返回失败，检查起点与终点都在可连通的 NavMesh 上。地面和门所在区域需要先烘焙；`NavMeshAgent` 无法穿过完全封闭的静态门。

## 模型目录与对象 ID

`CharacterCatalog` 是静态模型 ID 表。每个 `Model` 绑定一个预制体、可选 Animator Controller、移动速度、状态名，以及可手动播放的动画 ID 列表。模型 ID 如 `Demo` 可被多个角色对象共享；对象 ID 如 `Steve` 在当前系统中唯一。重复对象 ID 和未知模型 ID 会被拒绝。

```csharp
var spawn = new CharacterSpawn {
    modelId = "Demo", objectId = "Steve",
    position = new Vector3(2, 0, 2),
    eulerAngles = Vector3.zero, visible = true
};
system.TryCreate(spawn, out var actor, out var error);
actor.SetVisible(false);
actor.TryMoveTo(new Vector3(4, 0, 4), false, ok => Debug.Log(ok));
actor.TryPlayAnimation("Wave", ok => Debug.Log(ok));
system.TryRemove("Steve");
```

`TryCreateBatch` 会先校验整张初始化表。同表重复 ID 不会产生任何对象。`TryRemove` 会取消协程、停止导航并销毁角色对象。手动播放动画使用 Animator 协程，不阻塞主线程；新动画会中断旧动画。根运动被禁用，动作结束或中断后恢复 `Idle` 姿态，角色位置和旋转不因动画改变。`TryPlayAnimation` 还会检查 Animator 是否真的包含对应状态。

## 脚本数据结构（实现时设计）

`CharacterScript` 有两张表：

- `initialCharacters: List<CharacterSpawn>`：每项为 `[modelId, objectId, position, eulerAngles, visible]`。
- `steps: List<CharacterStep>`：每项为 `[index, commands]`，时间步 `index` 必须严格递增。
- `CharacterCommand` 为 `[objectId, operation, vector, animationId, visible, run]`。`Move` 使用 `vector` 作为目标点并可用 `run` 选择速度；`Face` 使用 `vector` 作为欧拉角；`PlayAnimation` 使用 `animationId`；`SetVisible` 使用 `visible`。

同一步中每个对象 ID 最多出现一次。`LoadScript` 只保存并校验数据，不执行动作；它检查模型、对象、操作和动画 ID。调用 `InitAsScript` 后，当前角色对象暂存并隐藏，按初始化表创建演示角色。每次 `PerformScript` 提交一个时间步，内部队列串行执行；同一步的不同角色并行执行，待全部完成后发出 `StepFinished(index, success)`。`ExitScript` 删除演示对象并恢复原对象实例、位置、旋转和可见性。进入演示模式时，原对象正在执行的导航或动画会被取消。

## 门和场景接入

角色每帧检查 1.2 米内的碰撞体；其 MonoBehaviour 若实现 `ICharacterDoor`，会调用 `OpenForCharacter(actor)`。门组件应打开门并确保 NavMesh 上有通路，例如预先设置可通行的门洞或链接。系统会先计算完整路径，若门在关闭时切断整条 NavMesh，需在场景层给门设置可通行链接/路径，或在命令前打开门。

## 人物素材的取舍

现有 `大作业2/人物模型素材包` 的 Rocketbox 人物可替换 `Demo` 预制体，并将对应动画片段配置到 Animator 与目录中。该包共约 168 MB，且 `Point` 只是候选演示手势，尚无确认的精确指向动画。本模块先提供可运行的轻量演示资产生成器，不将整包复制进仓库，也不宣称已实现 `Point`。如接入 Rocketbox，保留其 MIT 许可并按素材包 `使用说明.md` 配置 Generic 骨骼与贴图。

## 限制

- 场景需要可连通的 NavMesh。系统不会自动烘焙，也不会创建 NavMeshSurface。
- 默认胶囊体演示仅验证流程；最终人物外观和精确指向动画需按项目美术资源配置。
- 编辑器生成器需要在 Unity 内运行；本交付的静态检查不等同于 Unity 实机编译和播放验证。
