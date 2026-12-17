# Good House UI

在 Unity 2022.3 的 HouseMain 场景运行。House_UI_Demo 可单独预览界面，场景数据依赖相应子系统。

## 模式和组件

HouseUIManager 的 Configured Presets 可覆盖 overview、presentation。漫游仅保留右下角返回总览按钮。组件 ID 为 StatePanel、TipPanel、MainScreen、OverviewPanel、DemostratePanel、WanderExitButton。OverviewToggle 控制总览侧栏，demo 是临时场景选择列表。主相机直接渲染全屏，透明显示区和热力图不拦截射线。

进入漫游先退出环境脚本，再通过 IHouseTimeController 或 EnvironmentSystem 设置正午。返回总览后由相机系统恢复俯视。建筑系统可实现 IHouseBuildingView 的 SetRoofVisible 和 CheckLighting。缺少该接口时，UI 临时隐藏 Roof 系列渲染器并根据太阳高度调用交互系统开关灯。

## 总览

温度页按相机视线与室内采样平面的交点绘制温度遮罩，空调和物件控制通过 InteractSystem.GetItemState 和 Apply 调用。恢复默认会还原首次进入总览时记录的环境温度和空调状态。物件修改跨模式保留。光照页显示屋顶并提供时间滑条。机位是独立于子面板的右侧总览面板，提供鸟瞰、正门以及客厅、餐厅、厨房和卧室机位；在光照、光伏发电、物件子面板下可同时使用并保留当前子面板内容，仅在温度、通风子面板下隐藏且自动回到鸟瞰。选择非鸟瞰机位时自动显示屋顶，鸟瞰和其他默认总览页隐藏屋顶。通风和光照临时打开关闭的窗户，离开页面恢复，光照时间也会恢复，进入漫游时使用正午。通风面板复用原 Ventilation 场景的风路特效，光伏发电面板复用原 Solar 场景的配电线路特效，线路覆盖全部可交互空调与灯具；数据分别位于 Assets/Configs/Overview/VentilationEffects.asset 与 SolarEffects.asset，并在 HouseUIDemoBootstrap 的 Overview 字段中绑定。发电数据读取 PowerPlane 的 power 和 value。

## 演示

演示列表在每次打开时动态扫描 Assets/Demostrations 下的子目录，只显示包含 Demostrate.asset 的场景。Demostrate.asset 是 DemostrateMeta ScriptableObject，字段 scriptName、description、length、hideRoof 分别表示标题、说明、时间步数量和是否隐藏屋顶。构建时 DemostrateSystem 将目录元信息写入构建副本。

每个演示场景按子系统拆分为子目录，例如 `<ID>/CameraSystem/InitializeTable.asset`、`CameraScript.asset`，`<ID>/CharacterSystem/InitializeTable.asset`、`CharacterScript.asset`，`<ID>/VFXSystem/VFXScript.asset`，以及可选的 `<ID>/EnvironmentSystem/EnvironmentScript.asset`、`<ID>/InteractSystem/InteractScript.asset`、`<ID>/UISystem/PromptScript.asset`。`DemostrateSystem` 按约定由 `LoadScript` 加载并校验这些脚本，再由 `InitScript` 保存现场、应用初始化表并把时间步设为 0；`Next` 统一推进子系统，`Terminate` 退出或加载失败时回滚角色、相机（含 FOV）、环境、特效、交互物件和屋顶状态。仅在子系统确认完成当前时间步后更新进度。`PromptScript.asset` 为每个时间步提供讲解字幕，UI 通过 `DemostrateSystem.CurrentPrompt` 在进入演示和每次推进后显示，包括最后一步的讲解；`PhoneScript.asset` 按时间步提供手机弹出界面的应用名、标题、正文、按钮文案、图标与 `Info/Alert/Success` 色调，UI 通过 `DemostrateSystem.CurrentPhone` 显示或隐藏模拟手机，并带弹入动画和警报强调脉冲；`InteractScript.asset` 使用 `Toggle`、`SetOn`、`SetOff`、`Reset` 驱动交互物件。`Demo01` 是“火灾应急”三步演示：厨房起火并在第一步弹出手机火情警报与自动报警界面、一名室内居民沿客厅通道迅速撤离到远处、消防员到场用水枪扑灭明火；`SmartHome` 是“智慧家居”两步演示：屋外居民通过手机模拟界面远程启动空调、卧室镜头展示空调导风板打开，不使用信号线特效。底栏可切换场景、推进、重新播放或退出。外部可用 auto_presentation、presentation_next、presentation_restart 命令。
