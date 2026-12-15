# Good House 角色系统

角色系统代码位于 `Assets/GoodHouseCharacters`；独立人物素材目录位于 `Assets/Arts/Characters`，其中包含两名 Microsoft Rocketbox 人物、男女各七个 FBX 动画、贴图、六个 URP `.mat` 材质及 MIT 许可。适配 Unity 2022.3.62f3c1。本地交付中两部分分别位于 `GoodHouseCharacters` 和 `Assets/Arts/Characters`。

## 打开演示

1. 使用项目指定的 Unity 版本打开工程，等待素材导入。
2. 执行菜单 **Good House → Characters → Build Rocketbox Demo**。工具读取 `Assets/Arts/Characters/Materials` 中的 `.mat`，将其绑定到模型的 body、head、opacity 材质槽，生成 `RocketboxGenerated/Male.prefab`、`Female.prefab`、对应 Animator Controller 和 `RocketboxCatalog.asset`，并保存 `Scenes/RocketboxDemo.unity`。
3. 打开演示场景，点击 Play。场景运行时从地面网格生成演示用 NavMesh；正式场景应使用自身烘焙的 NavMesh。
4. 左上角依次点击 **Load example script**、**Enter script mode**、**Next time step**。第一次时间步让男女角色相向移动，第二次播放左右演示手势，第三次改变朝向和可见性。快速连续点击会排队。点击 **Exit and restore** 恢复演示前的原角色。

## 接口与数据格式

按 `脚本表` 的资产组织方式，场景文件应在 `Assets/Demostrations/<场景名>/CharacterSystem/` 下分别保存 `InitializeTable.asset` 和 `CharacterScript.asset`。在 Unity 中分别使用 `Create > Good House > Character Initialize Table` 与 `Create > Good House > Character Script` 创建。前者的 `initialCharacters` 每项填 `modelId`、`objectId`、`position`、`eulerAngles`、`visible`；后者的 `steps` 每项填严格递增的 `index` 和 `commands`。每条命令填 `objectId`、`operation` 及其参数：`Move` 用 `vector` 作为世界目标点并用 `run` 选行走/奔跑，`Face` 用 `vector` 作为欧拉角，`PlayAnimation` 用 `animationId`，`SetVisible` 用 `visible`。同一角色在同一时间步最多一条命令。

演示系统调用 `LoadScript(table, asset, out error)` 校验并加载两个资产，之后调用 `InitAsScript(out error)`，每步调用一次 `PerformScript()`，结束时调用 `ExitScript()`。相机系统可调用 `TryGetHeadPose(objectId, out position, out rotation)` 取得头骨世界位姿；输入管理系统可调用 `TrySetFacing(objectId, worldDirection)`，小于等于 55 度时按相对身体的水平夹角转头并保留头骨原有姿态，否则转动身体。该接口不取消正在进行的寻路；射线命中子物体时可调用 `TryGetFromHit(hitObject, out actor)` 反查角色。

`CharacterCatalog` 将静态模型 ID `Male`、`Female` 映射到预制体、Animator、移动速度和支持的动画 ID。`CharacterSystem.TryCreate(CharacterSpawn, out actor, out error)` 以模型 ID 创建角色，并以独立的对象 ID 注册；`TryRemove(objectId)` 取消操作并销毁对象。`TryCreateBatch` 在批量创建前检查未知模型和重复对象 ID。`CharacterActor` 提供 `SetVisible`、`TryMoveTo`、`TryPlayAnimation`、`Face`、`CancelAction` 和 `TryGetHeadPose(out position, out rotation)`。头部接口返回世界坐标系下的头骨位置与朝向；Generic Rocketbox 模型使用 `Bip01 Head` 骨骼。

主场景 `HouseMain` 的 `CharacterSystem.roamingPlayer` 配置为 `Male` / `Player`，在进入 `Wander` 时按场景入口坐标 `(0, 0, 10)` 创建一次，供相机绑定。离开演示状态时自动调用 `ExitScript()` 恢复原角色。角色预制体的 `NavMeshAgent` 默认禁用；初始化和首次移动时仅在出生点附近找到匹配 Agent 类型的 NavMesh 后启用并贴合网格。场景无烘焙网格时，角色系统按出生点附近 StaticCollider 层的碰撞体构建运行时网格，排除可开关门，销毁时释放。若仍无法贴合网格，移动会返回失败。Wander 下读取 GetMoveInput()，按视角的水平朝向移动，经过门时通过交互系统查询并打开关闭的门。

`CharacterScript` 包含：

| 字段 | 格式 | 用途 |
| --- | --- | --- |
| `initialCharacters` | `[modelId, objectId, position, eulerAngles, visible]` | 演示开始时的角色表；对象 ID 不得重复 |
| `steps` | `[index, commands]` | 严格递增的时间步 |
| `commands` | `[objectId, operation, vector, animationId, visible, run]` | 每个角色每步最多一个操作 |

`Move` 将 `vector` 当目标点；`Face` 将其当欧拉角；`PlayAnimation` 使用 `animationId`；`SetVisible` 使用 `visible`。`LoadScript` 仅保存和校验数据，不执行。`InitAsScript` 暂停并保存现有角色的位置、骨骼姿态、Animator 状态、可见性和在途动作，再按初始化表生成演示角色，并在创建后核查 Animator 状态。每次 `PerformScript` 排队一个时间步，同一步的不同角色并行，全部完成后触发 `StepFinished(index, success)`。`ExitScript` 删除演示角色并恢复原角色及在途动作；移动路径会从保存的位置重新计算。

系统实现仓库的 `ISubSystem`，注册为 `SubSystemType.Character`。调用 `MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character)` 可获取实例；主系统统一重置时会退出演示模式。

## 动画、寻路与门

素材提供 `Idle`、`Walk`、`SitIdle`、`SitDown`、`StandUp` 和左右 `Presentation...PointCandidate`。后两者是演示手势，**不是已确认的精确食指指向动画**，目录中保留 `PointCandidate` 名称。`Run` 使用加速的 `Walk` 动画。手动动画以协程运行，新的动画会中断旧动画；开始前保存位置、朝向、骨骼姿态、Animator 状态和在途移动，结束或中断后恢复并继续原移动。若目录或 Animator 不包含指定动画，调用会失败。

寻路使用 `NavMeshAgent`。若首次路径不通，角色会扫描前往目标的路线、请求 `ICharacterDoor` 开门，并在三秒内重算路径。演示门使用可雕刻的 `NavMeshObstacle`，收到开门请求后移除阻挡并旋转。正式场景仍需提供可更新的 NavMesh、门洞或 NavMesh 链接；静态烘焙进地面的封闭墙不会因门旋转自动变为可通行。

## 素材来源与验证

人物及动画来自 [Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox)，按 MIT 许可分发，见 `Assets/Arts/Characters/License/LICENSE.md`。导入设置位于 `Assets/Arts/Characters/Editor/RocketboxAssetSetup.cs`。六个 `.mat` 使用 URP Lit 的 Specular 工作流，body/head 绑定 BaseColor、Normal、SpecularGloss，opacity 使用 Alpha Clipping。两名人物约 7440/8732 个三角面，均有 80 个 LimbNode 骨骼；素材清单和源文件在相邻的 `大作业2/人物模型素材包`。

源码已使用本机 Unity 6 随附程序集完成 C# 编译检查。当前执行环境缺少有效 Unity Editor 许可证，未能实际运行菜单生成器和 Play 模式；在 Unity 2022 项目中首次打开时仍需检查 FBX 导入后的外观、骨骼映射、足底位置、动画播放与状态恢复。

漫游时按住鼠标右键拖动视角，左键点选，WASD 移动。小幅水平转动先转头，超过 55 度转身。角色离开漫游时隐藏。

男女模型的 Run 状态以 Idle 为基础姿势。CharacterActor 根据实际移动距离驱动双侧髋、膝、肩、肘和躯干，步幅周期为 2.05 米。项目依赖 AI Navigation 1.1.7，保留已有的导航数据和运行时导航逻辑。
