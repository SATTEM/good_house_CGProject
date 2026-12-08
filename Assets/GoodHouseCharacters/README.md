# Good House 角色系统

角色系统代码位于 `Assets/GoodHouseCharacters`；独立人物素材目录位于 `Assets/Arts/Characters`，其中包含两名 Microsoft Rocketbox 人物、男女各七个 FBX 动画、贴图、六个 URP `.mat` 材质及 MIT 许可。适配 Unity 2022.3.62f3c1。本地交付中两部分分别位于 `GoodHouseCharacters` 和 `Assets/Arts/Characters`。

## 打开演示

1. 使用项目指定的 Unity 版本打开工程，等待素材导入。
2. 执行菜单 **Good House → Characters → Build Rocketbox Demo**。工具读取 `Assets/Arts/Characters/Materials` 中的 `.mat`，将其绑定到模型的 body、head、opacity 材质槽，生成 `RocketboxGenerated/Male.prefab`、`Female.prefab`、对应 Animator Controller 和 `RocketboxCatalog.asset`，并保存 `Scenes/RocketboxDemo.unity`。
3. 打开演示场景，点击 Play。场景运行时从地面网格生成演示用 NavMesh；正式场景应使用自身烘焙的 NavMesh。
4. 左上角依次点击 **Load example script**、**Enter script mode**、**Next time step**。第一次时间步让男女角色相向移动，第二次播放左右演示手势，第三次改变朝向和可见性。快速连续点击会排队。点击 **Exit and restore** 恢复演示前的原角色。

## 接口与数据格式

`CharacterCatalog` 将静态模型 ID `Male`、`Female` 映射到预制体、Animator、移动速度和支持的动画 ID。`CharacterSystem.TryCreate(CharacterSpawn, out actor, out error)` 以模型 ID 创建角色，并以独立的对象 ID 注册；`TryRemove(objectId)` 取消操作并销毁对象。`TryCreateBatch` 在批量创建前检查未知模型和重复对象 ID。`CharacterActor` 提供 `SetVisible`、`TryMoveTo`、`TryPlayAnimation`、`Face`、`CancelAction` 和 `TryGetHeadPose(out position, out rotation)`。头部接口返回世界坐标系下的头骨位置与朝向；Generic Rocketbox 模型使用 `Bip01 Head` 骨骼。

`CharacterScript` 包含：

| 字段 | 格式 | 用途 |
| --- | --- | --- |
| `initialCharacters` | `[modelId, objectId, position, eulerAngles, visible]` | 演示开始时的角色表；对象 ID 不得重复 |
| `steps` | `[index, commands]` | 严格递增的时间步 |
| `commands` | `[objectId, operation, vector, animationId, visible, run]` | 每个角色每步最多一个操作 |

`Move` 将 `vector` 当目标点；`Face` 将其当欧拉角；`PlayAnimation` 使用 `animationId`；`SetVisible` 使用 `visible`。`LoadScript` 仅保存和校验数据，不执行。`InitAsScript` 隐藏并暂存现有角色，再按初始化表生成演示角色。每次 `PerformScript` 排队一个时间步，同一步的不同角色并行，全部完成后触发 `StepFinished(index, success)`。`ExitScript` 删除演示角色并恢复原角色实例、位置、旋转和可见性；进入演示模式时原角色的在途动作会取消。

系统实现仓库的 `ISubSystem`，注册为 `SubSystemType.Character`。调用 `MainSystem.Instance.GetSubSystem<CharacterSystem>(SubSystemType.Character)` 可获取实例；主系统统一重置时会退出演示模式。

## 动画、寻路与门

素材提供 `Idle`、`Walk`、`SitIdle`、`SitDown`、`StandUp` 和左右 `Presentation...PointCandidate`。后两者是演示手势，**不是已确认的精确食指指向动画**，目录中保留 `PointCandidate` 名称。`Run` 使用加速的 `Walk` 动画。手动动画以协程运行，新的动作会中断旧动作；禁用根运动，并在结束或中断时恢复 Idle 姿态。若目录或 Animator 不包含指定动画，调用会失败。

寻路使用 `NavMeshAgent`。场景需要从起点到终点的可通行 NavMesh。角色接近带 `ICharacterDoor` 的碰撞体时调用 `OpenForCharacter`；演示场景的 `CharacterSwingDoor` 会自动旋转开门。正式场景若关闭的门在 NavMesh 上切断路径，需为门洞提供可通行路径或链接。

## 素材来源与验证

人物及动画来自 [Microsoft Rocketbox](https://github.com/microsoft/Microsoft-Rocketbox)，按 MIT 许可分发，见 `Assets/Arts/Characters/License/LICENSE.md`。导入设置位于 `Assets/Arts/Characters/Editor/RocketboxAssetSetup.cs`。六个 `.mat` 使用 URP Lit 的 Specular 工作流，body/head 绑定 BaseColor、Normal、SpecularGloss，opacity 使用 Alpha Clipping。两名人物约 7440/8732 个三角面，均有 80 个 LimbNode 骨骼；素材清单和源文件在相邻的 `大作业2/人物模型素材包`。

源码已使用本机 Unity 6 随附程序集完成 C# 编译检查。当前执行环境缺少有效 Unity Editor 许可证，未能实际运行菜单生成器和 Play 模式；在 Unity 2022 项目中首次打开时仍需检查 FBX 导入后的外观、骨骼映射、足底位置和动画播放。
